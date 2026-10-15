using System.Diagnostics;
using System.Text;
using System.Text.Json;
using deeplynx.helpers.Clients;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using OpenSearch.Net;

namespace deeplynx.helpers.Search;

/// <summary>
/// Orchestrates a full rebuild of the records index into a new physical index, then atomically
/// swaps the alias. Runs fire-and-forget behind an in-memory single-flight guard (one rebuild per
/// instance); the advisory lock below additionally prevents concurrent rebuilds across instances.
/// The live <see cref="SearchSyncWorker"/> keeps writing to the old index through the alias while
/// a rebuild is running — after the swap, any outbox row newer than the rebuild's snapshot version
/// wins on the new index because of external versioning, so the worker is never paused.
/// </summary>
public class SearchReindexService
{
    private const int PageSize = 2000;
    private const long CountTolerance = 0;
    private const int BulkMaxAttempts = 5;
    private const int BulkInitialBackoffMs = 500;
    private const int BulkMaxBackoffMs = 8_000;

    internal readonly record struct BulkFailure(SearchRecordDocument Document, string Error, bool Retryable);
    // OpenSearch specific errors that can be resolved if retried
    private static readonly HashSet<string> RetryableBulkErrorTypes = new(StringComparer.Ordinal)
    {
        "es_rejected_execution_exception",
        "circuit_breaking_exception",
        "process_cluster_event_timeout_exception",
        "unavailable_shards_exception"
    };
    private static readonly int[] RetryableHTTPStatusCodes = [ 429, 502, 503, 504 ];

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SearchReindexService> _logger;

    private int _running;

    public SearchReindexService(IServiceScopeFactory scopeFactory, ILogger<SearchReindexService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public bool IsRunning => Volatile.Read(ref _running) == 1;

    /// <summary>
    /// Starts a reindex if one isn't already running on this instance. Returns false without
    /// starting anything if one is already in progress. The returned task represents only the
    /// kick-off; the rebuild itself continues in the background past request completion, so it
    /// must not be tied to the caller's (e.g. HTTP request's) CancellationToken.
    /// </summary>
    public bool TryStart()
    {
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
        {
            return false;
        }

        _ = Task.Run(() => RunAsync(CancellationToken.None), CancellationToken.None);
        return true;
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var settings = scope.ServiceProvider.GetRequiredService<OpenSearchSettings>();
            var dataSource = scope.ServiceProvider.GetRequiredService<NpgsqlDataSource>();
            var client = scope.ServiceProvider.GetRequiredService<IOpenSearchLowLevelClient>();
            var indexManager = scope.ServiceProvider.GetRequiredService<SearchIndexManager>();

            await using var lockConnection = await dataSource.OpenConnectionAsync(cancellationToken);
            var gotLock = await TryAcquireReindexLockAsync(lockConnection, cancellationToken);
            if (!gotLock)
            {
                _logger.LogInformation("Reindex already running on another instance; skipping.");
                return;
            }

            try
            {
                await RebuildAsync(settings, dataSource, client, indexManager, cancellationToken);
            }
            finally
            {
                await ReleaseReindexLockAsync(lockConnection, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Full reindex failed");
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    private async Task RebuildAsync(
        OpenSearchSettings settings,
        NpgsqlDataSource dataSource,
        IOpenSearchLowLevelClient client,
        SearchIndexManager indexManager,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);

        var v0 = await SnapshotOutboxVersionAsync(connection, cancellationToken);
        _logger.LogInformation("Starting full reindex; snapshot version v0={V0}", v0);

        var newIndex = SearchIndexManager.NewPhysicalIndexName();
        var created = await indexManager.CreateIndexAsync(newIndex, replicas: 0, cancellationToken);
        if (!created.Success)
        {
            throw new InvalidOperationException(
                $"Failed to create reindex target '{newIndex}': {created.Body ?? string.Empty}");
        }

        await SetRefreshIntervalAsync(client, newIndex, "-1", cancellationToken);

        long lastId = 0;
        long totalIndexed = 0;
        var page = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var ids = await LoadPageIdsAsync(connection, lastId, cancellationToken);
            if (ids.Count == 0) break;

            var documents = await SearchRecordReader.ReadAsync(connection, ids, cancellationToken);
            await BulkIndexPageAsync(client, newIndex, documents, v0, cancellationToken);

            totalIndexed += documents.Count;
            lastId = ids[^1];
            page++;

            _logger.LogInformation(
                "Reindex progress for '{NewIndex}': page {Page} indexed, {TotalIndexed} record(s) so far (last id={LastId}, elapsed={ElapsedMs}ms)",
                newIndex, page, totalIndexed, lastId, stopwatch.ElapsedMilliseconds);

            if (ids.Count < PageSize) break;
        }

        await SetRefreshIntervalAsync(client, newIndex, "1s", cancellationToken);
        await RestoreReplicasAsync(client, newIndex, settings.Replicas, cancellationToken);
        await RefreshIndexAsync(client, newIndex, cancellationToken);

        long sourceCount;
        await using (var sourceCountCmd = new NpgsqlCommand("SELECT count(*) FROM deeplynx.search_records", connection))
        {
            var result = await sourceCountCmd.ExecuteScalarAsync(cancellationToken);
            sourceCount = (long)(result ?? 0L);
        }

        var countResponse = await client.CountAsync<DynamicResponse>(newIndex, PostData.Empty, ctx: cancellationToken);
        if (!countResponse.Success)
        {
            throw new InvalidOperationException(
                $"Failed to count documents in '{newIndex}': {countResponse.Body ?? string.Empty}");
        }
        var indexedCount = ((DynamicDictionary)countResponse.Body).Get<long>("count");

        var countDiff = Math.Abs(sourceCount - indexedCount);

        _logger.LogInformation(
            "Reindex count validation for '{NewIndex}': source={SourceCount}, indexed={IndexedCount}, diff={Diff} (tolerance={Tolerance})",
            newIndex, sourceCount, indexedCount, countDiff, CountTolerance);

        if (countDiff > CountTolerance)
        {
            throw new InvalidOperationException(
                $"Reindex count validation failed for '{newIndex}': source={sourceCount}, indexed={indexedCount}, " +
                $"diff={countDiff} exceeds tolerance={CountTolerance}. Alias was not swapped; '{newIndex}' retained for inspection.");
        }

        var currentTargets = await indexManager.GetAliasTargetsAsync(cancellationToken);
        var currentAlias = currentTargets.FirstOrDefault();
        if (currentAlias is not null)
        {
            await indexManager.SwapAliasAsync(currentAlias, newIndex, cancellationToken);
        }
        else
        {
            // No existing alias target (should not normally happen, since startup ensures one
            // exists before the reindex endpoint can be reached); point it at the new index.
            await PointAliasAsync(client, settings.IndexAlias, newIndex, cancellationToken);
        }

        stopwatch.Stop();
        _logger.LogInformation(
            "Full reindex complete: indexed {Total} records into '{NewIndex}' in {ElapsedMs}ms; alias '{Alias}' now points there. Previous index retained for rollback.",
            totalIndexed, newIndex, stopwatch.ElapsedMilliseconds, settings.IndexAlias);
    }

    private static async Task<long> SnapshotOutboxVersionAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT COALESCE(max(id), 0) FROM deeplynx.search_outbox", connection);
        var result = await cmd.ExecuteScalarAsync(ct);
        return (long)(result ?? 0L);
    }

    private static async Task<List<long>> LoadPageIdsAsync(NpgsqlConnection connection, long lastId, CancellationToken ct)
    {
        var ids = new List<long>(PageSize);
        await using var cmd = new NpgsqlCommand(
            "SELECT id FROM deeplynx.search_records WHERE id > @lastId ORDER BY id LIMIT @pageSize", connection);
        cmd.Parameters.AddWithValue("lastId", lastId);
        cmd.Parameters.AddWithValue("pageSize", PageSize);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            ids.Add(reader.GetInt64(0));
        }

        return ids;
    }

