using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Ai;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using FamilyOs.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FamilyOs.Workers.Services;

/// <summary>
/// Runs once at startup. Creates Embed jobs for tasks and deadlines that have no chunk yet
/// (entities created before the embedding infrastructure was deployed), AND re-queues Embed jobs
/// for any chunk still stamped with an old <see cref="IEmbedder.ModelName"/> — e.g. rows embedded
/// before the F5 task-prefix scheme bumped the vector-space id. EmbedJobRunner finds the existing
/// chunk row by index and overwrites embedding + model in place, so re-running it is safe.
/// Known, accepted side effect (06-ai-minoseg-vegrehajtasi-terv F5): until an entity's re-embed
/// job completes, its content is invisible to semantic search (embedding_model mismatch) — FTS
/// still covers it in the meantime.
/// </summary>
public sealed class EmbedBackfillService : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmbedBackfillService> _logger;

    private static readonly Action<ILogger, int, int, Exception?> LogBackfill =
        LoggerMessage.Define<int, int>(LogLevel.Information, new EventId(1, nameof(LogBackfill)),
            "EmbedBackfill: queued {Tasks} task(s) and {Deadlines} deadline(s) for embedding.");

    private static readonly Action<ILogger, int, string, string, Exception?> LogReembed =
        LoggerMessage.Define<int, string, string>(LogLevel.Information, new EventId(2, nameof(LogReembed)),
            "EmbedBackfill: queued {Count} entit{Suffix} for re-embedding into vector space {Model}.");

    public EmbedBackfillService(IServiceScopeFactory scopeFactory, ILogger<EmbedBackfillService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var jobRepo = scope.ServiceProvider.GetRequiredService<IAiProcessingJobRepository>();
        var embedder = scope.ServiceProvider.GetRequiredService<IEmbedder>();

        var tasksWithoutChunks = await db.Tasks
            .Where(t => t.DeletedUtc == null && !db.TaskChunks.Any(c => c.TaskId == t.Id))
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);

        var deadlinesWithoutChunks = await db.Deadlines
            .Where(d => d.DeletedUtc == null && !db.DeadlineChunks.Any(c => c.DeadlineId == d.Id))
            .Select(d => d.Id)
            .ToListAsync(cancellationToken);

        foreach (var taskId in tasksWithoutChunks)
            await jobRepo.AddAsync(AiProcessingJob.CreateForTask(AiJobType.Embed, taskId), cancellationToken);

        foreach (var deadlineId in deadlinesWithoutChunks)
            await jobRepo.AddAsync(AiProcessingJob.CreateForDeadline(AiJobType.Embed, deadlineId), cancellationToken);

        LogBackfill(_logger, tasksWithoutChunks.Count, deadlinesWithoutChunks.Count, null);

        await ReembedStaleModelAsync(db, jobRepo, embedder.ModelName, cancellationToken);

        // jobRepo.AddAsync only stages entities on this scope's shared DbContext (Scoped
        // lifetime, same instance as `db`) — nothing else in this hosted service's lifecycle
        // ever flushes it. Pre-existing gap: without this, every job queued above (including
        // the original tasks/deadlines-without-chunks backfill) was silently discarded when the
        // scope disposed, and no Embed job was ever actually created.
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task ReembedStaleModelAsync(
        FamilyOsDbContext db, IAiProcessingJobRepository jobRepo, string currentModel, CancellationToken ct)
    {
        var staleDocumentIds = await db.DocumentChunks
            .Where(c => c.EmbeddingModel != string.Empty && c.EmbeddingModel != currentModel)
            .Select(c => c.DocumentId)
            .Distinct()
            .ToListAsync(ct);

        var staleNoteIds = await db.NoteChunks
            .Where(c => c.EmbeddingModel != string.Empty && c.EmbeddingModel != currentModel)
            .Select(c => c.NoteId)
            .Distinct()
            .ToListAsync(ct);

        var staleTaskIds = await db.TaskChunks
            .Where(c => c.EmbeddingModel != string.Empty && c.EmbeddingModel != currentModel)
            .Select(c => c.TaskId)
            .Distinct()
            .ToListAsync(ct);

        var staleDeadlineIds = await db.DeadlineChunks
            .Where(c => c.EmbeddingModel != string.Empty && c.EmbeddingModel != currentModel)
            .Select(c => c.DeadlineId)
            .Distinct()
            .ToListAsync(ct);

        foreach (var documentId in staleDocumentIds)
            await jobRepo.AddAsync(AiProcessingJob.Create(AiJobType.Embed, documentId), ct);

        foreach (var noteId in staleNoteIds)
            await jobRepo.AddAsync(AiProcessingJob.CreateForNote(AiJobType.Embed, noteId), ct);

        foreach (var taskId in staleTaskIds)
            await jobRepo.AddAsync(AiProcessingJob.CreateForTask(AiJobType.Embed, taskId), ct);

        foreach (var deadlineId in staleDeadlineIds)
            await jobRepo.AddAsync(AiProcessingJob.CreateForDeadline(AiJobType.Embed, deadlineId), ct);

        var totalStale = staleDocumentIds.Count + staleNoteIds.Count + staleTaskIds.Count + staleDeadlineIds.Count;
        if (totalStale > 0)
            LogReembed(_logger, totalStale, totalStale == 1 ? "y" : "ies", currentModel, null);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
