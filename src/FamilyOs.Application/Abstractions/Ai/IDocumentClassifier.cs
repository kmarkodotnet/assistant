namespace FamilyOs.Application.Abstractions.Ai;

/// <summary>One existing, user-created topic the classifier may pick from — never a topic name
/// invented by the model itself (see <see cref="IDocumentClassifier"/>'s own doc comment).</summary>
public sealed record TopicCandidate(string Slug, string Name);

/// <summary><see cref="TopicSlug"/> is at most ONE existing topic (from the candidates passed
/// into <see cref="IDocumentClassifier.ClassifyAsync"/>), or null if none genuinely fit — never
/// an invented topic name. <see cref="Tags"/> stays free-form/open-ended (new tags are created
/// on demand), unlike topics.</summary>
public record ClassificationResult(string? TopicSlug, string[] Tags, string? FacetType);

public interface IDocumentClassifier
{
    /// <summary>
    /// Classifies a document's extracted text: tags (free-form), an optional single best-fit
    /// topic chosen from <paramref name="candidateTopics"/> (the family's ACTUAL, already-created
    /// topics — never a hallucinated one), and an optional facet type. Pass an empty
    /// <paramref name="candidateTopics"/> list when the caller doesn't care about topic matching
    /// (e.g. a caller that only reads <see cref="ClassificationResult.FacetType"/>).
    /// </summary>
    Task<ClassificationResult> ClassifyAsync(
        string documentText, IReadOnlyList<TopicCandidate> candidateTopics, CancellationToken ct = default);
}
