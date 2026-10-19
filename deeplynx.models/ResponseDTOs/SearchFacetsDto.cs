namespace deeplynx.models;

/// <summary>
/// A single facet value and the number of matching records that have it.
/// </summary>
public class FacetBucketDto
{
    public string Value { get; set; } = null!;
    public long Count { get; set; }
}

/// <summary>
/// Facet bucket counts for the record search endpoint. Each facet's counts are computed with
/// every active filter applied except that facet's own dimension.
/// </summary>
public class SearchFacetsDto
{
    public List<FacetBucketDto> ClassId { get; set; } = [];
    public List<FacetBucketDto> FileType { get; set; } = [];
    public List<FacetBucketDto> TagId { get; set; } = [];
    public List<FacetBucketDto> IsArchived { get; set; } = [];
}

/// <summary>
/// Response for the record search endpoint: the paginated results, plus optional facet counts.
/// </summary>
public class SearchRecordSearchResponseDto
{
    public PaginatedResponse<SearchRecordResponseDto> Results { get; set; } = null!;
    public SearchFacetsDto? Facets { get; set; }
}
