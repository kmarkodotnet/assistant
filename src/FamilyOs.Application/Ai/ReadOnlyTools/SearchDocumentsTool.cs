using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Application.Search.Handlers;

namespace FamilyOs.Application.Ai.ReadOnlyTools;

/// <summary>
/// search_documents (07-llm-melyebb-integracio C1) — thin wrapper over the EXISTING hybrid
/// search (FTS+semantic+RRF), no new query path. RBAC comes from <see cref="HybridSearchHandler"/>
/// itself (role/familyMemberId-aware SQL, same as the human-facing search).
/// </summary>
public sealed class SearchDocumentsTool(HybridSearchHandler hybridHandler) : IReadOnlyTool
{
    public string Name => "search_documents";

    public string Description =>
        "Dokumentumok, feladatok, határidők és feljegyzések közötti keresés kulcsszó és/vagy jelentés alapján.";

    public JsonElement JsonSchema { get; } = JsonDocument.Parse("""
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "required": ["query"],
          "properties": {
            "query": { "type": "string", "minLength": 1, "maxLength": 300,
                       "description": "A keresett kifejezés vagy kérdés." }
          }
        }
        """).RootElement.Clone();

    public async Task<ReadOnlyToolResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext ctx, CancellationToken ct)
    {
        if (!arguments.TryGetProperty("query", out var queryEl) || queryEl.ValueKind != JsonValueKind.String)
            return ReadOnlyToolResult.Failure("A 'query' mező kötelező.");

        var req = new SearchRequest { Query = queryEl.GetString()!, PageSize = 10 };
        var response = await hybridHandler.SearchAsync(req, ctx.UserAccountId, ctx.Role, ctx.FamilyMemberId, ct);

        var items = response.Hits.Select(h => new
        {
            entityType = h.EntityType,
            entityId = h.EntityId,
            title = h.Title,
            snippet = h.Snippet,
        }).ToList();

        var resultJson = JsonSerializer.Serialize(new { results = items }, ReadOnlyToolJsonOptions.Default);
        var sourceIds = response.Hits.Select(h => h.EntityId.ToString()).ToList();

        return new ReadOnlyToolResult(true, resultJson, sourceIds);
    }
}
