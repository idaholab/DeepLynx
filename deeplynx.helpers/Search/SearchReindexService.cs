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
    private const int PageSize = 500;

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
    /// kick-off; the rebuild itself continues in the background past request completion.
    /// </summary>
    public bool TryStart(CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
        {
            return false;
        }

        _ = Task.Run(() => RunAsync(cancellationToken), CancellationToken.None);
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

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var ids = await LoadPageIdsAsync(connection, lastId, cancellationToken);
            if (ids.Count == 0) break;

            var documents = await SearchRecordReader.ReadAsync(connection, ids, cancellationToken);
            await BulkIndexPageAsync(client, newIndex, documents, v0, cancellationToken);

            totalIndexed += documents.Count;
            lastId = ids[^1];

            if (ids.Count < PageSize) break;
        }

        await SetRefreshIntervalAsync(client, newIndex, "1s", cancellationToken);
        await RestoreReplicasAsync(client, newIndex, settings.Replicas, cancellationToken);
        await RefreshIndexAsync(client, newIndex, cancellationToken);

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

        _logger.LogInformation(
            "Full reindex complete: indexed {Total} records into '{NewIndex}'; alias '{Alias}' now points there. Previous index retained for rollback.",
            totalIndexed, newIndex, settings.IndexAlias);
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

    private static async Task BulkIndexPageAsync(
        IOpenSearchLowLevelClient client,
        string index,
        List<SearchRecordDocument> documents,
        long version,
        CancellationToken ct)
    {
        if (documents.Count == 0) return;

        var sb = new StringBuilder();
        foreach (var doc in documents)
        {
            var action = new { index = new { _id = doc.Id.ToString(), version, version_type = "external" } };
            sb.AppendLine(JsonSerializer.Serialize(action));
            sb.AppendLine(JsonSerializer.Serialize(doc));
        }

        var response = await client.BulkAsync<DynamicResponse>(index, PostData.String(sb.ToString()), ctx: ct);
        if (!response.Success)
        {
            throw new InvalidOperationException(
                $"Reindex bulk request failed against '{index}': {response.Body ?? string.Empty}");
        }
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
