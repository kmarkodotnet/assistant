namespace FamilyOs.Application.Abstractions.Ai;

public record SemanticHit(string EntityType, Guid EntityId, Guid ChunkId, string Snippet, double Score);

public interface ISemanticSearchService
{
    /// <summary>
    /// <paramref name="role"/>/<paramref name="familyMemberId"/> enforce the same
    /// Document/Task/Deadline visibility rules as <c>FamilyOsAuthorizationService</c>
    /// (Child: only own-family-member-linked, non-private hits) — see security-privacy.md §4.3.
    /// </summary>
    Task<IReadOnlyList<SemanticHit>> SearchAsync(
        float[] queryEmbedding,
        int limit,
        Guid? userId,
        string? role,
        Guid? familyMemberId,
        double minSimilarity = 0.0,
        CancellationToken ct = default);
}
