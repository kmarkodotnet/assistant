using FamilyOs.Domain.Enums;

namespace FamilyOs.Application.Insights;

public sealed record WeeklyInsightDocumentItem(Guid Id, string Title, DateTime CreatedUtc);

public sealed record WeeklyInsightDeadlineItem(Guid Id, string Title, DateTime DueDateUtc, DeadlineCategory Category);

public sealed record WeeklyInsightFinancialSummary(
    decimal Total, string Currency, int Count, IReadOnlyList<Guid> RecordIds);

/// <summary>
/// One user's "this week" input for the weekly-insights LLM call (07-llm-melyebb-integracio
/// C3). Every ID the model is allowed to cite in an insight's "sourceIds" lives somewhere in
/// this structure — <see cref="AllCitableSourceIds"/> is the whitelist <see
/// cref="WeeklyInsightsGuard"/> checks every returned insight against; anything else is a
/// hallucinated citation and drops the whole insight.
/// </summary>
public sealed record WeeklyInsightsInputData(
    IReadOnlyList<WeeklyInsightDocumentItem> NewDocuments,
    IReadOnlyList<WeeklyInsightDeadlineItem> UpcomingDeadlines,
    WeeklyInsightFinancialSummary? FinancialSummary)
{
    public bool IsEmpty =>
        NewDocuments.Count == 0 && UpcomingDeadlines.Count == 0 && (FinancialSummary is null || FinancialSummary.Count == 0);

    public IReadOnlyCollection<string> AllCitableSourceIds()
    {
        var ids = new HashSet<string>();
        foreach (var d in NewDocuments) ids.Add(d.Id.ToString());
        foreach (var d in UpcomingDeadlines) ids.Add(d.Id.ToString());
        if (FinancialSummary is not null)
            foreach (var id in FinancialSummary.RecordIds) ids.Add(id.ToString());
        return ids;
    }
}
