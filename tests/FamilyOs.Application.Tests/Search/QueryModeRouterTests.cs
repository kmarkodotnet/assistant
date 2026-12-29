using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Common.Options;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Application.Search.Handlers;
using FamilyOs.Application.Tests.Common;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FamilyOs.Application.Tests.Search;

public sealed class QueryModeRouterTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static QueryModeRouter BuildRouter(IAiProvider aiProvider, IFamilyOsDbContext? db = null)
    {
        var auditLogger = Substitute.For<IAuditLogger>();
        var plannerOptions = Options.Create(new QueryPlannerOptions { Enabled = true });
        var planner = new QueryPlanner(aiProvider, plannerOptions, auditLogger);
        var resolver = new QueryPlanFilterResolver(db ?? Substitute.For<IFamilyOsDbContext>());
        var appOptions = Options.Create(new AppOptions { TimeZone = "Europe/Budapest" });
        return new QueryModeRouter(planner, resolver, appOptions);
    }

    [Fact]
    public async Task ClassifyModeAsync_HighConfidenceHeuristic_NeverCallsPlanner()
    {
        // "Mutasd az összes dokumentumot" is a confident Filter match (IntentClassifier.Classify
        // returns 0.8) — B1's core acceptance criterion: at high confidence, no LLM call.
        var provider = new SequencedAiProvider("""{"intent":"qa","confidence":0.9}""");
        var router = BuildRouter(provider);
        var req = new SearchRequest { Query = "Mutasd az összes dokumentumot" };

        var (mode, resultReq) = await router.ClassifyModeAsync(req, UserId, default);

        Assert.Equal(SearchMode.Filter, mode);
        Assert.Same(req, resultReq);
        Assert.Equal(0, provider.CallCount);
    }

    [Fact]
    public async Task ClassifyModeAsync_LowConfidenceHeuristic_ConsultsPlanner_UsesPlanIntentAndRewrittenQuery()
    {
        var provider = new SequencedAiProvider("""
            {"intent":"lookup","rewrittenQuery":"mikor jár le a Ford biztosítása","confidence":0.9}
            """);
        var router = BuildRouter(provider);
        var req = new SearchRequest { Query = "és a Fordé?" }; // short → low heuristic confidence

        var (mode, resultReq) = await router.ClassifyModeAsync(req, UserId, default);

        Assert.Equal(SearchMode.Text, mode);
        Assert.Equal("mikor jár le a Ford biztosítása", resultReq.Query);
        Assert.Equal(1, provider.CallCount);
    }

    [Fact]
    public async Task ClassifyModeAsync_LowConfidenceHeuristic_PlannerFails_FallsBackToHeuristicRouting()
    {
        var provider = new SequencedAiProvider("teljesen érthetetlen", "még mindig érthetetlen");
        var router = BuildRouter(provider);
        var req = new SearchRequest { Query = "és a Fordé?" };

        var (mode, resultReq) = await router.ClassifyModeAsync(req, UserId, default);

        // Heuristic on this short/unrecognized query falls through to its low-confidence
        // default (Find → Semantic) — the search never breaks because the planner failed.
        Assert.Equal(SearchMode.Semantic, mode);
        Assert.Same(req, resultReq);
        Assert.Equal(2, provider.CallCount);
    }

    [Fact]
    public async Task ClassifyModeAsync_FilterIntentWithFilters_AppliesResolvedFilters()
    {
        var provider = new SequencedAiProvider("""
            {"intent":"filter","filters":{"dateRange":{"from":"2026-01-01","to":"2026-06-30"}},"confidence":0.9}
            """);
        var router = BuildRouter(provider);
        var req = new SearchRequest { Query = "kellene infó erről a témáról" }; // low confidence (no heuristic keyword hits)

        var (mode, resultReq) = await router.ClassifyModeAsync(req, UserId, default);

        Assert.Equal(SearchMode.Filter, mode);
        Assert.Equal(new DateOnly(2026, 1, 1), resultReq.From);
        Assert.Equal(new DateOnly(2026, 6, 30), resultReq.To);
    }
}
