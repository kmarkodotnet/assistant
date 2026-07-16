using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Ai.Tools;
using FamilyOs.Application.Search.Dtos;
using Microsoft.EntityFrameworkCore;

namespace FamilyOs.Application.Search.Handlers;

/// <summary>
/// Resolves <see cref="QueryPlanner"/> (B1) natural-language filter names into the concrete
/// <see cref="SearchRequest"/> fields <see cref="FilterSearchHandler"/> already understands —
/// best-effort only: an unresolvable topic/family-member name is silently dropped rather than
/// blocking the search (the planner never causes a hard failure; ai-pipeline.md "a resolve
/// soha nem tippel" — same RefMatcher rule as the write-tools).
/// Deliberately does NOT apply <c>filters.docKinds</c>: there is no document-kind concept in
/// the current schema, and inventing one is out of scope for this card ("Tilos: a
/// search-handler kontraktjainak módosítása").
/// </summary>
public sealed class QueryPlanFilterResolver(IFamilyOsDbContext db)
{
    public async Task<SearchRequest> ApplyAsync(SearchRequest req, QueryPlanFilters filters, CancellationToken ct)
    {
        var topicSlugs = req.TopicSlugs;
        if (filters.Topics is { Length: > 0 })
        {
            var allTopics = await db.Topics.AsNoTracking().ToListAsync(ct);
            var matchedSlugs = filters.Topics
                .Select(name => RefMatcher.Match(allTopics, name, t => t.Name))
                .Where(r => r.Outcome == RefMatchOutcome.Found)
                .Select(r => r.Match!.Slug)
                .ToArray();
            // Ambiguous topic names are dropped silently (Candidates unused) — B1 filters are
            // best-effort only and never clarify (see class doc).

            if (matchedSlugs.Length > 0)
                topicSlugs = matchedSlugs;
        }

        var relatedFamilyMemberId = req.RelatedFamilyMemberId;
        if (!string.IsNullOrWhiteSpace(filters.FamilyMember))
        {
            var members = await db.FamilyMembers.AsNoTracking().ToListAsync(ct);
            var (outcome, member, _) = RefMatcher.Match(
                members, filters.FamilyMember, m => m.FullName is { Length: > 0 } fn ? fn : m.DisplayName);
            if (outcome != RefMatchOutcome.Found)
                (outcome, member, _) = RefMatcher.Match(members, filters.FamilyMember, m => m.DisplayName);

            if (outcome == RefMatchOutcome.Found && member is not null)
                relatedFamilyMemberId = member.Id;
        }

        return new SearchRequest
        {
            Query = req.Query,
            Mode = req.Mode,
            EntityTypes = req.EntityTypes,
            TopicSlugs = topicSlugs,
            TagNames = req.TagNames,
            From = filters.DateRange?.From ?? req.From,
            To = filters.DateRange?.To ?? req.To,
            RelatedFamilyMemberId = relatedFamilyMemberId,
            Page = req.Page,
            PageSize = req.PageSize,
            Conversation = req.Conversation,
            Stream = req.Stream,
            ConnectionId = req.ConnectionId,
            RequestId = req.RequestId,
        };
    }
}
