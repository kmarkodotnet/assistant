using FamilyOs.Api.Auth;
using FamilyOs.Api.Endpoints;
using FamilyOs.Api.Middleware;
using FamilyOs.Api.Realtime;
using FamilyOs.Application;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Notifications;
using FamilyOs.Application.Search.Qa;
using FamilyOs.Infrastructure;
using FamilyOs.Infrastructure.Ai.DependencyInjection;
using FamilyOs.Infrastructure.Hangfire;
using FamilyOs.Infrastructure.Health;
using FamilyOs.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;
using System.Globalization;
using System.Reflection;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;

// Bootstrap logger (no IFormatProvider overload in CreateBootstrapLogger; use formatProvider in WriteTo)
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
    .CreateBootstrapLogger();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog((ctx, cfg) => cfg.ReadFrom.Configuration(ctx.Configuration));

// Services
builder.Services.AddApplication(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddFamilyOsAiServices(builder.Configuration);
builder.Services.AddAuthorization(opts => opts.AddFamilyOsPolicies());

// HttpClient for OllamaHealthCheck
builder.Services.AddHttpClient("ollama", client =>
{
    client.BaseAddress = new Uri(
        builder.Configuration["Ollama:BaseUrl"] ?? "http://ollama:11434");
    client.Timeout = TimeSpan.FromSeconds(5);
});

var connStr =
    builder.Configuration.GetConnectionString("DefaultConnection") is { Length: > 0 } cs
        ? cs
        : builder.Configuration.GetConnectionString("Default") ?? string.Empty;

var hcBuilder = builder.Services.AddHealthChecks()
    .AddCheck<OllamaHealthCheck>("ollama", HealthStatus.Degraded, tags: ["ready"]);

if (!string.IsNullOrWhiteSpace(connStr))
{
    hcBuilder.AddNpgSql(connStr, name: "postgres",
        failureStatus: HealthStatus.Unhealthy, tags: ["ready"]);
}

builder.Services.AddMemoryCache();

// Rate limiting (security-privacy.md §9.7): global 100 req/min/user (anon: per-IP), a
// stricter 10 req/min/user "ai" policy for the Ollama-backed search Command/Qa mode and
// the tool-calls endpoints. RateLimiting:Enabled=false lets integration tests opt out
// entirely instead of tuning window timing around test runs.
var rateLimitingEnabled = builder.Configuration.GetValue("RateLimiting:Enabled", true);
var globalPermitLimit = builder.Configuration.GetValue("RateLimiting:Global:PermitLimit", 100);
var aiPermitLimit = builder.Configuration.GetValue("RateLimiting:Ai:PermitLimit", 10);

static string RateLimitKey(HttpContext ctx) =>
    ctx.User.FindFirst("sub")?.Value
    ?? ctx.Connection.RemoteIpAddress?.ToString()
    ?? "unknown";

builder.Services.AddRateLimiter(options =>
{
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        rateLimitingEnabled
            ? RateLimitPartition.GetFixedWindowLimiter(RateLimitKey(ctx), _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = globalPermitLimit,
                Window = TimeSpan.FromMinutes(1),
            })
            : RateLimitPartition.GetNoLimiter(RateLimitKey(ctx)));

    options.AddPolicy("ai", ctx =>
        rateLimitingEnabled
            ? RateLimitPartition.GetFixedWindowLimiter(RateLimitKey(ctx), _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = aiPermitLimit,
                Window = TimeSpan.FromMinutes(1),
            })
            : RateLimitPartition.GetNoLimiter(RateLimitKey(ctx)));

    options.OnRejected = async (ctx, ct) =>
    {
        var retryAfterSeconds = 60;
        if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            retryAfterSeconds = (int)retryAfter.TotalSeconds;

        ctx.HttpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        ctx.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        ctx.HttpContext.Response.ContentType = "application/problem+json";

        var traceId = System.Diagnostics.Activity.Current?.Id ?? ctx.HttpContext.TraceIdentifier;
        var problem = new Dictionary<string, object?>
        {
            ["type"] = "https://family-os.local/errors/too-many-requests",
            ["title"] = "Túl sok kérés",
            ["status"] = StatusCodes.Status429TooManyRequests,
            ["detail"] = "Túl sok kérést küldött rövid idő alatt. Kérjük, próbálja újra később.",
            ["traceId"] = traceId,
        };
        await ctx.HttpContext.Response.WriteAsJsonAsync(problem, ct);
    };
});

builder.Services.AddSignalR();
builder.Services.AddSingleton<IProcessingProgressNotifier, SignalRProgressNotifier>();

