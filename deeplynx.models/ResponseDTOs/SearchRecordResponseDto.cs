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

    /// <summary>
    /// Match highlighting for the free-text query, or <c>null</c> when there was no query or
    /// nothing in the displayed fields matched. Matches are wrapped in the private-use
    /// characters U+E000 (start) and U+E001 (end), never HTML; clients must split on them and
    /// render the markup themselves.
    /// </summary>
    public SearchRecordHighlightDto? Highlight { get; set; }
}

/// <summary>
/// Match markers (U+E000 / U+E001) for the displayed fields. <see cref="Name"/> and
/// <see cref="ClassName"/> are the full values; <see cref="Description"/> is a single snippet
/// around the best match and may be a fragment of the full text. A property is <c>null</c> when
/// that field had no match, in which case the plain field value should be shown.
/// </summary>
public class SearchRecordHighlightDto
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? ClassName { get; set; }
}

public class SearchRecordRefResponseDto
{
    public long Id { get; set; }
    public string Name { get; set; } = null!;
}
