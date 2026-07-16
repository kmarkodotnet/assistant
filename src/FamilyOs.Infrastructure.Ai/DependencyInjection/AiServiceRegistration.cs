using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Email;
using FamilyOs.Application.Search;
using FamilyOs.Infrastructure.Ai.Caching;
using FamilyOs.Infrastructure.Ai.Email;
using FamilyOs.Infrastructure.Ai.Extraction;
using FamilyOs.Infrastructure.Ai.Lang;
using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Providers;
using FamilyOs.Infrastructure.Ai.Search;
using FamilyOs.Infrastructure.Ai.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyOs.Infrastructure.Ai.DependencyInjection;

public static class AiServiceRegistration
{
    public static IServiceCollection AddFamilyOsAiServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<OllamaOptions>(configuration.GetSection(OllamaOptions.Section));
        services.Configure<AiPrivacyOptions>(configuration.GetSection(AiPrivacyOptions.Section));
        services.Configure<TesseractOptions>(configuration.GetSection(TesseractOptions.Section));
        services.Configure<GmailOptions>(configuration.GetSection(GmailOptions.Section));
        services.Configure<AiSearchOptions>(configuration.GetSection(AiSearchOptions.Section));
        services.Configure<AiQaOptions>(configuration.GetSection(AiQaOptions.Section));
        services.Configure<VisionOptions>(configuration.GetSection(VisionOptions.Section));

        // Shared concurrency gate (F7) — caps concurrent Ollama requests from this process across
        // both chat/completion (OllamaHttpClient) and embeddings (OllamaEmbedder).
        services.AddSingleton<OllamaConcurrencyGate>();

        // Ollama HTTP clients — base URL is set in the constructor via IOptions<OllamaOptions>
        services.AddHttpClient<OllamaHttpClient>();
        services.AddHttpClient<OllamaEmbedder>();

        // Named HttpClient for Gmail API calls
        services.AddHttpClient("gmail");

        // AI providers
        services.AddSingleton<OllamaAiProvider>();
        services.AddSingleton<IAiProviderFactory, AiProviderFactory>();
        services.AddSingleton<IEmbedder, OllamaEmbedder>();

        // ToolCallPlanner (Application layer, ai-pipeline.md §11.1) depends on IAiProvider
        // directly rather than IAiProviderFactory (which lives in this Infrastructure.Ai
        // project and Application must not reference) — this passthrough keeps the
        // PrivacyMode gate (AiProviderFactory.GetProvider()) honored transparently.
        services.AddScoped<IAiProvider>(sp => sp.GetRequiredService<IAiProviderFactory>().GetProvider());

        // Language detection
        services.AddSingleton<ILanguageDetector, NTextCatLanguageDetector>();

        // Document text extractors
        services.AddScoped<PdfTextLayerExtractor>();
        services.AddScoped<TesseractOcrExtractor>();
        services.AddScoped<IVisionTextExtractor, OllamaVisionExtractor>();
        services.AddScoped<IDocumentTextExtractor, CompositeDocumentTextExtractor>();

        // AI content analysis services (scoped)
        services.AddScoped<IDocumentSummarizer, OllamaDocumentSummarizer>();
        services.AddScoped<IDocumentClassifier, OllamaDocumentClassifier>();
        services.AddScoped<IDeadlineExtractor, OllamaDeadlineExtractor>();
        services.AddScoped<ITaskExtractor, OllamaTaskExtractor>();
        services.AddScoped<IWarrantyExtractor, OllamaWarrantyExtractor>();
        services.AddScoped<IMedicalRecordExtractor, OllamaMedicalRecordExtractor>();
        services.AddScoped<IFinancialRecordExtractor, OllamaFinancialRecordExtractor>();
        services.AddScoped<IEmailImportanceClassifier, OllamaEmailClassifier>();

        // Progress notifier — no-op for workers (cross-process SignalR is post-MVP)
        services.AddSingleton<IProcessingProgressNotifier, NoOpProgressNotifier>();

        // Search services (Epic E)
        services.AddMemoryCache();
        services.AddSingleton<IQueryEmbeddingCache, QueryEmbeddingCache>();
        services.AddScoped<ISemanticSearchService, SemanticSearchService>();
        services.AddScoped<IQuestionAnswerService, OllamaQuestionAnswerer>();
        services.AddScoped<IQuestionAnswerStreamService, OllamaQuestionAnswererStreaming>();
        services.AddScoped<IQuestionCondenser, OllamaQuestionCondenser>();
        services.AddScoped<IReadOnlyAgentService, OllamaReadOnlyAgent>();

        // Email ingestion
        services.AddScoped<IEmailIngestionService, GmailIngestionService>();

        return services;
    }
}
