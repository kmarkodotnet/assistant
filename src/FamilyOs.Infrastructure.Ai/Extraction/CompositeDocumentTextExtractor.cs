using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Infrastructure.Ai.Options;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Ai.Extraction;

public sealed class CompositeDocumentTextExtractor : IDocumentTextExtractor
{
    private readonly PdfTextLayerExtractor _pdfExtractor;
    private readonly TesseractOcrExtractor _ocrExtractor;
    private readonly IVisionTextExtractor _visionExtractor;
    private readonly VisionOptions _visionOptions;

    public CompositeDocumentTextExtractor(
        PdfTextLayerExtractor pdfExtractor,
        TesseractOcrExtractor ocrExtractor,
        IVisionTextExtractor visionExtractor,
        IOptions<VisionOptions> visionOptions)
    {
        _pdfExtractor = pdfExtractor;
        _ocrExtractor = ocrExtractor;
        _visionExtractor = visionExtractor;
        _visionOptions = visionOptions.Value;
    }

    public bool CanHandle(string mimeType) =>
        _pdfExtractor.CanHandle(mimeType)
        || _ocrExtractor.CanHandle(mimeType)
        || IsPlainText(mimeType)
        || IsDocx(mimeType);

    public async Task<ExtractionResult> ExtractAsync(
        Stream fileStream,
        string mimeType,
        CancellationToken ct = default)
    {
        if (IsPlainText(mimeType))
        {
            return await ExtractPlainTextAsync(fileStream, ct);
        }

        if (IsDocx(mimeType))
        {
            return await ExtractDocxAsync(fileStream, ct);
        }

        if (string.Equals(mimeType, "application/pdf", StringComparison.OrdinalIgnoreCase))
        {
            return await ExtractPdfAsync(fileStream, mimeType, ct);
        }

        if (mimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return await ExtractImageAsync(fileStream, mimeType, ct);
        }

        return new ExtractionResult(string.Empty, "Unsupported", null);
    }

    /// <summary>
    /// 07-llm-melyebb-integracio C4 — the Tesseract OCR result stands UNLESS the vision fallback
    /// is enabled AND the OCR confidence is low (or missing entirely, e.g. Tesseract itself
    /// failed) AND the vision model actually produces something. Scoped to the image/* branch
    /// only — "fotózott dokumentum" (a phone photo), not the PDF-scan-fallback branch above,
    /// which is a deliberately narrower reading of the card than rasterizing every OCR'd PDF
    /// page too.
    /// </summary>
    private async Task<ExtractionResult> ExtractImageAsync(Stream fileStream, string mimeType, CancellationToken ct)
    {
        var bytes = await ReadAllBytesAsync(fileStream, ct);

        using var ocrStream = new MemoryStream(bytes);
        var ocrResult = await _ocrExtractor.ExtractAsync(ocrStream, mimeType, ct);

        if (!_visionOptions.Enabled || ocrResult.Confidence >= _visionOptions.ConfidenceThreshold)
            return ocrResult;

        ExtractionResult visionResult;
        try
        {
            visionResult = await _visionExtractor.ExtractAsync(bytes, mimeType, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Vision unavailable/failed (model not pulled, Ollama down, timeout) — the OCR
            // result (however weak) is still strictly better than throwing and losing the
            // whole upload.
            return ocrResult;
        }

        return string.IsNullOrWhiteSpace(visionResult.Text) ? ocrResult : visionResult;
    }

    private async Task<ExtractionResult> ExtractPdfAsync(
        Stream fileStream,
        string mimeType,
        CancellationToken ct)
    {
        // Buffer the stream so it can be re-read
        var bytes = await ReadAllBytesAsync(fileStream, ct);

        // Try PDF text layer first; fall back to OCR on any PDF parse error
        ExtractionResult? result = null;
        try
        {
            using var firstStream = new MemoryStream(bytes);
            result = await _pdfExtractor.ExtractAsync(firstStream, mimeType, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // PdfPig throws on corrupt/invalid PDFs — fall through to OCR
        }

        if (result is not null)
        {
            var printableRatio = CountPrintable(result.Text) / (double)Math.Max(result.Text.Length, 1);

            if (result.Text.Length >= 100 && printableRatio >= 0.8)
            {
                return result;
            }
        }

        // Fallback to OCR
        using var secondStream = new MemoryStream(bytes);
        return await _ocrExtractor.ExtractAsync(secondStream, mimeType, ct);
    }

    private static async Task<ExtractionResult> ExtractPlainTextAsync(Stream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var text = await reader.ReadToEndAsync(ct);
        return new ExtractionResult(text.Trim(), "PlainText", null);
    }

    private static Task<ExtractionResult> ExtractDocxAsync(Stream stream, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            var documentXml = zip.GetEntry("word/document.xml");
            if (documentXml is null)
                return Task.FromResult(new ExtractionResult(string.Empty, "DocxExtract", null));

            using var xmlStream = documentXml.Open();
            using var reader = new StreamReader(xmlStream, Encoding.UTF8);
            var xml = reader.ReadToEnd();

            // Strip XML tags
            var text = Regex.Replace(xml, "<[^>]+>", " ");
            text = Regex.Replace(text, @"\s+", " ").Trim();

            return Task.FromResult(new ExtractionResult(text, "DocxExtract", null));
        }
        catch
        {
            return Task.FromResult(new ExtractionResult(string.Empty, "DocxExtract", null));
        }
    }

    private static int CountPrintable(string text)
        => text.Count(c => !char.IsControl(c));

    private static async Task<byte[]> ReadAllBytesAsync(Stream stream, CancellationToken ct)
    {
        if (stream is MemoryStream ms)
            return ms.ToArray();

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    }

    private static bool IsPlainText(string mimeType) =>
        string.Equals(mimeType, "text/plain", StringComparison.OrdinalIgnoreCase);

    private static bool IsDocx(string mimeType) =>
        string.Equals(mimeType,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            StringComparison.OrdinalIgnoreCase);
}
