using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Infrastructure.Ai.Prompts;
using FamilyOs.Infrastructure.Ai.Providers;
using Microsoft.Extensions.Logging;

namespace FamilyOs.Infrastructure.Ai.Tasks;

public sealed class OllamaMedicalRecordExtractor : IMedicalRecordExtractor
{
    private readonly IAiProviderFactory _providerFactory;
    private readonly ILogger<OllamaMedicalRecordExtractor> _logger;

    private static readonly Action<ILogger, Exception?> LogExtractDone =
        LoggerMessage.Define(LogLevel.Debug, new EventId(1, nameof(LogExtractDone)),
            "OllamaMedicalRecordExtractor: extraction complete.");

    private static readonly Action<ILogger, string, string?, string, Exception?> LogParseFailed =
        LoggerMessage.Define<string, string?, string>(LogLevel.Warning, new EventId(2, nameof(LogParseFailed)),
            "OllamaMedicalRecordExtractor: parse_failed for {PromptId} — {Error}. Response start: {Snippet}");

    private static readonly Action<ILogger, int, int, Exception?> LogTruncated =
        LoggerMessage.Define<int, int>(LogLevel.Debug, new EventId(3, nameof(LogTruncated)),
            "OllamaMedicalRecordExtractor: document truncated ({Length} chars → head/tail window {WindowChars}).");

    public OllamaMedicalRecordExtractor(IAiProviderFactory providerFactory, ILogger<OllamaMedicalRecordExtractor> logger)
    {
        _providerFactory = providerFactory;
        _logger = logger;
    }

    public async Task<MedicalRecordExtraction?> ExtractAsync(string text, CancellationToken ct = default)
    {
        var provider = _providerFactory.GetProvider();
        var template = PromptTemplate.Load(PromptCatalog.ExtractMedical);
        var truncated = AiTextWindow.HeadTail(text, headChars: 8000, tailChars: 4000, separator: "\n[…]\n");
        if (truncated.Length != text.Length)
            LogTruncated(_logger, text.Length, truncated.Length, null);

        var userPrompt = PromptTemplate.Replace(template, new Dictionary<string, string>
        {
            ["document"] = truncated,
        });

        var prompt = new AiPrompt(
            SystemPrompt: "You are a helpful assistant that extracts medical record information from documents.",
            UserPrompt: userPrompt,
            PromptId: PromptCatalog.ExtractMedical,
            PromptVersion: PromptCatalog.GetVersion(PromptCatalog.ExtractMedical));

        var (doc, error, rawContent) = await AiJsonResponse.CompleteAndParseAsync(provider, prompt, ct);
        if (doc is null)
        {
            LogParseFailed(_logger, PromptCatalog.ExtractMedical, error, AiJsonResponse.Snippet(rawContent), null);
            throw new AiParseFailedException($"parse_failed: {error} (PromptId={PromptCatalog.ExtractMedical})");
        }

        using (doc)
        {
            LogExtractDone(_logger, null);
            return ParseResult(doc.RootElement);
        }
    }

    private static MedicalRecordExtraction? ParseResult(JsonElement root)
    {
        var recordType = root.TryGetProperty("recordType", out var rt) ? rt.GetString() : null;
        var doctorName = root.TryGetProperty("doctorName", out var dn) ? dn.GetString() : null;
        var recordDateStr = root.TryGetProperty("recordDate", out var rd) ? rd.GetString() : null;
        var diagnosis = root.TryGetProperty("diagnosis", out var diag) ? diag.GetString() : null;
        var notes = root.TryGetProperty("notes", out var n) ? n.GetString() : null;

        DateOnly? recordDate = null;
        if (!string.IsNullOrWhiteSpace(recordDateStr) && recordDateStr != "null")
        {
            if (DateOnly.TryParseExact(recordDateStr, "yyyy-MM-dd", out var parsed))
                recordDate = parsed;
        }

        return new MedicalRecordExtraction(recordType, doctorName, recordDate, diagnosis, notes);
    }
}
