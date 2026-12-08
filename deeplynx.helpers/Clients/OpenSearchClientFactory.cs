using OpenSearch.Net;

namespace deeplynx.helpers.Clients;

/// <summary>
/// Builds the singleton low-level OpenSearch client. Index creation uses the low-level
/// client with a raw JSON body because the high-level mapping API may not support
/// `flat_object` (see Phase 2 of the sync plan).
/// </summary>
public static class OpenSearchClientFactory
{
    public static IOpenSearchLowLevelClient Create(OpenSearchSettings settings)
    {
        var pool = new SingleNodeConnectionPool(new Uri(settings.Url));
        var config = new ConnectionConfiguration(pool)
            .BasicAuthentication(settings.Username, settings.Password)
            .RequestTimeout(TimeSpan.FromSeconds(30));

        if (settings.AllowInvalidCert)
        {
            config = config.ServerCertificateValidationCallback((_, _, _, _) => true);
        }

        return new OpenSearchLowLevelClient(config);
    }
}
