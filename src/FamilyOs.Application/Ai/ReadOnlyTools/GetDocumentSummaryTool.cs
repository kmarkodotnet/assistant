using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FamilyOs.Application.Ai.ReadOnlyTools;

/// <summary>
/// get_document_summary (07-llm-melyebb-integracio C1) — reads the EXISTING
/// document_summary table (the same AI-generated summary the detail page shows). RBAC:
/// CanReadDocument BEFORE the summary is even looked up — a Child/foreign user gets a plain
/// "not found" result, never a hint that the document exists.
/// </summary>
public sealed class GetDocumentSummaryTool(
    IFamilyOsDbContext db, IFamilyOsAuthorizationService authService) : IReadOnlyTool
{
    public string Name => "get_document_summary";

    public string Description => "Egy adott dokumentum AI által generált összefoglalóját adja vissza.";

    public JsonElement JsonSchema { get; } = JsonDocument.Parse("""
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "required": ["documentId"],
          "properties": {
            "documentId": { "type": "string", "format": "uuid",
                            "description": "A search_documents által visszaadott entityId, ha entityType=document." }
          }
        }
        """).RootElement.Clone();

    public async Task<ReadOnlyToolResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext ctx, CancellationToken ct)
    {
        if (!arguments.TryGetProperty("documentId", out var idEl) || idEl.ValueKind != JsonValueKind.String
            || !Guid.TryParse(idEl.GetString(), out var documentId))
            return ReadOnlyToolResult.Failure("A 'documentId' mezőnek érvényes GUID-nak kell lennie.");

        var doc = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == documentId, ct);
        if (doc is null || !authService.CanReadDocument(doc))
            return ReadOnlyToolResult.Failure("Nem található ilyen azonosítójú dokumentum.");

        var summary = await db.DocumentSummaries
            .AsNoTracking()
            .Where(s => s.DocumentId == documentId && s.IsCurrent)
            .Select(s => s.Content)
            .FirstOrDefaultAsync(ct);

        if (summary is null)
            return new ReadOnlyToolResult(
                true,
                JsonSerializer.Serialize(
                    new { summary = (string?)null, note = "Még nincs kész összefoglaló ehhez a dokumentumhoz." },
                    ReadOnlyToolJsonOptions.Default),
                [documentId.ToString()]);

        return new ReadOnlyToolResult(
            true, JsonSerializer.Serialize(new { summary }, ReadOnlyToolJsonOptions.Default), [documentId.ToString()]);
    }
}
