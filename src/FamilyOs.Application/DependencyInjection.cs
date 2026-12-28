using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Auth;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Ai.ReadOnlyTools;
using FamilyOs.Application.Ai.Tools;
using FamilyOs.Application.Auth;
using FamilyOs.Application.Auth.Options;
using FamilyOs.Application.Common.Ai;
using FamilyOs.Application.Common.Behaviors;
using FamilyOs.Application.Common.Options;
using FamilyOs.Application.Search.Handlers;
using FluentValidation;
using Mapster;
using MapsterMapper;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace FamilyOs.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<AuthOptions>(configuration.GetSection("Auth"));
        services.Configure<TestLoginOptions>(configuration.GetSection(TestLoginOptions.Section));
        services.Configure<AppOptions>(configuration.GetSection("App"));
        services.Configure<LoginThrottleOptions>(configuration.GetSection("RateLimiting:Login"));
        services.Configure<QueryPlannerOptions>(configuration.GetSection(QueryPlannerOptions.Section));
        services.Configure<Search.AiMultiQueryOptions>(configuration.GetSection(Search.AiMultiQueryOptions.Section));
        services.Configure<AiAgentOptions>(configuration.GetSection(AiAgentOptions.Section));
        services.Configure<Insights.WeeklyInsightsOptions>(configuration.GetSection(Insights.WeeklyInsightsOptions.Section));
        services.AddSingleton(BuildToolCallTokenOptions(configuration));
        var assembly = Assembly.GetExecutingAssembly();

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(AuditBehavior<,>));
        });

        services.AddValidatorsFromAssembly(assembly);

        var config = TypeAdapterConfig.GlobalSettings;
        config.Scan(assembly);
        services.AddSingleton(config);
        services.AddScoped<IMapper, ServiceMapper>();

        // Search sub-handlers (not MediatR, registered as scoped services)
        services.AddScoped<FilterSearchHandler>();
        services.AddScoped<FtsSearchHandler>();
        services.AddScoped<SemanticSearchHandler>();
        services.AddScoped<HybridSearchHandler>();
        services.AddScoped<AggregateSearchHandler>();
        services.AddScoped<QaHandler>();
        services.AddScoped<CommandHandler>();
        services.AddScoped<AgentSearchHandler>();

        // Two-stage query router (07-llm-melyebb-integracio B1) — LLM fallback for
        // low-confidence heuristic classifications.
        services.AddScoped<QueryPlanner>();
        services.AddScoped<QueryPlanFilterResolver>();
        services.AddScoped<QueryModeRouter>();

        // Multi-query expansion (07-llm-melyebb-integracio B2) — default OFF (Ai:Search:MultiQuery:Enabled).
        services.AddScoped<QueryExpander>();

        // Tool-calling (CR260710-07 / ADR-0011) — whitelisted tools + planner + token service.
        services.AddScoped<ITool, CreateReminderTool>();
        services.AddScoped<ITool, AssignDocumentTool>();
        services.AddScoped<ITool, AddDocumentTagTool>();
        services.AddScoped<IToolRegistry, ToolRegistry>();
        services.AddScoped<IToolCallTokenService, ToolCallTokenService>();
        services.AddScoped<ToolCallPlanner>();

        // Read-only tool-calling ("kutató asszisztens", 07-llm-melyebb-integracio C1) — a
        // SEPARATE registry/DI collection from the write ITool space above; a class registered
        // here is never visible to IToolRegistry (and vice versa), which is how the card's
        // "két tool-tér" requirement is enforced at the DI/type level, not just by convention.
        services.AddScoped<IReadOnlyTool, SearchDocumentsTool>();
        services.AddScoped<IReadOnlyTool, GetDocumentSummaryTool>();
        services.AddScoped<IReadOnlyTool, ListDeadlinesTool>();
        services.AddScoped<IReadOnlyTool, ListTasksTool>();
        services.AddScoped<IReadOnlyTool, AggregateFinancialTool>();
        services.AddScoped<IReadOnlyToolRegistry, ReadOnlyToolRegistry>();

        // Proactive weekly insights (07-llm-melyebb-integracio C3) — default OFF
        // (Ai:Insights:Enabled); the Hangfire recurring job itself lives in FamilyOs.Workers.
        services.AddScoped<Insights.WeeklyInsightsDataGatherer>();
        services.AddScoped<Insights.WeeklyInsightsPlanner>();

        // In-process replay guard for /tool-calls/confirm (code review finding on c43dd87) —
        // singleton lifetime is required since the whole point is to remember jtis across
        // requests within the token's TTL window.
        services.AddSingleton<IToolCallReplayGuard, ToolCallReplayGuard>();

        // Failed-login throttle (security-privacy.md §3.4) — singleton for the same reason:
        // state must persist across requests within the lockout window.
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IFailedLoginThrottle, FailedLoginThrottle>();

        return services;
    }

    // ADR-0011 D1: FEATURE_NL_COMMANDS / TOOLCALL_SIGNING_KEY / TOOLCALL_PROPOSAL_TTL_SECONDS
    // are flat env vars (no "Section:" nesting), so they're read directly here — at service
    // registration time — rather than bound via services.Configure<T>(section). This also
    // gives true fail-fast behavior: an invalid setup throws before the host finishes building,
    // not lazily on first request.
    private static ToolCallTokenOptions BuildToolCallTokenOptions(IConfiguration configuration)
    {
        var featureEnabled = configuration.GetValue<bool>("FEATURE_NL_COMMANDS");
        var signingKey = configuration["TOOLCALL_SIGNING_KEY"];
        var ttlSeconds = configuration.GetValue<int?>("TOOLCALL_PROPOSAL_TTL_SECONDS") ?? 600;

        if (featureEnabled && string.IsNullOrWhiteSpace(signingKey))
            throw new InvalidOperationException(
                "TOOLCALL_SIGNING_KEY is required when FEATURE_NL_COMMANDS=true.");

        return new ToolCallTokenOptions
        {
            FeatureEnabled = featureEnabled,
            SigningKey = signingKey,
            TtlSeconds = ttlSeconds,
        };
    }
}
