using System.Text.Json;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Infrastructure.Ai.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;

namespace FamilyOs.Eval;

/// <summary>
/// 07-llm-melyebb-integracio A1 — the full 300-case query-condensation benchmark
/// (eval/datasets/followups.jsonl), built up over several rounds (see docs/backlog.md A1
/// section for the round-by-round history that produced prompt v5). Not previously wired into
/// an automated harness — those rounds were run ad hoc; this makes the SAME measurement
/// re-runnable against the current codebase (current prompt version, current model) instead of
/// only existing as historical eval/results/*.json snapshots.
/// </summary>
[Trait("Category", "Eval")]
public sealed class CondenseQuestionEvalTests(EvalFixture fixture) : IClassFixture<EvalFixture>
{
    private static readonly JsonSerializerOptions ResultJsonOptions = new() { WriteIndented = true };

    [Fact]
    public async Task RunFullCondensationEvaluation()
    {
        var cases = DatasetLoader.LoadFollowups();
        var condenser = new OllamaQuestionCondenser(fixture.ProviderFactory, NullLogger<OllamaQuestionCondenser>.Instance);

        var perCase = new List<object>();
        var categoryBreakdown = new Dictionary<string, (int Pass, int Total)>();
        var passed = 0;

        // "gate" category cases (e.g. "ho-08") test QaHandler.ShouldCondense's OWN heuristic —
        // whether condensation should be invoked at all — not the condenser's rewrite quality.
        // They carry expectedConcepts:null by design (see the dataset's own "note" field) and
        // are out of scope for this rewrite-quality measurement.
        var scoredCases = cases.Where(c => c.ExpectedConcepts is not null).ToList();

        foreach (var c in scoredCases)
        {
            var conversation = c.Conversation
                .Select(t => new ConversationTurn(t.Question, t.AnswerSummary, []))
                .ToArray();

            var rewritten = await condenser.CondenseAsync(c.FollowUp, conversation);

            var ok = c.ExpectedConcepts!.All(group => group.Any(kw => Metrics.ContainsKeyword(rewritten, kw)));
            if (ok) passed++;

            var (prevPass, prevTotal) = categoryBreakdown.GetValueOrDefault(c.Category, (0, 0));
            categoryBreakdown[c.Category] = (prevPass + (ok ? 1 : 0), prevTotal + 1);

            perCase.Add(new
            {
                id = c.Id,
                category = c.Category,
                followUp = c.FollowUp,
                rewritten,
                passed = ok,
            });
        }

        var result = new
        {
            date = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            gitSha = Environment.GetEnvironmentVariable("EVAL_GIT_SHA") ?? "unknown",
            model = fixture.ModelName,
            card = "07-llm-melyebb-integracio A1 — full 300-case followups.jsonl re-run against current codebase (prompt v5)",
            datasetTotal = cases.Count,
            scoredTotal = scoredCases.Count,
            passed,
            passRate = scoredCases.Count == 0 ? 0.0 : (double)passed / scoredCases.Count,
            categoryBreakdown = categoryBreakdown.ToDictionary(
                kv => kv.Key,
                kv => new { pass = kv.Value.Pass, total = kv.Value.Total }),
            cases = perCase,
        };

        var resultsDir = Path.Combine(AppContext.BaseDirectory, "eval", "results");
        Directory.CreateDirectory(resultsDir);
        var resultPath = Path.Combine(resultsDir, $"a1-condense-question-full300-{result.date}.json");
        await File.WriteAllTextAsync(resultPath, JsonSerializer.Serialize(result, ResultJsonOptions));

        // Measurement tool, not a pass/fail gate (ADR-0014 policy, same as EvalRunnerTests) —
        // only assert the run actually completed and produced a results file.
        cases.Should().HaveCount(300);
        File.Exists(resultPath).Should().BeTrue();
    }
}
