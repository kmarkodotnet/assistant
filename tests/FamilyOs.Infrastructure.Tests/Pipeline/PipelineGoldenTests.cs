using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Prompts;
using FamilyOs.Infrastructure.Ai.Providers;
using FamilyOs.Infrastructure.Ai.Tasks;
using FamilyOs.Infrastructure.Tests.Common;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Tests.Pipeline;

/// <summary>
/// Pipeline golden tests using InMemoryAiProvider stub.
/// Tests the AI content analysis services in isolation (no real Ollama needed).
/// </summary>
public sealed class PipelineGoldenTests
{
    private static StubAiProviderFactory CreateFactoryWithStub(Dictionary<string, string> responses)
    {
        var inMemoryProvider = new InMemoryAiProvider(responses);
        return new StubAiProviderFactory(inMemoryProvider);
    }

    [Fact]
    public async Task Pipeline_WithStubProvider_ProducesExpectedSummary()
    {
        // Arrange
        var responses = new Dictionary<string, string>
        {
            [PromptCatalog.Summarize] = "{\"summary\": \"Ez egy teszt összefoglaló.\"}",
        };
        var factory = CreateFactoryWithStub(responses);
        var summarizer = new OllamaDocumentSummarizer(factory, NullLogger<OllamaDocumentSummarizer>.Instance);

        // Act
        var result = await summarizer.SummarizeAsync("Teszt dokumentum szövege.", "hu");

        // Assert
        result.Summary.Should().Be("Ez egy teszt összefoglaló.");
        result.ModelName.Should().Be("in-memory");
        result.PromptVersion.Should().Be("v1");
    }

    [Fact]
    public async Task Pipeline_WithStubProvider_ProducesExpectedClassification()
    {
        // Arrange
        var responses = new Dictionary<string, string>
        {
            [PromptCatalog.Classify] = "{\"topicSlug\": \"biztositas\", \"tags\": [\"axa\", \"kötelező\"], \"facetType\": \"Financial\"}",
        };
        var factory = CreateFactoryWithStub(responses);
        var classifier = new OllamaDocumentClassifier(factory, NullLogger<OllamaDocumentClassifier>.Instance);
        var candidateTopics = new[] { new TopicCandidate("biztositas", "Biztosítás") };

        // Act
        var result = await classifier.ClassifyAsync("Biztosítási dokumentum szövege.", candidateTopics);

        // Assert
        result.TopicSlug.Should().Be("biztositas");
        result.Tags.Should().Contain("axa");
        result.Tags.Should().Contain("kötelező");
        result.FacetType.Should().Be("Financial");
    }

    [Fact]
    public async Task Pipeline_WithStubProvider_ClassifyNullFacetType_ReturnsNullFacetType()
    {
        // Arrange
        var responses = new Dictionary<string, string>
        {
            [PromptCatalog.Classify] = "{\"topicSlug\": null, \"tags\": [\"általános\"], \"facetType\": \"null\"}",
        };
        var factory = CreateFactoryWithStub(responses);
        var classifier = new OllamaDocumentClassifier(factory, NullLogger<OllamaDocumentClassifier>.Instance);

        // Act
        var result = await classifier.ClassifyAsync("Általános dokumentum.", []);

        // Assert
        result.FacetType.Should().BeNull();
    }

