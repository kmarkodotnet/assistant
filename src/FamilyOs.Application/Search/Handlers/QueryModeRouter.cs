using FamilyOs.Application.Ai;
using FamilyOs.Application.Common.Options;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Application.Search.Intent;
using Microsoft.Extensions.Options;

namespace FamilyOs.Application.Search.Handlers;

/// <summary>
/// Two-stage query router (07-llm-melyebb-integracio B1): <see cref="IntentClassifier"/>'s
/// heuristic is the fast path; only when its confidence is below
/// <see cref="HeuristicConfidenceThreshold"/> do we pay for an LLM call via
/// <see cref="QueryPlanner"/>. The planner never overrides a confident heuristic result, and
/// any planner failure (disabled, provider down, unparsable) silently falls back to the
/// heuristic's own (low-confidence) routing — search can never break because of this.
/// Extracted out of <see cref="SearchHandler"/> so it's unit-testable without constructing the
/// sealed, DB-backed sub-handlers (FilterSearchHandler et al.) SearchHandler otherwise needs.
/// </summary>
public sealed class QueryModeRouter(
    QueryPlanner queryPlanner,
    QueryPlanFilterResolver filterResolver,
    IOptions<AppOptions> appOptions)
{
    private const double HeuristicConfidenceThreshold = 0.5;

    private readonly string _timeZoneId = appOptions.Value.TimeZone;

    public async Task<(SearchMode Mode, SearchRequest Request)> ClassifyModeAsync(
        SearchRequest req, Guid? userId, CancellationToken ct)
    {
        var (intent, confidence) = IntentClassifier.Classify(req.Query);

        if (confidence >= HeuristicConfidenceThreshold)
            return (MapHeuristicIntent(intent, confidence), req);

        var plan = await queryPlanner.PlanAsync(req.Query, userId, DateTime.UtcNow, _timeZoneId, ct);
        if (plan is null)
            return (MapHeuristicIntent(intent, confidence), req);

        var mode = MapPlanIntent(plan.Intent);
        var enrichedReq = req;

        if (mode == SearchMode.Filter && plan.Filters is not null)
            enrichedReq = await filterResolver.ApplyAsync(req, plan.Filters, ct);
        else if (mode != SearchMode.Filter && !string.IsNullOrWhiteSpace(plan.RewrittenQuery))
            enrichedReq = CloneWithQuery(req, plan.RewrittenQuery);

        return (mode, enrichedReq);
    }

    private static SearchMode MapHeuristicIntent(SearchIntent intent, double confidence) => intent switch
    {
        SearchIntent.Filter => SearchMode.Filter,
        SearchIntent.Lookup => SearchMode.Text,
        SearchIntent.Summarize => SearchMode.Qa,
        SearchIntent.Aggregate => SearchMode.Qa,
        SearchIntent.Find when confidence >= 0.7 => SearchMode.Semantic,
        _ => SearchMode.Semantic, // low confidence → semantic (hybrid internally)
    };

    private static SearchMode MapPlanIntent(QueryPlanIntent intent) => intent switch
    {
        QueryPlanIntent.Filter => SearchMode.Filter,
        QueryPlanIntent.Lookup => SearchMode.Text,
        QueryPlanIntent.Find => SearchMode.Semantic,
        QueryPlanIntent.Summarize => SearchMode.Qa,
        QueryPlanIntent.Aggregate => SearchMode.Qa,
        _ => SearchMode.Qa,
    };

    private static SearchRequest CloneWithQuery(SearchRequest req, string query) => new()
    {
        Query = query,
        Mode = req.Mode,
        EntityTypes = req.EntityTypes,
        TopicSlugs = req.TopicSlugs,
        TagNames = req.TagNames,
        From = req.From,
        To = req.To,
        RelatedFamilyMemberId = req.RelatedFamilyMemberId,
        Page = req.Page,
        PageSize = req.PageSize,
        Conversation = req.Conversation,
        Stream = req.Stream,
        ConnectionId = req.ConnectionId,
        RequestId = req.RequestId,
    };
}
