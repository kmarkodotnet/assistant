using System.Net;
using System.Text;
using System.Text.Json;
using FamilyOs.Infrastructure.Ai.Extraction;
using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Providers;
using FluentAssertions;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Tests.Ai;

/// <summary>07-llm-melyebb-integracio C4 — the extractor's own responsibility is just: call the
/// configured vision model with the image, trim the result, tag it "OllamaVision". The
/// confidence-gated WHEN-to-call-it decision lives in CompositeDocumentTextExtractor, not here.</summary>
public sealed class OllamaVisionExtractorTests
{
    private sealed class FakeChatHandler(string content) : HttpMessageHandler
    {
        public string? LastRequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            LastRequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            var response = new { message = new { role = "assistant", content } };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(response), Encoding.UTF8, "application/json"),
            };
        }
    }

    private static OllamaVisionExtractor BuildExtractor(FakeChatHandler handler, string model = "qwen3-vl:30b")
    {
        var ollamaOptions = Options.Create(new OllamaOptions { BaseUrl = "http://ollama:11434", TimeoutSeconds = 10 });
        var client = new OllamaHttpClient(new HttpClient(handler), ollamaOptions, new OllamaConcurrencyGate(ollamaOptions));
        var visionOptions = Options.Create(new VisionOptions { Enabled = true, Model = model });
        return new OllamaVisionExtractor(client, visionOptions, ollamaOptions);
    }

    [Fact]
    public async Task ExtractAsync_TrimsWhitespaceAndTagsExtractionMethod()
    {
        var handler = new FakeChatHandler("  Kiolvasott szöveg a fotóról.  \n");
        var extractor = BuildExtractor(handler);

        var result = await extractor.ExtractAsync([1, 2, 3], "image/jpeg", default);

        result.Text.Should().Be("Kiolvasott szöveg a fotóról.");
        result.ExtractionMethod.Should().Be("OllamaVision");
    }

    [Fact]
    public async Task ExtractAsync_UsesConfiguredVisionModel_NotTheDefaultChatModel()
    {
        var handler = new FakeChatHandler("szöveg");
        var extractor = BuildExtractor(handler, model: "qwen3-vl:30b");

        await extractor.ExtractAsync([1, 2, 3], "image/jpeg", default);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        doc.RootElement.GetProperty("model").GetString().Should().Be("qwen3-vl:30b");
    }

    [Fact]
    public async Task ExtractAsync_SendsTheImageBytesBase64Encoded()
    {
        var handler = new FakeChatHandler("szöveg");
        var extractor = BuildExtractor(handler);
        var imageBytes = new byte[] { 10, 20, 30 };

        await extractor.ExtractAsync(imageBytes, "image/jpeg", default);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        var images = doc.RootElement.GetProperty("messages")[0].GetProperty("images");
        images[0].GetString().Should().Be(Convert.ToBase64String(imageBytes));
    }
}