    [Fact]
    public async Task Pipeline_WithStubProvider_ExtractsDeadlines_OnlyFutureDates()
    {
        // Arrange: response contains one past date (should be filtered) and one future date
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var futureDate = today.AddMonths(6).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var pastDate = today.AddMonths(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        var responses = new Dictionary<string, string>
        {
            [PromptCatalog.ExtractDeadlines] = $"{{\"deadlines\": [" +
                $"{{\"title\": \"Jövőbeli határidő\", \"dueDate\": \"{futureDate}\", \"description\": \"Fontos\"}}, " +
                $"{{\"title\": \"Múltbeli határidő\", \"dueDate\": \"{pastDate}\", \"description\": \"Nem kell\"}}" +
                $"]}}",
        };
        var factory = CreateFactoryWithStub(responses);
        var extractor = new OllamaDeadlineExtractor(factory, NullLogger<OllamaDeadlineExtractor>.Instance);

        // Act
        var results = await extractor.ExtractAsync("Dokumentum", today);

        // Assert: only future deadline returned
        results.Should().ContainSingle();
        results[0].Title.Should().Be("Jövőbeli határidő");
    }

    [Fact]
    public async Task Pipeline_WithStubProvider_ExtractsTasks()
    {
        // Arrange
        var responses = new Dictionary<string, string>
        {
            [PromptCatalog.ExtractTasks] = "{\"tasks\": [" +
                "{\"title\": \"Fizesse ki a számlát\", \"assignedToHint\": \"Apa\", \"dueDate\": null, \"description\": \"Fontos\"}" +
                "]}",
        };
        var factory = CreateFactoryWithStub(responses);
        var extractor = new OllamaTaskExtractor(factory, NullLogger<OllamaTaskExtractor>.Instance);

        // Act
        var results = await extractor.ExtractAsync("Számla dokumentum.", ["Apa", "Anya"]);

        // Assert
        results.Should().ContainSingle();
        results[0].Title.Should().Be("Fizesse ki a számlát");
        results[0].AssignedToHint.Should().Be("Apa");
        results[0].DueDate.Should().BeNull();
    }

    [Fact]
    public async Task Pipeline_WithStubProvider_ExtractsWarranty()
    {
        // Arrange
        var responses = new Dictionary<string, string>
        {
            [PromptCatalog.ExtractWarranty] = "{\"productName\": \"Samsung TV\", \"purchaseDate\": \"2026-01-15\", " +
                "\"expiryDate\": \"2028-01-15\", \"warrantyMonths\": 24, \"notes\": \"Eredeti jótállás\"}",
        };
        var factory = CreateFactoryWithStub(responses);
        var extractor = new OllamaWarrantyExtractor(factory, NullLogger<OllamaWarrantyExtractor>.Instance);

        // Act
        var result = await extractor.ExtractAsync("Jótállási jegy szövege.");

        // Assert
        result.Should().NotBeNull();
        result!.ProductName.Should().Be("Samsung TV");
        result.WarrantyMonths.Should().Be(24);
        result.PurchaseDate.Should().Be(new DateOnly(2026, 1, 15));
    }

    [Fact]
    public async Task Pipeline_WithStubProvider_ExtractsMedicalRecord()
    {
        // Arrange
        var responses = new Dictionary<string, string>
        {
            [PromptCatalog.ExtractMedical] = "{\"recordType\": \"Prescription\", \"doctorName\": \"Dr. Kovács\", " +
                "\"recordDate\": \"2026-06-01\", \"diagnosis\": \"Magas vérnyomás\", \"notes\": \"3 hónapra szól\"}",
        };
        var factory = CreateFactoryWithStub(responses);
        var extractor = new OllamaMedicalRecordExtractor(factory, NullLogger<OllamaMedicalRecordExtractor>.Instance);

        // Act
        var result = await extractor.ExtractAsync("Receptszöveg.");

        // Assert
        result.Should().NotBeNull();
        result!.RecordType.Should().Be("Prescription");
        result.DoctorName.Should().Be("Dr. Kovács");
        result.Diagnosis.Should().Be("Magas vérnyomás");
    }

    [Fact]
    public async Task Pipeline_WithStubProvider_ExtractsFinancialRecord()
    {
        // Arrange
        var responses = new Dictionary<string, string>
        {
            [PromptCatalog.ExtractFinancial] = "{\"amount\": 15000.0, \"currency\": \"HUF\", " +
                "\"recordDate\": \"2026-06-15\", \"isPaid\": true, \"recurrencePeriod\": \"Monthly\", \"notes\": \"\"}",
        };
        var factory = CreateFactoryWithStub(responses);
        var extractor = new OllamaFinancialRecordExtractor(factory, NullLogger<OllamaFinancialRecordExtractor>.Instance);

        // Act
        var result = await extractor.ExtractAsync("Számla szövege.");

        // Assert
        result.Should().NotBeNull();
        result!.Amount.Should().Be(15000m);
        result.Currency.Should().Be("HUF");
        result.IsPaid.Should().BeTrue();
        result.RecurrencePeriod.Should().Be("Monthly");
    }

    [Fact]
    public async Task Pipeline_WithStubProvider_FencedJsonResponse_ParsesSuccessfully()
    {
        // Arrange (F3): the model wraps the JSON in a ```json fence with surrounding prose —
        // AiJsonResponse (via JsonBlockExtractor) must strip that, unlike the raw
        // JsonDocument.Parse this extractor used before F3.
        var responses = new Dictionary<string, string>
        {
            [PromptCatalog.Classify] = "Itt az eredmény:\n```json\n" +
                "{\"topicSlug\": \"iskola\", \"tags\": [], \"facetType\": \"null\"}\n```\nRemélem segít!",
        };
        var factory = CreateFactoryWithStub(responses);
        var classifier = new OllamaDocumentClassifier(factory, NullLogger<OllamaDocumentClassifier>.Instance);
        var candidateTopics = new[] { new TopicCandidate("iskola", "Iskola") };

        // Act
        var result = await classifier.ClassifyAsync("Iskolai értesítő szövege.", candidateTopics);

        // Assert
        result.TopicSlug.Should().Be("iskola");
        result.FacetType.Should().BeNull();
    }

    [Fact]
    public async Task Pipeline_WithStubProvider_TrulyUnparseableResponse_ThrowsAiParseFailedException()
    {
        // Arrange (F3): a structured extractor (unlike the summarizer/QA/email graceful
        // fallbacks) has no safe "empty" default — an empty result would be indistinguishable
        // from "genuinely no deadlines found", so it must throw instead.
        var responses = new Dictionary<string, string>
        {
            [PromptCatalog.ExtractDeadlines] = "Sajnálom, nem tudok határidőt találni ebben a dokumentumban.",
        };
        var factory = CreateFactoryWithStub(responses);
        var extractor = new OllamaDeadlineExtractor(factory, NullLogger<OllamaDeadlineExtractor>.Instance);

        // Act
        var act = () => extractor.ExtractAsync("Dokumentum", DateOnly.FromDateTime(DateTime.UtcNow));

        // Assert
        await act.Should().ThrowAsync<FamilyOs.Application.Common.Errors.AiParseFailedException>();
    }

    [Fact]
    public async Task Pipeline_WithStubProvider_InvalidJson_ReturnsSafeDefault()
    {
        // Arrange
        var responses = new Dictionary<string, string>
        {
            [PromptCatalog.Summarize] = "This is not valid JSON",
        };
        var factory = CreateFactoryWithStub(responses);
        var summarizer = new OllamaDocumentSummarizer(factory, NullLogger<OllamaDocumentSummarizer>.Instance);

        // Act
        var result = await summarizer.SummarizeAsync("Dokumentum.", "hu");

        // Assert: should not throw, returns raw content as fallback
        result.Should().NotBeNull();
        result.Summary.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Pipeline_WithStubProvider_CondensesFollowUpQuestion()
    {
        // Arrange (07-llm-melyebb-integracio A1)
        var responses = new Dictionary<string, string>
        {
            [PromptCatalog.CondenseQuestion] = "{\"rewrittenQuestion\": \"Mikor jár le a Ford biztosítása?\"}",
        };
        var factory = CreateFactoryWithStub(responses);
        var condenser = new OllamaQuestionCondenser(factory, NullLogger<OllamaQuestionCondenser>.Instance);
        var conversation = new[]
        {
            new FamilyOs.Application.Search.Dtos.ConversationTurn(
                "Mikor jár le a Toyota biztosítása?", "2026-09-14-én jár le.", ["chunk-1"]),
        };

        // Act
        var result = await condenser.CondenseAsync("És a Fordé?", conversation);

        // Assert
        result.Should().Be("Mikor jár le a Ford biztosítása?");
    }

    [Fact]
    public async Task Pipeline_WithStubProvider_CondenseInvalidJson_FallsBackToOriginalQuestion()
    {
        // Arrange
        var responses = new Dictionary<string, string>
        {
            [PromptCatalog.CondenseQuestion] = "This is not valid JSON",
        };
        var factory = CreateFactoryWithStub(responses);
        var condenser = new OllamaQuestionCondenser(factory, NullLogger<OllamaQuestionCondenser>.Instance);
        var conversation = new[]
        {
            new FamilyOs.Application.Search.Dtos.ConversationTurn("Q", "A", []),
        };

        // Act
        var result = await condenser.CondenseAsync("És a Fordé?", conversation);

        // Assert: parse failure must never throw — falls back to the original question so
        // retrieval still runs (rather than surfacing an empty/broken query downstream).
        result.Should().Be("És a Fordé?");
    }

    /// <summary>
    /// Stub provider factory that always returns the in-memory provider.
    /// </summary>
    private sealed class StubAiProviderFactory : IAiProviderFactory
    {
        private readonly IAiProvider _provider;
        public StubAiProviderFactory(IAiProvider provider) => _provider = provider;
        public IAiProvider GetProvider() => _provider;
    }
}
