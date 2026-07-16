using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Providers;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Ai.Extraction;

/// <summary>
/// 07-llm-melyebb-integracio C4 — ADR-0019's chosen vision model (default <c>qwen3-vl:30b</c>,
/// already present locally, no separate pull). Only ever invoked by
/// <see cref="CompositeDocumentTextExtractor"/> when Ai:Vision:Enabled and the OCR branch's own
/// confidence is below <see cref="VisionOptions.ConfidenceThreshold"/> — this class has no
/// opinion on when it should run, it just runs the one call it's asked for.
/// </summary>
public sealed class OllamaVisionExtractor(
    OllamaHttpClient client, IOptions<VisionOptions> visionOptions, IOptions<OllamaOptions> ollamaOptions)
    : IVisionTextExtractor
{
    private const string PromptId = "vision_extract";

    private const string Prompt =
        "Ez egy fotózott dokumentum (pl. számla, levél, cetli). Írd le PONTOSAN a képen látható " +
        "szöveget, a sortörések/bekezdések megőrzésével, magyarázat vagy összefoglalás nélkül. " +
        "Ha egy rész nem olvasható, hagyd ki — SOHA ne találj ki szöveget, amit nem látsz.";

    public async Task<ExtractionResult> ExtractAsync(byte[] imageBytes, string mimeType, CancellationToken ct = default)
    {
        var inferenceOpts = ollamaOptions.Value.Tasks.TryGetValue(
            OllamaInferenceOptions.NormalizePromptId(PromptId), out var taskOpts)
            ? taskOpts
            : ollamaOptions.Value.Defaults;

        var (content, _, _) = await client.PostChatWithImageAsync(
            visionOptions.Value.Model, Prompt, imageBytes, inferenceOpts, ct);

        return new ExtractionResult(content.Trim(), "OllamaVision", null);
    }
}
