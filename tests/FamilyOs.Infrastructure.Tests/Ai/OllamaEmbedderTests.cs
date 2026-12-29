using System.Net;
using System.Text;
using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Providers;
using FluentAssertions;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Tests.Ai;

/// <summary>
/// 06-ai-minoseg-vegrehajtasi-terv F5 — task-prefixed embeddings and the /api/embed native batch
/// call. nomic-embed-text scores retrieval higher when indexed content and search queries are
/// prefixed differently ("search_document: " vs "search_query: "); mixing them up would silently
/// degrade recall without any test ever catching it, since both still produce valid 768-dim
/// vectors.
/// </summary>
public sealed class OllamaEmbedderTests
{
    private sealed class CapturingHttpMessageHandler : HttpMessageHandler
    {
        public string? LastRequestBody { get; private set; }
        public float[][] ResponseEmbeddings { get; set; } = [[0.1f, 0.2f]];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            var response = new { embeddings = ResponseEmbeddings };

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(response), Encoding.UTF8, "application/json"),
            };
        }
    }

    private static (OllamaEmbedder Embedder, CapturingHttpMessageHandler Handler) CreateEmbedder()
    {
        var handler = new CapturingHttpMessageHandler();
        var httpClient = new HttpClient(handler);
        var options = Options.Create(new OllamaOptions
        {
            BaseUrl = "http://ollama:11434",
            TimeoutSeconds = 10,
        });
        return (new OllamaEmbedder(httpClient, options, new OllamaConcurrencyGate(options)), handler);
    }

    [Fact]
    public async Task EmbedAsync_DocumentPurpose_PrefixesWithSearchDocument()
    {
        var (embedder, handler) = CreateEmbedder();

        await embedder.EmbedAsync("kutyás dokumentum", EmbeddingPurpose.Document);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        doc.RootElement.GetProperty("input")[0].GetString().Should().Be("search_document: kutyás dokumentum");
    }

    [Fact]
    public async Task EmbedAsync_QueryPurpose_PrefixesWithSearchQuery()
    {
        var (embedder, handler) = CreateEmbedder();

        await embedder.EmbedAsync("hol a számla?", EmbeddingPurpose.Query);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        doc.RootElement.GetProperty("input")[0].GetString().Should().Be("search_query: hol a számla?");
    }

    [Fact]
    public async Task EmbedBatchAsync_PrefixesEveryInputWithDocumentPrefix()
    {
        var (embedder, handler) = CreateEmbedder();
        handler.ResponseEmbeddings = [[0.1f], [0.2f]];

        await embedder.EmbedBatchAsync(["első", "második"], EmbeddingPurpose.Document);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        var input = doc.RootElement.GetProperty("input");
        input.GetArrayLength().Should().Be(2);
        input[0].GetString().Should().Be("search_document: első");
        input[1].GetString().Should().Be("search_document: második");
    }

    [Fact]
    public async Task EmbedAsync_RequestUsesLiteralPhysicalModelName_NotTheVersionedVectorSpaceId()
    {
        var (embedder, handler) = CreateEmbedder();

        await embedder.EmbedAsync("szöveg", EmbeddingPurpose.Query);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        doc.RootElement.GetProperty("model").GetString().Should().Be("nomic-embed-text:v1.5");
    }

    [Fact]
    public void ModelName_IsVectorSpaceVersionedIdentifier_DistinctFromPhysicalModelName()
    {
        var (embedder, _) = CreateEmbedder();

        embedder.ModelName.Should().Be("nomic-embed-text:v1.5#p1");
    }

    [Fact]
    public async Task EmbedBatchAsync_EmptyInput_ReturnsEmptyWithoutCallingProvider()
    {
        var (embedder, handler) = CreateEmbedder();

        var result = await embedder.EmbedBatchAsync([], EmbeddingPurpose.Document);

        result.Should().BeEmpty();
        handler.LastRequestBody.Should().BeNull();
    }

    [Fact]
    public async Task EmbedBatchAsync_ProviderReturnsMismatchedCount_Throws()
    {
        var (embedder, handler) = CreateEmbedder();
        handler.ResponseEmbeddings = [[0.1f]]; // only 1, but we ask for 2

        var act = () => embedder.EmbedBatchAsync(["a", "b"], EmbeddingPurpose.Document);

        await act.Should().ThrowAsync<AiProviderUnavailableException>();
    }
}
