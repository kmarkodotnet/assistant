namespace FamilyOs.Application.Search.Dtos;

/// <summary><see cref="Agent"/> (07-llm-melyebb-integracio C1) is explicit opt-in ONLY — never
/// auto-classified from <see cref="Auto"/>. It's a materially more expensive path (up to
/// <c>Ai:Agent:MaxToolRounds</c> extra LLM round-trips per question), so escalating to it is a
/// deliberate client choice, not a heuristic decision made silently on the user's behalf.</summary>
public enum SearchMode { Auto, Filter, Text, Semantic, Qa, Command, Agent }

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

    /// <summary>Opt-in streamed answer (07-llm-melyebb-integracio A2) — false/null preserves
    /// today's behavior exactly (POST /search returns the full answer synchronously). Only
    /// honored in Qa mode; <see cref="ConnectionId"/> and <see cref="RequestId"/> are required
    /// when true.</summary>
    public bool Stream { get; set; }

    /// <summary>The client's own SignalR connection id to the qa-stream hub — chunks are pushed
    /// ONLY to this connection, never broadcast.</summary>
    public string? ConnectionId { get; set; }

    /// <summary>Client-generated correlation id echoed back on every streamed event, so the
    /// frontend can match events to the chat bubble that triggered them even if a second question
    /// is asked before the first stream finishes.</summary>
    public string? RequestId { get; set; }
}
