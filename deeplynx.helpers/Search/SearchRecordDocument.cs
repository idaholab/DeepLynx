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

    [JsonPropertyName("class_id")]
    public long? ClassId { get; set; }

    [JsonPropertyName("class_name")]
    public string? ClassName { get; set; }

    [JsonPropertyName("data_source_id")]
    public long DataSourceId { get; set; }

    [JsonPropertyName("data_source_name")]
    public string DataSourceName { get; set; } = null!;

    [JsonPropertyName("object_storage_id")]
    public long? ObjectStorageId { get; set; }

    [JsonPropertyName("object_storage_name")]
    public string? ObjectStorageName { get; set; }

    [JsonPropertyName("project_id")]
    public long ProjectId { get; set; }

    [JsonPropertyName("project_name")]
    public string ProjectName { get; set; } = null!;

    [JsonPropertyName("organization_id")]
    public long OrganizationId { get; set; }

    [JsonPropertyName("file_type")]
    public string? FileType { get; set; }

    [JsonPropertyName("file_size")]
    public long? FileSize { get; set; }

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
