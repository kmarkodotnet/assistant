using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Application.Search.Intent;
using FamilyOs.Application.Search.Qa;
using FamilyOs.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace FamilyOs.Application.Search.Handlers;

public sealed class QaHandler
{
    // 07-llm-melyebb-integracio A1: condensation only runs for SHORT or referential follow-ups
    // (e.g. "És a Fordé?") — long, self-contained questions skip the extra LLM round-trip.
    private const int ShortQuestionThreshold = 40;
    private static readonly string[] FollowUpStarters =
        ["és", "de", "hát", "akkor", "az", "azt", "ő", "őt", "neki", "ez", "ezt", "annak", "ahhoz"];

    private static readonly JsonSerializerOptions AuditJsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private const string NoDataAnswer = "Nincs erre vonatkozó adat a rendelkezésre álló tartalomban.";

    private readonly HybridSearchHandler _hybridHandler;
    private readonly IQuestionAnswerService _qaService;
    private readonly IQuestionAnswerStreamService _qaStreamService;
    private readonly IQaStreamPublisher _qaStreamPublisher;
    private readonly IQuestionCondenser _condenser;
    private readonly IAuditLogger _auditLogger;
    private readonly AggregateSearchHandler _aggregateHandler;
    private readonly ILogger<QaHandler> _logger;

    public QaHandler(
        HybridSearchHandler hybridHandler,
        IQuestionAnswerService qaService,
        IQuestionAnswerStreamService qaStreamService,
        IQaStreamPublisher qaStreamPublisher,
        IQuestionCondenser condenser,
        IAuditLogger auditLogger,
        AggregateSearchHandler aggregateHandler,
        ILogger<QaHandler> logger)
    {
        _hybridHandler = hybridHandler;
        _qaService = qaService;
        _qaStreamService = qaStreamService;
        _qaStreamPublisher = qaStreamPublisher;
        _condenser = condenser;
        _auditLogger = auditLogger;
        _aggregateHandler = aggregateHandler;
        _logger = logger;
    }

