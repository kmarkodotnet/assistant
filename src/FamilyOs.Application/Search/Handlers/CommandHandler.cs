using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Common.Options;
using FamilyOs.Application.Search.Dtos;
using Microsoft.Extensions.Options;

namespace FamilyOs.Application.Search.Handlers;

/// <summary>
/// SearchMode.Command (api-design.md §16.1). Delegates to ToolCallPlanner; falls back to the
/// normal Q&amp;A flow when the LLM says "none" (ai-pipeline.md §11.3 step 2).
/// </summary>
public sealed class CommandHandler(ToolCallPlanner planner, QaHandler qaHandler, IOptions<AppOptions> appOptions)
{
    public async Task<SearchResponse> SearchAsync(
        SearchRequest req, Guid? userId, Guid? familyMemberId, string? role, CancellationToken ct)
    {
        if (userId is null)
        {
            return new SearchResponse
            {
                ModeUsed = SearchMode.Command,
                Answer = "A parancs végrehajtásához bejelentkezés szükséges.",
            };
        }

        var ctx = new ToolExecutionContext(userId.Value, familyMemberId, role ?? "Adult", DateTime.UtcNow, appOptions.Value.TimeZone);
        var plan = await planner.PlanAsync(req.Query, ctx, ct, req.Conversation);

        switch (plan.Outcome)
        {
            case ToolPlanOutcome.FallbackToQa:
                var qaResponse = await qaHandler.SearchAsync(req, userId, role, familyMemberId, ct);
                qaResponse.ModeUsed = SearchMode.Command;
                return qaResponse;

            case ToolPlanOutcome.Ready:
                return new SearchResponse { ModeUsed = SearchMode.Command, ToolCallProposal = plan.Proposal };

            case ToolPlanOutcome.BatchReady:
                return new SearchResponse { ModeUsed = SearchMode.Command, ToolCallProposalBatch = plan.BatchProposal };

            case ToolPlanOutcome.Clarify:
                return new SearchResponse
                {
                    ModeUsed = SearchMode.Command,
                    ClarifyQuestion = plan.Message,
                    ClarifyOptions = plan.ClarifyOptions,
                };

            default: // ParseFailed / ResolveFailed
                return new SearchResponse { ModeUsed = SearchMode.Command, Answer = plan.Message };
        }
    }
}
