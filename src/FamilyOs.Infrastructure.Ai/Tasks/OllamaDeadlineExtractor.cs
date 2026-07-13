using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Infrastructure.Ai.Prompts;
using FamilyOs.Infrastructure.Ai.Providers;
using Microsoft.Extensions.Logging;

namespace FamilyOs.Infrastructure.Ai.Tasks;

public sealed class OllamaDeadlineExtractor : IDeadlineExtractor
{
    private readonly IAiProviderFactory _providerFactory;
    private readonly ILogger<OllamaDeadlineExtractor> _logger;

    private static readonly Action<ILogger, int, Exception?> LogDeadlinesFound =
        LoggerMessage.Define<int>(LogLevel.Debug, new EventId(1, nameof(LogDeadlinesFound)),
            "OllamaDeadlineExtractor: found {Count} future deadlines.");

    private static readonly Action<ILogger, string, string?, string, Exception?> LogParseFailed =
        LoggerMessage.Define<string, string?, string>(LogLevel.Warning, new EventId(2, nameof(LogParseFailed)),
            "OllamaDeadlineExtractor: parse_failed for {PromptId} — {Error}. Response start: {Snippet}");

    private static readonly Action<ILogger, int, int, Exception?> LogTruncated =
        LoggerMessage.Define<int, int>(LogLevel.Debug, new EventId(3, nameof(LogTruncated)),
            "OllamaDeadlineExtractor: document truncated ({Length} chars → head/tail window {WindowChars}).");

    public OllamaDeadlineExtractor(IAiProviderFactory providerFactory, ILogger<OllamaDeadlineExtractor> logger)
    {
        _providerFactory = providerFactory;
        _logger = logger;
    }

    public async Task<IReadOnlyList<DeadlineSuggestion>> ExtractAsync(
        string documentText, DateOnly today, CancellationToken ct = default)
    {
        var provider = _providerFactory.GetProvider();
        var template = PromptTemplate.Load(PromptCatalog.ExtractDeadlines);
        var truncated = AiTextWindow.HeadTail(documentText, headChars: 8000, tailChars: 4000, separator: "\n[…]\n");
        if (truncated.Length != documentText.Length)
            LogTruncated(_logger, documentText.Length, truncated.Length, null);

        var userPrompt = PromptTemplate.Replace(template, new Dictionary<string, string>
        {
            ["document"] = truncated,
            ["today"] = today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        });

        var prompt = new AiPrompt(
            SystemPrompt: "You are a helpful assistant that extracts deadlines from documents.",
            UserPrompt: userPrompt,
            PromptId: PromptCatalog.ExtractDeadlines,
            PromptVersion: PromptCatalog.GetVersion(PromptCatalog.ExtractDeadlines));

        var (doc, error, rawContent) = await AiJsonResponse.CompleteAndParseAsync(provider, prompt, ct);
        if (doc is null)
        {
            LogParseFailed(_logger, PromptCatalog.ExtractDeadlines, error, AiJsonResponse.Snippet(rawContent), null);
            throw new AiParseFailedException($"parse_failed: {error} (PromptId={PromptCatalog.ExtractDeadlines})");
        }

        using (doc)
        {
            var results = ParseDeadlines(doc.RootElement, today);
            LogDeadlinesFound(_logger, results.Count, null);
            return results;
        }
    }

    private static List<DeadlineSuggestion> ParseDeadlines(JsonElement root, DateOnly today)
    {
        var suggestions = new List<DeadlineSuggestion>();

        if (!root.TryGetProperty("deadlines", out var deadlinesEl)
            || deadlinesEl.ValueKind != JsonValueKind.Array)
            return suggestions;

        foreach (var item in deadlinesEl.EnumerateArray())
        {
            var title = item.TryGetProperty("title", out var t) ? t.GetString() : null;
            var dueDateStr = item.TryGetProperty("dueDate", out var d) ? d.GetString() : null;
            var description = item.TryGetProperty("description", out var desc) ? desc.GetString() : null;

            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(dueDateStr))
                continue;

            if (!DateOnly.TryParseExact(dueDateStr, "yyyy-MM-dd", out var dueDate))
                continue;

            // Only future dates
            if (dueDate < today)
                continue;

            suggestions.Add(new DeadlineSuggestion(title, dueDate, description));
        }

        return suggestions;
    }
}
