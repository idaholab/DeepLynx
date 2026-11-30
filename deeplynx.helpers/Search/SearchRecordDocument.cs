using System.Text.Json;
using System.Text.Json.Serialization;

namespace deeplynx.helpers.Search;

/// <summary>
/// Mirrors a row of the `deeplynx.search_records` view, field-for-field, with JSON property
/// names matching `search-records-mapping.json`. Never includes `uri` — that column is
/// excluded from the view itself and must never be indexed or returned by search.
/// </summary>
public class SearchRecordDocument
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("original_id")]
    public string? OriginalId { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("properties")]
    public JsonElement Properties { get; set; }

    /// <summary>
    /// Flattened leaf values of <see cref="Properties"/>, space-joined, for analyzed full-text
    /// matching. <c>properties</c> itself is `flat_object` and only matches exact whole values.
    /// </summary>
    [JsonPropertyName("properties_text")]
    public string? PropertiesText { get; set; }

    [JsonPropertyName("class_id")]
    public long? ClassId { get; set; }

    [JsonPropertyName("class_name")]
    public string? ClassName { get; set; }

    [JsonPropertyName("project_id")]
    public long ProjectId { get; set; }

    [JsonPropertyName("project_name")]
    public string ProjectName { get; set; } = null!;

    [JsonPropertyName("organization_id")]
    public long OrganizationId { get; set; }

    [JsonPropertyName("file_type")]
    public string? FileType { get; set; }

    [JsonPropertyName("tags")]
    public List<SearchRecordRef> Tags { get; set; } = [];

    [JsonPropertyName("label_ids")]
    public long[] LabelIds { get; set; } = [];

    [JsonPropertyName("label_count")]
    public int LabelCount { get; set; }

    [JsonPropertyName("labels")]
    public List<SearchRecordRef> Labels { get; set; } = [];

    [JsonPropertyName("last_updated_at")]
    public DateTime LastUpdatedAt { get; set; }

    [JsonPropertyName("last_updated_by")]
    public long? LastUpdatedBy { get; set; }

    [JsonPropertyName("is_archived")]
    public bool IsArchived { get; set; }

    private const int PropertiesTextMaxLength = 32_000;

    /// <summary>
    /// Collects string, number and boolean leaf values from <paramref name="properties"/> (at
    /// any depth, including inside arrays), space-joins them, and caps the result so one huge
    /// record can't bloat the index. Keys are not included — they are schema noise that would
    /// match nearly every record of a class.
    /// </summary>
    public static string? FlattenProperties(JsonElement properties)
    {
        var values = new List<string>();
        CollectLeafValues(properties, values);
        if (values.Count == 0) return null;

        var joined = string.Join(' ', values);
        return joined.Length > PropertiesTextMaxLength
            ? joined[..PropertiesTextMaxLength]
            : joined;
    }

    private static void CollectLeafValues(JsonElement element, List<string> values)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    CollectLeafValues(property.Value, values);
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    CollectLeafValues(item, values);
                }
                break;
            case JsonValueKind.String:
                var str = element.GetString();
                if (!string.IsNullOrEmpty(str)) values.Add(str);
                break;
            case JsonValueKind.Number:
            case JsonValueKind.True:
            case JsonValueKind.False:
                values.Add(element.GetRawText());
                break;
            default:
                break;
        }
    }
}

/// <summary>
/// A `{id, name}` reference as embedded in the `tags`/`labels` columns of `search_records`.
/// </summary>
public class SearchRecordRef
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = null!;
}
