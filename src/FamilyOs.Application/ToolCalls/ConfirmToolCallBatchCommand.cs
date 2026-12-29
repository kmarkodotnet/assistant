using FamilyOs.Application.Common.Behaviors;
using MediatR;

namespace FamilyOs.Application.ToolCalls;

public sealed record ConfirmToolCallBatchItemResultDto(
    string ProposalToken, bool Executed, string? ResultType, Guid? ResultId, string? Summary, string? Error);

// [NoAudit]: each item is executed via a nested ConfirmToolCallCommand Send, which writes its
// own "ToolCall:<toolName>" Approve audit entry per item (ADR-0011 D4) — no separate
// batch-level entry needed on top of that.
[NoAudit]
public sealed record ConfirmToolCallBatchCommand(IReadOnlyList<string> ProposalTokens)
    : IRequest<IReadOnlyList<ConfirmToolCallBatchItemResultDto>>;
