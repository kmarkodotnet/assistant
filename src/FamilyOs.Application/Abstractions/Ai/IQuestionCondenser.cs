using FamilyOs.Application.Search.Dtos;

namespace FamilyOs.Application.Abstractions.Ai;

/// <summary>Rewrites a follow-up question into a standalone question using prior conversation
/// turns (07-llm-melyebb-integracio A1) — e.g. "És a Fordé?" + prior turn about a Ford's
/// insurance -> "Mikor jár le a Ford biztosítása?". The condensed question goes into the existing
/// retrieval pipeline unchanged; this only rewrites the query text.</summary>
public interface IQuestionCondenser
{
    Task<string> CondenseAsync(string question, IReadOnlyList<ConversationTurn> conversation, CancellationToken ct = default);
}
