using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Ai.Tools;
using FamilyOs.Application.Common.Authorization;
using Microsoft.EntityFrameworkCore;
using DomainTaskStatus = FamilyOs.Domain.Enums.TaskStatus;

namespace FamilyOs.Application.Ai.ReadOnlyTools;

/// <summary>
/// list_tasks (07-llm-melyebb-integracio C1) — reads the EXISTING Tasks table directly (NOT
/// <c>ListTasksQueryHandler</c>, for the same RBAC reason as <see cref="ListDeadlinesTool"/>:
/// that handler lacks the Child-role family-member restriction). "Suggested" tasks (not yet
/// approved by a human) are excluded by default, mirroring <c>FilterSearchHandler</c>'s rule —
/// an AI agent should not treat an unapproved suggestion as an established fact.
/// </summary>
public sealed class ListTasksTool(
    IFamilyOsDbContext db, IFamilyOsAuthorizationService authService) : IReadOnlyTool
{
    public string Name => "list_tasks";

    public string Description => "Felsorolja a feladatokat állapot és/vagy egy családtag szerint szűrve.";

    public JsonElement JsonSchema { get; } = JsonDocument.Parse("""
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "status": { "type": ["string", "null"], "enum": ["Open", "InProgress", "Done", "Cancelled", null] },
            "familyMemberRef": { "type": ["string", "null"], "maxLength": 100 }
          }
        }
        """).RootElement.Clone();

    public async Task<ReadOnlyToolResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext ctx, CancellationToken ct)
    {
        var query = db.Tasks.AsNoTracking().Where(t => t.Status != DomainTaskStatus.Suggested);

        if (arguments.TryGetProperty("status", out var statusEl) && statusEl.ValueKind == JsonValueKind.String
            && Enum.TryParse<DomainTaskStatus>(statusEl.GetString(), ignoreCase: true, out var status))
            query = query.Where(t => t.Status == status);

        var candidates = await query.OrderByDescending(t => t.CreatedUtc).Take(200).ToListAsync(ct);
        var visible = candidates.Where(authService.CanReadTask).ToList();

        // Best-effort name filter — same "never guess, never dead-end" rationale as ListDeadlinesTool.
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
                    visible = visible.Where(t => t.AssignedToFamilyMemberId == member.Id).ToList();
            }
        }

        var items = visible.Select(t => new
        {
            id = t.Id,
            title = t.Title,
            status = t.Status.ToString(),
            dueDateUtc = t.DueDateUtc,
        }).ToList();

        return new ReadOnlyToolResult(
            true,
            JsonSerializer.Serialize(new { results = items }, ReadOnlyToolJsonOptions.Default),
            visible.Select(t => t.Id.ToString()).ToList());
    }
}
