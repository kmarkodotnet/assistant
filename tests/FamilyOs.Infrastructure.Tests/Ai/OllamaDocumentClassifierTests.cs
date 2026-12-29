using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Infrastructure.Ai.Providers;
using FamilyOs.Infrastructure.Ai.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;

namespace FamilyOs.Infrastructure.Tests.Ai;

/// <summary>
/// Document-upload topic auto-classification: the model must pick AT MOST ONE topic from the
/// family's ACTUAL, already-created topics — never invent a new one. Before this, the classifier
/// asked the model to freely generate topic names with no idea what topics actually existed,
/// and the caller (ClassifyJobRunner) silently discarded anything that didn't happen to match —
/// so in practice a topic was rarely assigned at all. This class's job is now a closed-set pick.
/// </summary>
public sealed class OllamaDocumentClassifierTests
{
    private sealed class CapturingAiProvider(string response) : IAiProvider
    {
        public string? LastUserPrompt { get; private set; }
        public string ProviderName => "capturing-test-stub";
        public AiCapabilities Capabilities => AiCapabilities.JsonMode;

        public Task<AiCompletion> CompleteAsync(AiPrompt prompt, CancellationToken ct = default)
        {
            LastUserPrompt = prompt.UserPrompt;
            return Task.FromResult(new AiCompletion(response, 10, 10, "capturing-test-stub"));
        }
    }

    private sealed class StubAiProviderFactory(IAiProvider provider) : IAiProviderFactory
    {
        public IAiProvider GetProvider() => provider;
    }

    [Fact]
    public async Task ClassifyAsync_PromptListsEveryCandidateTopicBySlugAndName()
    {
        var provider = new CapturingAiProvider("""{"topicSlug": null, "tags": [], "facetType": "null"}""");
        var classifier = new OllamaDocumentClassifier(new StubAiProviderFactory(provider), NullLogger<OllamaDocumentClassifier>.Instance);
        var candidates = new[]
        {
            new TopicCandidate("egeszsegugy", "EÜ"),
            new TopicCandidate("szamla", "Számla"),
        };

        await classifier.ClassifyAsync("Valami dokumentum szövege.", candidates);

        provider.LastUserPrompt.Should().Contain("egeszsegugy: EÜ");
        provider.LastUserPrompt.Should().Contain("szamla: Számla");
    }

    [Fact]
    public async Task ClassifyAsync_NoCandidates_PromptSaysNoneAvailable_NotACrash()
    {
        var provider = new CapturingAiProvider("""{"topicSlug": null, "tags": [], "facetType": "null"}""");
        var classifier = new OllamaDocumentClassifier(new StubAiProviderFactory(provider), NullLogger<OllamaDocumentClassifier>.Instance);

        var result = await classifier.ClassifyAsync("Valami dokumentum szövege.", []);

        provider.LastUserPrompt.Should().Contain("nincs elérhető téma");
        result.TopicSlug.Should().BeNull();
    }

    [Fact]
    public async Task ClassifyAsync_ModelPicksAMatchingCandidate_ReturnsThatSlug()
    {
        var provider = new CapturingAiProvider("""{"topicSlug": "szamla", "tags": ["áram"], "facetType": null}""");
        var classifier = new OllamaDocumentClassifier(new StubAiProviderFactory(provider), NullLogger<OllamaDocumentClassifier>.Instance);
        var candidates = new[] { new TopicCandidate("szamla", "Számla"), new TopicCandidate("egeszsegugy", "EÜ") };

        var result = await classifier.ClassifyAsync("Villanyszámla, fizetendő 18450 Ft.", candidates);

        result.TopicSlug.Should().Be("szamla");
    }

    [Fact]
    public async Task ClassifyAsync_ModelHallucinatesASlugNotInCandidates_ResultIsNulledOut()
    {
        // Defense in depth: even though the prompt instructs a closed-set pick, a model can
        // still ignore it — the classifier's own contract must hold regardless of the caller.
        var provider = new CapturingAiProvider("""{"topicSlug": "nem-letezo-tema", "tags": [], "facetType": null}""");
        var classifier = new OllamaDocumentClassifier(new StubAiProviderFactory(provider), NullLogger<OllamaDocumentClassifier>.Instance);
        var candidates = new[] { new TopicCandidate("szamla", "Számla") };

        var result = await classifier.ClassifyAsync("Valami dokumentum szövege.", candidates);

        result.TopicSlug.Should().BeNull();
    }

    [Fact]
    public async Task ClassifyAsync_TagsStayFreeFormRegardlessOfTopicCandidates()
    {
        // Tags are a genuinely different concept from topics in this app — they're created on
        // demand, never restricted to a closed set, unlike topics.
        var provider = new CapturingAiProvider("""{"topicSlug": null, "tags": ["új-cimke-amit-meg-soha-senki-nem-hasznalt"], "facetType": null}""");
        var classifier = new OllamaDocumentClassifier(new StubAiProviderFactory(provider), NullLogger<OllamaDocumentClassifier>.Instance);

        var result = await classifier.ClassifyAsync("Valami dokumentum szövege.", []);

        result.Tags.Should().Contain("új-cimke-amit-meg-soha-senki-nem-hasznalt");
    }
}
