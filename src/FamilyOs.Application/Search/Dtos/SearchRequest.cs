namespace FamilyOs.Application.Search.Dtos;

public enum SearchMode { Auto, Filter, Text, Semantic, Qa, Command }

/// <summary>One prior turn of a Q&amp;A conversation (07-llm-melyebb-integracio A1). The client
/// resends the last few turns with each request — there is no server-side conversation
/// persistence; the context travels in the request.</summary>
public sealed record ConversationTurn(string Question, string AnswerSummary, string[] ReferencedIds);

public sealed class SearchRequest
{
    public string Query { get; set; } = string.Empty;
    public SearchMode Mode { get; set; } = SearchMode.Auto;
    public string[]? EntityTypes { get; set; } // "documents", "tasks", "deadlines", "notes", "reminders", "suggestions"
    public string[]? TopicSlugs { get; set; }
    public string[]? TagNames { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public Guid? RelatedFamilyMemberId { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;

    /// <summary>Last few conversation turns, oldest first (07-llm-melyebb-integracio A1). Null/empty
    /// = today's single-turn behavior, fully backward compatible. Only consulted in Qa mode.</summary>
    public ConversationTurn[]? Conversation { get; set; }
}
