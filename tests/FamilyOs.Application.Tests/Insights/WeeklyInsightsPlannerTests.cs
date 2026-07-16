using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Insights;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Enums;
using NSubstitute;

namespace FamilyOs.Application.Tests.Insights;

public sealed class WeeklyInsightsPlannerTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid DocId = Guid.NewGuid();

    private static WeeklyInsightsInputData BuildInput() => new(
        [new WeeklyInsightDocumentItem(DocId, "Villanyszámla", DateTime.UtcNow)], [], null);

    private static WeeklyInsightsPlanner BuildPlanner(IAiProvider provider, out IAuditLogger auditLogger)
    {
        auditLogger = Substitute.For<IAuditLogger>();
        return new WeeklyInsightsPlanner(provider, auditLogger);
    }

    [Fact]
    public async Task PlanAsync_ValidResponseFirstTry_ReturnsCitedInsight()
    {
        var provider = new SequencedAiProvider($$"""
            {"insights":[{"text":"Egy új dokumentumot töltöttél fel.","sourceIds":["{{DocId}}"],"suggestedCommand":null}]}
            """);
        var planner = BuildPlanner(provider, out _);

        var result = await planner.PlanAsync(BuildInput(), UserId, default);

        result.Should().ContainSingle();
        result[0].Text.Should().Be("Egy új dokumentumot töltöttél fel.");
        provider.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task PlanAsync_InsightCitesUnknownId_DropsIt()
    {
        var provider = new SequencedAiProvider(
            """{"insights":[{"text":"Kitalált dolog.","sourceIds":["nem-letezo-id"],"suggestedCommand":null}]}""");
        var planner = BuildPlanner(provider, out _);

        var result = await planner.PlanAsync(BuildInput(), UserId, default);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task PlanAsync_BadJsonThenValid_RetriesOnceAndSucceeds()
    {
        var provider = new SequencedAiProvider(
            "ez nem JSON",
            $$"""{"insights":[{"text":"Rendben.","sourceIds":["{{DocId}}"],"suggestedCommand":null}]}""");
        var planner = BuildPlanner(provider, out _);

        var result = await planner.PlanAsync(BuildInput(), UserId, default);

        result.Should().ContainSingle();
        provider.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task PlanAsync_BadJsonBothTimes_ReturnsEmptyAndLogsAiCallFailure()
    {
        var provider = new SequencedAiProvider("érthetetlen", "még mindig érthetetlen");
        var planner = BuildPlanner(provider, out var auditLogger);

        var result = await planner.PlanAsync(BuildInput(), UserId, default);

        result.Should().BeEmpty();
        provider.CallCount.Should().Be(2);
        await auditLogger.Received(1).LogAsync(
            AuditAction.AiCall, UserId, "WeeklyInsightsPlanner",
            Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PlanAsync_EmptyInsightsArray_ReturnsEmptyWithoutError()
    {
        var provider = new SequencedAiProvider("""{"insights":[]}""");
        var planner = BuildPlanner(provider, out _);

        var result = await planner.PlanAsync(BuildInput(), UserId, default);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task PlanAsync_MoreThanThreeCitedInsights_CapsAtThree()
    {
        var provider = new SequencedAiProvider($$"""
            {"insights":[
                {"text":"1","sourceIds":["{{DocId}}"],"suggestedCommand":null},
                {"text":"2","sourceIds":["{{DocId}}"],"suggestedCommand":null},
                {"text":"3","sourceIds":["{{DocId}}"],"suggestedCommand":null},
                {"text":"4","sourceIds":["{{DocId}}"],"suggestedCommand":null}
            ]}
            """);
        var planner = BuildPlanner(provider, out _);

        var result = await planner.PlanAsync(BuildInput(), UserId, default);

        result.Should().HaveCount(3);
    }

    [Fact]
    public async Task PlanAsync_SuggestedCommandPresent_IsPassedThrough()
    {
        var provider = new SequencedAiProvider($$"""
            {"insights":[{"text":"Közeleg a határidő.","sourceIds":["{{DocId}}"],"suggestedCommand":"Állíts be emlékeztetőt"}]}
            """);
        var planner = BuildPlanner(provider, out _);

        var result = await planner.PlanAsync(BuildInput(), UserId, default);

        result[0].SuggestedCommand.Should().Be("Állíts be emlékeztetőt");
    }
}
