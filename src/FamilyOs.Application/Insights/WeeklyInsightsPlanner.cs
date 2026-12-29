using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Domain.Enums;

namespace FamilyOs.Application.Insights;

/// <summary>
/// 07-llm-melyebb-integracio C3 — turns one user's <see cref="WeeklyInsightsInputData"/> into
/// at most <see cref="WeeklyInsightsGuard.MaxInsights"/> source-cited, Hungarian insights. Same
/// strict-JSON protocol as ToolCallPlanner/QueryPlanner: one corrective retry, then a silent,
/// audited, EMPTY fallback on any parse/provider failure — a broken weekly run must never
/// surface an error, it should just produce no notification this week.
/// </summary>
public sealed class WeeklyInsightsPlanner(IAiProvider aiProvider, IAuditLogger auditLogger)
{
    private const string PromptId = "weekly_insights";
    private const string PromptVersion = "v1";

    private static readonly JsonSerializerOptions AuditJsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task<IReadOnlyList<WeeklyInsight>> PlanAsync(
        WeeklyInsightsInputData input, Guid userAccountId, CancellationToken ct)
    {
        var systemPrompt = WeeklyInsightsPromptBuilder.BuildSystemPrompt();
        var userPrompt = WeeklyInsightsPromptBuilder.BuildUserPrompt(input);

        var (parsed, error) = await TryCompleteAndParseAsync(systemPrompt, userPrompt, ct);

        if (parsed is null)
        {
            var correctiveUserPrompt =
                userPrompt + "\n\n[Az előző válaszod nem volt érvényes. Válaszolj KIZÁRÓLAG a fenti sémának " +
                "megfelelő érvényes JSON-nal, magyarázat nélkül.]";
            (parsed, error) = await TryCompleteAndParseAsync(systemPrompt, correctiveUserPrompt, ct);
        }

        await auditLogger.LogAsync(
            AuditAction.AiCall,
            userAccountId,
            entityType: "WeeklyInsightsPlanner",
            detailsJson: JsonSerializer.Serialize(
                new { success = parsed is not null, error, promptId = PromptId, rawCount = parsed?.Count ?? 0 }, AuditJsonOpts),
            ct: ct);

        if (parsed is null)
            return [];

        return WeeklyInsightsGuard.Validate(parsed, input.AllCitableSourceIds());
    }

    private async Task<(List<WeeklyInsight>? Parsed, string? Error)> TryCompleteAndParseAsync(
        string systemPrompt, string userPrompt, CancellationToken ct)
    {
        AiCompletion completion;
        try
        {
            completion = await aiProvider.CompleteAsync(new AiPrompt(systemPrompt, userPrompt, PromptId, PromptVersion), ct);
        }
        catch (AiProviderUnavailableException ex)
        {
            return (null, $"provider unavailable: {ex.Message}");
        }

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
            if (!root.TryGetProperty("insights", out var insightsEl) || insightsEl.ValueKind != JsonValueKind.Array)
                return (null, "missing 'insights' array");

            var result = new List<WeeklyInsight>();
            foreach (var item in insightsEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;
                if (!item.TryGetProperty("text", out var textEl) || textEl.ValueKind != JsonValueKind.String)
                    continue;

                var sourceIds = item.TryGetProperty("sourceIds", out var sidsEl) && sidsEl.ValueKind == JsonValueKind.Array
                    ? sidsEl.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
                    : [];

                var suggestedCommand = item.TryGetProperty("suggestedCommand", out var cmdEl) && cmdEl.ValueKind == JsonValueKind.String
                    ? cmdEl.GetString()
                    : null;

                result.Add(new WeeklyInsight(textEl.GetString()!, sourceIds, suggestedCommand));
            }

            return (result, null);
        }
    }
}
