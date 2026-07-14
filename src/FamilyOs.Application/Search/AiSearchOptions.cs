namespace FamilyOs.Application.Search;

public sealed class AiSearchOptions
{
    public const string Section = "Ai:Search";

    /// <summary>
    /// Standalone semantic search (`mode=semantic`) similarity floor — see
    /// docs/search-strategy.md §2.3 for why 0.60 (0.50 let through subject-mismatched hits).
    /// The hybrid/Q&amp;A gathering threshold (0.20) is intentionally separate and not
    /// configurable here — it feeds RRF fusion, which the F5 card forbids touching.
    /// </summary>
    public double MinSimilarity { get; set; } = 0.60;
}
