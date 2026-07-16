namespace FamilyOs.Application.Abstractions.Ai;

/// <summary>07-llm-melyebb-integracio C4 added <see cref="Confidence"/> (0-1, null when the
/// extractor doesn't produce one) — trailing optional param keeps every pre-existing 3-arg call
/// site valid without change.</summary>
public record ExtractionResult(string Text, string ExtractionMethod, string? Language, decimal? Confidence = null);

public interface IDocumentTextExtractor
{
    bool CanHandle(string mimeType);
    Task<ExtractionResult> ExtractAsync(Stream fileStream, string mimeType, CancellationToken ct = default);
}

/// <summary>
/// Vision-model text extraction from a photographed document (07-llm-melyebb-integracio C4) —
/// the Tesseract OCR branch's low-confidence FALLBACK, never a replacement for it. Only ever
/// consulted when <c>Ai:Vision:Enabled</c> is true AND the OCR result's own confidence is below
/// the configured threshold (see CompositeDocumentTextExtractor).
/// </summary>
public interface IVisionTextExtractor
{
    Task<ExtractionResult> ExtractAsync(byte[] imageBytes, string mimeType, CancellationToken ct = default);
}
