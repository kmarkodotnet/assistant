using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Ai;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using FamilyOs.Infrastructure.Persistence;
using FamilyOs.Infrastructure.Persistence.Repositories;
using FamilyOs.Workers.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Npgsql.NameTranslation;
using Pgvector;
using Testcontainers.PostgreSql;

namespace FamilyOs.Workers.Tests;

/// <summary>
/// 06-ai-minoseg-vegrehajtasi-terv F5 — EmbedBackfillService must (a) still queue Embed jobs for
/// tasks/deadlines with no chunk yet (pre-existing behavior) and (b) queue a re-embed job for any
/// chunk stamped with an embedding_model other than the current one (vector-space version bump).
/// Also guards against a real bug found while writing this: IAiProcessingJobRepository.AddAsync
/// only stages entities on the shared scoped DbContext — nothing ever called SaveChangesAsync, so
/// every job this service ever queued was silently discarded when the hosted-service scope
/// disposed. These tests assert against a freshly re-read DbContext, so they would fail again if
/// that SaveChangesAsync call were ever removed.
/// </summary>
[Trait("Category", "Integration")]
public sealed class EmbedBackfillServiceIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("pgvector/pgvector:pg16")
        .Build();

    private NpgsqlDataSource _dataSource = null!;
    private Guid _ownerId;

    private const string CurrentModel = "nomic-embed-text:v1.5#p1";
    private const string StaleModel = "nomic-embed-text:v1.5";

    private static readonly float[] FakeVector = Enumerable.Repeat(0.1f, 768).ToArray();

    private sealed class FakeEmbedder : IEmbedder
    {
        public string ModelName => CurrentModel;
        public int Dimensions => 768;
        public Task<float[]> EmbedAsync(string text, EmbeddingPurpose purpose, CancellationToken ct = default)
            => Task.FromResult(FakeVector);
        public Task<float[][]> EmbedBatchAsync(IEnumerable<string> texts, EmbeddingPurpose purpose, CancellationToken ct = default)
            => Task.FromResult(texts.Select(_ => FakeVector).ToArray());
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        var migrationOptions = new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseNpgsql(_postgres.GetConnectionString(), npgsql =>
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

        var pgNameTranslator = new NpgsqlNullNameTranslator();
        var dataSourceBuilder = new NpgsqlDataSourceBuilder(_postgres.GetConnectionString());
        dataSourceBuilder.MapEnum<UserRole>("app.user_role", nameTranslator: pgNameTranslator);
        dataSourceBuilder.MapEnum<Relation>("app.relation", nameTranslator: pgNameTranslator);
        dataSourceBuilder.MapEnum<SourceType>("app.source_type", nameTranslator: pgNameTranslator);
        dataSourceBuilder.MapEnum<Origin>("app.origin", nameTranslator: pgNameTranslator);
        dataSourceBuilder.MapEnum<ProcessingStatus>("app.processing_status", nameTranslator: pgNameTranslator);
        dataSourceBuilder.UseVector();
        _dataSource = dataSourceBuilder.Build();

        await using var seedDb = CreateDbContext();
        var member = FamilyMember.Create("Szülő", Relation.Self);
        seedDb.FamilyMembers.Add(member);
        var owner = UserAccount.Create(
            member.Id, googleSubject: $"g-{Guid.NewGuid()}", email: $"{Guid.NewGuid():N}@test.local",
            displayName: "Szülő", role: UserRole.Adult);
        seedDb.UserAccounts.Add(owner);
        await seedDb.SaveChangesAsync();
        _ownerId = owner.Id;
    }

    public async Task DisposeAsync()
    {
        await _dataSource.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    private FamilyOsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseNpgsql(_dataSource, npgsql =>
            {
                npgsql.MigrationsHistoryTable("__ef_migrations_history", "app");
                npgsql.UseVector();
            })
            .UseSnakeCaseNamingConvention()
            .Options;
        return new FamilyOsDbContext(options);
    }

    private static Document CreateDocument(Guid ownerId) => Document.Create(
        title: "Villanyszámla",
        originalFileName: "szamla.pdf",
        mimeType: "application/pdf",
        sizeBytes: 100,
        storagePath: $"/tmp/{Guid.NewGuid()}.pdf",
        sha256: Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
        sourceType: SourceType.Upload,
        origin: Origin.Manual,
        createdByUserAccountId: ownerId);

    private async Task<IServiceScopeFactory> BuildScopeFactoryAsync()
    {
        var services = new ServiceCollection();
        services.AddDbContext<FamilyOsDbContext>(opts => opts
            .UseNpgsql(_dataSource, npgsql =>
            {
                npgsql.MigrationsHistoryTable("__ef_migrations_history", "app");
                npgsql.UseVector();
            })
            .UseSnakeCaseNamingConvention());
        services.AddScoped<IAiProcessingJobRepository, AiProcessingJobRepository>();
        services.AddSingleton<IEmbedder, FakeEmbedder>();
        var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IServiceScopeFactory>();
    }

    [Fact]
    public async Task StartAsync_ChunkWithStaleEmbeddingModel_QueuesEmbedJobForReembedding()
    {
        Guid documentId;
        await using (var seedDb = CreateDbContext())
        {
            var document = CreateDocument(_ownerId);
            seedDb.Documents.Add(document);
            documentId = document.Id;

            var chunk = DocumentChunk.Create(document.Id, 0, "A villanyszámla összege 12000 Ft.");
            chunk.SetEmbedding(new Vector(FakeVector), StaleModel);
            seedDb.DocumentChunks.Add(chunk);

            await seedDb.SaveChangesAsync();
        }

        var scopeFactory = await BuildScopeFactoryAsync();
        var service = new EmbedBackfillService(scopeFactory, NullLogger<EmbedBackfillService>.Instance);
        await service.StartAsync(CancellationToken.None);

        await using var assertDb = CreateDbContext();
        var jobs = await assertDb.AiProcessingJobs
            .Where(j => j.TargetId == documentId && j.JobType == AiJobType.Embed)
            .ToListAsync();

        jobs.Should().ContainSingle();
    }

    [Fact]
    public async Task StartAsync_ChunkAlreadyOnCurrentModel_DoesNotQueueAnything()
    {
        Guid documentId;
        await using (var seedDb = CreateDbContext())
        {
            var document = CreateDocument(_ownerId);
            seedDb.Documents.Add(document);
            documentId = document.Id;

            var chunk = DocumentChunk.Create(document.Id, 0, "A villanyszámla összege 12000 Ft.");
            chunk.SetEmbedding(new Vector(FakeVector), CurrentModel);
            seedDb.DocumentChunks.Add(chunk);

            await seedDb.SaveChangesAsync();
        }

        var scopeFactory = await BuildScopeFactoryAsync();
        var service = new EmbedBackfillService(scopeFactory, NullLogger<EmbedBackfillService>.Instance);
        await service.StartAsync(CancellationToken.None);

        await using var assertDb = CreateDbContext();
        var jobs = await assertDb.AiProcessingJobs
            .Where(j => j.TargetId == documentId && j.JobType == AiJobType.Embed)
            .ToListAsync();

        jobs.Should().BeEmpty();
    }

    [Fact]
    public async Task StartAsync_TaskWithNoChunkAtAll_StillQueuesEmbedJob_AndPersistsIt()
    {
        Guid taskId;
        await using (var seedDb = CreateDbContext())
        {
            var task = FamilyTask.Create("Kutyaoltás lefoglalása", _ownerId);
            seedDb.Tasks.Add(task);
            taskId = task.Id;
            await seedDb.SaveChangesAsync();
        }

        var scopeFactory = await BuildScopeFactoryAsync();
        var service = new EmbedBackfillService(scopeFactory, NullLogger<EmbedBackfillService>.Instance);
        await service.StartAsync(CancellationToken.None);

        // Regression guard: confirms jobs queued by this service are actually persisted (not
        // just staged on a DbContext instance that gets thrown away with the scope) — read back
        // through a brand-new DbContext/connection, not the one the service used.
        await using var assertDb = CreateDbContext();
        var jobs = await assertDb.AiProcessingJobs
            .Where(j => j.TargetId == taskId && j.JobType == AiJobType.Embed)
            .ToListAsync();

        jobs.Should().ContainSingle();
    }
}
