using System.Globalization;
using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Ai.Tools;
using FamilyOs.Application.Common.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FamilyOs.Application.Ai.ReadOnlyTools;

/// <summary>
/// list_deadlines (07-llm-melyebb-integracio C1) — reads the EXISTING Deadlines table directly
/// (NOT <c>ListDeadlinesQueryHandler</c>: that handler's RBAC is only "non-private OR own" —
/// it does not apply the Child-role family-member restriction
/// <see cref="IFamilyOsAuthorizationService.CanReadDeadline"/> enforces, which this card's MUST
/// invariant ("Child-dal a tool sem lát többet") requires). Broad fetch + in-memory
/// <c>CanReadDeadline</c> filter mirrors the exact pattern <c>CreateReminderTool</c> already uses.
/// </summary>
public sealed class ListDeadlinesTool(
    IFamilyOsDbContext db, IFamilyOsAuthorizationService authService) : IReadOnlyTool
{
    public string Name => "list_deadlines";

    public string Description => "Felsorolja a határidőket egy dátumtartományban, opcionálisan egy családtagra szűrve.";

    public JsonElement JsonSchema { get; } = JsonDocument.Parse("""
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "from": { "type": ["string", "null"], "format": "date" },
            "to":   { "type": ["string", "null"], "format": "date" },
            "familyMemberRef": { "type": ["string", "null"], "maxLength": 100 }
          }
        }
        """).RootElement.Clone();

    public async Task<ReadOnlyToolResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext ctx, CancellationToken ct)
    {
        var from = TryGetDate(arguments, "from");
        var to = TryGetDate(arguments, "to");

        var query = db.Deadlines.AsNoTracking().AsQueryable();
        if (from.HasValue)
            query = query.Where(d => d.DueDateUtc >= from.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (to.HasValue)
            query = query.Where(d => d.DueDateUtc <= to.Value.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc));

        var candidates = await query.OrderBy(d => d.DueDateUtc).Take(200).ToListAsync(ct);
        var visible = candidates.Where(authService.CanReadDeadline).ToList();

        // Best-effort name filter — ambiguous/unresolved familyMemberRef is silently ignored
        // rather than failing the tool call (ai-pipeline.md §11.2 "a resolve soha nem tippel",
        // but an agent tool call shouldn't dead-end on a fuzzy name either; the model still gets
        // ALL RBAC-visible deadlines back and can note the ambiguity in its final answer).
        if (arguments.TryGetProperty("familyMemberRef", out var refEl) && refEl.ValueKind == JsonValueKind.String)
        {
            var reference = refEl.GetString();
            if (!string.IsNullOrWhiteSpace(reference))
            {
                var members = await db.FamilyMembers.AsNoTracking().ToListAsync(ct);
                var (outcome, member, _) = RefMatcher.Match(
                    members, reference, m => m.FullName is { Length: > 0 } fn ? fn : m.DisplayName);
                if (outcome != RefMatchOutcome.Found)
                    (outcome, member, _) = RefMatcher.Match(members, reference, m => m.DisplayName);
                if (outcome == RefMatchOutcome.Found && member is not null)
                    visible = visible.Where(d => d.RelatedFamilyMemberId == member.Id).ToList();
            }
        }

        var items = visible.Select(d => new
        {
            id = d.Id,
            title = d.Title,
            dueDate = DateOnly.FromDateTime(d.DueDateUtc).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            status = d.Status.ToString(),
            category = d.Category.ToString(),
        }).ToList();

        return new ReadOnlyToolResult(
            true,
            JsonSerializer.Serialize(new { results = items }, ReadOnlyToolJsonOptions.Default),
            visible.Select(d => d.Id.ToString()).ToList());
    }

    private static DateOnly? TryGetDate(JsonElement obj, string propName)
    {
        if (obj.TryGetProperty(propName, out var el) && el.ValueKind == JsonValueKind.String
            && DateOnly.TryParse(el.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return date;
        return null;
    }
}
