namespace deeplynx.helpers.Clients;

/// <summary>
/// OpenSearch configuration, read once from environment variables at startup.
/// </summary>
public sealed record OpenSearchSettings(
    bool Enabled,
    string Url,
    string Username,
    string Password,
    string IndexAlias,
    int Replicas,
    int SyncBatchSize,
    int SyncPollMs,
    int SyncMaxAttempts,
    bool AllowInvalidCert,
    int SearchTimeoutMs)
{
    public const string DefaultIndexAlias = "deeplynx-records";

    public static OpenSearchSettings FromEnvironment()
    {
        var enabled = Environment.GetEnvironmentVariable("ENABLE_SEARCH_SYNC") == "true";

        var url = Environment.GetEnvironmentVariable("OPENSEARCH_URL") ?? string.Empty;
        var username = Environment.GetEnvironmentVariable("OPENSEARCH_USERNAME") ?? string.Empty;
        var password = Environment.GetEnvironmentVariable("OPENSEARCH_PASSWORD") ?? string.Empty;

        var indexAlias = Environment.GetEnvironmentVariable("OPENSEARCH_INDEX_ALIAS");
        indexAlias = string.IsNullOrWhiteSpace(indexAlias) ? DefaultIndexAlias : indexAlias;

        var replicas = ParseIntOrDefault(Environment.GetEnvironmentVariable("OPENSEARCH_REPLICAS"), 1);
        var batchSize = ParseIntOrDefault(Environment.GetEnvironmentVariable("SEARCH_SYNC_BATCH_SIZE"), 200);
        var pollMs = ParseIntOrDefault(Environment.GetEnvironmentVariable("SEARCH_SYNC_POLL_MS"), 2000);
        var maxAttempts = ParseIntOrDefault(Environment.GetEnvironmentVariable("SEARCH_SYNC_MAX_ATTEMPTS"), 10);

        var allowInvalidCert = Environment.GetEnvironmentVariable("OPENSEARCH_ALLOW_INVALID_CERT") == "true";
        var searchTimeoutMs = ParseIntOrDefault(Environment.GetEnvironmentVariable("OPENSEARCH_SEARCH_TIMEOUT_MS"), 2000);

        if (enabled)
        {
            if (string.IsNullOrWhiteSpace(url))
                throw new InvalidOperationException("OPENSEARCH_URL not configured");
            if (string.IsNullOrWhiteSpace(username))
                throw new InvalidOperationException("OPENSEARCH_USERNAME not configured");
            if (string.IsNullOrWhiteSpace(password))
                throw new InvalidOperationException("OPENSEARCH_PASSWORD not configured");
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("OPENSEARCH_URL must use https (TLS is required)");
        }

        return new OpenSearchSettings(
            enabled,
            url,
            username,
            password,
            indexAlias,
            replicas,
            batchSize,
            pollMs,
            maxAttempts,
            allowInvalidCert,
            searchTimeoutMs);
    }

    private static int ParseIntOrDefault(string? value, int fallback)
        => int.TryParse(value, out var parsed) ? parsed : fallback;
}
