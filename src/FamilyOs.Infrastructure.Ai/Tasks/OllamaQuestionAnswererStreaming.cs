using System.Runtime.CompilerServices;
using System.Text;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Prompts;
using FamilyOs.Infrastructure.Ai.Providers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Ai.Tasks;

/// <summary>
/// Streaming counterpart of <see cref="OllamaQuestionAnswerer"/> (07-llm-melyebb-integracio A2).
/// Depends on <see cref="OllamaHttpClient"/> directly rather than the generic <c>IAiProvider</c>
/// abstraction — streaming needs a call shape (<c>IAsyncEnumerable</c> of text deltas) the
/// single-shot <c>IAiProvider.CompleteAsync</c> interface can't express, and the card scopes this
/// to Ollama specifically (the same provider <c>AiProviderFactory</c>'s LocalOnly gate always
/// resolves to today anyway).
/// </summary>
public sealed class OllamaQuestionAnswererStreaming : IQuestionAnswerStreamService
{
    private readonly OllamaHttpClient _client;
    private readonly OllamaOptions _options;
    private readonly int _snippetChars;
    private readonly ILogger<OllamaQuestionAnswererStreaming> _logger;

    private static readonly Action<ILogger, string?, Exception?> LogQaStreamParseError =
        LoggerMessage.Define<string?>(
            LogLevel.Warning,
            new EventId(1, nameof(LogQaStreamParseError)),
            "OllamaQuestionAnswererStreaming: parse_failed ({Error}) after stream completed, falling back.");

    public OllamaQuestionAnswererStreaming(
        OllamaHttpClient client,
        IOptions<OllamaOptions> options,
        IOptions<AiQaOptions> qaOptions,
        ILogger<OllamaQuestionAnswererStreaming> logger)
    {
        _client = client;
        _options = options.Value;
        _snippetChars = qaOptions.Value.SnippetChars;
        _logger = logger;
    }

    public async IAsyncEnumerable<AnswerStreamEvent> StreamAnswerAsync(
        string question,
        IReadOnlyList<(string chunkId, string content)> sources,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var inferenceOpts = _options.Tasks.TryGetValue(
            OllamaInferenceOptions.NormalizePromptId(PromptCatalog.QaMagyar), out var taskOpts)
            ? taskOpts
            : _options.Defaults;
        var model = inferenceOpts.Model ?? _options.DefaultModel;

        var sysPrefix = PromptTemplate.Load(PromptCatalog.SysPrefix);
        var systemPrompt = sysPrefix +
            "\nYou are a helpful Hungarian-language assistant that answers questions based strictly on provided document sources.";

        var template = PromptTemplate.Load(PromptCatalog.QaMagyar);
        var sourcesText = OllamaQuestionAnswerer.FormatSources(sources, _snippetChars);
        var userPrompt = PromptTemplate.Replace(template, new Dictionary<string, string>
        {
            ["question"] = question,
            ["sources"] = sourcesText,
        });

        var extractor = new AnswerFieldStreamExtractor();
        var rawBuffer = new StringBuilder();

        await foreach (var delta in _client.PostChatStreamAsync(model, systemPrompt, userPrompt, inferenceOpts, ct))
        {
            rawBuffer.Append(delta);
            var text = extractor.Feed(delta);
            if (text.Length > 0)
                yield return new AnswerTextDelta(text);
        }

        var (doc, error) = AiJsonResponse.TryParse(rawBuffer.ToString());
        if (doc is null)
        {
            LogQaStreamParseError(_logger, error, null);
            yield return new AnswerStreamDone(new AnswerResult(OllamaQuestionAnswerer.FallbackAnswer, [], 0.0), ParseFailed: true);
            yield break;
        }

        using (doc)
        {
            yield return new AnswerStreamDone(OllamaQuestionAnswerer.ParseAnswer(doc.RootElement), ParseFailed: false);
        }
    }
}
