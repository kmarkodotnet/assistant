using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Application.Search.Intent;
using FamilyOs.Application.Search.Qa;
using FamilyOs.Domain.Enums;

namespace FamilyOs.Application.Search.Handlers;

public sealed class QaHandler
{
    // 07-llm-melyebb-integracio A1: condensation only runs for SHORT or referential follow-ups
    // (e.g. "És a Fordé?") — long, self-contained questions skip the extra LLM round-trip.
    private const int ShortQuestionThreshold = 40;
    private static readonly string[] FollowUpStarters =
        ["és", "de", "hát", "akkor", "az", "azt", "ő", "őt", "neki", "ez", "ezt", "annak", "ahhoz"];

    private static readonly JsonSerializerOptions AuditJsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly HybridSearchHandler _hybridHandler;
    private readonly IQuestionAnswerService _qaService;
    private readonly IQuestionCondenser _condenser;
    private readonly IAuditLogger _auditLogger;
    private readonly AggregateSearchHandler _aggregateHandler;

    public QaHandler(
        HybridSearchHandler hybridHandler,
        IQuestionAnswerService qaService,
        IQuestionCondenser condenser,
        IAuditLogger auditLogger,
        AggregateSearchHandler aggregateHandler)
    {
        _hybridHandler = hybridHandler;
        _qaService = qaService;
        _condenser = condenser;
        _auditLogger = auditLogger;
        _aggregateHandler = aggregateHandler;
    }

    public async Task<SearchResponse> SearchAsync(
        SearchRequest req,
        Guid? userId,
        string? role,
        Guid? familyMemberId,
        CancellationToken ct)
    {
        if (req.Conversation is { Length: > 0 } conversation && ShouldCondense(req.Query))
        {
            var condensed = await _condenser.CondenseAsync(req.Query, conversation, ct);
            await _auditLogger.LogAsync(
                AuditAction.AiCall,
                userId,
                entityType: "QuestionCondenser",
                detailsJson: JsonSerializer.Serialize(
                    new { originalQuestion = req.Query, condensedQuestion = condensed }, AuditJsonOpts),
                ct: ct);
            req.Query = condensed;
        }

        var (intent, confidence) = IntentClassifier.Classify(req.Query);
        if (intent == SearchIntent.Aggregate && confidence >= 0.6)
            return await _aggregateHandler.SearchAsync(req, userId, ct);

        var (searchResponse, topChunks) = await _hybridHandler.SearchWithChunksAsync(req, userId, role, familyMemberId, ct);

        if (topChunks.Count == 0)
        {
            return new SearchResponse
            {
                Hits = searchResponse.Hits,
                TotalCount = searchResponse.TotalCount,
                ModeUsed = SearchMode.Qa,
                Answer = "Nincs erre vonatkozó adat a rendelkezésre álló tartalomban.",
                Confidence = 0.0,
            };
        }

        var answer = await _qaService.AnswerAsync(req.Query, topChunks, ct);
        var retrievedIds = topChunks.Select(c => c.chunkId).ToList();
        var validated = HallucinationGuard.Validate(answer, retrievedIds);

        return new SearchResponse
        {
            Hits = searchResponse.Hits,
            TotalCount = searchResponse.TotalCount,
            ModeUsed = SearchMode.Qa,
            Answer = validated.Answer,
            AnswerSources = validated.CitedSourceIds,
            Confidence = validated.Confidence,
        };
    }

    internal static bool ShouldCondense(string query)
    {
        var trimmed = query.TrimStart();
        if (trimmed.Length < ShortQuestionThreshold) return true;

        var firstWord = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (firstWord is null) return false;

        var normalized = firstWord.Trim('?', '.', ',', '!').ToLowerInvariant();
        return FollowUpStarters.Contains(normalized);
    }
}
