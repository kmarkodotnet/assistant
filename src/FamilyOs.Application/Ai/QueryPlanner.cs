using System.Globalization;
using System.Text;
using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Common.Options;
using FamilyOs.Domain.Enums;
using Microsoft.Extensions.Options;

namespace FamilyOs.Application.Ai;

/// <summary>
/// Second-stage query router (07-llm-melyebb-integracio B1). The heuristic
/// <see cref="Search.Intent.IntentClassifier"/> stays the fast path; this planner is only
/// consulted when that heuristic's confidence is below 0.5. It translates a Hungarian
/// free-text query into a structured intent + filters + a retrieval-ready rewritten query —
/// it never searches itself ("az LLM nem keres, hanem fordít"). Same strict-JSON protocol as
/// <see cref="ToolCallPlanner"/>: one corrective retry, then a silent, logged fallback to the
/// heuristic result on any parse/provider failure — the search path must never break because
/// of this planner.
/// </summary>
public sealed class QueryPlanner(
    IAiProvider aiProvider,
    IOptions<QueryPlannerOptions> options,
    IAuditLogger auditLogger)
{
    private const string PromptId = "query_planner";
    private const string PromptVersion = "v1";

    private static readonly JsonSerializerOptions AuditJsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public bool Enabled => options.Value.Enabled;

    public async Task<QueryPlanResult?> PlanAsync(
        string query, Guid? userAccountId, DateTime nowUtc, string timeZoneId, CancellationToken ct)
    {
        if (!Enabled)
            return null;

        var systemPrompt = BuildSystemPrompt(nowUtc, timeZoneId);

        var (parsed, error) = await TryCompleteAndParseAsync(systemPrompt, query, ct);

        if (parsed is null)
        {
            var correctiveUserPrompt =
                query + "\n\n[Az előző válaszod nem volt érvényes. Válaszolj KIZÁRÓLAG a fenti sémának " +
                "megfelelő érvényes JSON-nal, magyarázat nélkül.]";
            (parsed, error) = await TryCompleteAndParseAsync(systemPrompt, correctiveUserPrompt, ct);
        }

        await auditLogger.LogAsync(
            AuditAction.AiCall,
            userAccountId,
            entityType: "QueryPlanner",
            detailsJson: JsonSerializer.Serialize(new { success = parsed is not null, error, promptId = PromptId }, AuditJsonOpts),
            ct: ct);

        return parsed;
    }

    private async Task<(QueryPlanResult? Parsed, string? Error)> TryCompleteAndParseAsync(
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

            if (!TryParseIntent(root, out var intent))
                return (null, "missing/invalid 'intent'");

            if (!root.TryGetProperty("confidence", out var confEl) || confEl.ValueKind != JsonValueKind.Number)
                return (null, "missing 'confidence'");

            var rewrittenQuery = root.TryGetProperty("rewrittenQuery", out var rq) && rq.ValueKind == JsonValueKind.String
                ? rq.GetString()
                : null;

            var filters = ParseFilters(root);

            return (new QueryPlanResult(intent, filters, rewrittenQuery, confEl.GetDouble()), null);
        }
    }

    private static bool TryParseIntent(JsonElement root, out QueryPlanIntent intent)
    {
        intent = QueryPlanIntent.Qa;
        if (!root.TryGetProperty("intent", out var el) || el.ValueKind != JsonValueKind.String)
            return false;

        switch (el.GetString())
        {
            case "filter": intent = QueryPlanIntent.Filter; return true;
            case "lookup": intent = QueryPlanIntent.Lookup; return true;
            case "find": intent = QueryPlanIntent.Find; return true;
            case "summarize": intent = QueryPlanIntent.Summarize; return true;
            case "aggregate": intent = QueryPlanIntent.Aggregate; return true;
            case "qa": intent = QueryPlanIntent.Qa; return true;
            default: return false;
        }
    }

    private static QueryPlanFilters? ParseFilters(JsonElement root)
    {
        if (!root.TryGetProperty("filters", out var f) || f.ValueKind != JsonValueKind.Object)
            return null;

        var topics = f.TryGetProperty("topics", out var t) && t.ValueKind == JsonValueKind.Array
            ? t.EnumerateArray().Select(x => x.GetString() ?? string.Empty).Where(s => s.Length > 0).ToArray()
            : null;
        if (topics is { Length: 0 }) topics = null;

        var familyMember = f.TryGetProperty("familyMember", out var fm) && fm.ValueKind == JsonValueKind.String
            ? fm.GetString()
            : null;

        QueryPlanDateRange? dateRange = null;
        if (f.TryGetProperty("dateRange", out var dr) && dr.ValueKind == JsonValueKind.Object)
        {
            var from = TryGetDate(dr, "from");
            var to = TryGetDate(dr, "to");
            if (from is not null || to is not null)
                dateRange = new QueryPlanDateRange(from, to);
        }

        var docKinds = f.TryGetProperty("docKinds", out var dk) && dk.ValueKind == JsonValueKind.Array
            ? dk.EnumerateArray().Select(x => x.GetString() ?? string.Empty).Where(s => s.Length > 0).ToArray()
            : null;
        if (docKinds is { Length: 0 }) docKinds = null;

        if (topics is null && string.IsNullOrWhiteSpace(familyMember) && dateRange is null && docKinds is null)
            return null;

        return new QueryPlanFilters(topics, familyMember, dateRange, docKinds);
    }

    private static DateOnly? TryGetDate(JsonElement obj, string propName)
    {
        if (obj.TryGetProperty(propName, out var el) && el.ValueKind == JsonValueKind.String
            && DateOnly.TryParse(el.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return date;
        return null;
    }

    private static string BuildSystemPrompt(DateTime nowUtc, string timeZoneId)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Te a Family OS keresési tervezője vagy. A felhasználó egy magyar nyelvű keresési/kérdés-üzenetet ír,");
        sb.AppendLine("amit egy találati módra ÉS strukturált szűrőkre kell lefordítanod. Te magad NEM keresel, csak fordítasz.");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"A jelenlegi időpont (NowUtc): {nowUtc:yyyy-MM-ddTHH:mm:ssZ}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"A felhasználó időzónája (TimeZoneId): {timeZoneId}");
        sb.AppendLine();
        sb.AppendLine("Az \"intent\" PONTOSAN egy az alábbiak közül:");
        sb.AppendLine("- \"filter\": listázó/felsoroló kérés (pl. \"mutasd az összes...\", \"listázd...\")");
        sb.AppendLine("- \"lookup\": egy konkrét tényt/dátumot keres (pl. \"mikor jár le...\")");
        sb.AppendLine("- \"find\": egy konkrét dokumentumot/tételt keres (pl. \"hol van...\")");
        sb.AppendLine("- \"summarize\": összefoglalást kér");
        sb.AppendLine("- \"aggregate\": összegzést/számítást kér (pl. \"mennyi összesen...\")");
        sb.AppendLine("- \"qa\": egyéb, szabad szöveges kérdés, ami nem illik a fentiek egyikére sem");
        sb.AppendLine();
        sb.AppendLine("Relatív dátumokat (\"múlt hónapban\", \"idén\") a fenti NowUtc+TimeZoneId alapján abszolút");
        sb.AppendLine("yyyy-MM-dd dátumra normalizálj a \"filters.dateRange\" mezőben.");
        sb.AppendLine();
        sb.AppendLine("A válaszod KIZÁRÓLAG egyetlen JSON objektum legyen, más szöveg nélkül, PONTOSAN ez a séma:");
        sb.AppendLine("""
            {"intent":"filter|lookup|find|summarize|aggregate|qa","filters":{"topics":["..."],"familyMember":"...","dateRange":{"from":"yyyy-MM-dd","to":"yyyy-MM-dd"},"docKinds":["..."]},"rewrittenQuery":"...","confidence":0.9}
            """);
        sb.AppendLine("A \"filters\" bármely mezője elhagyható vagy null, ha nem alkalmazható. A \"rewrittenQuery\" a");
        sb.AppendLine("keresésre optimalizált, önálló kifejezés/kérdés legyen.");
        return sb.ToString();
    }
}
