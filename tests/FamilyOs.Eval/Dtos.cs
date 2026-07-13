using System.Text.Json.Serialization;

namespace FamilyOs.Eval;

public sealed record ExpectedDeadline(string Title, string DueDate);

public sealed record ExpectedClassify(string? FacetType);

public sealed record ExpectedDocument(
    string Id,
    string Text,
    ExpectedClassify Classify,
    ExpectedDeadline[] Deadlines,
    string[] SummaryMustContain);

public sealed record ExpectedEmail(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("importance")] string Importance,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("hasDeadlineHint")] bool HasDeadlineHint)
{
    public string Subject { get; init; } = "";
    public string Body { get; init; } = "";
}

public sealed record QuestionCase(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("question")] string Question,
    [property: JsonPropertyName("sourceDocId")] string SourceDocId,
    [property: JsonPropertyName("expectedFacts")] string[] ExpectedFacts);

public sealed record IntentCase(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("query")] string Query,
    [property: JsonPropertyName("expectedIntent")] string ExpectedIntent);
