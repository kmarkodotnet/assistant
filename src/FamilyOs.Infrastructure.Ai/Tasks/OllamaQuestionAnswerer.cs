using System.Globalization;
using System.Text;
using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Prompts;
using FamilyOs.Infrastructure.Ai.Providers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Ai.Tasks;

public sealed class OllamaQuestionAnswerer : IQuestionAnswerService
{
    // internal — reused by OllamaQuestionAnswererStreaming (A2), which parses the same
    // {"answer","citedSourceIds","confidence"} JSON shape once its stream completes.
    internal const string FallbackAnswer =
        "Nincs erre vonatkozó adat a rendelkezésre álló dokumentumokban.";

    private readonly IAiProviderFactory _providerFactory;
    private readonly ILogger<OllamaQuestionAnswerer> _logger;
    private readonly int _snippetChars;

    private static readonly Action<ILogger, string, Exception?> LogQaComplete =
        LoggerMessage.Define<string>(
            LogLevel.Debug,
            new EventId(1, nameof(LogQaComplete)),
            "OllamaQuestionAnswerer: Q&A complete for question={Question}");

    private static readonly Action<ILogger, string?, string, Exception?> LogQaParseError =
        LoggerMessage.Define<string?, string>(
            LogLevel.Warning,
            new EventId(2, nameof(LogQaParseError)),
            "OllamaQuestionAnswerer: parse_failed ({Error}), returning fallback. Response start: {Snippet}");

    public OllamaQuestionAnswerer(
        IAiProviderFactory providerFactory,
        ILogger<OllamaQuestionAnswerer> logger,
        IOptions<AiQaOptions> qaOptions)
    {
        _providerFactory = providerFactory;
        _logger = logger;
        _snippetChars = qaOptions.Value.SnippetChars;
    }

    public async Task<AnswerResult> AnswerAsync(
        string question,
        IReadOnlyList<(string chunkId, string content)> sources,
        CancellationToken ct = default)
    {
        var template = PromptTemplate.Load(PromptCatalog.QaMagyar);
        var sourcesText = FormatSources(sources, _snippetChars);

        var userPrompt = PromptTemplate.Replace(template, new Dictionary<string, string>
        {
            ["question"] = question,
            ["sources"] = sourcesText,
        });

        var prompt = new AiPrompt(
            SystemPrompt: "You are a helpful Hungarian-language assistant that answers questions based strictly on provided document sources.",
            UserPrompt: userPrompt,
            PromptId: PromptCatalog.QaMagyar,
            PromptVersion: PromptCatalog.GetVersion(PromptCatalog.QaMagyar));

        var provider = _providerFactory.GetProvider();
        var (doc, error, rawContent) = await AiJsonResponse.CompleteAndParseAsync(provider, prompt, ct);

        LogQaComplete(_logger, question[..Math.Min(80, question.Length)], null);

        if (doc is null)
        {
            LogQaParseError(_logger, error, AiJsonResponse.Snippet(rawContent), null);
            return new AnswerResult(FallbackAnswer, [], 0.0);
        }

        using (doc)
        {
            return ParseAnswer(doc.RootElement);
        }
    }

    internal static string FormatSources(IReadOnlyList<(string chunkId, string content)> sources, int snippetChars)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < sources.Count; i++)
        {
            var (chunkId, content) = sources[i];
            sb.AppendLine(CultureInfo.InvariantCulture, $"[{i + 1}] (ID: {chunkId})");
            sb.AppendLine(content.Length > snippetChars ? content[..snippetChars] + "…" : content);
            sb.AppendLine();
        }
        return sb.ToString();
    }

    internal static AnswerResult ParseAnswer(JsonElement root)
    {
        var answer = root.TryGetProperty("answer", out var answerEl)
            ? answerEl.GetString() ?? FallbackAnswer
            : FallbackAnswer;

        var citedIds = Array.Empty<string>();
        if (root.TryGetProperty("citedSourceIds", out var citedEl) && citedEl.ValueKind == JsonValueKind.Array)
            citedIds = citedEl.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToArray();

        var confidence = root.TryGetProperty("confidence", out var confEl)
            ? confEl.GetDouble()
            : 0.5;

        return new AnswerResult(answer, citedIds, confidence);
    }
}
