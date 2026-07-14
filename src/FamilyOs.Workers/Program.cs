using FamilyOs.Application.Common.Ai;
using FamilyOs.Infrastructure;
using FamilyOs.Infrastructure.Ai.DependencyInjection;
using FamilyOs.Infrastructure.Hangfire;
using FamilyOs.Infrastructure.Persistence.Repositories;
using FamilyOs.Workers.Services;
using Hangfire;

var builder = Host.CreateDefaultBuilder(args)
    .ConfigureServices((ctx, services) =>
    {
        // Core infrastructure (DB, auth, storage, audit, etc.)
        services.AddInfrastructure(ctx.Configuration);

        // AI services (Ollama, Tesseract, extractors, language detector, content analyzers)
        services.AddFamilyOsAiServices(ctx.Configuration);

        // Hangfire with PostgreSQL storage
        var connStr =
            ctx.Configuration.GetConnectionString("DefaultConnection") is { Length: > 0 } cs
                ? cs
                : ctx.Configuration.GetConnectionString("Default")
                    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

        services.AddFamilyOsHangfire(connStr);

        // Two Hangfire servers on separate queues (06-ai-minoseg-vegrehajtasi-terv F7): the
        // default queue keeps its original WorkerCount=4 for any future non-AI job (currently
        // none exist — AiJobScheduler is the only BackgroundJob.Enqueue call site in the repo,
        // and it always targets AiJobExecutor, which is [Queue("ai")]-tagged). The "ai" queue's
        // worker count is configurable and deliberately small — Ollama itself is the real
        // bottleneck (see OllamaConcurrencyGate/MaxConcurrentRequests), so extra Hangfire workers
        // beyond that would just queue up waiting on the semaphore instead of doing useful work.
        services.AddHangfireServer(opts =>
        {
            opts.ServerName = "default-queue";
            opts.Queues = ["default"];
            opts.WorkerCount = 4;
        });

        var aiQueueWorkerCount = ctx.Configuration.GetValue("Hangfire:AiQueueWorkerCount", 2);
        services.AddHangfireServer(opts =>
        {
            opts.ServerName = "ai-queue";
            opts.Queues = ["ai"];
            opts.WorkerCount = aiQueueWorkerCount;
        });

        // AI job runners (scoped — one per job execution)
        services.AddScoped<ExtractTextJobRunner>();
        services.AddScoped<DetectLanguageJobRunner>();
        services.AddScoped<SummarizeJobRunner>();
        services.AddScoped<ClassifyJobRunner>();
        services.AddScoped<ExtractDeadlinesJobRunner>();
        services.AddScoped<ExtractTasksJobRunner>();
        services.AddScoped<ExtractFacetJobRunner>();
        services.AddScoped<EmbedJobRunner>();
        services.AddScoped<ClassifyEmailJobRunner>();
        services.AddScoped<PipelineOrchestrator>();

        // AiJobExecutor is transient — Hangfire resolves it per invocation
        services.AddTransient<AiJobExecutor>();

        // Scheduler background service
        services.AddHostedService<AiJobScheduler>();
        services.AddHostedService<EmbedBackfillService>();

        // Reminder engine background services
        services.Configure<ReminderOptions>(ctx.Configuration.GetSection("Reminders"));
        services.AddHostedService<DueReminderDispatcher>();
        services.AddHostedService<EscalationScheduler>();
        services.AddHostedService<NotificationFeedRetentionJob>();

        // Proactive daily/weekly digest (docs/contracts/daily-digest-contract.md, ADR-0011)
        services.Configure<DailyDigestOptions>(ctx.Configuration.GetSection("DailyDigest"));
        services.AddHostedService<DailyDigestJob>();
    });

var host = builder.Build();
await host.RunAsync();
