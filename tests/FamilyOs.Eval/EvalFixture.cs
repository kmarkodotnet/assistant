using DotNet.Testcontainers.Builders;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Providers;
using FamilyOs.Infrastructure.Ai.Search;
using FamilyOs.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Npgsql.NameTranslation;
using Pgvector;
using Testcontainers.PostgreSql;

namespace FamilyOs.Eval;

/// <summary>
/// Wires the real Ollama-backed AI pipeline (no stubs) against a real Testcontainers Postgres,
/// for the F2 eval harness (06-ai-minoseg-vegrehajtasi-terv). Requires a reachable Ollama at
/// <c>OLLAMA_BASE_URL</c> (default http://localhost:11434) with the configured model pulled.
/// </summary>
public sealed class EvalFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("pgvector/pgvector:pg16")
        .Build();

    public FamilyOsDbContext Db { get; private set; } = null!;
    public IEmbedder Embedder { get; private set; } = null!;
    public IAiProviderFactory ProviderFactory { get; private set; } = null!;
    public IDocumentClassifier Classifier { get; private set; } = null!;
    public IDeadlineExtractor DeadlineExtractor { get; private set; } = null!;
    public IDocumentSummarizer Summarizer { get; private set; } = null!;
    public IEmailImportanceClassifier EmailClassifier { get; private set; } = null!;
    public IQuestionAnswerService QaService { get; private set; } = null!;
    public string ModelName { get; private set; } = null!;

    public Guid CorpusOwnerUserAccountId { get; private set; }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        var connectionString = _postgres.GetConnectionString();

        // Migrations create the app.* enum types — MapEnum below needs them to already exist,
        // so run migrations first through a plain, unmapped connection (raw SQL doesn't care
        // about enum type mapping). Mirrors FamilyOsTestFixture's two-phase approach.
        var migrationOptions = new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsHistoryTable("__ef_migrations_history", "app");
                npgsql.UseVector();
            })
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var migrationDb = new FamilyOsDbContext(migrationOptions))
        {
            await migrationDb.Database.MigrateAsync();
        }

        // Mirrors DependencyInjection.cs exactly — DB enums are stored PascalCase, and without
        // these MapEnum calls (+ the null name translator) Npgsql sends snake_case values,
        // which the real app's own DbContext registration never hits because it goes through
        // this same setup via DI.
        var pgNameTranslator = new NpgsqlNullNameTranslator();
        var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
        dataSourceBuilder.MapEnum<UserRole>("app.user_role", nameTranslator: pgNameTranslator);
        dataSourceBuilder.MapEnum<Relation>("app.relation", nameTranslator: pgNameTranslator);
        dataSourceBuilder.MapEnum<FamilyOs.Domain.Enums.AuditAction>("app.audit_action", nameTranslator: pgNameTranslator);
        dataSourceBuilder.MapEnum<ProcessingStatus>("app.processing_status", nameTranslator: pgNameTranslator);
        dataSourceBuilder.MapEnum<SourceType>("app.source_type", nameTranslator: pgNameTranslator);
        dataSourceBuilder.MapEnum<Origin>("app.origin", nameTranslator: pgNameTranslator);
        dataSourceBuilder.MapEnum<FamilyOs.Domain.Enums.ExtractionMethod>("app.extraction_method", nameTranslator: pgNameTranslator);
        dataSourceBuilder.MapEnum<FamilyOs.Domain.Enums.MedicalRecordType>("app.medical_record_type", nameTranslator: pgNameTranslator);
        dataSourceBuilder.MapEnum<FamilyOs.Domain.Enums.FinancialRecordType>("app.financial_record_type", nameTranslator: pgNameTranslator);
        dataSourceBuilder.MapEnum<FamilyOs.Domain.Enums.RecurrencePeriod>("app.recurrence_period", nameTranslator: pgNameTranslator);
        dataSourceBuilder.UseVector();
        var dataSource = dataSourceBuilder.Build();

        var options = new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseNpgsql(dataSource, npgsql =>
            {
                npgsql.MigrationsHistoryTable("__ef_migrations_history", "app");
                npgsql.UseVector();
            })
            .UseSnakeCaseNamingConvention()
            .Options;

        Db = new FamilyOsDbContext(options);

        var baseUrl = Environment.GetEnvironmentVariable("OLLAMA_BASE_URL") ?? "http://localhost:11434";
        ModelName = Environment.GetEnvironmentVariable("EVAL_MODEL") ?? "qwen3-coder:30b";

        var ollamaOptions = Options.Create(new OllamaOptions
        {
            BaseUrl = baseUrl,
            DefaultModel = ModelName,
            TimeoutSeconds = 300,
            // Fixed seed for reproducibility across eval runs (F1/F2 contract).
            Defaults = new OllamaInferenceOptions { NumCtx = 8192, Temperature = 0.1, Seed = 42, KeepAlive = "5m" },
        });

        var concurrencyGate = new OllamaConcurrencyGate(ollamaOptions);
        var httpClient = new OllamaHttpClient(new HttpClient(), ollamaOptions, concurrencyGate);
        var ollamaProvider = new OllamaAiProvider(httpClient, ollamaOptions);
        var privacyOptions = Options.Create(new AiPrivacyOptions { PrivacyMode = PrivacyMode.LocalOnly });
        ProviderFactory = new AiProviderFactory(privacyOptions, ollamaProvider);

        Embedder = new OllamaEmbedder(new HttpClient(), ollamaOptions, concurrencyGate);

        Classifier = new FamilyOs.Infrastructure.Ai.Tasks.OllamaDocumentClassifier(
            ProviderFactory, NullLogger<FamilyOs.Infrastructure.Ai.Tasks.OllamaDocumentClassifier>.Instance);
        DeadlineExtractor = new FamilyOs.Infrastructure.Ai.Tasks.OllamaDeadlineExtractor(
            ProviderFactory, NullLogger<FamilyOs.Infrastructure.Ai.Tasks.OllamaDeadlineExtractor>.Instance);
        Summarizer = new FamilyOs.Infrastructure.Ai.Tasks.OllamaDocumentSummarizer(
            ProviderFactory, NullLogger<FamilyOs.Infrastructure.Ai.Tasks.OllamaDocumentSummarizer>.Instance);
        EmailClassifier = new FamilyOs.Infrastructure.Ai.Tasks.OllamaEmailClassifier(
            ProviderFactory, NullLogger<FamilyOs.Infrastructure.Ai.Tasks.OllamaEmailClassifier>.Instance);
        QaService = new FamilyOs.Infrastructure.Ai.Tasks.OllamaQuestionAnswerer(
            ProviderFactory,
            NullLogger<FamilyOs.Infrastructure.Ai.Tasks.OllamaQuestionAnswerer>.Instance,
            Options.Create(new AiQaOptions()));

        var ownerMember = FamilyMember.Create("Eval Corpus Owner", Relation.Self);
        Db.FamilyMembers.Add(ownerMember);
        var owner = UserAccount.Create(
            familyMemberId: ownerMember.Id,
            googleSubject: $"eval_{Guid.NewGuid():N}",
            email: $"eval-{Guid.NewGuid():N}@eval.local",
            displayName: "Eval Corpus Owner",
            role: UserRole.Admin);
        Db.UserAccounts.Add(owner);
        await Db.SaveChangesAsync();
        CorpusOwnerUserAccountId = owner.Id;
    }

    /// <summary>Embeds and stores every eval document as a single-chunk, non-private, Admin-owned
    /// Document — retrieval/QA metrics only care about corpus recall, not RBAC (F0 already covers
    /// RBAC separately).</summary>
    public async Task<Dictionary<string, Guid>> SeedCorpusAsync(IReadOnlyList<ExpectedDocument> documents)
    {
        var idToDocumentId = new Dictionary<string, Guid>();

        foreach (var doc in documents)
        {
            var document = Document.Create(
                title: doc.Id,
                originalFileName: $"{doc.Id}.txt",
                mimeType: "text/plain",
                sizeBytes: doc.Text.Length,
                storagePath: $"/eval/{doc.Id}.txt",
                sha256: Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
                sourceType: SourceType.Upload,
                origin: Origin.Manual,
                createdByUserAccountId: CorpusOwnerUserAccountId,
                isPrivate: false);
            Db.Documents.Add(document);
            idToDocumentId[doc.Id] = document.Id;
        }

        await Db.SaveChangesAsync();

        foreach (var doc in documents)
        {
            var embedding = await Embedder.EmbedAsync(doc.Text, EmbeddingPurpose.Document);
            var chunk = DocumentChunk.Create(idToDocumentId[doc.Id], 0, doc.Text);
            chunk.SetEmbedding(new Vector(embedding), Embedder.ModelName);
            Db.DocumentChunks.Add(chunk);
        }

        await Db.SaveChangesAsync();
        return idToDocumentId;
    }

    public async Task DisposeAsync()
    {
        await Db.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}
