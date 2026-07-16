using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Common.Authorization;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Search.Handlers;
using FamilyOs.Application.Search.Qa;
using FamilyOs.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOs.Application.Documents.AskDocumentQuestion;

public sealed class AskDocumentQuestionQueryHandler(
    IFamilyOsDbContext db,
    IFamilyOsAuthorizationService authService,
    IQuestionAnswerService qaService,
    IQuestionCondenser condenser,
    IQueryEmbeddingCache embeddingCache,
    IEmbedder embedder,
    IAuditLogger auditLogger)
    : IRequestHandler<AskDocumentQuestionQuery, DocumentAskResponseDto>
{
    // Beyond this, a plain ChunkIndex order risks missing the relevant part of a long document —
    // narrow down with the same cosine-similarity ranking corpus-wide semantic search uses
    // (SemanticSearchService), just scoped to this one document. Most documents chunk well
    // under this, so the common case never pays for the extra embedding call.
    private const int MaxChunks = 20;

    private const string NoDataAnswer =
        "Ehhez a dokumentumhoz nincs kinyert szöveg, nem tudok választ adni rá.";

    private static readonly JsonSerializerOptions AuditJsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task<DocumentAskResponseDto> Handle(AskDocumentQuestionQuery query, CancellationToken cancellationToken)
    {
        var doc = await db.Documents
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == query.DocumentId, cancellationToken)
            ?? throw new NotFoundException("Document", query.DocumentId);

        if (!authService.CanReadDocument(doc))
            throw new ForbiddenException("Nincs jogosultsága ehhez a dokumentumhoz kérdést feltenni.");

        var question = query.Question;
        if (query.Conversation is { Length: > 0 } conversation && QaHandler.ShouldCondense(question))
        {
            var condensed = await condenser.CondenseAsync(question, conversation, cancellationToken);
            await auditLogger.LogAsync(
                AuditAction.AiCall,
                userAccountId: null,
                entityType: "QuestionCondenser",
                entityId: query.DocumentId,
                detailsJson: JsonSerializer.Serialize(
                    new { originalQuestion = question, condensedQuestion = condensed }, AuditJsonOpts),
                ct: cancellationToken);
            question = condensed;
        }

        var chunks = await GetDocumentChunksAsync(query.DocumentId, question, cancellationToken);
        if (chunks.Count == 0)
            return new DocumentAskResponseDto(NoDataAnswer, [], 0.0);

        var answer = await qaService.AnswerAsync(question, chunks, cancellationToken);
        var retrievedIds = chunks.Select(c => c.chunkId).ToList();
        var validated = HallucinationGuard.Validate(answer, retrievedIds);

        return new DocumentAskResponseDto(validated.Answer, validated.CitedSourceIds, validated.Confidence);
    }

    /// <summary>
    /// Up to <see cref="MaxChunks"/>, plain ChunkIndex order (no ranking needed — this is
    /// already scoped to one document, unlike the global corpus search). Beyond that, ranks
    /// this document's OWN chunks by cosine similarity to the question — computed in-memory
    /// (not a raw pgvector `&lt;=&gt;` query) because the Application layer stays
    /// database-provider-agnostic; bounded by one document's chunk count, never the corpus.
    /// </summary>
    private async Task<IReadOnlyList<(string chunkId, string content)>> GetDocumentChunksAsync(
        Guid documentId, string question, CancellationToken ct)
    {
        var all = await db.DocumentChunks
            .AsNoTracking()
            .Where(c => c.DocumentId == documentId)
            .OrderBy(c => c.ChunkIndex)
            .ToListAsync(ct);

        if (all.Count <= MaxChunks)
            return all.Select(c => (c.Id.ToString(), c.Content)).ToList();

        var queryEmbedding = await embeddingCache.GetOrComputeAsync(question, ct);
        var modelName = embedder.ModelName;

        return all
            .Where(c => c.Embedding is not null && c.EmbeddingModel == modelName)
            .Select(c => (chunk: c, score: CosineSimilarity(queryEmbedding, c.Embedding!.ToArray())))
            .OrderByDescending(x => x.score)
            .Take(MaxChunks)
            .Select(x => (x.chunk.Id.ToString(), x.chunk.Content))
            .ToList();
    }

    private static double CosineSimilarity(float[] a, float[] b)
    {
        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }
        return normA == 0 || normB == 0 ? 0 : dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }
}
