using System.Text.Json;

namespace FamilyOs.Eval;

/// <summary>Loads the eval/ golden dataset (copied next to the test binaries by the .csproj).</summary>
public static class DatasetLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static string EvalRoot => Path.Combine(AppContext.BaseDirectory, "eval");

    private sealed record RawExpectedDeadline(string Title, string DueDate);
    private sealed record RawExpectedClassify(string? FacetType);
    private sealed record RawExpectedDocument(
        RawExpectedClassify Classify, RawExpectedDeadline[] Deadlines, string[] SummaryMustContain);

    public static IReadOnlyList<ExpectedDocument> LoadDocuments()
    {
        var docsDir = Path.Combine(EvalRoot, "datasets", "documents");
        var expectedDir = Path.Combine(EvalRoot, "expected");
        var result = new List<ExpectedDocument>();

        foreach (var txtPath in Directory.GetFiles(docsDir, "*.txt").OrderBy(p => p, StringComparer.Ordinal))
        {
            var id = Path.GetFileNameWithoutExtension(txtPath);
            var expectedPath = Path.Combine(expectedDir, $"{id}.expected.json");
            var raw = JsonSerializer.Deserialize<RawExpectedDocument>(File.ReadAllText(expectedPath), JsonOptions)
                ?? throw new InvalidOperationException($"Could not parse {expectedPath}");

            result.Add(new ExpectedDocument(
                id,
                File.ReadAllText(txtPath),
                new ExpectedClassify(raw.Classify.FacetType),
                raw.Deadlines.Select(d => new ExpectedDeadline(d.Title, d.DueDate)).ToArray(),
                raw.SummaryMustContain));
        }

        return result;
    }

    public static IReadOnlyList<ExpectedEmail> LoadEmails()
    {
        var emailsDir = Path.Combine(EvalRoot, "datasets", "emails");
        var expectedPath = Path.Combine(EvalRoot, "expected", "emails.expected.jsonl");

        var expectedById = File.ReadAllLines(expectedPath)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<ExpectedEmail>(l, JsonOptions)!)
            .ToDictionary(e => e.Id);

        var result = new List<ExpectedEmail>();
        foreach (var txtPath in Directory.GetFiles(emailsDir, "*.txt").OrderBy(p => p, StringComparer.Ordinal))
        {
            var id = Path.GetFileNameWithoutExtension(txtPath);
            var lines = File.ReadAllLines(txtPath);
            var subject = lines[0].StartsWith("Subject:", StringComparison.OrdinalIgnoreCase)
                ? lines[0]["Subject:".Length..].Trim()
                : lines[0];
            var body = string.Join('\n', lines.Skip(1)).Trim();

            var expected = expectedById[id];
            result.Add(expected with { Subject = subject, Body = body });
        }

        return result;
    }

    public static IReadOnlyList<QuestionCase> LoadQuestions()
    {
        var path = Path.Combine(EvalRoot, "datasets", "questions.jsonl");
        return File.ReadAllLines(path)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<QuestionCase>(l, JsonOptions)!)
            .ToList();
    }

    public static IReadOnlyList<IntentCase> LoadIntents()
    {
        var path = Path.Combine(EvalRoot, "datasets", "intents.jsonl");
        return File.ReadAllLines(path)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<IntentCase>(l, JsonOptions)!)
            .ToList();
    }

    public static IReadOnlyList<FollowupCase> LoadFollowups()
    {
        var path = Path.Combine(EvalRoot, "datasets", "followups.jsonl");
        return File.ReadAllLines(path)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<FollowupCase>(l, JsonOptions)!)
            .ToList();
    }
}