    /// <summary>
    /// Sends a page as one or more bulk requests, retrying with exponential backoff on transient failures.
    /// </summary>
    internal async Task BulkIndexPageAsync(
        IOpenSearchLowLevelClient client,
        string index,
        List<SearchRecordDocument> documents,
        long version,
        CancellationToken ct)
    {
        if (documents.Count == 0) return;

        var pending = documents;
        var attempt = 0;
        var backoffMs = BulkInitialBackoffMs;

        while (true)
        {
            attempt++;

            DynamicResponse response;
            try
            {
                response = await SendBulkRequestAsync(client, index, pending, version, ct);
            }
            catch (Exception ex) when (attempt < BulkMaxAttempts && ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex,
                    "Reindex bulk request to '{Index}' threw (attempt {Attempt}/{MaxAttempts}); retrying in {BackoffMs}ms",
                    index, attempt, BulkMaxAttempts, backoffMs);
                await Task.Delay(backoffMs, ct);
                backoffMs = Math.Min(backoffMs * 2, BulkMaxBackoffMs);
                continue;
            }

            if (!response.Success)
            {
                bool isRetryable = RetryableHTTPStatusCodes.Contains(response.HttpStatusCode ?? 0) || response.HttpStatusCode is null; 
                if (attempt < BulkMaxAttempts && isRetryable)
                {
                    _logger.LogWarning(
                        "Reindex bulk request to '{Index}' failed (attempt {Attempt}/{MaxAttempts}, status={Status}); retrying in {BackoffMs}ms",
                        index, attempt, BulkMaxAttempts, response.HttpStatusCode, backoffMs);
                    await Task.Delay(backoffMs, ct);
                    backoffMs = Math.Min(backoffMs * 2, BulkMaxBackoffMs);
                    continue;
                }

                throw new InvalidOperationException(
                    $"Reindex bulk request failed against '{index}' after {attempt} attempt(s): {response.Body ?? string.Empty}");
            }

            var failures = ParseBulkFailures(response, pending);
            if (failures.Count == 0) return;

            var fatal = failures.Where(f => !f.Retryable).ToList();
            if (fatal.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Reindex bulk request against '{index}' had non-retryable failures: " +
                    string.Join("; ", fatal.Select(f => $"record_id={f.Document.Id}: {f.Error}")));
            }

