using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Application.Search.Handlers;

namespace FamilyOs.Application.Ai.ReadOnlyTools;

/// <summary>
/// aggregate_financial (07-llm-melyebb-integracio C1) — thin wrapper over the EXISTING
/// deterministic SQL-aggregation path (<see cref="AggregateSearchHandler"/>), which sums real
/// <c>FinancialRecord</c> rows rather than letting the LLM compute/guess a total — the same
/// no-hallucinated-numbers guarantee the plain Q&amp;A aggregate-intent path already has.
/// </summary>
public sealed class AggregateFinancialTool(AggregateSearchHandler aggregateHandler) : IReadOnlyTool
{
    public string Name => "aggregate_financial";

    public string Description =>
        "Összegzi a rögzített pénzügyi tételeket (számlák, kiadások) egy dátumtartományban, opcionálisan egy témára/szolgáltatóra szűrve.";

    public JsonElement JsonSchema { get; } = JsonDocument.Parse("""
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "kind": { "type": ["string", "null"], "maxLength": 100,
                      "description": "Szolgáltató/téma-szűrő kulcsszó, pl. \"gáz\" vagy \"autó\"." },
            "from": { "type": ["string", "null"], "format": "date" },
            "to":   { "type": ["string", "null"], "format": "date" }
          }
        }
        """).RootElement.Clone();

    public async Task<ReadOnlyToolResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext ctx, CancellationToken ct)
    {
        var kind = arguments.TryGetProperty("kind", out var kindEl) && kindEl.ValueKind == JsonValueKind.String
            ? kindEl.GetString()
            : null;
        var from = TryGetDate(arguments, "from");
        var to = TryGetDate(arguments, "to");

        var req = new SearchRequest { Query = kind ?? string.Empty, From = from, To = to };
        var response = await aggregateHandler.SearchAsync(req, ctx.UserAccountId, ct, ctx.Role, ctx.FamilyMemberId);

        var resultJson = JsonSerializer.Serialize(new { answer = response.Answer }, ReadOnlyToolJsonOptions.Default);
        return new ReadOnlyToolResult(true, resultJson, response.AnswerSources ?? []);
    }

    private static DateOnly? TryGetDate(JsonElement obj, string propName)
    {
        if (obj.TryGetProperty(propName, out var el) && el.ValueKind == JsonValueKind.String
            && DateOnly.TryParse(el.GetString(), out var date))
            return date;
        return null;
    }
}
