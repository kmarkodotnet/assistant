using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Errors;
using Microsoft.Extensions.Logging;

namespace FamilyOs.Application.Ai;

/// <summary>
/// Multi-query expansion (07-llm-melyebb-integracio B2): generates up to 2 alternative
/// rephrasings of a search query via one cheap LLM call, so retrieval can embed all 3
/// (original + alternatives, <see cref="IQueryEmbeddingCache"/>-cached) and let the EXISTING
/// RRF fusion (<see cref="Rrf.ReciprocalRankFusion"/>) combine however many ranked lists result
/// — this class never searches itself. Any failure (provider down, unparsable) is silent and
/// only Debug-logged: the caller proceeds with the original query alone, exactly as if
/// multi-query were disabled.
/// </summary>
public sealed class QueryExpander(IAiProvider aiProvider, ILogger<QueryExpander> logger)
{
    private const string PromptId = "expand_query";
    private const string PromptVersion = "v1";

    private const string SystemPrompt = """
        Te egy keresés-bővítő asszisztens vagy. A felhasználó egy magyar nyelvű keresési kérdést
        vagy kifejezést ír. Adj PONTOSAN 2 alternatív megfogalmazást ugyanarra a keresésre — más
        szavakkal, szinonimákkal, de a jelentést megőrizve. Ne válaszolj a kérdésre, csak fogalmazd
        át. A válaszod KIZÁRÓLAG egyetlen JSON objektum legyen, más szöveg nélkül, pontosan ez a séma:
        {"alternatives":["...","..."]}
        """;

    private static readonly Action<ILogger, string, Exception?> LogExpandFailed =
        LoggerMessage.Define<string>(
            LogLevel.Debug,
            new EventId(1, nameof(LogExpandFailed)),
            "QueryExpander: expansion failed ({Reason}), proceeding with the original query only.");

    public async Task<IReadOnlyList<string>> ExpandAsync(string query, CancellationToken ct)
    {
        AiCompletion completion;
        try
        {
            completion = await aiProvider.CompleteAsync(new AiPrompt(SystemPrompt, query, PromptId, PromptVersion), ct);
        }
        catch (AiProviderUnavailableException ex)
        {
            LogExpandFailed(logger, "provider unavailable", ex);
            return [];
        }

        var block = JsonBlockExtractor.ExtractFirstObject(completion.Content);
        if (block is null)
        {
            LogExpandFailed(logger, "no JSON object found in model output", null);
            return [];
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(block);
        }
        catch (JsonException ex)
        {
            LogExpandFailed(logger, "invalid JSON", ex);
            return [];
        }

        using (doc)
        {
            if (!doc.RootElement.TryGetProperty("alternatives", out var altEl) || altEl.ValueKind != JsonValueKind.Array)
            {
                LogExpandFailed(logger, "missing 'alternatives'", null);
                return [];
            }

            return altEl.EnumerateArray()
                .Select(e => e.ValueKind == JsonValueKind.String ? e.GetString() : null)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!)
                .Take(2)
                .ToList();
        }
    }
}
