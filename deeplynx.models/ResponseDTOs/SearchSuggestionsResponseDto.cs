namespace deeplynx.models;

/// <summary>
/// Names returned by the OpenSearch-backed record autocomplete endpoint.
/// </summary>
public class SearchSuggestionsResponseDto
{
    public List<string> Suggestions { get; set; } = [];

    // TEMP: remove after latency diagnosis
    public Dictionary<string, long>? Timings { get; set; }
}
