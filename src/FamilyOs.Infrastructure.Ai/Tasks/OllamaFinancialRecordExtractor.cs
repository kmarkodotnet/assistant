using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Infrastructure.Ai.Prompts;
using FamilyOs.Infrastructure.Ai.Providers;
using Microsoft.Extensions.Logging;

namespace FamilyOs.Infrastructure.Ai.Tasks;

public sealed class OllamaFinancialRecordExtractor : IFinancialRecordExtractor
{
    private readonly IAiProviderFactory _providerFactory;
    private readonly ILogger<OllamaFinancialRecordExtractor> _logger;

    private static readonly Action<ILogger, Exception?> LogExtractDone =
        LoggerMessage.Define(LogLevel.Debug, new EventId(1, nameof(LogExtractDone)),
            "OllamaFinancialRecordExtractor: extraction complete.");

    private static readonly Action<ILogger, string, string?, string, Exception?> LogParseFailed =
        LoggerMessage.Define<string, string?, string>(LogLevel.Warning, new EventId(2, nameof(LogParseFailed)),
            "OllamaFinancialRecordExtractor: parse_failed for {PromptId} — {Error}. Response start: {Snippet}");

    private static readonly Action<ILogger, int, int, Exception?> LogTruncated =
        LoggerMessage.Define<int, int>(LogLevel.Debug, new EventId(3, nameof(LogTruncated)),
            "OllamaFinancialRecordExtractor: document truncated ({Length} chars → head/tail window {WindowChars}).");

    public OllamaFinancialRecordExtractor(IAiProviderFactory providerFactory, ILogger<OllamaFinancialRecordExtractor> logger)
    {
        _providerFactory = providerFactory;
        _logger = logger;
    }

    public async Task<FinancialRecordExtraction?> ExtractAsync(string text, CancellationToken ct = default)
    {
        var provider = _providerFactory.GetProvider();
        var template = PromptTemplate.Load(PromptCatalog.ExtractFinancial);
        var truncated = AiTextWindow.HeadTail(text, headChars: 8000, tailChars: 4000, separator: "\n[…]\n");
        if (truncated.Length != text.Length)
            LogTruncated(_logger, text.Length, truncated.Length, null);

        var userPrompt = PromptTemplate.Replace(template, new Dictionary<string, string>
        {
            ["document"] = truncated,
        });

        var prompt = new AiPrompt(
            SystemPrompt: "You are a helpful assistant that extracts financial information from documents.",
            UserPrompt: userPrompt,
            PromptId: PromptCatalog.ExtractFinancial,
            PromptVersion: PromptCatalog.GetVersion(PromptCatalog.ExtractFinancial));

        var (doc, error, rawContent) = await AiJsonResponse.CompleteAndParseAsync(provider, prompt, ct);
        if (doc is null)
        {
            LogParseFailed(_logger, PromptCatalog.ExtractFinancial, error, AiJsonResponse.Snippet(rawContent), null);
            throw new AiParseFailedException($"parse_failed: {error} (PromptId={PromptCatalog.ExtractFinancial})");
        }

        using (doc)
        {
            LogExtractDone(_logger, null);
            return ParseResult(doc.RootElement);
        }
    }

    private static FinancialRecordExtraction? ParseResult(JsonElement root)
    {
        decimal? amount = null;
        if (root.TryGetProperty("amount", out var amEl) && amEl.ValueKind == JsonValueKind.Number)
            amount = amEl.GetDecimal();

        var recordType = NullIfLiteralNull(root.TryGetProperty("recordType", out var rt) ? rt.GetString() : null);
        var vendor = NullIfLiteralNull(root.TryGetProperty("vendor", out var v) ? v.GetString() : null);
        var currency = NullIfLiteralNull(root.TryGetProperty("currency", out var cur) ? cur.GetString() : null);
        var recurrencePeriod = NullIfLiteralNull(root.TryGetProperty("recurrencePeriod", out var rp) ? rp.GetString() : null);

        bool? isPaid = root.TryGetProperty("isPaid", out var ip) && ip.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? ip.GetBoolean()
            : null;

        var issueDate = ParseDate(root, "issueDate");
        var dueDate = ParseDate(root, "dueDate");

        return new FinancialRecordExtraction(recordType, vendor, amount, currency, issueDate, dueDate, isPaid, recurrencePeriod);
    }

    private static DateOnly? ParseDate(JsonElement root, string propertyName)
    {
        var raw = root.TryGetProperty(propertyName, out var el) ? el.GetString() : null;
        if (string.IsNullOrWhiteSpace(raw) || raw == "null")
            return null;

        return DateOnly.TryParseExact(raw, "yyyy-MM-dd", out var parsed) ? parsed : null;
    }

    private static string? NullIfLiteralNull(string? value)
        => value is null or "null" or "" ? null : value;
}
