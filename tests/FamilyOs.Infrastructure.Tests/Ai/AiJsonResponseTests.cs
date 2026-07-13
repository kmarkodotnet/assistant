using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Infrastructure.Ai;
using FluentAssertions;

namespace FamilyOs.Infrastructure.Tests.Ai;

/// <summary>
/// F3 (06-ai-minoseg-vegrehajtasi-terv) — the shared parser+retry helper that replaced each of
/// the 9 extractors' own raw JsonDocument.Parse(content) call.
/// </summary>
public sealed class AiJsonResponseTests
{
    [Fact]
    public void TryParse_FencedJsonBlock_ParsesSuccessfully()
    {
        var content = "Itt az eredmény:\n```json\n{\"topics\": [\"Iskola\"], \"tags\": []}\n```\nRemélem segít!";

        var (doc, error) = AiJsonResponse.TryParse(content);

        error.Should().BeNull();
        doc.Should().NotBeNull();
        doc!.RootElement.GetProperty("topics")[0].GetString().Should().Be("Iskola");
    }

    [Fact]
    public void TryParse_ProseMixedWithJson_ParsesSuccessfully()
    {
        var content = "Persze, itt van: {\"answer\": \"42\"} — remélem ez segít a kérdésben.";

        var (doc, error) = AiJsonResponse.TryParse(content);

        error.Should().BeNull();
        doc.Should().NotBeNull();
        doc!.RootElement.GetProperty("answer").GetString().Should().Be("42");
    }

    [Fact]
    public void TryParse_TruncatedJson_ReturnsStructuredError()
    {
        var content = "{\"topics\": [\"Iskola\", \"Egés";

        var (doc, error) = AiJsonResponse.TryParse(content);

        doc.Should().BeNull();
        error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void TryParse_NoJsonAtAll_ReturnsStructuredError()
    {
        var (doc, error) = AiJsonResponse.TryParse("Sajnálom, nem tudok válaszolni erre.");

        doc.Should().BeNull();
        error.Should().Be("no JSON object found in model output");
    }

    [Fact]
    public async Task CompleteAndParseAsync_FirstAttemptValid_CallsProviderExactlyOnce()
    {
        var provider = new SequencedAiProvider(["{\"ok\": true}"]);
        var prompt = new AiPrompt("sys", "user", "test-prompt", "v1");

        var (doc, error, _) = await AiJsonResponse.CompleteAndParseAsync(provider, prompt, CancellationToken.None);

        error.Should().BeNull();
        doc.Should().NotBeNull();
        provider.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task CompleteAndParseAsync_FirstAttemptInvalid_RetriesExactlyOnceAndSucceeds()
    {
        var provider = new SequencedAiProvider(["not json at all", "{\"ok\": true}"]);
        var prompt = new AiPrompt("sys", "user", "test-prompt", "v1");

        var (doc, error, _) = await AiJsonResponse.CompleteAndParseAsync(provider, prompt, CancellationToken.None);

        error.Should().BeNull();
        doc.Should().NotBeNull();
        provider.CallCount.Should().Be(2);
        provider.SecondUserPrompt.Should().Contain("nem volt érvényes JSON");
    }

    [Fact]
    public async Task CompleteAndParseAsync_BothAttemptsInvalid_ReturnsErrorAfterExactlyTwoCalls()
    {
        var provider = new SequencedAiProvider(["not json", "still not json"]);
        var prompt = new AiPrompt("sys", "user", "test-prompt", "v1");

        var (doc, error, _) = await AiJsonResponse.CompleteAndParseAsync(provider, prompt, CancellationToken.None);

        doc.Should().BeNull();
        error.Should().NotBeNullOrEmpty();
        provider.CallCount.Should().Be(2);
    }

    [Fact]
    public void Snippet_LongContent_TruncatesTo200Chars()
    {
        var content = new string('a', 500);

        AiJsonResponse.Snippet(content).Should().HaveLength(200);
    }

    [Fact]
    public void Snippet_ShortContent_ReturnsUnchanged()
    {
        AiJsonResponse.Snippet("short").Should().Be("short");
    }

    private sealed class SequencedAiProvider(IReadOnlyList<string> responses) : IAiProvider
    {
        public int CallCount { get; private set; }
        public string? SecondUserPrompt { get; private set; }

        public string ProviderName => "sequenced-stub";
        public AiCapabilities Capabilities => AiCapabilities.JsonMode;

        public Task<AiCompletion> CompleteAsync(AiPrompt prompt, CancellationToken ct = default)
        {
            CallCount++;
            if (CallCount == 2) SecondUserPrompt = prompt.UserPrompt;
            var response = responses[Math.Min(CallCount - 1, responses.Count - 1)];
            return Task.FromResult(new AiCompletion(response, 10, 5, "sequenced-stub"));
        }
    }
}
