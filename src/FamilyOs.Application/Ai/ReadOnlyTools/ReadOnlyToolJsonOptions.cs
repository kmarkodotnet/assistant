using System.Text.Encodings.Web;
using System.Text.Json;

namespace FamilyOs.Application.Ai.ReadOnlyTools;

/// <summary>
/// Shared JSON options for read-only tool results (07-llm-melyebb-integracio C1). The default
/// <see cref="JsonSerializer"/> escapes non-ASCII characters (e.g. "ü" → "ü"), which is
/// pointless overhead here: the consumer is the LLM's own tool-result message, not a browser, so
/// plain UTF-8 Hungarian text is both cheaper (fewer tokens) and easier for the model to read
/// back verbatim into its final answer/citations.
/// </summary>
internal static class ReadOnlyToolJsonOptions
{
    public static readonly JsonSerializerOptions Default = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}
