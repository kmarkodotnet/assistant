using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Common.Options;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Enums;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FamilyOs.Application.Tests.Ai;

public sealed class QueryPlannerTests
{
    private static readonly DateTime NowUtc = new(2026, 7, 16, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid UserId = Guid.NewGuid();

    private static QueryPlanner BuildPlanner(
        IAiProvider aiProvider, out IAuditLogger auditLogger, bool enabled = true)
    {
        auditLogger = Substitute.For<IAuditLogger>();
        var options = Options.Create(new QueryPlannerOptions { Enabled = enabled });
        return new QueryPlanner(aiProvider, options, auditLogger);
    }

    [Fact]
    public async Task PlanAsync_Disabled_ReturnsNullWithoutCallingProvider()
    {
        var provider = new SequencedAiProvider("""{"intent":"qa","confidence":0.9}""");
        var planner = BuildPlanner(provider, out _, enabled: false);

        var result = await planner.PlanAsync("bármi", UserId, NowUtc, "Europe/Budapest", default);

        Assert.Null(result);
        Assert.Equal(0, provider.CallCount);
    }

    [Fact]
    public async Task PlanAsync_ValidFilterIntentFirstTry_ParsesFiltersAndRewrittenQuery()
    {
        var provider = new SequencedAiProvider("""
            {"intent":"filter","filters":{"topics":["jármű"],"familyMember":"Peti","dateRange":{"from":"2026-01-01","to":"2026-06-30"},"docKinds":["szamla"]},"rewrittenQuery":"gépjármű biztosítás díj","confidence":0.9}
            """);
        var planner = BuildPlanner(provider, out _);

        var result = await planner.PlanAsync("mutasd Peti autós számláit idén első félévben", UserId, NowUtc, "Europe/Budapest", default);

        Assert.NotNull(result);
        Assert.Equal(QueryPlanIntent.Filter, result!.Intent);
        Assert.Equal(0.9, result.Confidence);
        Assert.Equal("gépjármű biztosítás díj", result.RewrittenQuery);
        Assert.NotNull(result.Filters);
        Assert.Equal(["jármű"], result.Filters!.Topics!);
        Assert.Equal("Peti", result.Filters.FamilyMember);
        Assert.Equal(new DateOnly(2026, 1, 1), result.Filters.DateRange!.From);
        Assert.Equal(new DateOnly(2026, 6, 30), result.Filters.DateRange.To);
        Assert.Equal(["szamla"], result.Filters.DocKinds!);
        Assert.Equal(1, provider.CallCount);
    }

    [Fact]
    public async Task PlanAsync_ValidQaIntentWithoutFilters_FiltersIsNull()
    {
        var provider = new SequencedAiProvider("""{"intent":"qa","confidence":0.6}""");
        var planner = BuildPlanner(provider, out _);

        var result = await planner.PlanAsync("mesélj a biztosításokról", UserId, NowUtc, "Europe/Budapest", default);

        Assert.NotNull(result);
        Assert.Equal(QueryPlanIntent.Qa, result!.Intent);
        Assert.Null(result.Filters);
        Assert.Null(result.RewrittenQuery);
    }

    [Fact]
    public async Task PlanAsync_BadJsonThenValid_RetriesOnceAndSucceeds()
    {
        var provider = new SequencedAiProvider(
            "ez nem JSON, csak sima szöveg",
            """{"intent":"lookup","confidence":0.8}""");
        var planner = BuildPlanner(provider, out _);

        var result = await planner.PlanAsync("mikor jár le?", UserId, NowUtc, "Europe/Budapest", default);

        Assert.NotNull(result);
        Assert.Equal(QueryPlanIntent.Lookup, result!.Intent);
        Assert.Equal(2, provider.CallCount);
    }

    [Fact]
    public async Task PlanAsync_BadJsonBothTimes_ReturnsNull_AndLogsAiCallFailure()
    {
        var provider = new SequencedAiProvider("teljesen érthetetlen kimenet", "még mindig érthetetlen");
        var planner = BuildPlanner(provider, out var auditLogger);

        var result = await planner.PlanAsync("valami furcsa üzenet", UserId, NowUtc, "Europe/Budapest", default);

        Assert.Null(result);
        Assert.Equal(2, provider.CallCount);

        await auditLogger.Received(1).LogAsync(
            AuditAction.AiCall, UserId, "QueryPlanner",
            Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PlanAsync_UnknownIntentValue_TreatedAsParseFailure_RetriesThenReturnsNull()
    {
        var provider = new SequencedAiProvider("""{"intent":"delete_everything","confidence":0.9}""");
        var planner = BuildPlanner(provider, out _);

        var result = await planner.PlanAsync("valami", UserId, NowUtc, "Europe/Budapest", default);

        Assert.Null(result);
        Assert.Equal(2, provider.CallCount); // corrective retry attempted
    }

    private sealed class ThrowingAiProvider : IAiProvider
    {
        public string ProviderName => "throwing-test-stub";
        public AiCapabilities Capabilities => AiCapabilities.JsonMode;
        public int CallCount { get; private set; }

        public Task<AiCompletion> CompleteAsync(AiPrompt prompt, CancellationToken ct = default)
        {
            CallCount++;
            throw new AiProviderUnavailableException("Ollama offline");
        }
    }

    [Fact]
    public async Task PlanAsync_ProviderUnavailable_ReturnsNull_AndLogsFailure()
    {
        var provider = new ThrowingAiProvider();
        var planner = BuildPlanner(provider, out var auditLogger);

        var result = await planner.PlanAsync("valami", UserId, NowUtc, "Europe/Budapest", default);

        Assert.Null(result);
        Assert.Equal(2, provider.CallCount); // both the first attempt and the corrective retry hit the provider

        await auditLogger.Received(1).LogAsync(
            AuditAction.AiCall, UserId, "QueryPlanner",
            Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }
}
