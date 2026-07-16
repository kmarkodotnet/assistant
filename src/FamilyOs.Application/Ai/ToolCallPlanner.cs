using System.Globalization;
using System.Text;
using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Domain.Enums;

namespace FamilyOs.Application.Ai;

public enum ToolPlanOutcome { FallbackToQa, ParseFailed, ResolveFailed, Ready, Clarify }

/// <summary>
/// Ready/ResolveFailed/ParseFailed carry a message (Hungarian) for the caller to surface as
/// SearchResponse.Answer; FallbackToQa means the caller should run the normal Q&amp;A/search flow.
/// Clarify (07-llm-melyebb-integracio B3) carries a question + button options instead — NOT a
/// failure the user must rephrase, and no proposal token/confirm-gate is involved.
/// </summary>
public sealed record ToolPlanResult(
    ToolPlanOutcome Outcome, ToolCallProposalDto? Proposal, string? Message,
    IReadOnlyList<ClarifyOptionDto>? ClarifyOptions = null);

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

        // parsed.Action == "tool_call" here — Tool/Arguments are guaranteed non-null by
        // TryCompleteAndParseAsync's validation, so this TryGet is expected to always
        // succeed; the check is kept to satisfy null-flow analysis and fail safely regardless.
        if (!registry.TryGet(parsed.Tool!, out var tool))
            return new ToolPlanResult(ToolPlanOutcome.ParseFailed, null, "Nem sikerült értelmeznem ezt utasításként.");

        var resolution = await tool.ResolveAsync(parsed.Arguments, ctx, ct);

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

        var (token, expiresUtc) = tokenService.CreateToken(tool.Name, resolution.ResolvedArguments, ctx.UserAccountId);
        var proposal = new ToolCallProposalDto(
            token,
            tool.Name,
            resolution.Summary,
            resolution.Display.Select(d => new ToolCallParameterDto(d.Label, d.Value)).ToList(),
            resolution.Warnings,
            expiresUtc);

        return new ToolPlanResult(ToolPlanOutcome.Ready, proposal, null);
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
                return (new ParsedToolCall("none", null, default), null);

            if (action != "tool_call")
                return (null, $"unknown action '{action}'");

            if (!root.TryGetProperty("tool", out var toolEl) || toolEl.ValueKind != JsonValueKind.String)
                return (null, "missing 'tool'");

            var toolName = toolEl.GetString()!;
            if (!registry.TryGet(toolName, out var tool))
                return (null, $"unknown tool '{toolName}'");

            if (!root.TryGetProperty("arguments", out var argsEl) || argsEl.ValueKind != JsonValueKind.Object)
                return (null, "missing 'arguments'");

            if (!JsonSchemaLiteValidator.TryValidate(tool.JsonSchema, argsEl, out var schemaError))
                return (null, schemaError);

            // Clone: argsEl is backed by `doc`, which is disposed at the end of this block.
            return (new ParsedToolCall("tool_call", toolName, argsEl.Clone()), null);
        }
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
        sb.AppendLine("A válaszod KIZÁRÓLAG egyetlen JSON objektum legyen, más szöveg nélkül. Formátum tool-hívásnál:");
        sb.AppendLine("""{"action":"tool_call","tool":"<név>","arguments":{...},"userConfirmationText":"<magyar megerősítő kérdés>"}""");
        sb.AppendLine("Ha nincs illeszkedő szándék:");
        sb.AppendLine("""{"action":"none","reason":"<magyar indoklás>"}""");

        return sb.ToString();
    }

    private sealed record ParsedToolCall(string Action, string? Tool, JsonElement Arguments);
}
