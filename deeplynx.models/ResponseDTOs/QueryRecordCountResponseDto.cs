namespace deeplynx.models;

/// <summary>
/// Exact total for a records query, fetched separately from the (capped) paginated response.
/// </summary>
public class QueryRecordCountResponseDto
{
    /// <summary>
    /// Number of matching records. Only meaningful when <see cref="IsExact"/> is true.
    /// </summary>
    public long TotalCount { get; set; }

    /// <summary>
    /// False when the request cannot be counted cheaply (for example text search); callers should keep the
    /// capped count from the paginated response.
    /// </summary>
    public bool IsExact { get; set; }
}
