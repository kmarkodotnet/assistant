using FamilyOs.Application.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FamilyOs.Application.Insights;

/// <summary>
/// Gathers ONE user's "this week" data window for the weekly-insights LLM call
/// (07-llm-melyebb-integracio C3). RBAC mirrors the canonical formula used throughout the
/// codebase (SemanticSearchService / FamilyOsAuthorizationService / AggregateSearchHandler):
/// Admin sees everything; a Child sees ONLY non-private records tied to their OWN family
/// member; anyone else (Adult) sees non-private records or their own.
/// </summary>
public sealed class WeeklyInsightsDataGatherer(IFamilyOsDbContext db)
{
    public async Task<WeeklyInsightsInputData> GatherAsync(
        Guid userId, string role, Guid? familyMemberId, DateTime nowUtc, int lookbackDays, CancellationToken ct)
    {
        var windowStart = nowUtc.AddDays(-lookbackDays);

        var documents = await db.Documents.AsNoTracking()
            .Where(d => d.DeletedUtc == null && d.CreatedUtc >= windowStart)
            .Where(d => role == "Admin"
                || (role == "Child" ? !d.IsPrivate && d.RelatedFamilyMemberId == familyMemberId : !d.IsPrivate || d.CreatedByUserAccountId == userId))
            .OrderByDescending(d => d.CreatedUtc)
            .Select(d => new WeeklyInsightDocumentItem(d.Id, d.Title, d.CreatedUtc))
            .ToListAsync(ct);

        var deadlines = await db.Deadlines.AsNoTracking()
            .Where(d => d.DeletedUtc == null && d.DueDateUtc >= nowUtc && d.DueDateUtc < nowUtc.AddDays(lookbackDays))
            .Where(d => role == "Admin"
                || (role == "Child" ? !d.IsPrivate && d.RelatedFamilyMemberId == familyMemberId : !d.IsPrivate || d.CreatedByUserAccountId == userId))
            .OrderBy(d => d.DueDateUtc)
            .Select(d => new WeeklyInsightDeadlineItem(d.Id, d.Title, d.DueDateUtc, d.Category))
            .ToListAsync(ct);

        // The IssueDate-falls-back-to-CreatedUtc effective-date comparison mixes a `date` and a
        // `timestamptz` column, which Npgsql can't translate in one WHERE clause (mirrors
        // AggregateSearchHandler's exact same fetch-then-filter-in-memory approach, for the
        // exact same reason) — fetch RBAC-filtered candidates first, THEN apply the date window
        // client-side.
        var windowStartDate = DateOnly.FromDateTime(windowStart);
        var financialRecords = (await db.FinancialRecords.AsNoTracking()
            .Where(r => r.Document != null && r.Document.DeletedUtc == null)
            .Where(r => role == "Admin"
                || (role == "Child" ? r.Document!.IsPrivate == false && r.Document.RelatedFamilyMemberId == familyMemberId : r.Document!.IsPrivate == false || r.Document.CreatedByUserAccountId == userId))
            .Select(r => new { r.Id, r.Amount, r.Currency, r.IssueDate, r.CreatedUtc })
            .ToListAsync(ct))
            .Where(r => (r.IssueDate ?? DateOnly.FromDateTime(r.CreatedUtc)) >= windowStartDate)
            .ToList();

        WeeklyInsightFinancialSummary? financialSummary = financialRecords.Count > 0
            ? new WeeklyInsightFinancialSummary(
                financialRecords.Sum(r => r.Amount ?? 0m),
                financialRecords.Select(r => r.Currency).FirstOrDefault(c => c != null) ?? "HUF",
                financialRecords.Count,
                financialRecords.Select(r => r.Id).ToList())
            : null;

        return new WeeklyInsightsInputData(documents, deadlines, financialSummary);
    }
}
