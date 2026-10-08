namespace deeplynx.models;

/// <summary>
/// A record as returned by the search endpoint. Display fields only — no `uri` (never indexed)
/// and no raw `properties`. Callers fetch full records through the existing record endpoints,
/// which already apply <c>ExposeURIHelper</c> and the rest of record authorization.
/// </summary>
public class SearchRecordResponseDto
{
    public long Id { get; set; }
    public string? OriginalId { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    public long? ClassId { get; set; }
    public string? ClassName { get; set; }
    public long DataSourceId { get; set; }
    public string DataSourceName { get; set; } = null!;
    public long? ObjectStorageId { get; set; }
    public string? ObjectStorageName { get; set; }
    public long ProjectId { get; set; }
    public string ProjectName { get; set; } = null!;
    public long OrganizationId { get; set; }
    public string? FileType { get; set; }
    public long? FileSize { get; set; }
    public List<SearchRecordRefResponseDto> Tags { get; set; } = [];
    public List<SearchRecordRefResponseDto> Labels { get; set; } = [];
    public DateTime LastUpdatedAt { get; set; }
    public long? LastUpdatedBy { get; set; }
    public bool IsArchived { get; set; }
}

public class SearchRecordRefResponseDto
{
    public long Id { get; set; }
    public string Name { get; set; } = null!;
}
