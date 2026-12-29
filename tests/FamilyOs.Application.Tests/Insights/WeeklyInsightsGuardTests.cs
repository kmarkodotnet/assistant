using FamilyOs.Application.Insights;

namespace FamilyOs.Application.Tests.Insights;

/// <summary>
/// 07-llm-melyebb-integracio C3 — HallucinationGuard-style validation: an insight is only kept
/// if EVERY one of its source IDs is in the whitelist actually given to the model, AND it has
/// at least one source ID ("MINDEN észrevétel forrás-ID-kkal").
/// </summary>
public sealed class WeeklyInsightsGuardTests
{
    private static readonly string[] CitableIds = ["doc-1", "deadline-1"];

    [Fact]
    public void Validate_AllSourceIdsCitable_KeepsInsight()
    {
        var insights = new[] { new WeeklyInsight("Szöveg", ["doc-1"], null) };

        var result = WeeklyInsightsGuard.Validate(insights, CitableIds);

        result.Should().ContainSingle();
    }

    [Fact]
    public void Validate_OneSourceIdNotCitable_DropsWholeInsight()
    {
        // Not a partial fix — one hallucinated ID drops the ENTIRE insight, even though
        // "doc-1" is otherwise valid.
        var insights = new[] { new WeeklyInsight("Szöveg", ["doc-1", "made-up-id"], null) };

        var result = WeeklyInsightsGuard.Validate(insights, CitableIds);

        result.Should().BeEmpty();
    }

    [Fact]
    public void Validate_NoSourceIds_DropsInsight()
    {
        // Zero source IDs is not "citable" either (card: "MINDEN észrevétel forrás-ID-kkal").
        var insights = new[] { new WeeklyInsight("Szöveg", [], null) };

        var result = WeeklyInsightsGuard.Validate(insights, CitableIds);

        result.Should().BeEmpty();
    }

    [Fact]
    public void Validate_MoreThanMaxInsights_CapsAtMax()
    {
        var insights = Enumerable.Range(0, 5)
            .Select(i => new WeeklyInsight($"Szöveg {i}", ["doc-1"], null))
            .ToArray();

        var result = WeeklyInsightsGuard.Validate(insights, CitableIds);

        result.Should().HaveCount(WeeklyInsightsGuard.MaxInsights);
    }

    [Fact]
    public void Validate_MixOfValidAndInvalid_OnlyValidSurvive()
    {
        var insights = new[]
        {
            new WeeklyInsight("Jó 1", ["doc-1"], null),
            new WeeklyInsight("Rossz", ["nem-letezik"], null),
            new WeeklyInsight("Jó 2", ["deadline-1"], "Állíts be emlékeztetőt"),
        };

        var result = WeeklyInsightsGuard.Validate(insights, CitableIds);

        result.Select(i => i.Text).Should().BeEquivalentTo(["Jó 1", "Jó 2"]);
    }
}
