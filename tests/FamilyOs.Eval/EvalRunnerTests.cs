using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Common.Options;
using FamilyOs.Domain.Enums;
using FamilyOs.Application.Search.Intent;
using FamilyOs.Application.Search.Rrf;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FamilyOs.Eval;

/// <summary>
/// F2 (06-ai-minoseg-vegrehajtasi-terv) eval harness. Excluded from `make test`/CI by the
/// "Eval" trait — run explicitly via `make eval`. Requires a reachable, seeded local Ollama.
/// This is a MEASUREMENT tool, not a pass/fail gate: it asserts the run completed and produced a
/// results file, never asserts on the metric VALUES themselves (see eval/thresholds.json for the
/// human-reviewed gate policy — ADR-0014).
/// </summary>
[Trait("Category", "Eval")]
public sealed class EvalRunnerTests(EvalFixture fixture) : IClassFixture<EvalFixture>
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly JsonSerializerOptions ResultJsonOptions = new() { WriteIndented = true };

    [Fact]
    public async Task RunFullEvaluation()
    {
        var documents = DatasetLoader.LoadDocuments();
        var emails = DatasetLoader.LoadEmails();
        var questions = DatasetLoader.LoadQuestions();
        var intents = DatasetLoader.LoadIntents();

        var classifyMetric = await EvaluateClassifyAsync(documents);
        var deadlinesMetric = await EvaluateDeadlinesAsync(documents);
        var summarizeMetric = await EvaluateSummarizeAsync(documents);
        var emailMetric = await EvaluateEmailClassificationAsync(emails);
        var intentMetric = EvaluateIntentClassifier(intents);
        var queryPlannerMetric = await EvaluateQueryPlannerAsync(intents);
        var (retrievalMetric, qaMetric) = await EvaluateRetrievalAndQaAsync(documents, questions);

        var result = new
        {
            date = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            gitSha = Environment.GetEnvironmentVariable("EVAL_GIT_SHA") ?? "unknown",
            model = fixture.ModelName,
            datasetCounts = new { documents = documents.Count, emails = emails.Count, questions = questions.Count, intents = intents.Count },
            metrics = new
            {
                extractDeadlines = deadlinesMetric,
                classify = classifyMetric,
                classifyEmail = emailMetric,
                summarize = summarizeMetric,
                qa = qaMetric,
                intentClassifier = intentMetric,
                queryPlanner = queryPlannerMetric,
                retrieval = retrievalMetric,
            },
        };

        var json = JsonSerializer.Serialize(result, ResultJsonOptions);
        Console.WriteLine("=== EVAL SUMMARY ===");
        Console.WriteLine(json);

        var resultsDir = Path.Combine(AppContext.BaseDirectory, "eval", "results");
        Directory.CreateDirectory(resultsDir);
        var fileName = $"{result.date}-{result.gitSha}-{fixture.ModelName.Replace(':', '-')}.json";
        await File.WriteAllTextAsync(Path.Combine(resultsDir, fileName), json);

        // Measurement only — a completed run with a written results file is success. Quality
        // judgment happens by reading the numbers, not by failing this test (F2: "tilos bukó
        // küszöb beállítása").
        File.Exists(Path.Combine(resultsDir, fileName)).Should().BeTrue();
    }

    private async Task<object> EvaluateClassifyAsync(IReadOnlyList<ExpectedDocument> documents)
    {
        var confusion = new Dictionary<string, Dictionary<string, int>>();
        var correct = 0;

        foreach (var doc in documents)
        {
            var result = await fixture.Classifier.ClassifyAsync(doc.Text, []);
            var expected = doc.Classify.FacetType ?? "null";
            var actual = result.FacetType ?? "null";
            if (expected == actual) correct++;

            confusion.TryAdd(expected, new Dictionary<string, int>());
            confusion[expected].TryGetValue(actual, out var count);
            confusion[expected][actual] = count + 1;
        }

        return new { accuracy = (double)correct / documents.Count, confusionMatrix = confusion };
    }

    private async Task<object> EvaluateDeadlinesAsync(IReadOnlyList<ExpectedDocument> documents)
    {
        var truePositives = 0;
        var predictedTotal = 0;
        var expectedTotal = 0;

        foreach (var doc in documents)
        {
            var predicted = await fixture.DeadlineExtractor.ExtractAsync(doc.Text, Today);
            predictedTotal += predicted.Count;
            expectedTotal += doc.Deadlines.Length;

            foreach (var expected in doc.Deadlines)
            {
                // Card spec: "cím fuzzy ≥ 0.8". Note (see baseline commentary): our golden
                // titles are short human labels ("Fizetesi hatarido"), not necessarily the exact
                // wording an extractor produces, so token-Jaccard at 0.8 is a strict bar that can
                // under-count semantically-correct extractions with different phrasing.
                var matched = predicted.Any(p =>
                    p.DueDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) == expected.DueDate &&
                    Metrics.TitleSimilarity(p.Title, expected.Title) >= 0.8);
                if (matched) truePositives++;
            }
        }

        var (precision, recall, f1) = Metrics.PrecisionRecallF1(truePositives, predictedTotal, expectedTotal);
        return new { precision, recall, f1, truePositives, predictedTotal, expectedTotal };
    }

    private async Task<object> EvaluateSummarizeAsync(IReadOnlyList<ExpectedDocument> documents)
    {
        var coverageRatios = new List<double>();

        foreach (var doc in documents)
        {
            var summary = await fixture.Summarizer.SummarizeAsync(doc.Text, "hu");
            var hits = doc.SummaryMustContain.Count(kw => Metrics.ContainsKeyword(summary.Summary, kw));
            coverageRatios.Add(doc.SummaryMustContain.Length == 0 ? 1.0 : (double)hits / doc.SummaryMustContain.Length);
        }

        return new { keywordCoverage = coverageRatios.Average() };
    }

    private async Task<object> EvaluateEmailClassificationAsync(IReadOnlyList<ExpectedEmail> emails)
    {
        var correct = 0;
        var highExpectedCount = 0;
        var highCorrectlyFound = 0;

        foreach (var email in emails)
        {
            var result = await fixture.EmailClassifier.ClassifyAsync(email.Subject, email.Body);
            var actualImportance = result.Importance.ToString();
            if (actualImportance == email.Importance) correct++;

            if (email.Importance == "High")
            {
                highExpectedCount++;
                if (actualImportance == "High") highCorrectlyFound++;
            }
        }

        return new
        {
            accuracy = (double)correct / emails.Count,
            highRecall = highExpectedCount == 0 ? 1.0 : (double)highCorrectlyFound / highExpectedCount,
        };
    }

    private static object EvaluateIntentClassifier(IReadOnlyList<IntentCase> intents)
    {
        var correct = intents.Count(i => IntentClassifier.Classify(i.Query).intent.ToString() == i.ExpectedIntent);
        return new { accuracy = (double)correct / intents.Count };
    }

    /// <summary>
    /// B1 (07-llm-melyebb-integracio) A/B measurement: heuristic-only vs. two-stage
    /// (heuristic + LLM QueryPlanner, only consulted below 0.5 confidence) routing accuracy on
    /// the SAME intents.jsonl set. Reports the escalated subset separately — that is where B1
    /// can actually move the needle, since a confident heuristic result is never overridden.
    /// </summary>
    private async Task<object> EvaluateQueryPlannerAsync(IReadOnlyList<IntentCase> intents)
    {
        var planner = new QueryPlanner(
            fixture.ProviderFactory.GetProvider(),
            Options.Create(new QueryPlannerOptions { Enabled = true }),
            new NoOpAuditLogger());

        var nowUtc = DateTime.UtcNow;
        var escalated = 0;
        var heuristicCorrectOnEscalated = 0;
        var twoStageCorrectOnEscalated = 0;
        var twoStageCorrectOverall = 0;

        foreach (var i in intents)
        {
            var (heuristicIntent, confidence) = IntentClassifier.Classify(i.Query);
            var heuristicLabel = heuristicIntent.ToString();
            var twoStageLabel = heuristicLabel;

            if (confidence < 0.5)
            {
                escalated++;
                if (heuristicLabel == i.ExpectedIntent) heuristicCorrectOnEscalated++;

                var plan = await planner.PlanAsync(i.Query, userAccountId: null, nowUtc, "Europe/Budapest", default);
                if (plan is not null)
                    twoStageLabel = plan.Intent.ToString();

                if (twoStageLabel == i.ExpectedIntent) twoStageCorrectOnEscalated++;
            }

            if (twoStageLabel == i.ExpectedIntent) twoStageCorrectOverall++;
        }

        return new
        {
            overall = new
            {
                heuristicOnlyAccuracy = (double)intents.Count(i => IntentClassifier.Classify(i.Query).intent.ToString() == i.ExpectedIntent) / intents.Count,
                twoStageAccuracy = (double)twoStageCorrectOverall / intents.Count,
            },
            escalatedSubset = new
            {
                count = escalated,
                heuristicOnlyAccuracy = escalated == 0 ? (double?)null : (double)heuristicCorrectOnEscalated / escalated,
                twoStageAccuracy = escalated == 0 ? (double?)null : (double)twoStageCorrectOnEscalated / escalated,
            },
        };
    }

    private sealed class NoOpAuditLogger : IAuditLogger
    {
        public Task LogAsync(
            AuditAction action, Guid? userAccountId, string? entityType = null, Guid? entityId = null,
            string? ipAddress = null, string? userAgent = null, string? detailsJson = null, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private async Task<(object Retrieval, object Qa)> EvaluateRetrievalAndQaAsync(
        IReadOnlyList<ExpectedDocument> documents, IReadOnlyList<QuestionCase> questions)
    {
        var idToDocumentId = await fixture.SeedCorpusAsync(documents);
        var semanticSearch = new FamilyOs.Infrastructure.Ai.Search.SemanticSearchService(fixture.Db, fixture.Embedder);
        var queryExpander = new QueryExpander(fixture.ProviderFactory.GetProvider(), NullLogger<QueryExpander>.Instance);

        var recallHits = 0;
        var multiQueryRecallHits = 0;
        var groundedCount = 0;
        var factCoverageRatios = new List<double>();

        foreach (var q in questions)
        {
            var queryEmbedding = await fixture.Embedder.EmbedAsync(q.Question, EmbeddingPurpose.Query);
            var hits = await semanticSearch.SearchAsync(
                queryEmbedding, limit: 10, userId: null, role: null, familyMemberId: null, minSimilarity: 0.0);

            var expectedDocumentId = idToDocumentId[q.SourceDocId];
            if (hits.Any(h => h.EntityId == expectedDocumentId)) recallHits++;

            // B2 (07-llm-melyebb-integracio) — same corpus/question, WITH multi-query expansion:
            // measurement only, does not affect the baseline recallAt10 above.
            if (await EvaluateMultiQueryRecallAsync(queryExpander, semanticSearch, q.Question, expectedDocumentId))
                multiQueryRecallHits++;

            var sources = hits.Take(5).Select(h => (h.ChunkId.ToString(), h.Snippet)).ToList();
            var retrievedIds = sources.Select(s => s.Item1).ToList();
            var answer = await fixture.QaService.AnswerAsync(q.Question, sources);
            var validated = FamilyOs.Application.Search.Qa.HallucinationGuard.Validate(answer, retrievedIds);

            if (validated.CitedSourceIds.Except(retrievedIds).Any() == false) groundedCount++;

            var hits2 = q.ExpectedFacts.Count(f => Metrics.ContainsKeyword(validated.Answer, f));
            factCoverageRatios.Add(q.ExpectedFacts.Length == 0 ? 1.0 : (double)hits2 / q.ExpectedFacts.Length);
        }

        var retrieval = new
        {
            recallAt10 = (double)recallHits / questions.Count,
            multiQueryRecallAt10 = (double)multiQueryRecallHits / questions.Count,
        };
        var qa = new { groundedness = (double)groundedCount / questions.Count, factCoverage = factCoverageRatios.Average() };
        return (retrieval, qa);
    }

    /// <summary>
    /// B2 (07-llm-melyebb-integracio) A/B measurement: expands the question into up to 2
    /// alternative rephrasings, embeds all query variants, and RRF-fuses the resulting
    /// entity-ranked lists (the same N-way <see cref="ReciprocalRankFusion.Fuse"/> HybridSearchHandler
    /// uses) — reports whether the expected document lands in the fused top 10.
    /// </summary>
    private async Task<bool> EvaluateMultiQueryRecallAsync(
        QueryExpander queryExpander,
        FamilyOs.Infrastructure.Ai.Search.SemanticSearchService semanticSearch,
        string question,
        Guid expectedDocumentId)
    {
        var alternatives = await queryExpander.ExpandAsync(question, default);

        var rankedLists = new List<IReadOnlyList<Guid>>();
        foreach (var variant in new[] { question }.Concat(alternatives))
        {
            var embedding = await fixture.Embedder.EmbedAsync(variant, EmbeddingPurpose.Query);
            var hits = await semanticSearch.SearchAsync(
                embedding, limit: 10, userId: null, role: null, familyMemberId: null, minSimilarity: 0.0);
            rankedLists.Add(hits.Select(h => h.EntityId).ToList());
        }

        var fused = ReciprocalRankFusion.Fuse(rankedLists);
        return fused.Take(10).Any(f => f.id == expectedDocumentId);
    }
}
