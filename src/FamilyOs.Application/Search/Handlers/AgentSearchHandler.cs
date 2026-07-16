using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Common.Options;
using FamilyOs.Application.Search.Dtos;
using Microsoft.Extensions.Options;

namespace FamilyOs.Application.Search.Handlers;

/// <summary>
/// SearchMode.Agent (07-llm-melyebb-integracio C1) — dispatches to the read-only agent loop.
/// Explicit opt-in mode; never reached via SearchMode.Auto classification.
/// </summary>
public sealed class AgentSearchHandler(
    IReadOnlyAgentService agentService, IOptions<AppOptions> appOptions, IOptions<AiAgentOptions> agentOptions)
{
    public async Task<SearchResponse> SearchAsync(
        SearchRequest req, Guid? userId, Guid? familyMemberId, string? role, CancellationToken ct)
    {
        if (userId is null)
        {
            return new SearchResponse
            {
                ModeUsed = SearchMode.Agent,
                Answer = "A kutató asszisztens használatához bejelentkezés szükséges.",
            };
        }

        if (!agentOptions.Value.Enabled)
        {
            return new SearchResponse
            {
                ModeUsed = SearchMode.Agent,
                Answer = "A kutató asszisztens jelenleg nincs bekapcsolva ezen a szerveren.",
            };
        }

        // A missing role claim means an invalid/incomplete session, not "an average adult"
        // (same reasoning as ConfirmToolCallCommandHandler) — defaulting to "Adult" here would
        // let a malformed session read non-private family data the tool set's Child-role
        // filters would otherwise deny (07-llm-melyebb-integracio C1 review, second-opinion
        // finding: fail-open default was inconsistent with the CanReadTask/CanReadDeadline
        // tools, which already fail closed for an unrecognized role).
        if (role is null)
        {
            return new SearchResponse
            {
                ModeUsed = SearchMode.Agent,
                Answer = "A munkamenet érvénytelen (hiányzó szerepkör). Kérjük, jelentkezzen be újra.",
            };
        }

        var ctx = new ToolExecutionContext(userId.Value, familyMemberId, role, DateTime.UtcNow, appOptions.Value.TimeZone);
        var result = await agentService.AnswerAsync(req.Query, ctx, ct);

        return new SearchResponse
        {
            ModeUsed = SearchMode.Agent,
            Answer = result.Answer,
            AnswerSources = result.CitedSourceIds.ToArray(),
            Confidence = result.Confidence,
        };
    }
}
