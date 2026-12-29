using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Tests.Common;
using Microsoft.Extensions.Logging.Abstractions;

namespace FamilyOs.Application.Tests.Ai;

public sealed class QueryExpanderTests
{
    private static QueryExpander BuildExpander(IAiProvider provider) =>
        new(provider, NullLogger<QueryExpander>.Instance);

    [Fact]
    public async Task ExpandAsync_ValidJson_ReturnsUpToTwoAlternatives()
    {
        var provider = new SequencedAiProvider("""{"alternatives":["gépjármű biztosítás díja","autóbiztosítás összege"]}""");
        var expander = BuildExpander(provider);

        var result = await expander.ExpandAsync("mennyi az autóbiztosítás", default);

        Assert.Equal(["gépjármű biztosítás díja", "autóbiztosítás összege"], result);
    }

    [Fact]
    public async Task ExpandAsync_MoreThanTwoAlternatives_TruncatesToTwo()
    {
        var provider = new SequencedAiProvider("""{"alternatives":["a","b","c","d"]}""");
        var expander = BuildExpander(provider);

        var result = await expander.ExpandAsync("kérdés", default);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public async Task ExpandAsync_BadJson_ReturnsEmptyList_NoRetry()
    {
        var provider = new SequencedAiProvider("teljesen érthetetlen kimenet");
        var expander = BuildExpander(provider);

        var result = await expander.ExpandAsync("kérdés", default);

        Assert.Empty(result);
        Assert.Equal(1, provider.CallCount); // no corrective retry — B2 is cheap/best-effort
    }

    [Fact]
    public async Task ExpandAsync_MissingAlternativesProperty_ReturnsEmptyList()
    {
        var provider = new SequencedAiProvider("""{"something":"else"}""");
        var expander = BuildExpander(provider);

        var result = await expander.ExpandAsync("kérdés", default);

        Assert.Empty(result);
    }

    private sealed class ThrowingAiProvider : IAiProvider
    {
        public string ProviderName => "throwing-test-stub";
        public AiCapabilities Capabilities => AiCapabilities.JsonMode;

        public Task<AiCompletion> CompleteAsync(AiPrompt prompt, CancellationToken ct = default) =>
            throw new AiProviderUnavailableException("Ollama offline");
    }

    [Fact]
    public async Task ExpandAsync_ProviderUnavailable_ReturnsEmptyList()
    {
        var expander = BuildExpander(new ThrowingAiProvider());

        var result = await expander.ExpandAsync("kérdés", default);

        Assert.Empty(result);
    }
}
