using System.Data;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;
using Pgvector;

namespace FamilyOs.Infrastructure.Ai.Search;

public sealed class SemanticSearchService : ISemanticSearchService
{
    private readonly IFamilyOsDbContext _db;
    private readonly IEmbedder _embedder;

    public SemanticSearchService(IFamilyOsDbContext db, IEmbedder embedder)
    {
        _db = db;
        _embedder = embedder;
    }

    public async Task<IReadOnlyList<SemanticHit>> SearchAsync(
        float[] queryEmbedding,
        int limit,
        Guid? userId,
        string? role,
        Guid? familyMemberId,
        double minSimilarity = 0.0,
        CancellationToken ct = default)
    {
        var vector = new Vector(queryEmbedding);
        var modelName = _embedder.ModelName;

        // A szabálykészlet forrása: security-privacy.md §4.3 + FamilyOsAuthorizationService —
        // módosítás csak együtt. Document/task/deadline visibility mirrors CanRead{Document,Task,
        // Deadline}: Admin sees all; Adult sees own + anyone's non-private; Child sees ONLY
        // non-private items linked to their own family member (stricter than Adult — a Child must
        // NOT get a hit just because a document is non-private, unlike the other two entity kinds
        // this UNION covers). Note has no such Child-specific rule anywhere else in the app (see
        // ListNotesQueryHandler), so its branch is intentionally left on the Adult-style check.
        var sql = @"
            SELECT entity_type, entity_id, chunk_id, snippet, score FROM (
                SELECT 'document' as entity_type,
                       dc.document_id as entity_id,
                       dc.id as chunk_id,
                       dc.content as snippet,
                       1 - (dc.embedding <=> @vector) as score
                FROM app.document_chunk dc
                JOIN app.document d ON d.id = dc.document_id
                WHERE dc.embedding IS NOT NULL
                  AND dc.embedding_model = @model
                  AND d.deleted_utc IS NULL
                  AND (
                    @userId IS NULL OR @role = 'Admin'
                    OR (@role = 'Child' AND d.is_private = false AND d.related_family_member_id = @familyMemberId::uuid)
                    OR (@role IS DISTINCT FROM 'Child' AND (d.is_private = false OR d.created_by_user_account_id = @userId::uuid))
                  )
                UNION ALL
                SELECT 'note' as entity_type,
                       nc.note_id as entity_id,
                       nc.id as chunk_id,
                       nc.content as snippet,
                       1 - (nc.embedding <=> @vector) as score
                FROM app.note_chunk nc
                JOIN app.note n ON n.id = nc.note_id
                WHERE nc.embedding IS NOT NULL
                  AND nc.embedding_model = @model
                  AND n.deleted_utc IS NULL
                  AND (@userId IS NULL OR n.is_private = false OR n.created_by_user_account_id = @userId::uuid)
                UNION ALL
                SELECT 'task' as entity_type,
                       tc.task_id as entity_id,
                       tc.id as chunk_id,
                       tc.content as snippet,
                       1 - (tc.embedding <=> @vector) as score
                FROM app.task_chunk tc
                JOIN app.task t ON t.id = tc.task_id
                WHERE tc.embedding IS NOT NULL
                  AND tc.embedding_model = @model
                  AND t.deleted_utc IS NULL
                  AND (
                    @userId IS NULL OR @role = 'Admin'
                    OR (@role = 'Child' AND t.is_private = false AND t.assigned_to_family_member_id = @familyMemberId::uuid)
                    OR (@role IS DISTINCT FROM 'Child' AND (t.is_private = false OR t.created_by_user_account_id = @userId::uuid))
                  )
                UNION ALL
                SELECT 'deadline' as entity_type,
                       dc2.deadline_id as entity_id,
                       dc2.id as chunk_id,
                       dc2.content as snippet,
                       1 - (dc2.embedding <=> @vector) as score
                FROM app.deadline_chunk dc2
                JOIN app.deadline d2 ON d2.id = dc2.deadline_id
                WHERE dc2.embedding IS NOT NULL
                  AND dc2.embedding_model = @model
                  AND d2.deleted_utc IS NULL
                  AND (
                    @userId IS NULL OR @role = 'Admin'
                    OR (@role = 'Child' AND d2.is_private = false AND d2.related_family_member_id = @familyMemberId::uuid)
                    OR (@role IS DISTINCT FROM 'Child' AND (d2.is_private = false OR d2.created_by_user_account_id = @userId::uuid))
                  )
            ) combined
            WHERE score >= @minSimilarity
            ORDER BY score DESC
            LIMIT @limit";

        var results = await _db.Database
            .SqlQueryRaw<SemanticQueryResult>(
                sql,
                new Npgsql.NpgsqlParameter("@vector", vector),
                new Npgsql.NpgsqlParameter("@model", modelName),
                // Explicit NpgsqlDbType: a plain DBNull.Value (no other non-null use in the same
                // call to infer a type from) makes Npgsql fail with "could not determine data
                // type of parameter" — surfaced by the eval harness (F2) calling with userId/role/
                // familyMemberId all null (unrestricted, internal tooling use).
                new Npgsql.NpgsqlParameter("@userId", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)userId ?? DBNull.Value },
                new Npgsql.NpgsqlParameter("@role", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)role ?? DBNull.Value },
                new Npgsql.NpgsqlParameter("@familyMemberId", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)familyMemberId ?? DBNull.Value },
                new Npgsql.NpgsqlParameter("@minSimilarity", minSimilarity),
                new Npgsql.NpgsqlParameter("@limit", limit))
            .ToListAsync(ct);

        return results
            .Select(r => new SemanticHit(r.EntityType, r.EntityId, r.ChunkId, r.Snippet, r.Score))
            .ToList();
    }

    private sealed class SemanticQueryResult
    {
        public string EntityType { get; set; } = string.Empty;
        public Guid EntityId { get; set; }
        public Guid ChunkId { get; set; }
        public string Snippet { get; set; } = string.Empty;
        public double Score { get; set; }
    }
}
