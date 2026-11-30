using System.Text.Json.Serialization;

namespace deeplynx.models;

public class PaginatedResponse<T>
{
    public List<T> Items { get; set; }
    public int PageNumber { get; set; }
    public int PageSize { get; set; }

    /// <summary>
    /// Number of matching rows. When <see cref="TotalCountIsApproximate"/> is true this is a lower
    /// bound (the count stopped at a cap), not the exact total.
    /// </summary>
    public int TotalCount { get; set; }

    /// <summary>
    /// True when counting stopped at a cap, so there are at least <see cref="TotalCount"/> matches.
    /// </summary>
    public bool TotalCountIsApproximate { get; set; }

    /// <summary>
    /// Optional notice about this page. Omitted when null.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Message { get; set; }

    public int TotalPages
    {
        get
        {
            var pages = (int)Math.Ceiling(TotalCount / (double)PageSize);
            // Past the cap the true page count is unknown: keep "next" available while pages come back full.
            return TotalCountIsApproximate && Items != null && Items.Count >= PageSize
                ? Math.Max(pages, PageNumber + 1)
                : pages;
        }
    }

    public bool HasPrevious => PageNumber > 1;
    public bool HasNext => PageNumber < TotalPages;
}