            if (attempt >= BulkMaxAttempts)
            {
                throw new InvalidOperationException(
                    $"Reindex bulk request against '{index}' still had {failures.Count} failing record(s) after " +
                    $"{BulkMaxAttempts} attempts: " +
                    string.Join("; ", failures.Take(5).Select(f => $"record_id={f.Document.Id}: {f.Error}")));
            }

            _logger.LogWarning(
                "Reindex bulk request to '{Index}' had {FailureCount} retryable per-item failure(s) (attempt {Attempt}/{MaxAttempts}); retrying in {BackoffMs}ms",
                index, failures.Count, attempt, BulkMaxAttempts, backoffMs);

            pending = failures.Select(f => f.Document).ToList();
            await Task.Delay(backoffMs, ct);
            backoffMs = Math.Min(backoffMs * 2, BulkMaxBackoffMs);
        }
    }

    private static Task<DynamicResponse> SendBulkRequestAsync(
        IOpenSearchLowLevelClient client,
        string index,
        List<SearchRecordDocument> documents,
        long version,
        CancellationToken ct)
    {
        var sb = new StringBuilder();
        foreach (var doc in documents)
        {
            var action = new { index = new { _id = doc.Id.ToString(), version, version_type = "external" } };
            sb.AppendLine(JsonSerializer.Serialize(action));
            sb.AppendLine(JsonSerializer.Serialize(doc));
        }

        return client.BulkAsync<DynamicResponse>(index, PostData.String(sb.ToString()), ctx: ct);
    }

    /// <summary>
    /// Inspects per-item bulk results: the overall HTTP status alone is not sufficient, 
    /// since a bulk call can return 200 while individual items fail.
    /// </summary>
    internal static List<BulkFailure> ParseBulkFailures(DynamicResponse response, List<SearchRecordDocument> pending)
    {
        var failures = new List<BulkFailure>();
        List<object> items = response.Body.Get<List<object>>("items") ?? new List<object>();

        for (var i = 0; i < items.Count && i < pending.Count; i++)
        {
            var itemDict = (Dictionary<string, object>)items[i];
            var opResult = (Dictionary<string, object>)itemDict["index"];
            var status = Convert.ToInt32(opResult["status"]);

            if (status is >= 200 and < 300) continue;

            var errorObj = opResult.TryGetValue("error", out var errVal) ? errVal : null;
            var errorType = (errorObj as Dictionary<string, object>)?.GetValueOrDefault("type")?.ToString();
            var errorText = errorObj?.ToString() ?? $"status {status}";

            var retryable = RetryableHTTPStatusCodes.Contains(status)
                || (errorType is not null && RetryableBulkErrorTypes.Contains(errorType));

            failures.Add(new BulkFailure(pending[i], errorText, retryable));
        }

        return failures;
    }

    private static async Task SetRefreshIntervalAsync(
        IOpenSearchLowLevelClient client, string index, string interval, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(new { index = new { refresh_interval = interval } });
        var response = await client.Indices.UpdateSettingsAsync<StringResponse>(index, PostData.String(body), ctx: ct);
        if (!response.Success)
        {
            throw new InvalidOperationException(
                $"Failed to set refresh_interval={interval} on '{index}': {response.Body ?? string.Empty}");
        }
    }

    private static async Task RestoreReplicasAsync(
        IOpenSearchLowLevelClient client, string index, int replicas, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(new { index = new { number_of_replicas = replicas } });
        var response = await client.Indices.UpdateSettingsAsync<StringResponse>(index, PostData.String(body), ctx: ct);
        if (!response.Success)
        {
            throw new InvalidOperationException(
                $"Failed to restore number_of_replicas={replicas} on '{index}': {response.Body ?? string.Empty}");
        }
    }

    private static async Task RefreshIndexAsync(IOpenSearchLowLevelClient client, string index, CancellationToken ct)
    {
        var response = await client.Indices.RefreshAsync<StringResponse>(index, ctx: ct);
        if (!response.Success)
        {
            throw new InvalidOperationException($"Failed to refresh '{index}': {response.Body ?? string.Empty}");
        }
    }

    private static async Task PointAliasAsync(
        IOpenSearchLowLevelClient client, string alias, string index, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(new { actions = new[] { new { add = new { index, alias } } } });
        var response = await client.Indices.BulkAliasForAllAsync<StringResponse>(PostData.String(body), ctx: ct);
        if (!response.Success)
        {
            throw new InvalidOperationException(
                $"Failed to point alias '{alias}' at index '{index}': {response.Body ?? string.Empty}");
        }
    }

    private static async Task<bool> TryAcquireReindexLockAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT pg_try_advisory_lock(hashtext('deeplynx.search_reindex'))", connection);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is bool b && b;
    }

    private static async Task ReleaseReindexLockAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT pg_advisory_unlock(hashtext('deeplynx.search_reindex'))", connection);
        await cmd.ExecuteScalarAsync(ct);
    }
}
