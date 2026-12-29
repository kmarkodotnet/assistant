using FamilyOs.Application.Search.Dtos;
using MediatR;

namespace FamilyOs.Application.Documents.AskDocumentQuestion;

/// <summary>
/// Document-scoped Q&amp;A (07-llm-melyebb-integracio A3) — retrieval is limited to THIS
/// document's own chunks, never the global corpus. <see cref="Conversation"/> reuses A1's
/// follow-up condensation mechanism for multi-turn document chat.
/// </summary>
public record AskDocumentQuestionQuery(Guid DocumentId, string Question, ConversationTurn[]? Conversation)
    : IRequest<DocumentAskResponseDto>;

public record DocumentAskResponseDto(string Answer, string[] AnswerSources, double Confidence);
