namespace deeplynx.business;

/// <summary>
/// Typo-tolerance settings for the free-text search clause. Fuzzy matches are added as an
/// alternative to the exact clause and boosted below it, so exact matches always outrank
/// fuzzy-only matches. Codes and IDs (`original_id`, `properties_text`) are deliberately not
/// fuzzed: `FT-4001` and `FT-4002` are one edit apart but are different records.
/// </summary>
public record SearchFuzzyOptions(
    bool Enabled,
    string Fuzziness,
    int PrefixLength,
    int MaxExpansions,
    bool Transpositions,
    double Boost,
    string[] Fields)
{
    public static readonly SearchFuzzyOptions Default = new(
        Enabled: true,
        Fuzziness: "AUTO:4,8",
        PrefixLength: 1,
        MaxExpansions: 50,
        Transpositions: true,
        Boost: 0.5,
        Fields: ["name^4", "description^1", "class_name^2"]);

    public static readonly SearchFuzzyOptions Disabled = Default with { Enabled = false };
}
