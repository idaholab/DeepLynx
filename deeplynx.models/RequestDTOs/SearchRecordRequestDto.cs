namespace deeplynx.models;

/// <summary>
/// Search parameters for the OpenSearch-backed records search endpoint. Project scope is
/// computed server-side from the caller's access, never trusted from the request: when
/// <see cref="ProjectIds"/> is supplied it is intersected with the caller's accessible set,
/// and an empty intersection returns an empty result rather than falling back to the full set.
/// </summary>
public class SearchRecordRequestDto
{
    /// <summary>
    /// Free text, matched against name, description, class name, and properties.
    /// </summary>
    public string? UserQuery { get; set; }

    /// <summary>
    /// Optional project IDs to restrict the search to. Intersected with the caller's
    /// accessible project set; omitted means the full accessible set.
    /// </summary>
    public long[]? ProjectIds { get; set; }

    public long[]? ClassIds { get; set; }

    public long[]? TagIds { get; set; }

    public string? FileType { get; set; }

    /// <summary>
    /// Whether to include archived records. Any reader may request this — it matches
    /// <c>RecordController</c>'s existing behavior, not an extra permission.
    /// </summary>
    public bool IncludeArchived { get; set; } = false;

    /// <summary>
    /// Inclusive lower bound on <c>last_updated_at</c>.
    /// </summary>
    public DateTime? LastUpdatedFrom { get; set; }

    /// <summary>
    /// Inclusive upper bound on <c>last_updated_at</c>.
    /// </summary>
    public DateTime? LastUpdatedTo { get; set; }

    /// <summary>
    /// When true, the response includes facet bucket counts.
    /// </summary>
    public bool IncludeFacets { get; set; } = false;

    /// <summary>
    /// Field to sort by: one of "last_updated_at" (default), "name", "id".
    /// </summary>
    public string SortField { get; set; } = "last_updated_at";

    public bool SortDescending { get; set; } = true;
}