// Override NullNotificationPusher with real SignalR implementation
builder.Services.AddScoped<IInAppNotificationPusher, SignalRNotificationPusher>();

// Streamed Q&A (07-llm-melyebb-integracio A2) — singleton like the other SignalR-backed
// publishers: IHubContext<T> is itself singleton, and PushChunkAsync/PushDoneAsync hold no
// per-request state.
builder.Services.AddSingleton<IQaStreamPublisher, SignalRQaStreamPublisher>();

builder.Services.ConfigureHttpJsonOptions(opts =>
    opts.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// BUG-11 (docs/qa/bugs-2026-12-28.md, REQ-ADMIN-06) — Hangfire dashboard storage only; the API
// does not run an AddHangfireServer() worker (that stays in FamilyOs.Workers), it only needs to
// read job/queue state from the SAME PostgreSQL-backed JobStorage for the dashboard UI.
builder.Services.AddFamilyOsHangfire(connStr);

var app = builder.Build();

// Run migrations and sync DB role passwords before accepting traffic
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<DbSeedRunner>().RunAsync();
}

// Trust X-Forwarded-Proto from nginx so the app knows it's behind HTTPS
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedFor
});

// Middleware pipeline (order critical)
app.UseMiddleware<ExceptionToProblemDetailsMiddleware>();
app.UseMiddleware<TraceIdEnrichmentMiddleware>();
app.UseAuthentication();
// Must run after auth: the partition key is the sub claim (falls back to IP if anonymous).
app.UseRateLimiter();
app.UseAuthorization();
// Must run after auth: the cache key is scoped to the authenticated user (sub claim).
app.UseMiddleware<IdempotencyMiddleware>();

// BUG-11 (docs/qa/bugs-2026-12-28.md, REQ-ADMIN-06) — must run after UseAuthentication so
// context.User is populated; the dashboard itself gates on it (see HangfireSetup).
app.UseFamilyOsHangfireDashboard();

// Health endpoints
app.MapHealthChecks("/healthz/live", new HealthCheckOptions
{
    Predicate = _ => false,
    ResponseWriter = (ctx, _) =>
    {
        ctx.Response.ContentType = "application/json";
        return ctx.Response.WriteAsync("{\"status\":\"live\"}");
    },
});
app.MapHealthChecks("/healthz/ready", new HealthCheckOptions
{
    Predicate = hc => hc.Tags.Contains("ready"),
});

// API endpoints
app.MapAuthEndpoints();
app.MapFamilyEndpoints();
app.MapUsersEndpoints();
app.MapDocumentEndpoints();
app.MapSearchEndpoints();
app.MapTasksEndpoints();
app.MapDeadlinesEndpoints();
app.MapSuggestionsEndpoints();
app.MapRemindersEndpoints();
app.MapNotificationsEndpoints();
app.MapNotesEndpoints();
app.MapTagsEndpoints();
app.MapTopicsEndpoints();
app.MapDashboardEndpoints();
app.MapAuditEndpoints();
app.MapAiJobsAdminEndpoints();
app.MapAiProvidersAdminEndpoints();
app.MapSourcesEndpoints();
app.MapSettingsEndpoints();
app.MapToolCallsEndpoints();

// SignalR hubs
app.MapHub<DocumentsHub>("/hubs/documents");
app.MapHub<NotificationsHub>("/hubs/notifications");
app.MapHub<QaStreamHub>("/hubs/qa-stream");

// System endpoints
app.MapGet("/api/v1/system/heartbeat",
    () => Results.Ok(new { ok = true, serverTimeUtc = DateTime.UtcNow }));

// GET /api/v1/system/version (code-review-teendok C-A3) — any authenticated role, no admin
// gate; the 09-es telepítő-terv update-check feature will consume this later.
app.MapGet("/api/v1/system/version", () =>
{
    var informationalVersion = Assembly.GetEntryAssembly()
        ?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
        ?.InformationalVersion;

    string? version = informationalVersion;
    string? commit = null;

    if (informationalVersion is not null)
    {
        var plusIndex = informationalVersion.IndexOf('+');
        if (plusIndex >= 0)
        {
            version = informationalVersion[..plusIndex];
            commit = informationalVersion[(plusIndex + 1)..];
        }
    }

    return Results.Ok(new { version, commit });
}).RequireAuthorization("RequireAuthenticated");

// Stable OpenAPI JSON route (code-review-teendok C-A8), admin-only in every environment —
// frontend gen:api points here. Swagger UI itself stays Development-only.
app.MapSwagger("/openapi/{documentName}.json").RequireAuthorization("RequireAdmin");

if (app.Environment.IsDevelopment())
{
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Family OS API v1"));
}

await app.RunAsync();

public partial class Program { }
