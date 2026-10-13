using System.Text;
using System.Text.Json;
using deeplynx.helpers.Clients;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;
using OpenSearch.Net;

namespace deeplynx.helpers.Search;

/// <summary>
/// Drains `deeplynx.search_outbox` and syncs the corresponding `search_records` rows into
/// OpenSearch. Only registered (via Program.cs) when `ENABLE_SEARCH_SYNC=true`.
/// </summary>
public class SearchSyncWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SearchSyncWorker> _logger;

    private DateTime _lastStatsLog = DateTime.MinValue;
    private static readonly TimeSpan StatsLogInterval = TimeSpan.FromMinutes(1);

    public SearchSyncWorker(IServiceScopeFactory scopeFactory, ILogger<SearchSyncWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var startupScope = _scopeFactory.CreateScope();
        var initialSettings = startupScope.ServiceProvider.GetRequiredService<OpenSearchSettings>();

        var backoffMs = initialSettings.SyncPollMs;
        var maxBackoffMs = Math.Max(initialSettings.SyncPollMs * 32, 60_000);

        while (!stoppingToken.IsCancellationRequested)
        {
            bool didWork;
            int pollMs;
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var settings = scope.ServiceProvider.GetRequiredService<OpenSearchSettings>();
                var dataSource = scope.ServiceProvider.GetRequiredService<NpgsqlDataSource>();
                var client = scope.ServiceProvider.GetRequiredService<IOpenSearchLowLevelClient>();

                pollMs = settings.SyncPollMs;
                didWork = await RunIterationAsync(settings, dataSource, client, stoppingToken);
                backoffMs = pollMs;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Search sync iteration failed; backing off {BackoffMs}ms", backoffMs);
                didWork = false;
                pollMs = backoffMs;
                backoffMs = Math.Min(backoffMs * 2, maxBackoffMs);
            }

            await TryLogStatsAsync(stoppingToken);

            if (didWork) continue;

            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(pollMs), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>
    /// Runs a single outbox iteration. Returns true if a full batch of record rows was
    /// processed (meaning the caller should loop again immediately instead of waiting).
    /// </summary>
    private async Task<bool> RunIterationAsync(
        OpenSearchSettings settings,
        NpgsqlDataSource dataSource,
        IOpenSearchLowLevelClient client,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);

        var gotLock = await TryAcquireAdvisoryLockAsync(connection, tx, ct);
        if (!gotLock)
        {
            await tx.CommitAsync(ct);
            return false;
        }

        await ExpandFanOutAsync(connection, tx, settings, ct);

        var claimed = await ClaimRecordRowsAsync(connection, tx, settings, ct);
        if (claimed.Count == 0)
        {
            await tx.CommitAsync(ct);
            return false;
        }

        var collapsed = Collapse(claimed);
        var documents = await SearchRecordReader.ReadAsync(connection, collapsed.Keys, ct);
        var documentsById = documents.ToDictionary(d => d.Id);

        var existingIds = await LoadExistingRecordIdsAsync(connection, tx, collapsed.Keys, ct);

        var deletes = new List<long>();
        var indexes = new List<SearchRecordDocument>();
        var skippedBug = new List<long>();

        foreach (var id in collapsed.Keys)
        {
            if (documentsById.TryGetValue(id, out var doc))
            {
                indexes.Add(doc);
            }
            else if (!existingIds.Contains(id))
            {
                deletes.Add(id);
            }
            else
            {
                // The record exists but search_records didn't return it: a view bug.
                skippedBug.Add(id);
            }
        }

        if (skippedBug.Count > 0)
        {
            _logger.LogError(
                "search_records view did not return rows for existing record ids {Ids}; leaving outbox rows in place",
                skippedBug);
        }

        var bulkResult = await SendBulkAsync(client, settings, indexes, deletes, collapsed, ct);

        var succeededIds = new HashSet<long>();
        foreach (var (id, outcome) in bulkResult)
        {
            if (outcome.Success) succeededIds.Add(id);
        }

        await ApplyOutboxOutcomesAsync(connection, tx, claimed, succeededIds, bulkResult, skippedBug, ct);

        await tx.CommitAsync(ct);

        return claimed.Count >= settings.SyncBatchSize;
    }

    /// <summary>
    /// Tries to acquire the single-active-processor advisory lock for the duration of the
    /// transaction, so only one worker instance drains the outbox at a time.
    /// </summary>
    private static async Task<bool> TryAcquireAdvisoryLockAsync(
        NpgsqlConnection connection, NpgsqlTransaction tx, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT pg_try_advisory_xact_lock(hashtext('deeplynx.search_outbox'))", connection, tx);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is bool b && b;
    }

    /// <summary>
    /// Expands non-`record` fan-out rows (class/tag/sensitivity_label/
    /// project renames) into `record` rows for every affected record, then deletes the fan-out
    /// row. Claims up to a batch worth at a time with `FOR UPDATE SKIP LOCKED`.
    /// </summary>
    private async Task ExpandFanOutAsync(
        NpgsqlConnection connection, NpgsqlTransaction tx, OpenSearchSettings settings, CancellationToken ct)
    {
        var fanOutRows = new List<(long OutboxId, string EntityType, long EntityId)>();

        await using (var claimCmd = new NpgsqlCommand(
            @"SELECT id, entity_type, entity_id FROM deeplynx.search_outbox
              WHERE entity_type != 'record'
              ORDER BY id LIMIT @batchSize FOR UPDATE SKIP LOCKED",
            connection, tx))
        {
            claimCmd.Parameters.AddWithValue("batchSize", settings.SyncBatchSize);
            await using var reader = await claimCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                fanOutRows.Add((reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2)));
            }
        }

        if (fanOutRows.Count == 0) return;

        foreach (var (outboxId, entityType, entityId) in fanOutRows)
        {
            var selectRecordIdsSql = entityType switch
            {
                "class" => "SELECT id FROM deeplynx.records WHERE class_id = @entityId",
                "project" => "SELECT id FROM deeplynx.records WHERE project_id = @entityId",
                "tag" => "SELECT record_id AS id FROM deeplynx.record_tags WHERE tag_id = @entityId",
                "sensitivity_label" => "SELECT record_id AS id FROM deeplynx.record_labels WHERE label_id = @entityId",
                _ => null
            };

            if (selectRecordIdsSql is null)
            {
                _logger.LogError("Unknown search_outbox entity_type '{EntityType}' for outbox id {OutboxId}", entityType, outboxId);
            }
            else
            {
                await using var insertCmd = new NpgsqlCommand(
                    $@"INSERT INTO deeplynx.search_outbox (entity_type, entity_id, op)
                       SELECT 'record', id, 'U' FROM ({selectRecordIdsSql}) affected",
                    connection, tx);
                insertCmd.Parameters.AddWithValue("entityId", entityId);
                await insertCmd.ExecuteNonQueryAsync(ct);
            }

            await using var deleteCmd = new NpgsqlCommand(
                "DELETE FROM deeplynx.search_outbox WHERE id = @id", connection, tx);
            deleteCmd.Parameters.AddWithValue("id", outboxId);
            await deleteCmd.ExecuteNonQueryAsync(ct);
        }
    }

    /// <summary>
    /// Claims up to a batch worth of pending `record` outbox rows (excluding rows that have
    /// hit <see cref="OpenSearchSettings.SyncMaxAttempts"/>) with `FOR UPDATE SKIP LOCKED`, so
    /// concurrent processors never claim the same row.
    /// </summary>
    private static async Task<List<(long OutboxId, long RecordId, int Attempts)>> ClaimRecordRowsAsync(
        NpgsqlConnection connection, NpgsqlTransaction tx, OpenSearchSettings settings, CancellationToken ct)
    {
        var rows = new List<(long, long, int)>();

        await using var cmd = new NpgsqlCommand(
            @"SELECT id, entity_id, attempts FROM deeplynx.search_outbox
              WHERE entity_type = 'record' AND attempts < @maxAttempts
              ORDER BY id LIMIT @batchSize FOR UPDATE SKIP LOCKED",
            connection, tx);
        cmd.Parameters.AddWithValue("maxAttempts", settings.SyncMaxAttempts);
        cmd.Parameters.AddWithValue("batchSize", settings.SyncBatchSize);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add((reader.GetInt64(0), reader.GetInt64(1), reader.GetInt32(2)));
        }

        return rows;
    }

    /// <summary>
    /// Collapses claimed outbox rows by record id, keeping the highest outbox id (used as the
    /// OpenSearch document version) per record.
    /// </summary>
    private static Dictionary<long, long> Collapse(List<(long OutboxId, long RecordId, int Attempts)> claimed)
    {
        var collapsed = new Dictionary<long, long>();
        foreach (var (outboxId, recordId, _) in claimed)
        {
            if (!collapsed.TryGetValue(recordId, out var currentVersion) || outboxId > currentVersion)
            {
                collapsed[recordId] = outboxId;
            }
        }
        return collapsed;
    }

    /// <summary>
    /// Returns which of the given record ids still exist, used to distinguish an OpenSearch
    /// delete (record gone) from a `search_records` view bug (record exists but didn't come
    /// back from <see cref="SearchRecordReader"/>).
    /// </summary>
    private static async Task<HashSet<long>> LoadExistingRecordIdsAsync(
        NpgsqlConnection connection, NpgsqlTransaction tx, IReadOnlyCollection<long> ids, CancellationToken ct)
    {
        var existing = new HashSet<long>();
        if (ids.Count == 0) return existing;

        await using var cmd = new NpgsqlCommand(
            "SELECT id FROM deeplynx.records WHERE id = ANY(@ids)", connection, tx);
        cmd.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = ids.ToArray() });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            existing.Add(reader.GetInt64(0));
        }

        return existing;
    }

    private readonly record struct BulkOutcome(bool Success, string? Error);

    /// <summary>
    /// Sends one `_bulk` request for the collapsed indexes/deletes and inspects the per-item
    /// results. The overall HTTP status alone is not sufficient: individual items can fail
    /// in an otherwise-200 response.
    /// </summary>
    private static async Task<Dictionary<long, BulkOutcome>> SendBulkAsync(
        IOpenSearchLowLevelClient client,
        OpenSearchSettings settings,
        List<SearchRecordDocument> indexes,
        List<long> deletes,
        Dictionary<long, long> versions,
        CancellationToken ct)
    {
        var outcomes = new Dictionary<long, BulkOutcome>();
        if (indexes.Count == 0 && deletes.Count == 0) return outcomes;

        var sb = new StringBuilder();
        foreach (var doc in indexes)
        {
            var action = new { index = new { _id = doc.Id.ToString(), version = versions[doc.Id], version_type = "external" } };
            sb.AppendLine(JsonSerializer.Serialize(action));
            sb.AppendLine(JsonSerializer.Serialize(doc));
        }
        foreach (var id in deletes)
        {
            var action = new { delete = new { _id = id.ToString(), version = versions[id], version_type = "external" } };
            sb.AppendLine(JsonSerializer.Serialize(action));
        }

        var response = await client.BulkAsync<DynamicResponse>(
            settings.IndexAlias, PostData.String(sb.ToString()), ctx: ct);

        if (!response.Success)
        {
            throw new InvalidOperationException(
                $"OpenSearch bulk request failed: {response.Body ?? string.Empty}");
        }

        var items = response.Body.Get<List<object>>("items") ?? new List<object>();
        var orderedIds = indexes.Select(d => d.Id).Concat(deletes).ToList();

        for (var i = 0; i < items.Count && i < orderedIds.Count; i++)
        {
            var id = orderedIds[i];
            var isDelete = i >= indexes.Count;
            var itemDict = (Dictionary<string, object>)items[i];
            var opResult = (Dictionary<string, object>)itemDict[isDelete ? "delete" : "index"];

            var status = Convert.ToInt32(opResult["status"]);

            if (status is >= 200 and < 300)
            {
                outcomes[id] = new BulkOutcome(true, null);
            }
            else if (status == 409)
            {
                // version_conflict_engine_exception: a newer version is already indexed. Treat as success.
                outcomes[id] = new BulkOutcome(true, null);
            }
            else if (isDelete && status == 404)
            {
                // Deleting something already absent is a no-op success.
                outcomes[id] = new BulkOutcome(true, null);
            }
            else
            {
                var error = opResult.TryGetValue("error", out var errVal) ? errVal.ToString() : $"status {status}";
                outcomes[id] = new BulkOutcome(false, error);
            }
        }

        return outcomes;
    }

    /// <summary>
    /// Deletes outbox rows whose record synced successfully, and bumps `attempts`/`last_error`
    /// on the rest for retry. Rows for ids flagged in <paramref name="skippedBug"/> are left
    /// untouched for investigation.
    /// </summary>
    private static async Task ApplyOutboxOutcomesAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction tx,
        List<(long OutboxId, long RecordId, int Attempts)> claimed,
        HashSet<long> succeededIds,
        Dictionary<long, BulkOutcome> outcomes,
        List<long> skippedBug,
        CancellationToken ct)
    {
        var skippedSet = skippedBug.ToHashSet();
        var toDelete = new List<long>();
        var toRetry = new List<(long OutboxId, string Error)>();

        foreach (var (outboxId, recordId, _) in claimed)
        {
            if (skippedSet.Contains(recordId))
            {
                continue; // leave in place for investigation
            }

            if (succeededIds.Contains(recordId))
            {
                toDelete.Add(outboxId);
            }
            else
            {
                var error = outcomes.TryGetValue(recordId, out var outcome) ? outcome.Error : "unknown error";
                toRetry.Add((outboxId, error ?? "unknown error"));
            }
        }

        if (toDelete.Count > 0)
        {
            await using var cmd = new NpgsqlCommand(
                "DELETE FROM deeplynx.search_outbox WHERE id = ANY(@ids)", connection, tx);
            cmd.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = toDelete.ToArray() });
            await cmd.ExecuteNonQueryAsync(ct);
        }

        foreach (var (outboxId, error) in toRetry)
        {
            await using var cmd = new NpgsqlCommand(
                @"UPDATE deeplynx.search_outbox SET attempts = attempts + 1, last_error = @error WHERE id = @id",
                connection, tx);
            cmd.Parameters.AddWithValue("error", error);
            cmd.Parameters.AddWithValue("id", outboxId);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    private async Task TryLogStatsAsync(CancellationToken ct)
    {
        if (DateTime.UtcNow - _lastStatsLog < StatsLogInterval) return;
        _lastStatsLog = DateTime.UtcNow;

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var settings = scope.ServiceProvider.GetRequiredService<OpenSearchSettings>();
            var dataSource = scope.ServiceProvider.GetRequiredService<NpgsqlDataSource>();

            await using var connection = await dataSource.OpenConnectionAsync(ct);
            await using var cmd = new NpgsqlCommand(
                @"SELECT count(*) AS depth,
                         min(created_at) AS oldest_created_at,
                         count(*) FILTER (WHERE attempts >= @maxAttempts) AS dead_letter_count
                  FROM deeplynx.search_outbox",
                connection);
            cmd.Parameters.AddWithValue("maxAttempts", settings.SyncMaxAttempts);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                var depth = reader.GetInt64(0);
                var oldestCreatedAt = reader.IsDBNull(1) ? (DateTime?)null : reader.GetDateTime(1);
                var deadLetterCount = reader.GetInt64(2);
                var lagSeconds = oldestCreatedAt.HasValue
                    ? (DateTime.UtcNow - DateTime.SpecifyKind(oldestCreatedAt.Value, DateTimeKind.Utc)).TotalSeconds
                    : 0;

                _logger.LogInformation(
                    "search_outbox stats: depth={Depth} lag_seconds={LagSeconds} dead_letter_count={DeadLetterCount}",
                    depth, lagSeconds, deadLetterCount);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // shutting down
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to log search_outbox stats");
        }
    }
}
