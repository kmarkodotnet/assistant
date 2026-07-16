using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace FamilyOs.Application.Abstractions.Ai;

/// <summary>
/// A whitelisted, READ-ONLY tool the LLM may call directly and repeatedly within a single
/// agent turn (07-llm-melyebb-integracio C1) — contrast with <see cref="ITool"/> (write tools),
/// which only ever produce a proposal for human confirmation via a signed token (ADR-0011).
/// <see cref="IReadOnlyTool"/> has no Resolve/Execute two-phase split and no dependency on
/// <c>ISender</c>: by construction it can only return query results, never dispatch a command.
/// Registered into a SEPARATE DI collection (<see cref="IReadOnlyToolRegistry"/>, never
/// <see cref="IToolRegistry"/>) so the write-confirm code path (ToolCallPlanner →
/// <c>/tool-calls/confirm</c>) can never reach a read-only tool, and the read-only agent loop
/// can never reach a write tool's <c>ExecuteAsync</c> — the two tool-spaces the card calls for
/// are enforced by which registry a caller is given, not by convention.
/// </summary>
public interface IReadOnlyTool
{
    /// <summary>Stable, whitelisted identifier; goes into the Ollama native tool schema.</summary>
    string Name { get; }

    /// <summary>Hungarian description for the model's tool catalog.</summary>
    string Description { get; }

    /// <summary>JSON Schema (draft 2020-12) for the tool's arguments.</summary>
    JsonElement JsonSchema { get; }

    /// <summary>
    /// Executes immediately — no confirm step, since a read-only tool never mutates anything.
    /// MUST run under <paramref name="ctx"/>'s RBAC (role/familyMemberId) exactly like a write
    /// tool's <c>ResolveAsync</c> does: a Child must never see more through a tool call than
    /// through the equivalent UI/search path.
    /// </summary>
    Task<ReadOnlyToolResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext ctx, CancellationToken ct);
}

/// <summary>
/// <paramref name="ResultJson"/> is fed back to the model as the tool's output (compact JSON,
/// `{}` on failure); <paramref name="SourceIds"/> accumulates across the whole agent turn so the
/// final answer can be hallucination-guarded against real citations, exactly like the RAG Q&amp;A
/// path (<see cref="FamilyOs.Application.Search.Qa.HallucinationGuard"/>).
/// </summary>
public sealed record ReadOnlyToolResult(
    bool Ok, string ResultJson, IReadOnlyList<string> SourceIds, string? Error = null)
{
    public static ReadOnlyToolResult Failure(string error) => new(false, "{}", [], error);
}

public interface IReadOnlyToolRegistry
{
    /// <summary>All registered (whitelisted) read-only tools.</summary>
    IReadOnlyList<IReadOnlyTool> All { get; }

    bool TryGet(string name, [MaybeNullWhen(false)] out IReadOnlyTool tool);
}