    public async Task<SearchResponse> SearchAsync(
        SearchRequest req,
        Guid? userId,
        string? role,
        Guid? familyMemberId,
        CancellationToken ct)
    {
        var (aggregateResponse, searchResponse, topChunks) =
            await ResolveAndRetrieveAsync(req, userId, role, familyMemberId, ct);
        if (aggregateResponse is not null) return aggregateResponse;

        if (topChunks.Count == 0)
        {
            return new SearchResponse
            {
                Hits = searchResponse.Hits,
                TotalCount = searchResponse.TotalCount,
                ModeUsed = SearchMode.Qa,
                Answer = NoDataAnswer,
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

    /// <summary>Streamed counterpart of <see cref="SearchAsync"/> (07-llm-melyebb-integracio A2).
    /// Returns as soon as retrieval is done (Hits/TotalCount populated, Answer left null) — the
    /// answer itself arrives over SignalR (<c>qaStreamChunk</c>/<c>qaStreamDone</c> on
    /// <paramref name="req"/>.ConnectionId) via a detached background task. Aggregate-intent
    /// queries and the "no data" case never stream (nothing to stream), matching <see
    /// cref="SearchAsync"/> exactly for those branches.</summary>
    public async Task<SearchResponse> SearchStreamAsync(
        SearchRequest req,
        Guid? userId,
        string? role,
        Guid? familyMemberId,
        CancellationToken ct)
    {
        var (aggregateResponse, searchResponse, topChunks) =
            await ResolveAndRetrieveAsync(req, userId, role, familyMemberId, ct);
        if (aggregateResponse is not null) return aggregateResponse;

        if (topChunks.Count == 0)
        {
            return new SearchResponse
            {
                Hits = searchResponse.Hits,
                TotalCount = searchResponse.TotalCount,
                ModeUsed = SearchMode.Qa,
                Answer = NoDataAnswer,
                Confidence = 0.0,
            };
        }

        var connectionId = req.ConnectionId
            ?? throw new InvalidOperationException("Stream=true requires ConnectionId.");
        var requestId = req.RequestId
            ?? throw new InvalidOperationException("Stream=true requires RequestId.");

        // Fire-and-forget on purpose: this method returns before the answer exists, so the task
        // keeps running after the HTTP request scope (and its DbContext) is disposed. This is
        // safe ONLY because the task below touches nothing request-scoped — _qaStreamService is a
        // plain HTTP client wrapper and _qaStreamPublisher's IHubContext is itself a singleton.
        // _hybridHandler/_aggregateHandler (which DO use the DbContext) already finished above,
        // synchronously, before this point.
        _ = StreamAndPublishAsync(req.Query, topChunks, connectionId, requestId, ct);

        return new SearchResponse
        {
            Hits = searchResponse.Hits,
            TotalCount = searchResponse.TotalCount,
            ModeUsed = SearchMode.Qa,
        };
    }

    private async Task StreamAndPublishAsync(
        string query,
        IReadOnlyList<(string chunkId, string content)> topChunks,
        string connectionId,
        string requestId,
        CancellationToken ct)
    {
        try
        {
            await foreach (var evt in _qaStreamService.StreamAnswerAsync(query, topChunks, ct))
            {
                switch (evt)
                {
                    case AnswerTextDelta delta:
                        await _qaStreamPublisher.PushChunkAsync(connectionId, requestId, delta.Text, ct);
                        break;

                    case AnswerStreamDone done:
                        var retrievedIds = topChunks.Select(c => c.chunkId).ToList();
                        var resolved = ResolveStreamDone(done, retrievedIds);
                        await _qaStreamPublisher.PushDoneAsync(
                            connectionId, requestId, resolved.Answer, resolved.CitedSourceIds,
                            resolved.Confidence, resolved.Fallback, ct);
                        break;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogQaStreamFailed(_logger, requestId, ex);
            await _qaStreamPublisher.PushDoneAsync(
                connectionId, requestId, NoDataAnswer, [], 0.0, fallback: true, CancellationToken.None);
        }
    }

    private static readonly Action<ILogger, string, Exception> LogQaStreamFailed =
        LoggerMessage.Define<string>(
            LogLevel.Error,
            new EventId(1, nameof(LogQaStreamFailed)),
            "QaHandler: streaming failed for requestId={RequestId}");

    /// <summary>The guard-integration + fallback-detection core of the streaming path, pulled out
    /// as a pure function so it's unit-testable without the full DB-backed DI graph (<see
    /// cref="HybridSearchHandler"/>/<see cref="AggregateSearchHandler"/> are sealed and need a real
    /// database, so a full <c>QaHandler</c> can't be constructed in a unit test). If
    /// <see cref="AnswerStreamDone.ParseFailed"/>, <paramref name="done"/>.Result is ALREADY a
    /// fallback (no real citations exist to guard-check) — otherwise the guard runs for real, and
    /// <c>Fallback</c> is true exactly when it rejected the answer.</summary>
    internal static (string Answer, string[] CitedSourceIds, double Confidence, bool Fallback) ResolveStreamDone(
        AnswerStreamDone done, IReadOnlyList<string> retrievedChunkIds)
    {
        if (done.ParseFailed)
            return (done.Result.Answer, done.Result.CitedSourceIds, done.Result.Confidence, true);

        var validated = HallucinationGuard.Validate(done.Result, retrievedChunkIds);
        var fallback = validated.Answer != done.Result.Answer;
        return (validated.Answer, validated.CitedSourceIds, validated.Confidence, fallback);
    }

    private async Task<(SearchResponse? AggregateResponse, SearchResponse SearchResponse, IReadOnlyList<(string chunkId, string content)> TopChunks)>
        ResolveAndRetrieveAsync(SearchRequest req, Guid? userId, string? role, Guid? familyMemberId, CancellationToken ct)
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
        {
            var aggregateResponse = await _aggregateHandler.SearchAsync(req, userId, ct, role, familyMemberId);
            return (aggregateResponse, aggregateResponse, []);
        }

        var (searchResponse, topChunks) = await _hybridHandler.SearchWithChunksAsync(req, userId, role, familyMemberId, ct);
        return (null, searchResponse, topChunks);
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
