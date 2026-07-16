namespace FamilyOs.Application.Abstractions.Ai;

/// <summary>
/// 07-llm-melyebb-integracio C1 — multi-round, native-tool-calling "research assistant" over
/// the read-only tool catalog (<see cref="IReadOnlyToolRegistry"/>). Every tool call runs under
/// the caller's own RBAC context; the loop is capped at a configured round limit
/// (<c>Ai:Agent:MaxToolRounds</c>) so a single question can never run away with unbounded LLM
/// calls.
/// </summary>
public interface IReadOnlyAgentService
{
    Task<AgentAnswerResult> AnswerAsync(string question, ToolExecutionContext ctx, CancellationToken ct = default);
}

/// <summary>
/// <paramref name="CitedSourceIds"/> accumulates every source ID any tool call returned during
/// the turn (documents/tasks/deadlines/financial records) — the closest equivalent to the RAG
/// path's <c>HallucinationGuard</c>-checked citations, since a native-tool-calling turn has no
/// single structured JSON answer to validate the way <c>qa-magyar</c> does.
/// <paramref name="ToolRoundsUsed"/> is reported back for observability/eval, not asserted on.
/// </summary>
public sealed record AgentAnswerResult(
    string Answer, IReadOnlyList<string> CitedSourceIds, double Confidence, int ToolRoundsUsed);
