namespace deeplynx.models;

/// <summary>
/// A record as returned by the search endpoint. Display fields only — no `uri` (never indexed)
/// and no raw `properties`. Callers fetch full records through the existing record endpoints,
/// which already apply <c>ExposeURIHelper</c> and the rest of record authorization.
/// </summary>
public class SearchRecordResponseDto
{
    public long Id { get; set; }

    /// <summary>
    /// The OpenSearch relevance score for this hit, or <c>null</c> when the search had no
    /// free-text query (results are then ordered by the requested sort field, not score).
    /// </summary>
    public double? Score { get; set; }

    public string? OriginalId { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    public long? ClassId { get; set; }
    public string? ClassName { get; set; }
    public long ProjectId { get; set; }
    public string ProjectName { get; set; } = null!;
    public long OrganizationId { get; set; }
    public string? FileType { get; set; }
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
