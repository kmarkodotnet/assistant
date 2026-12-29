namespace FamilyOs.Application.Abstractions.Ai;

/// <summary>
/// nomic-embed-text (and most modern embedding models) score higher when the text is prefixed
/// with its role in the retrieval pair — indexed content vs. the query searching for it
/// (06-ai-minoseg-vegrehajtasi-terv F5). Callers must say which one they're embedding.
/// </summary>
public enum EmbeddingPurpose { Document, Query }

public interface IEmbedder
{
    /// <summary>
    /// Logical vector-space identifier stored in `*_chunk.embedding_model`, e.g.
    /// "nomic-embed-text:v1.5#p1" — the "#p1" prefix-scheme suffix means old rows embedded
    /// without task prefixes (no suffix) live in a different vector space and are never mixed
    /// into the same similarity comparison (see the semantic search `embedding_model = @model`
    /// filter). NOT the literal model name passed to the provider API.
    /// </summary>
    string ModelName { get; }
    int Dimensions { get; }
    Task<float[]> EmbedAsync(string text, EmbeddingPurpose purpose, CancellationToken ct = default);
    Task<float[][]> EmbedBatchAsync(IEnumerable<string> texts, EmbeddingPurpose purpose, CancellationToken ct = default);
}
