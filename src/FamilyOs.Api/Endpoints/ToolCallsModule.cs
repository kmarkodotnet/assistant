using FamilyOs.Application.Common.Ai;
using FamilyOs.Application.ToolCalls;
using MediatR;

namespace FamilyOs.Api.Endpoints;

/// <summary>api-design.md §16.3 — tool-call proposal confirm/reject (CR260710-07).</summary>
public static class ToolCallsModule
{
    public static void MapToolCallsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/tool-calls").RequireAuthorization("RequireAdult");

        // POST /api/v1/tool-calls/confirm — part of the AI-partition rate limit (code-review-
        // teendok T6): the proposal it executes came from the Ollama-backed search Command mode.
        group.MapPost("/confirm", async (
            ConfirmToolCallRequest req,
            ISender sender,
            ToolCallTokenOptions toolCallOptions,
            CancellationToken ct) =>
        {
            if (!toolCallOptions.FeatureEnabled)
                return Results.StatusCode(501);

            var result = await sender.Send(new ConfirmToolCallCommand(req.ProposalToken), ct);
            return Results.Ok(result);
        }).RequireRateLimiting("ai");

        // POST /api/v1/tool-calls/reject
        group.MapPost("/reject", async (
            RejectToolCallRequest req,
            ISender sender,
            ToolCallTokenOptions toolCallOptions,
            CancellationToken ct) =>
        {
            if (!toolCallOptions.FeatureEnabled)
                return Results.StatusCode(501);

            await sender.Send(new RejectToolCallCommand(req.ProposalToken, req.Reason), ct);
            return Results.NoContent();
        }).RequireRateLimiting("ai");

        // POST /api/v1/tool-calls/confirm-batch — api-design.md §16.3.3 (07-llm-melyebb-integracio
        // C2): approves up to 3 chained proposals with ONE click. Each item still validates/
        // executes through its OWN token — see ConfirmToolCallBatchCommandHandler.
        group.MapPost("/confirm-batch", async (
            ConfirmToolCallBatchRequest req,
            ISender sender,
            ToolCallTokenOptions toolCallOptions,
            CancellationToken ct) =>
        {
            if (!toolCallOptions.FeatureEnabled)
                return Results.StatusCode(501);

            var results = await sender.Send(new ConfirmToolCallBatchCommand(req.ProposalTokens), ct);
            return Results.Ok(results);
        }).RequireRateLimiting("ai");
    }
}

public record ConfirmToolCallRequest(string ProposalToken);
public record RejectToolCallRequest(string ProposalToken, string? Reason);
public record ConfirmToolCallBatchRequest(IReadOnlyList<string> ProposalTokens);
