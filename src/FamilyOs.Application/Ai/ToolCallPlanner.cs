using System.Globalization;
using System.Text;
using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Domain.Enums;

namespace FamilyOs.Application.Ai;

public enum ToolPlanOutcome { FallbackToQa, ParseFailed, ResolveFailed, Ready, Clarify, BatchReady }

/// <summary>
/// Ready/ResolveFailed/ParseFailed carry a message (Hungarian) for the caller to surface as
/// SearchResponse.Answer; FallbackToQa means the caller should run the normal Q&amp;A/search flow.
/// Clarify (07-llm-melyebb-integracio B3) carries a question + button options instead — NOT a
/// failure the user must rephrase, and no proposal token/confirm-gate is involved.
/// BatchReady (07-llm-melyebb-integracio C2) carries 2-3 independently-tokenized proposals
/// instead of a single one — see <see cref="ToolCallBatchProposalDto"/>.
/// </summary>
public sealed record ToolPlanResult(
    ToolPlanOutcome Outcome, ToolCallProposalDto? Proposal, string? Message,
    IReadOnlyList<ClarifyOptionDto>? ClarifyOptions = null,
    ToolCallBatchProposalDto? BatchProposal = null);

/// <summary>
/// Builds the tool-catalog system prompt, calls IAiProvider.CompleteAsync, and runs the
/// robust strict-JSON parse (ai-pipeline.md §11.3) with a single corrective retry.
/// </summary>
public sealed class ToolCallPlanner(
    IAiProvider aiProvider,
    IToolRegistry registry,
    IToolCallTokenService tokenService,
    IAuditLogger auditLogger)
{
    private const string PromptId = "tool_call_planner";
    private const string PromptVersion = "v1";

    /// <summary>07-llm-melyebb-integracio C2 "Tilos": no batch-level token, and — implicitly —
    /// no unbounded batch size. A hard cap on both the parsed model output AND (separately,
    /// defense in depth) the confirm-batch command keeps a single click's blast radius small.</summary>
    public const int MaxBatchSize = 3;

    private static readonly JsonSerializerOptions AuditJsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task<ToolPlanResult> PlanAsync(
        string query, ToolExecutionContext ctx, CancellationToken ct, ConversationTurn[]? conversation = null)
    {
        var systemPrompt = BuildSystemPrompt(ctx);
        var userPrompt = BuildUserPrompt(query, conversation);

        var (parsed, error) = await TryCompleteAndParseAsync(systemPrompt, userPrompt, ct);

        if (parsed is null)
        {
            var correctiveUserPrompt =
                userPrompt + "\n\n[Az előző válaszod nem volt érvényes. Válaszolj KIZÁRÓLAG a fenti sémának " +
                "megfelelő érvényes JSON-nal, magyarázat nélkül.]";
            (parsed, error) = await TryCompleteAndParseAsync(systemPrompt, correctiveUserPrompt, ct);
        }

        if (parsed is null)
        {
            await auditLogger.LogAsync(
                AuditAction.AiCall,
                ctx.UserAccountId,
                entityType: "ToolCallPlanner",
                detailsJson: JsonSerializer.Serialize(new { success = false, error, promptId = PromptId }, AuditJsonOpts),
                ct: ct);

            return new ToolPlanResult(ToolPlanOutcome.ParseFailed, null,
                "Nem sikerült értelmeznem ezt utasításként. Fogalmazza meg másképp, vagy használja a megfelelő űrlapot.");
        }

        if (parsed.Action == "none")
            return new ToolPlanResult(ToolPlanOutcome.FallbackToQa, null, null);

        return parsed.Calls.Count == 1
            ? await ResolveSingleAsync(parsed.Calls[0], ctx, conversation, ct)
            : await ResolveBatchAsync(parsed.Calls, ctx, ct);
    }

    private async Task<ToolPlanResult> ResolveSingleAsync(
        ParsedCall call, ToolExecutionContext ctx, ConversationTurn[]? conversation, CancellationToken ct)
    {
        // Tool/Arguments are guaranteed valid by TryCompleteAndParseAsync's validation, so this
        // TryGet is expected to always succeed; the check is kept to satisfy null-flow analysis
        // and fail safely regardless.
        if (!registry.TryGet(call.Tool, out var tool))
            return new ToolPlanResult(ToolPlanOutcome.ParseFailed, null, "Nem sikerült értelmeznem ezt utasításként.");

        var resolution = await tool.ResolveAsync(call.Arguments, ctx, ct);

        if (!resolution.Ok)
        {
            // Max 1 clarify-kör kérdésenként (B3): only offer the clarify buttons on the FIRST
            // round (no conversation yet). If the SECOND round (conversation present, i.e. the
            // user already answered a clarify question) is still ambiguous, fall through to the
            // plain ResolveFailed message instead of asking again.
            if (resolution.ClarifyOptions is { Count: > 0 } clarifyOptions && conversation is not { Length: > 0 })
            {
                var options = clarifyOptions.Select(o => new ClarifyOptionDto(o.Label, o.Ref)).ToList();
                return new ToolPlanResult(ToolPlanOutcome.Clarify, null, resolution.Error, options);
            }

            var message = resolution.Error ?? string.Join(" ", resolution.Warnings);
            return new ToolPlanResult(ToolPlanOutcome.ResolveFailed, null, message);
        }

        var proposal = BuildProposal(tool.Name, resolution, ctx);
        return new ToolPlanResult(ToolPlanOutcome.Ready, proposal, null);
    }

    /// <summary>
    /// 07-llm-melyebb-integracio C2 — resolves every item in the batch before issuing ANY
    /// token. Batch-level clarify buttons are out of scope (a single-item concept, B3); an
    /// ambiguous item in a multi-call batch falls back to the plain ResolveFailed message
    /// instead, asking the user to rephrase the whole request — there is nothing to roll back
    /// yet at resolve time, so a half-issued batch would only add confusing partial state for
    /// no benefit.
    /// </summary>
    private async Task<ToolPlanResult> ResolveBatchAsync(
        IReadOnlyList<ParsedCall> calls, ToolExecutionContext ctx, CancellationToken ct)
    {
        var proposals = new List<ToolCallProposalDto>(calls.Count);
        foreach (var call in calls)
        {
            if (!registry.TryGet(call.Tool, out var tool))
                return new ToolPlanResult(ToolPlanOutcome.ParseFailed, null, "Nem sikerült értelmeznem ezt utasításként.");

            var resolution = await tool.ResolveAsync(call.Arguments, ctx, ct);
            if (!resolution.Ok)
            {
                var message = resolution.Error ?? string.Join(" ", resolution.Warnings);
                return new ToolPlanResult(ToolPlanOutcome.ResolveFailed, null, message);
            }

            proposals.Add(BuildProposal(tool.Name, resolution, ctx));
        }

        return new ToolPlanResult(ToolPlanOutcome.BatchReady, null, null, BatchProposal: new ToolCallBatchProposalDto(proposals));
    }

    private ToolCallProposalDto BuildProposal(string toolName, ToolResolution resolution, ToolExecutionContext ctx)
    {
        var (token, expiresUtc) = tokenService.CreateToken(toolName, resolution.ResolvedArguments, ctx.UserAccountId);
        return new ToolCallProposalDto(
            token,
            toolName,
            resolution.Summary,
            resolution.Display.Select(d => new ToolCallParameterDto(d.Label, d.Value)).ToList(),
            resolution.Warnings,
            expiresUtc);
    }

    private async Task<(ParsedToolCall? Parsed, string? Error)> TryCompleteAndParseAsync(
        string systemPrompt, string userPrompt, CancellationToken ct)
    {
        var completion = await aiProvider.CompleteAsync(
            new AiPrompt(systemPrompt, userPrompt, PromptId, PromptVersion), ct);

        var block = JsonBlockExtractor.ExtractFirstObject(completion.Content);
        if (block is null)
            return (null, "no JSON object found in model output");

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(block);
        }
        catch (JsonException)
        {
            return (null, "invalid JSON");
        }

        using (doc)
        {
            var root = doc.RootElement;

            if (!root.TryGetProperty("action", out var actionEl) || actionEl.ValueKind != JsonValueKind.String)
                return (null, "missing 'action'");

            var action = actionEl.GetString();
            if (action == "none")
                return (new ParsedToolCall("none", []), null);

            if (action == "tool_call")
            {
                var (call, callError) = ParseSingleCall(root);
                return call is null ? (null, callError) : (new ParsedToolCall("tool_call", [call]), null);
            }

            if (action == "tool_calls")
            {
                if (!root.TryGetProperty("calls", out var callsEl) || callsEl.ValueKind != JsonValueKind.Array)
                    return (null, "missing 'calls'");

                var callElements = callsEl.EnumerateArray().ToList();
                if (callElements.Count == 0)
                    return (null, "empty 'calls' array");
                if (callElements.Count > MaxBatchSize)
                    return (null, $"too many calls in batch (max {MaxBatchSize})");

                var parsedCalls = new List<ParsedCall>(callElements.Count);
                foreach (var callEl in callElements)
                {
                    var (call, callError) = ParseSingleCall(callEl);
                    if (call is null)
                        return (null, callError);
                    parsedCalls.Add(call);
                }

                return (new ParsedToolCall("tool_calls", parsedCalls), null);
            }

            return (null, $"unknown action '{action}'");
        }
    }

    /// <summary>Reads "tool"/"arguments" off a JSON object — the root object itself for a
    /// single "tool_call", or one element of the "calls" array for "tool_calls" (C2).</summary>
    private (ParsedCall? Call, string? Error) ParseSingleCall(JsonElement obj)
    {
        if (!obj.TryGetProperty("tool", out var toolEl) || toolEl.ValueKind != JsonValueKind.String)
            return (null, "missing 'tool'");

        var toolName = toolEl.GetString()!;
        if (!registry.TryGet(toolName, out var tool))
            return (null, $"unknown tool '{toolName}'");

        if (!obj.TryGetProperty("arguments", out var argsEl) || argsEl.ValueKind != JsonValueKind.Object)
            return (null, "missing 'arguments'");

        if (!JsonSchemaLiteValidator.TryValidate(tool.JsonSchema, argsEl, out var schemaError))
            return (null, schemaError);

        // Clone: argsEl is backed by the enclosing JsonDocument, which is disposed once
        // TryCompleteAndParseAsync's caller-side using block returns.
        return (new ParsedCall(toolName, argsEl.Clone()), null);
    }

    /// <summary>
    /// 07-llm-melyebb-integracio B3, round 2: when the client resends a clarify answer, it
    /// arrives as A1's <c>conversation</c> array (one turn: the ORIGINAL command as `Question`,
    /// the clarify question we asked as `AnswerSummary`) plus a new `query` that is just the
    /// chosen option's plain disambiguating text (e.g. "Kis Kata"). Stitch these into one prompt
    /// so the model can reconstruct the FULL tool call, not just the disambiguated field.
    /// </summary>
    private static string BuildUserPrompt(string query, ConversationTurn[]? conversation)
    {
        if (conversation is not { Length: > 0 })
            return query;

        var sb = new StringBuilder();
        sb.AppendLine("Egy tisztázó visszakérdezés után vagyunk. A válasz alapján állítsd össze a");
        sb.AppendLine("TELJES, végrehajtható tool-hívást (ne csak a hiányzó/tisztázott részt).");
        foreach (var turn in conversation)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"- Korábbi üzenet: \"{turn.Question}\"");
            sb.AppendLine(CultureInfo.InvariantCulture, $"  Korábbi rendszerkérdés: \"{turn.AnswerSummary}\"");
        }
        sb.AppendLine(CultureInfo.InvariantCulture, $"Új felhasználói válasz: \"{query}\"");
        return sb.ToString();
    }

    private string BuildSystemPrompt(ToolExecutionContext ctx)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Te a Family OS asszisztense vagy. A felhasználó egy magyar nyelvű üzenetet ír.");
        sb.AppendLine("Ha az üzenet egy VÉGREHAJTHATÓ UTASÍTÁS az alábbi tool-katalógusból, javasolj egy tool-hívást.");
        sb.AppendLine("Ha az üzenet kérdés, keresés vagy nem illik egyik tool-ra sem, ne javasolj tool-hívást.");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"A jelenlegi időpont (NowUtc): {ctx.NowUtc:yyyy-MM-ddTHH:mm:ssZ}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"A felhasználó időzónája (TimeZoneId): {ctx.TimeZoneId}");
        sb.AppendLine();
        sb.AppendLine("Elérhető tool-ok:");

        foreach (var tool in registry.All)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"- \"{tool.Name}\": {tool.Description}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"  JSON Schema: {tool.JsonSchema.GetRawText()}");
        }

        sb.AppendLine();
        sb.AppendLine("Ha az utasítás a \"create_reminder\" tool-ra illik, de nem nevez meg feladatot, határidőt vagy ");
        sb.AppendLine("terméket, használd az \"anchorType\": \"none\" ágat, és a relatív időt (holnap, jövő hétfőn, ");
        sb.AppendLine("3 nap múlva) számold ki a fenti NowUtc+TimeZoneId alapján abszolút \"dueDate\" (yyyy-MM-dd) ");
        sb.AppendLine("formára. Ha konkrét horgony elhangzik, azt részesítsd előnyben a \"none\" helyett.");
        sb.AppendLine();
        sb.AppendLine("Ha az üzenet TÖBB, egymással összefüggő végrehajtható utasítást");
        sb.AppendLine("tartalmaz (pl. \"vegyél fel egy fogorvosi határidőt, ÉS állíts be hozzá egy emlékeztetőt\"),");
        sb.AppendLine("NE csak az elsőt javasold: adj egy tool-hívás LISTÁT (\"action\":");
        sb.AppendLine(CultureInfo.InvariantCulture, $"\"tool_calls\"), legfeljebb {MaxBatchSize} tétellel. Ha ennél több");
        sb.AppendLine("különálló utasítás van, csak az elsőket vedd fel a limitig, a többit hagyd figyelmen kívül.");
        sb.AppendLine("Egyetlen, önmagában álló utasításnál MARADJ az \"action\":\"tool_call\" formánál.");
        sb.AppendLine();
        sb.AppendLine("A válaszod KIZÁRÓLAG egyetlen JSON objektum legyen, más szöveg nélkül. Formátum EGYETLEN tool-hívásnál:");
        sb.AppendLine("""{"action":"tool_call","tool":"<név>","arguments":{...},"userConfirmationText":"<magyar megerősítő kérdés>"}""");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Formátum TÖBB összefüggő tool-hívásnál (legfeljebb {MaxBatchSize}):");
        sb.AppendLine("""{"action":"tool_calls","calls":[{"tool":"<név1>","arguments":{...}},{"tool":"<név2>","arguments":{...}}]}""");
        sb.AppendLine("Ha nincs illeszkedő szándék:");
        sb.AppendLine("""{"action":"none","reason":"<magyar indoklás>"}""");

        return sb.ToString();
    }

    private sealed record ParsedCall(string Tool, JsonElement Arguments);

    private sealed record ParsedToolCall(string Action, IReadOnlyList<ParsedCall> Calls);
}
