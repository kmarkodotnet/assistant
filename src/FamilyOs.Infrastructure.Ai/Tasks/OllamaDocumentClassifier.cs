using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Infrastructure.Ai.Prompts;
using FamilyOs.Infrastructure.Ai.Providers;
using Microsoft.Extensions.Logging;

namespace FamilyOs.Infrastructure.Ai.Tasks;

public sealed class OllamaDocumentClassifier : IDocumentClassifier
{
    private readonly IAiProviderFactory _providerFactory;
    private readonly ILogger<OllamaDocumentClassifier> _logger;

    private static readonly Action<ILogger, Exception?> LogClassifyDone =
        LoggerMessage.Define(LogLevel.Debug, new EventId(1, nameof(LogClassifyDone)),
            "OllamaDocumentClassifier: classification complete.");

    private static readonly Action<ILogger, string, string?, string, Exception?> LogParseFailed =
        LoggerMessage.Define<string, string?, string>(LogLevel.Warning, new EventId(2, nameof(LogParseFailed)),
            "OllamaDocumentClassifier: parse_failed for {PromptId} — {Error}. Response start: {Snippet}");

    private static readonly Action<ILogger, int, int, Exception?> LogTruncated =
        LoggerMessage.Define<int, int>(LogLevel.Debug, new EventId(3, nameof(LogTruncated)),
            "OllamaDocumentClassifier: document truncated ({Length} chars → head/tail window {WindowChars}).");

    public OllamaDocumentClassifier(IAiProviderFactory providerFactory, ILogger<OllamaDocumentClassifier> logger)
    {
        _providerFactory = providerFactory;
        _logger = logger;
    }

    public async Task<ClassificationResult> ClassifyAsync(
        string documentText, IReadOnlyList<TopicCandidate> candidateTopics, CancellationToken ct = default)
    {
        var provider = _providerFactory.GetProvider();
        var template = PromptTemplate.Load(PromptCatalog.Classify);
        var truncated = AiTextWindow.HeadTail(documentText, headChars: 8000, tailChars: 4000, separator: "\n[…]\n");
        if (truncated.Length != documentText.Length)
            LogTruncated(_logger, documentText.Length, truncated.Length, null);

        var userPrompt = PromptTemplate.Replace(template, new Dictionary<string, string>
        {
            ["document"] = truncated,
            ["topics"] = FormatTopicCandidates(candidateTopics),
        });

        var prompt = new AiPrompt(
            SystemPrompt: "You are a helpful assistant that classifies documents.",
            UserPrompt: userPrompt,
            PromptId: PromptCatalog.Classify,
            PromptVersion: PromptCatalog.GetVersion(PromptCatalog.Classify));

        var (doc, error, rawContent) = await AiJsonResponse.CompleteAndParseAsync(provider, prompt, ct);
        if (doc is null)
        {
            LogParseFailed(_logger, PromptCatalog.Classify, error, AiJsonResponse.Snippet(rawContent), null);
            throw new AiParseFailedException($"parse_failed: {error} (PromptId={PromptCatalog.Classify})");
        }

        using (doc)
        {
            LogClassifyDone(_logger, null);
            var result = ParseResult(doc.RootElement);

            // Defense in depth: never hand back a slug the model hallucinated despite the
            // prompt's closed-set instruction — ClassifyJobRunner would discard it anyway (it
            // does its own DB lookup), but the classifier's own contract should hold regardless
            // of who the caller is.
            if (result.TopicSlug is not null && !candidateTopics.Any(t => t.Slug == result.TopicSlug))
                result = result with { TopicSlug = null };

            return result;
        }
    }

    private static string FormatTopicCandidates(IReadOnlyList<TopicCandidate> candidateTopics)
    {
        if (candidateTopics.Count == 0)
            return "(nincs elérhető téma — a topicSlug mindig legyen null)";

        return string.Join('\n', candidateTopics.Select(t => $"- {t.Slug}: {t.Name}"));
    }

    private static ClassificationResult ParseResult(JsonElement root)
    {
        string? topicSlug = null;
        if (root.TryGetProperty("topicSlug", out var topicEl) && topicEl.ValueKind == JsonValueKind.String)
        {
            var raw = topicEl.GetString();
            topicSlug = string.IsNullOrWhiteSpace(raw) || raw is "null" ? null : raw.Trim().ToLowerInvariant();
        }

        var tags = ParseStringArray(root, "tags");

        string? facetType = null;
        if (root.TryGetProperty("facetType", out var facetEl)
            && facetEl.ValueKind == JsonValueKind.String)
        {
            var raw = facetEl.GetString();
            facetType = raw is "null" or "" ? null : raw;
        }

        return new ClassificationResult(topicSlug, tags, facetType);
    }

    private static string[] ParseStringArray(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var el) || el.ValueKind != JsonValueKind.Array)
            return [];

        var result = new List<string>();
        foreach (var item in el.EnumerateArray())
        {
            var val = item.GetString();
            if (!string.IsNullOrWhiteSpace(val))
                result.Add(val);
        }
        return [.. result];
    }
}
