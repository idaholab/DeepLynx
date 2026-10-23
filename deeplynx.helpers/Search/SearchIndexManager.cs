using System.Text;
using System.Text.Json;
using deeplynx.helpers.Clients;
using OpenSearch.Net;

namespace deeplynx.helpers.Search;

/// <summary>
/// Creates physical `deeplynx-records-{timestamp}` indexes from the embedded mapping resource
/// and manages the `deeplynx-records` alias that queries and writes actually target.
/// </summary>
public class SearchIndexManager
{
    private const string MappingResourceName = "deeplynx.helpers.Search.Resources.search-records-mapping.json";

    private readonly IOpenSearchLowLevelClient _client;
    private readonly OpenSearchSettings _settings;

    public SearchIndexManager(IOpenSearchLowLevelClient client, OpenSearchSettings settings)
    {
        _client = client;
        _settings = settings;
    }

    /// <summary>
    /// Ensures the alias exists, creating the first physical index and pointing the alias at it
    /// if it doesn't. Returns true when the existing index requires a full reindex because a
    /// field type changed. Idempotent and safe to call from multiple instances concurrently: an
    /// "already exists" response from either call is treated as success.
    /// </summary>
    public async Task<bool> EnsureAliasExistsAsync(CancellationToken cancellationToken = default)
    {
        var aliasExists = await _client.Indices.AliasExistsForAllAsync<StringResponse>(_settings.IndexAlias,
            ctx: cancellationToken);
        if (aliasExists.Success)
        {
            return await EnsureMappingUpToDateAsync(cancellationToken);
        }

        var indexName = NewPhysicalIndexName();

        var created = await CreateIndexAsync(indexName, _settings.Replicas, cancellationToken);
        if (!created.Success && !IsAlreadyExists(created))
        {
            throw new InvalidOperationException(
                $"Failed to create OpenSearch index '{indexName}': {created.Body ?? string.Empty}");
        }

        var aliasBody = BuildAliasActionsBody(add: indexName);
        var aliasResult = await _client.Indices.BulkAliasForAllAsync<StringResponse>(
            PostData.String(aliasBody), ctx: cancellationToken);

        if (!aliasResult.Success)
        {
            throw new InvalidOperationException(
                $"Failed to point alias '{_settings.IndexAlias}' at index '{indexName}': {aliasResult.Body ?? string.Empty}");
        }

        return false;
    }

    /// <summary>
    /// Pushes new fields from the embedded mapping resource onto the alias's existing physical
    /// index via `PUT _mapping`. Adding fields to an open index is allowed and idempotent, unlike
    /// changing an existing field's type or analyzer, so this is safe to call on every startup.
    /// </summary>
    public async Task<bool> EnsureMappingUpToDateAsync(CancellationToken cancellationToken = default)
    {
        var mappingProperties = LoadMappingProperties();
        var body = JsonSerializer.Serialize(new { properties = mappingProperties });

        var result = await _client.Indices.PutMappingAsync<StringResponse>(_settings.IndexAlias,
            PostData.String(body), ctx: cancellationToken);

        if (!result.Success)
        {
            if (result.Body?.Contains("cannot be changed from type", StringComparison.OrdinalIgnoreCase) == true)
            {
                return true;
            }

            throw new InvalidOperationException(
                $"Failed to update mapping for alias '{_settings.IndexAlias}': {result.Body ?? string.Empty}");
        }

        return false;
    }

    public async Task<StringResponse> CreateIndexAsync(
        string indexName,
        int replicas,
        CancellationToken cancellationToken = default)
    {
        var mapping = LoadMappingResource(replicas);
        return await _client.Indices.CreateAsync<StringResponse>(indexName, PostData.String(mapping),
            ctx: cancellationToken);
    }

    public async Task SwapAliasAsync(string removeIndex, string addIndex, CancellationToken cancellationToken = default)
    {
        var body = BuildAliasActionsBody(add: addIndex, remove: removeIndex);
        var result = await _client.Indices.BulkAliasForAllAsync<StringResponse>(
            PostData.String(body), ctx: cancellationToken);

        if (!result.Success)
        {
            throw new InvalidOperationException(
                $"Failed to swap alias '{_settings.IndexAlias}' from '{removeIndex}' to '{addIndex}': {result.Body ?? string.Empty}");
        }
    }

    public static string NewPhysicalIndexName()
        => $"deeplynx-records-{DateTime.UtcNow:yyyyMMddHHmmss}";

    /// <summary>
    /// Returns the physical index name(s) the alias currently points at.
    /// </summary>
    public async Task<IReadOnlyCollection<string>> GetAliasTargetsAsync(CancellationToken cancellationToken = default)
    {
        var response = await _client.Indices.GetAliasForAllAsync<DynamicResponse>(_settings.IndexAlias,
            ctx: cancellationToken);
        if (!response.Success) return [];

        var body = (DynamicDictionary)response.Body;
        return body.Keys.ToList();
    }

    /// <summary>
    /// Deletes a physical index. Refuses to delete an index the alias currently points at,
    /// since that would make the alias (and therefore search/sync) unresolvable.
    /// </summary>
    public async Task DeleteIndexAsync(string indexName, CancellationToken cancellationToken = default)
    {
        var targets = await GetAliasTargetsAsync(cancellationToken);
        if (targets.Contains(indexName))
        {
            throw new InvalidOperationException(
                $"Refusing to delete '{indexName}': the alias '{_settings.IndexAlias}' currently points at it.");
        }

        var result = await _client.Indices.DeleteAsync<StringResponse>(indexName, ctx: cancellationToken);
        if (!result.Success)
        {
            throw new InvalidOperationException(
                $"Failed to delete index '{indexName}': {result.Body ?? string.Empty}");
        }
    }

    private string BuildAliasActionsBody(string add, string? remove = null)
    {
        var actions = new List<object>();
        if (remove is not null)
        {
            actions.Add(new { remove = new { index = remove, alias = _settings.IndexAlias } });
        }
        actions.Add(new { add = new { index = add, alias = _settings.IndexAlias } });

        return JsonSerializer.Serialize(new { actions });
    }

    private static string LoadMappingResource(int replicas)
    {
        var template = ReadMappingResourceText();
        return template.Replace("__REPLICAS__", replicas.ToString());
    }

    /// <summary>
    /// Returns just the `mappings.properties` object from the embedded resource, as a raw JSON
    /// element, for use in a `PUT _mapping` body.
    /// </summary>
    private static JsonElement LoadMappingProperties()
    {
        var template = ReadMappingResourceText().Replace("__REPLICAS__", "0");
        using var document = JsonDocument.Parse(template);
        return document.RootElement.GetProperty("mappings").GetProperty("properties").Clone();
    }

    private static string ReadMappingResourceText()
    {
        var assembly = typeof(SearchIndexManager).Assembly;
        using var stream = assembly.GetManifestResourceStream(MappingResourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{MappingResourceName}' not found.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static bool IsAlreadyExists(StringResponse response)
        => response.HttpStatusCode == 400 && response.Body is not null &&
           response.Body.Contains("resource_already_exists_exception", StringComparison.OrdinalIgnoreCase);
}
