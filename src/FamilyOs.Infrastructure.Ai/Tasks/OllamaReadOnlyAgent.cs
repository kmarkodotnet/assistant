using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Domain.Enums;
using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Providers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Ai.Tasks;

/// <summary>
/// "Kutató asszisztens" (07-llm-melyebb-integracio C1) — a native-tool-calling agent loop over
/// <see cref="IReadOnlyToolRegistry"/>. NEVER touches <see cref="IToolRegistry"/> (the write-tool
/// space): this class doesn't even reference it, so a write tool is structurally unreachable
/// from here, not just unused by convention.
/// </summary>
public sealed class OllamaReadOnlyAgent(
    OllamaHttpClient client,
    IReadOnlyToolRegistry registry,
    IOptions<OllamaOptions> ollamaOptions,
    IOptions<AiAgentOptions> agentOptions,
    IAuditLogger auditLogger,
    ILogger<OllamaReadOnlyAgent> logger)
    : IReadOnlyAgentService
{
    private const string PromptId = "readonly_agent";

    private const string NoAnswerFallback =
        "Nem sikerült elegendő adatot találnom a kérdés megválaszolásához.";

    private const string RoundLimitMessage =
        "A kérdés megválaszolásához túl sok lépés kellene ahhoz, hogy ez alatt a beszélgetésen belül végigmenjek rajta — kérlek, fogalmazd meg egyszerűbben, vagy bontsd több kérdésre.";

    private static readonly JsonSerializerOptions AuditJsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static readonly Action<ILogger, string, Exception?> LogRoundLimitHit =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1, nameof(LogRoundLimitHit)),
            "OllamaReadOnlyAgent: round limit hit before a final answer for question={Question}");

    public async Task<AgentAnswerResult> AnswerAsync(string question, ToolExecutionContext ctx, CancellationToken ct = default)
    {
        var inferenceOpts = ollamaOptions.Value.Tasks.TryGetValue(
            OllamaInferenceOptions.NormalizePromptId(PromptId), out var taskOpts)
            ? taskOpts
            : ollamaOptions.Value.Defaults;
        var model = inferenceOpts.Model ?? ollamaOptions.Value.DefaultModel;

        var tools = registry.All
            .Select(t => new OllamaToolDefinition(t.Name, t.Description, t.JsonSchema))
            .ToList();

        var messages = new List<OllamaChatMessage>
        {
            new("system", BuildSystemPrompt(ctx)),
            new("user", question),
        };

        var citedSourceIds = new List<string>();
        var maxRounds = agentOptions.Value.MaxToolRounds;

        for (var round = 0; round < maxRounds; round++)
        {
            var response = await client.PostChatWithToolsAsync(model, messages, tools, inferenceOpts, ct);

            if (response.ToolCalls.Count == 0)
            {
                var answer = string.IsNullOrWhiteSpace(response.Content) ? NoAnswerFallback : response.Content;
                var confidence = citedSourceIds.Count > 0 ? 0.8 : 0.3;
                return new AgentAnswerResult(answer, citedSourceIds.Distinct().ToList(), confidence, round + 1);
            }

            messages.Add(new OllamaChatMessage("assistant", response.Content ?? string.Empty, response.ToolCalls));

            foreach (var call in response.ToolCalls)
            {
                var resultJson = await ExecuteToolCallAsync(call, ctx, citedSourceIds, ct);
                messages.Add(new OllamaChatMessage("tool", resultJson));
            }
        }

        LogRoundLimitHit(logger, question[..Math.Min(80, question.Length)], null);
        return new AgentAnswerResult(RoundLimitMessage, [], 0.0, maxRounds);
    }

    private async Task<string> ExecuteToolCallAsync(
        OllamaToolCallResult call, ToolExecutionContext ctx, List<string> citedSourceIds, CancellationToken ct)
    {
        if (!registry.TryGet(call.ToolName, out var tool))
        {
            // Invariant #5 applies here too (07-llm-melyebb-integracio C1 review, second-opinion
            // finding): a model calling a non-whitelisted tool name is exactly the anomalous event
            // worth an audit trail entry, not just a silent error fed back to the model.
            await auditLogger.LogAsync(
                AuditAction.AiCall, ctx.UserAccountId, entityType: $"ReadOnlyTool:{call.ToolName}",
                detailsJson: JsonSerializer.Serialize(new { tool = call.ToolName, ok = false, error = "unknown tool" }, AuditJsonOpts),
                ct: ct);
            return JsonSerializer.Serialize(new { error = $"Ismeretlen tool: {call.ToolName}" });
        }

        ReadOnlyToolResult result;
        try
        {
            result = await tool.ExecuteAsync(call.Arguments, ctx, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            result = ReadOnlyToolResult.Failure("A tool végrehajtása váratlan hibába ütközött.");
            await auditLogger.LogAsync(
                AuditAction.AiCall, ctx.UserAccountId, entityType: $"ReadOnlyTool:{call.ToolName}",
                detailsJson: JsonSerializer.Serialize(new { tool = call.ToolName, ok = false, error = ex.Message }, AuditJsonOpts),
                ct: ct);
            return result.ResultJson;
        }

        if (result.Ok)
            citedSourceIds.AddRange(result.SourceIds);

        // 07-llm-melyebb-integracio invariant #5 — every intermediate tool call is an AiCall
        // audit entry, success or failure alike.
        await auditLogger.LogAsync(
            AuditAction.AiCall, ctx.UserAccountId, entityType: $"ReadOnlyTool:{call.ToolName}",
            detailsJson: JsonSerializer.Serialize(new { tool = call.ToolName, ok = result.Ok, error = result.Error }, AuditJsonOpts),
            ct: ct);

        return result.ResultJson;
    }

    private static string BuildSystemPrompt(ToolExecutionContext ctx)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Te egy kutató asszisztens vagy egy családi dokumentum- és feladatkezelő rendszerben.");
        sb.AppendLine("A rendelkezésedre álló tool-okkal járj utána a válasznak — dokumentumkeresés,");
        sb.AppendLine("dokumentum-összefoglaló lekérése, határidők/feladatok listázása, pénzügyi összesítés.");
        sb.AppendLine("SOHA ne találgass és SOHA ne állíts olyat, amit egyik tool eredménye sem támaszt alá.");
        sb.AppendLine("Ha a kérdés TÖBB RÉSZBŐL áll (pl. \"mennyit költöttünk X-re, ÉS van-e ezzel kapcsolatos");
        sb.AppendLine("teendőnk\"), MINDEN részhez hívj meg egy megfelelő tool-t, mielőtt válaszolsz — egy");
        sb.AppendLine("üres/negatív eredmény egy tool-tól nem ok arra, hogy a kérdés MÁSIK felét megválaszolatlanul");
        sb.AppendLine("hagyd. Válaszd a legpontosabb tool-t a kérdés MINDEN részéhez, NE csak egyet próbálj meg:");
        sb.AppendLine("- \"van-e teendőnk / feladatunk\" → list_tasks (NE search_documents-et próbáld erre)");
        sb.AppendLine("- \"van-e határidőnk\" → list_deadlines");
        sb.AppendLine("- \"mennyit fizettünk / költöttünk\" → aggregate_financial");
        sb.AppendLine("- konkrét dokumentum tartalmáról/összefoglalójáról → search_documents, majd get_document_summary");
        sb.AppendLine("Ha egyetlen releváns tool sem ad releváns találatot, mondd ki egyenesen, hogy nincs");
        sb.AppendLine("elég adat — ne fogalmazz meg kitalált választ. A végső válaszod tömör, magyar nyelvű legyen.");
        sb.AppendLine();
        sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"A jelenlegi időpont (NowUtc): {ctx.NowUtc:yyyy-MM-ddTHH:mm:ssZ}");
        sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"A felhasználó időzónája (TimeZoneId): {ctx.TimeZoneId}");
        sb.AppendLine("Relatív időkifejezéseket (\"idén\", \"ebben a hónapban\", \"tavaly\") a FENTI NowUtc alapján");
        sb.AppendLine("számított abszolút dátumtartományra fordíts a tool-hívások \"from\"/\"to\" mezőiben — SOHA");
        sb.AppendLine("ne találgass vagy feltételezz egy másik évet.");
        return sb.ToString();
    }
}
