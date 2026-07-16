namespace FamilyOs.Application.Search.Rrf;

public static class ReciprocalRankFusion
{
    public static IReadOnlyList<(Guid id, double score)> Fuse(
        IReadOnlyList<Guid> ftsRanked,
        IReadOnlyList<Guid> vectorRanked,
        int k = 60)
        => Fuse([ftsRanked, vectorRanked], k);

    /// <summary>
    /// N-way generalization (07-llm-melyebb-integracio B2 — multi-query expansion feeds one
    /// vector-ranked list per query variant into the SAME formula/default <paramref name="k"/>
    /// as the 2-list overload above; nothing about the RRF algorithm itself changes, it just
    /// sums the same per-list 1/(k+rank+1) score across however many ranked lists it's given.
    /// </summary>
    public static IReadOnlyList<(Guid id, double score)> Fuse(
        IReadOnlyList<IReadOnlyList<Guid>> rankedLists,
        int k = 60)
    {
        var scores = new Dictionary<Guid, double>();

        foreach (var list in rankedLists)
            for (int i = 0; i < list.Count; i++)
                scores[list[i]] = scores.GetValueOrDefault(list[i]) + 1.0 / (k + i + 1);

        return scores
            .OrderByDescending(kv => kv.Value)
            .Select(kv => (kv.Key, kv.Value))
            .ToList();
    }
}
