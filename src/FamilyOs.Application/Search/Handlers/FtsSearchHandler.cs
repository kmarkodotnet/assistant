using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Search.Dtos;
using Microsoft.EntityFrameworkCore;

namespace FamilyOs.Application.Search.Handlers;

public sealed class FtsSearchHandler
{
    private readonly IFamilyOsDbContext _db;
    private readonly ITaskDeadlineFtsSearchService _taskDeadlineFts;

    public FtsSearchHandler(IFamilyOsDbContext db, ITaskDeadlineFtsSearchService taskDeadlineFts)
    {
        _db = db;
        _taskDeadlineFts = taskDeadlineFts;
    }

    public async Task<SearchResponse> SearchAsync(
        SearchRequest req,
        Guid? userId,
        string? role,
        Guid? familyMemberId,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Query))
            return new SearchResponse { ModeUsed = SearchMode.Text };

        var q = req.Query;
        // Document/Note/Reminder still use Contains(); for multi-word queries also search
        // by the longest significant word as a fallback (Task/Deadline use tsvector instead — see below).
        var tokens = q.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var primaryWord = tokens.Length > 1
            ? (tokens.OrderByDescending(w => w.Length).FirstOrDefault(w => w.Length >= 4) ?? q)
            : q;
        var entityTypes = req.EntityTypes ?? ["documents", "tasks", "deadlines", "notes", "reminders", "suggestions"];
        var hits = new List<SearchHit>();

        if (entityTypes.Contains("documents", StringComparer.OrdinalIgnoreCase))
        {
            // Visibility mirrors FamilyOsAuthorizationService.CanReadDocument: Admin sees all;
            // Adult sees own + anyone's non-private; Child sees ONLY non-private documents
            // related to their own family member.
            var docResults = await _db.DocumentTexts
                .AsNoTracking()
                .Where(dt =>
                    dt.Content.Contains(q) || dt.Content.Contains(primaryWord) ||
                    dt.Document!.Title.Contains(q) || dt.Document!.Title.Contains(primaryWord))
                .Where(dt =>
                    role == "Admin"
                    || (role == "Child"
                        ? !dt.Document!.IsPrivate && dt.Document.RelatedFamilyMemberId == familyMemberId
                        : !dt.Document!.IsPrivate || dt.Document.CreatedByUserAccountId == userId))
                .OrderByDescending(dt => dt.Document!.CreatedUtc)
                .Skip((req.Page - 1) * req.PageSize)
                .Take(req.PageSize)
                .Select(dt => new
                {
                    dt.DocumentId,
                    dt.Document!.Title,
                    dt.Content,
                })
                .ToListAsync(ct);

            hits.AddRange(docResults.Select(r => new SearchHit
            {
                EntityType = "document",
                EntityId = r.DocumentId,
                Title = r.Title,
                Snippet = r.Content.Length > 200 ? r.Content[..200] + "…" : r.Content,
                Score = 0.7,
            }));
        }

        if (entityTypes.Contains("notes", StringComparer.OrdinalIgnoreCase))
        {
            // Visibility mirrors the documents branch above / FamilyOsAuthorizationService.CanReadDocument
            // (07-llm-melyebb-integracio C1 review, second-opinion finding): a Child must only see
            // non-private notes related to their OWN family member, not every family member's notes.
            var noteResults = await _db.Notes
                .AsNoTracking()
                .Where(n => n.Title.Contains(q) || n.Title.Contains(primaryWord) ||
                            n.Body.Contains(q) || n.Body.Contains(primaryWord))
                .Where(n =>
                    role == "Admin"
                    || (role == "Child"
                        ? !n.IsPrivate && n.RelatedFamilyMemberId == familyMemberId
                        : !n.IsPrivate || n.CreatedByUserAccountId == userId))
                .OrderByDescending(n => n.UpdatedUtc)
                .Take(req.PageSize)
                .Select(n => new
                {
                    n.Id,
                    n.Title,
                    Snippet = n.Body.Length > 200 ? n.Body.Substring(0, 200) : n.Body,
                })
                .ToListAsync(ct);

            hits.AddRange(noteResults.Select(n => new SearchHit
            {
                EntityType = "note",
                EntityId = n.Id,
                Title = n.Title,
                Snippet = n.Snippet,
                Score = 0.65,
            }));
        }

        if (entityTypes.Contains("tasks", StringComparer.OrdinalIgnoreCase))
        {
            var taskResults = await _taskDeadlineFts.SearchTasksAsync(q, userId, role, familyMemberId, req.PageSize, suggestedOnly: false, ct);

            hits.AddRange(taskResults.Select(t => new SearchHit
            {
                EntityType = "task",
                EntityId = t.EntityId,
                Title = t.Title,
                Snippet = t.Snippet != null && t.Snippet.Length > 200 ? t.Snippet[..200] : t.Snippet,
                Score = t.Rank,
            }));
        }

        if (entityTypes.Contains("deadlines", StringComparer.OrdinalIgnoreCase))
        {
            var deadlineResults = await _taskDeadlineFts.SearchDeadlinesAsync(q, userId, role, familyMemberId, req.PageSize, ct);

            hits.AddRange(deadlineResults.Select(d => new SearchHit
            {
                EntityType = "deadline",
                EntityId = d.EntityId,
                Title = d.Title,
                Snippet = d.Snippet != null && d.Snippet.Length > 200 ? d.Snippet[..200] : d.Snippet,
                Score = d.Rank,
            }));
        }

        if (entityTypes.Contains("reminders", StringComparer.OrdinalIgnoreCase))
        {
            var reminderResults = await _db.Reminders
                .AsNoTracking()
                .Where(r => r.TargetUserAccountId == userId || r.CreatedByUserAccountId == userId)
                .Where(r =>
                    (r.Task != null && (r.Task.Title.Contains(q) || r.Task.Title.Contains(primaryWord))) ||
                    (r.Deadline != null && (r.Deadline.Title.Contains(q) || r.Deadline.Title.Contains(primaryWord))) ||
                    (r.SnoozeNote != null && (r.SnoozeNote.Contains(q) || r.SnoozeNote.Contains(primaryWord))))
                .OrderBy(r => r.TriggerUtc)
                .Take(req.PageSize)
                .Select(r => new
                {
                    r.Id,
                    Title = r.Task != null ? r.Task.Title : r.Deadline!.Title,
                    r.TriggerUtc,
                })
                .ToListAsync(ct);

            hits.AddRange(reminderResults.Select(r => new SearchHit
            {
                EntityType = "reminder",
                EntityId = r.Id,
                Title = r.Title,
                Score = 0.55,
            }));
        }

        if (entityTypes.Contains("suggestions", StringComparer.OrdinalIgnoreCase))
        {
            var suggestionResults = await _taskDeadlineFts.SearchTasksAsync(q, userId, role, familyMemberId, req.PageSize, suggestedOnly: true, ct);

            hits.AddRange(suggestionResults.Select(s => new SearchHit
            {
                EntityType = "suggestion",
                EntityId = s.EntityId,
                Title = s.Title,
                Snippet = s.Snippet != null && s.Snippet.Length > 200 ? s.Snippet[..200] : s.Snippet,
                Score = s.Rank,
            }));
        }

        return new SearchResponse
        {
            Hits = hits,
            TotalCount = hits.Count,
            ModeUsed = SearchMode.Text,
        };
    }
}
