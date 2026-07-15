using System.Globalization;
using System.Text;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Infrastructure.Ai.Prompts;
using FamilyOs.Infrastructure.Ai.Providers;
using Microsoft.Extensions.Logging;

namespace FamilyOs.Infrastructure.Ai.Tasks;

public sealed class OllamaQuestionCondenser : IQuestionCondenser
{
    private readonly IAiProviderFactory _providerFactory;
    private readonly ILogger<OllamaQuestionCondenser> _logger;

    private static readonly Action<ILogger, string?, string, Exception?> LogCondenseParseError =
        LoggerMessage.Define<string?, string>(
            LogLevel.Warning,
            new EventId(1, nameof(LogCondenseParseError)),
            "OllamaQuestionCondenser: parse_failed ({Error}), falling back to original question. Response start: {Snippet}");

    public OllamaQuestionCondenser(IAiProviderFactory providerFactory, ILogger<OllamaQuestionCondenser> logger)
    {
        _providerFactory = providerFactory;
        _logger = logger;
    }

    public async Task<string> CondenseAsync(
        string question, IReadOnlyList<ConversationTurn> conversation, CancellationToken ct = default)
    {
        var template = PromptTemplate.Load(PromptCatalog.CondenseQuestion);
        var userPrompt = PromptTemplate.Replace(template, new Dictionary<string, string>
        {
            ["question"] = question,
            ["conversation"] = FormatConversation(conversation),
        });

        var prompt = new AiPrompt(
            SystemPrompt: "You are a Hungarian-language assistant that rewrites follow-up questions into standalone questions. You never answer the question.",
            UserPrompt: userPrompt,
            PromptId: PromptCatalog.CondenseQuestion,
            PromptVersion: PromptCatalog.GetVersion(PromptCatalog.CondenseQuestion));

        var provider = _providerFactory.GetProvider();
        var (doc, error, rawContent) = await AiJsonResponse.CompleteAndParseAsync(provider, prompt, ct);

        if (doc is null)
        {
            LogCondenseParseError(_logger, error, AiJsonResponse.Snippet(rawContent), null);
            return question;
        }

        using (doc)
        {
            var rewritten = doc.RootElement.TryGetProperty("rewrittenQuestion", out var el)
                ? el.GetString()
                : null;
            return string.IsNullOrWhiteSpace(rewritten) ? question : rewritten;
        }
    }

    private static string FormatConversation(IReadOnlyList<ConversationTurn> conversation)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < conversation.Count; i++)
        {
            var turn = conversation[i];
            sb.AppendLine(CultureInfo.InvariantCulture, $"{i + 1}. Kérdés: {turn.Question}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"   Válasz-összegzés: {turn.AnswerSummary}");
        }
        return sb.ToString();
    }
}
