using FamilyOs.Application.Insights;
using FamilyOs.Domain.Enums;

namespace FamilyOs.Application.Tests.Insights;

public sealed class WeeklyInsightsPromptBuilderTests
{
    [Fact]
    public void BuildUserPrompt_IncludesDocumentIdsAndTitles()
    {
        var docId = Guid.NewGuid();
        var input = new WeeklyInsightsInputData(
            [new WeeklyInsightDocumentItem(docId, "Villanyszámla", new DateTime(2026, 7, 10, 0, 0, 0, DateTimeKind.Utc))],
            [],
            null);

        var prompt = WeeklyInsightsPromptBuilder.BuildUserPrompt(input);

        prompt.Should().Contain(docId.ToString());
        prompt.Should().Contain("Villanyszámla");
    }

    [Fact]
    public void BuildUserPrompt_IncludesDeadlineIdsAndCategory()
    {
        var deadlineId = Guid.NewGuid();
        var input = new WeeklyInsightsInputData(
            [],
            [new WeeklyInsightDeadlineItem(deadlineId, "Gépjármű biztosítás", new DateTime(2026, 7, 20, 0, 0, 0, DateTimeKind.Utc), DeadlineCategory.Insurance)],
            null);

        var prompt = WeeklyInsightsPromptBuilder.BuildUserPrompt(input);

        prompt.Should().Contain(deadlineId.ToString());
        prompt.Should().Contain("Gépjármű biztosítás");
        prompt.Should().Contain("Insurance");
    }

    [Fact]
    public void BuildUserPrompt_IncludesFinancialSummaryTotalAndRecordIds()
    {
        var recordId = Guid.NewGuid();
        var input = new WeeklyInsightsInputData(
            [], [],
            new WeeklyInsightFinancialSummary(15000m, "HUF", 2, [recordId]));

        var prompt = WeeklyInsightsPromptBuilder.BuildUserPrompt(input);

        prompt.Should().Contain("HUF");
        prompt.Should().Contain(recordId.ToString());
    }

    [Fact]
    public void BuildUserPrompt_EmptyInput_StatesNothingHappenedThisWeek()
    {
        var input = new WeeklyInsightsInputData([], [], null);

        var prompt = WeeklyInsightsPromptBuilder.BuildUserPrompt(input);

        input.IsEmpty.Should().BeTrue();
        prompt.Should().Contain("nem történt");
    }

    [Fact]
    public void BuildSystemPrompt_RequiresSourceIdsAndCapsAtThree()
    {
        var prompt = WeeklyInsightsPromptBuilder.BuildSystemPrompt();

        prompt.Should().Contain("LEGFELJEBB 3");
        prompt.Should().Contain("sourceIds");
    }
}
