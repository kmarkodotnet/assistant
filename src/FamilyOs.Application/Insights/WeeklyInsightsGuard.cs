namespace FamilyOs.Application.Insights;

/// <summary>
/// HallucinationGuard-style validation for weekly insights (07-llm-melyebb-integracio C3): an
/// insight that cites even ONE source ID outside the data actually given to the model — or
/// cites none at all — is dropped entirely, never partially fixed. Mirrors
/// <see cref="Search.Qa.HallucinationGuard"/>'s binary drop-on-any-invalid-citation approach,
/// applied per-insight instead of per-whole-answer, plus the card's own "MINDEN észrevétel
/// forrás-ID-kkal" requirement (zero source IDs is not citable either).
/// </summary>
public static class WeeklyInsightsGuard
{
    public const int MaxInsights = 3;

    public static IReadOnlyList<WeeklyInsight> Validate(
        IReadOnlyList<WeeklyInsight> insights, IReadOnlyCollection<string> citableSourceIds)
        => insights
            .Where(i => i.SourceIds.Count > 0 && i.SourceIds.All(citableSourceIds.Contains))
            .Take(MaxInsights)
            .ToList();
}
