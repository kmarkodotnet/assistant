using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Infrastructure.Ai.Options;
using Microsoft.Extensions.Options;
using Tesseract;

namespace FamilyOs.Infrastructure.Ai.Extraction;

public sealed class TesseractOcrExtractor : IDocumentTextExtractor
{
    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "image/jpeg",
        "image/jpg",
        "image/png",
        "image/tiff",
        "image/bmp",
        "image/heic",
        "image/webp",
    };

    private readonly TesseractOptions _options;

    public TesseractOcrExtractor(IOptions<TesseractOptions> options)
    {
        _options = options.Value;
    }

    public bool CanHandle(string mimeType) => SupportedMimeTypes.Contains(mimeType);

    public Task<ExtractionResult> ExtractAsync(
        Stream fileStream,
        string mimeType,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var bytes = ReadAllBytes(fileStream);

        try
        {
            using var engine = new TesseractEngine(_options.DataPath, _options.Languages, EngineMode.Default);
            using var loaded = Pix.LoadFromMemory(bytes);
            using var img = Preprocess(loaded);
            using var page = engine.Process(img);

            var text = page.GetText()?.Trim() ?? string.Empty;
            var confidence = (decimal)page.GetMeanConfidence();

            // Confidence is 0-1 (Tesseract's own scale) — consumed by the C4 vision-fallback
            // gate (CompositeDocumentTextExtractor), previously computed here and discarded.
            return Task.FromResult(new ExtractionResult(text, "TesseractOcr", null, confidence));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // If Tesseract fails (e.g. tessdata missing in test env), return empty with no
            // confidence score at all — the C4 vision-fallback gate treats a null Confidence
            // the same as a low one (nothing usable to compare against).
            return Task.FromResult(new ExtractionResult(string.Empty, "TesseractOcr", null));
        }
    }

    /// <summary>
    /// Deskew before OCR (06-ai-minoseg-vegrehajtasi-terv F8). Phone-photo and flatbed-scan
    /// uploads are rarely perfectly level. <see cref="Pix.Deskew()"/> is safe by construction —
    /// Leptonica falls back to a clone of the original when skew-angle confidence is low — and is
    /// empirically measured to reduce character error rate slightly on synthetic skewed samples
    /// (see eval/scanned/). Binarization was evaluated and deliberately dropped: it was measured to
    /// be highly parameter-sensitive and, at every parameter set tried, either failed to help or
    /// actively corrupted OCR output (CER up to 15-20x baseline) on at least one of the two
    /// language samples — see backlog.md F8 for the measurement. Do not re-add binarization
    /// without a broader, validated parameter sweep across more real-world-like samples.
    /// </summary>
    private static Pix Preprocess(Pix original)
    {
        try
        {
            return original.Deskew();
        }
        catch
        {
            // Low-confidence or unsupported skew estimation — use the original.
            return original.Clone();
        }
    }

    private static byte[] ReadAllBytes(Stream stream)
    {
        if (stream is MemoryStream ms)
            return ms.ToArray();

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
