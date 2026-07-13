using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Ai;

namespace FamilyOs.Infrastructure.Ai;

/// <summary>
/// Shared, never-throwing JSON extraction for LLM responses (06-ai-minoseg-vegrehajtasi-terv F3).
/// Replaces each of the 9 extractors' own raw <c>JsonDocument.Parse(content)</c> call, which
/// silently produced an empty result on a fenced (```json) or prose-wrapped response instead of
/// stripping the fence like <see cref="ToolCallPlanner"/> already did.
/// </summary>
public static class AiJsonResponse
{
    private const string CorrectiveSuffix =
        "\n\n[Az előző válaszod nem volt érvényes JSON. Válaszolj KIZÁRÓLAG egyetlen érvényes JSON objektummal, magyarázat nélkül.]";

    /// <summary>Never throws — returns (null, diagnostic reason) on any failure.</summary>
    public static (JsonDocument? Doc, string? Error) TryParse(string content)
    {
        var block = JsonBlockExtractor.ExtractFirstObject(content);
        if (block is null)
            return (null, "no JSON object found in model output");

        try
        {
            return (JsonDocument.Parse(block), null);
        }
        catch (JsonException ex)
        {
            return (null, $"invalid JSON: {ex.Message}");
        }
    }

    /// <summary>
    /// Calls the provider, parses the response, and — mirroring <see cref="ToolCallPlanner"/>'s
    /// pattern — retries EXACTLY once with a corrective instruction appended to the user prompt
    /// if the first attempt didn't parse. Rare alongside F1's <c>format:"json"</c>; a defensive net.
    /// </summary>
    public static async Task<(JsonDocument? Doc, string? Error, string RawContent)> CompleteAndParseAsync(
        IAiProvider provider, AiPrompt prompt, CancellationToken ct)
    {
        var completion = await provider.CompleteAsync(prompt, ct);
        var (doc, error) = TryParse(completion.Content);
        if (doc is not null)
            return (doc, null, completion.Content);

        var retryPrompt = prompt with { UserPrompt = prompt.UserPrompt + CorrectiveSuffix };
        var retryCompletion = await provider.CompleteAsync(retryPrompt, ct);
        var (retryDoc, retryError) = TryParse(retryCompletion.Content);

        return retryDoc is not null
            ? (retryDoc, null, retryCompletion.Content)
            : (null, retryError, retryCompletion.Content);
    }

    /// <summary>First 200 chars of the raw response, for log diagnostics — never throws on short strings.</summary>
    public static string Snippet(string content) =>
        content.Length <= 200 ? content : content[..200];
}
