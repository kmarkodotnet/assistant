using System.Text;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Infrastructure.Ai.Extraction;
using FamilyOs.Infrastructure.Ai.Options;
using FluentAssertions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FamilyOs.Infrastructure.Tests.Ai;

public sealed class CompositeDocumentTextExtractorTests
{
    // The real TesseractOcrExtractor ALWAYS fails in this test environment (no real tessdata at
    // this fake path) and returns ExtractionResult(string.Empty, "TesseractOcr", null, null) —
    // a null Confidence, which the C4 vision-fallback gate treats as "low confidence". This is
    // convenient: it means the OCR branch's own failure mode already exercises the
    // "vision should be tried" condition organically, without needing to fake OCR itself.
    private static CompositeDocumentTextExtractor CreateSut(
        IVisionTextExtractor? visionExtractor = null, VisionOptions? visionOptions = null)
    {
        var tesseractOptions = Options.Create(new TesseractOptions
        {
            DataPath = "/tessdata-not-real",
            Languages = "hun+eng",
        });

        var pdfExtractor = new PdfTextLayerExtractor();
        var ocrExtractor = new TesseractOcrExtractor(tesseractOptions);
        return new CompositeDocumentTextExtractor(
            pdfExtractor,
            ocrExtractor,
            visionExtractor ?? Substitute.For<IVisionTextExtractor>(),
            Options.Create(visionOptions ?? new VisionOptions { Enabled = false }));
    }

    [Fact]
    public async Task ExtractAsync_PlainText_ReturnsTextContent()
    {
        var sut = CreateSut();
        var text = "Hello FamilyOs World!";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));

        var result = await sut.ExtractAsync(stream, "text/plain");

        result.Text.Should().Be(text);
        result.ExtractionMethod.Should().Be("PlainText");
    }

    [Fact]
    public async Task ExtractAsync_PlainText_EmptyContent_ReturnsEmptyString()
    {
        var sut = CreateSut();
        using var stream = new MemoryStream(Array.Empty<byte>());

        var result = await sut.ExtractAsync(stream, "text/plain");

        result.Text.Should().BeEmpty();
        result.ExtractionMethod.Should().Be("PlainText");
    }

    [Fact]
    public void CanHandle_PlainText_ReturnsTrue()
    {
        var sut = CreateSut();

        sut.CanHandle("text/plain").Should().BeTrue();
    }

    [Fact]
    public void CanHandle_Pdf_ReturnsTrue()
    {
        var sut = CreateSut();

        sut.CanHandle("application/pdf").Should().BeTrue();
    }

    [Fact]
    public void CanHandle_ImageJpeg_ReturnsTrue()
    {
        var sut = CreateSut();

        sut.CanHandle("image/jpeg").Should().BeTrue();
    }

    [Fact]
    public void CanHandle_Docx_ReturnsTrue()
    {
        var sut = CreateSut();

        sut.CanHandle("application/vnd.openxmlformats-officedocument.wordprocessingml.document")
            .Should().BeTrue();
    }

    [Fact]
    public void CanHandle_UnknownMimeType_ReturnsFalse()
    {
        var sut = CreateSut();

        sut.CanHandle("application/octet-stream").Should().BeFalse();
    }

    [Fact]
    public async Task ExtractAsync_InvalidDocx_ReturnsEmptyExtractionResult()
    {
        var sut = CreateSut();
        // Not a valid ZIP/docx — just garbage bytes
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("not a zip file"));

        var result = await sut.ExtractAsync(stream,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document");

        result.ExtractionMethod.Should().Be("DocxExtract");
        result.Text.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtractAsync_InvalidPdf_FallsBackToOcr_AndReturnsEmptyOrText()
    {
        var sut = CreateSut();
        // Not a real PDF — should fail PdfPig and try Tesseract (which also fails gracefully)
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("not a pdf"));

        // We just check it doesn't throw
        var act = async () => await sut.ExtractAsync(stream, "application/pdf");
        await act.Should().NotThrowAsync();
    }

    // 07-llm-melyebb-integracio C4 — vision fallback for photographed (image/*) documents

    [Fact]
    public async Task ExtractAsync_Image_VisionDisabled_NeverCallsVisionExtractor()
    {
        var visionExtractor = Substitute.For<IVisionTextExtractor>();
        var sut = CreateSut(visionExtractor, new VisionOptions { Enabled = false });
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("fake-jpeg-bytes"));

        var result = await sut.ExtractAsync(stream, "image/jpeg");

        result.ExtractionMethod.Should().Be("TesseractOcr");
        await visionExtractor.DidNotReceiveWithAnyArgs()
            .ExtractAsync(Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExtractAsync_Image_VisionEnabled_OcrConfidenceLow_CallsVisionAndPrefersItsText()
    {
        // TesseractOcrExtractor always fails in this test env (fake tessdata path), so its
        // Confidence is null — treated as "low" by the C4 gate, exactly like a genuinely poor
        // scan would be.
        var visionExtractor = Substitute.For<IVisionTextExtractor>();
        visionExtractor.ExtractAsync(Arg.Any<byte[]>(), "image/jpeg", Arg.Any<CancellationToken>())
            .Returns(new ExtractionResult("Vision által kiolvasott szöveg.", "OllamaVision", null));
        var sut = CreateSut(visionExtractor, new VisionOptions { Enabled = true, ConfidenceThreshold = 0.6m });
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("fake-jpeg-bytes"));

        var result = await sut.ExtractAsync(stream, "image/jpeg");

        result.Text.Should().Be("Vision által kiolvasott szöveg.");
        result.ExtractionMethod.Should().Be("OllamaVision");
    }

    [Fact]
    public async Task ExtractAsync_Image_VisionEnabled_ButAlsoReturnsEmpty_FallsBackToOcrResult()
    {
        var visionExtractor = Substitute.For<IVisionTextExtractor>();
        visionExtractor.ExtractAsync(Arg.Any<byte[]>(), "image/jpeg", Arg.Any<CancellationToken>())
            .Returns(new ExtractionResult(string.Empty, "OllamaVision", null));
        var sut = CreateSut(visionExtractor, new VisionOptions { Enabled = true });
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("fake-jpeg-bytes"));

        var result = await sut.ExtractAsync(stream, "image/jpeg");

        // Neither extractor produced anything usable — the (empty) OCR result is still returned,
        // not an exception, and NOT the also-empty vision result relabeled as authoritative.
        result.ExtractionMethod.Should().Be("TesseractOcr");
        result.Text.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtractAsync_Image_VisionThrows_FallsBackToOcrResultWithoutPropagating()
    {
        var visionExtractor = Substitute.For<IVisionTextExtractor>();
        visionExtractor.ExtractAsync(Arg.Any<byte[]>(), "image/jpeg", Arg.Any<CancellationToken>())
            .Returns<ExtractionResult>(_ => throw new InvalidOperationException("Ollama unavailable"));
        var sut = CreateSut(visionExtractor, new VisionOptions { Enabled = true });
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("fake-jpeg-bytes"));

        var result = await sut.ExtractAsync(stream, "image/jpeg");

        result.ExtractionMethod.Should().Be("TesseractOcr");
    }
}
