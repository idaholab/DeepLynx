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
    /// Free text, matched against name, original ID, class name, tags, description, and
    /// property values, with per-field weighting and a phrase-match bonus (see
    /// <c>SearchBusiness.BuildQuery</c>). Minor typos in names, descriptions, and class names
    /// are tolerated; exact matches always rank above typo-corrected ones. Results are ranked
    /// by relevance score by default unless <see cref="SortField"/> is set to something else.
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
    /// Field to sort by: one of "relevance", "last_updated_at", "name", "id". When omitted,
    /// defaults to "relevance" if <see cref="UserQuery"/> is set, otherwise "last_updated_at".
    /// "relevance" with no query falls back to "last_updated_at". <see cref="SortDescending"/>
    /// is ignored for "relevance" — score order is always descending, with id ascending as a
    /// stable tiebreak.
    /// </summary>
    public string? SortField { get; set; }

    public bool SortDescending { get; set; } = true;
}
