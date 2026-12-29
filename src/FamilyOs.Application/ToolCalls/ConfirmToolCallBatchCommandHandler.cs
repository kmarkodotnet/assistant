using FamilyOs.Application.Common.Errors;
using MediatR;

namespace FamilyOs.Application.ToolCalls;

/// <summary>
/// api-design.md §16.3.3 (07-llm-melyebb-integracio C2) — executes up to <see cref="MaxBatchSize"/>
/// independently-tokenized proposals behind ONE approval click. No shared batch token, no
/// transactional rollback (plan decision, C2 "Tilos"): each item goes through the EXACT SAME
/// single-item confirm path (token validate, per-item replay guard, tool execute, Approve audit)
/// via a nested <see cref="ISender"/>.Send — a business-rule failure on one item
/// (<see cref="DomainException"/>) is captured and reported for THAT item only. It does not undo
/// an earlier item's already-committed write, and it does not stop later items from running.
/// </summary>
public sealed class ConfirmToolCallBatchCommandHandler(ISender sender)
    : IRequestHandler<ConfirmToolCallBatchCommand, IReadOnlyList<ConfirmToolCallBatchItemResultDto>>
{
    public const int MaxBatchSize = 3;

    public async Task<IReadOnlyList<ConfirmToolCallBatchItemResultDto>> Handle(
        ConfirmToolCallBatchCommand request, CancellationToken cancellationToken)
    {
        if (request.ProposalTokens.Count == 0 || request.ProposalTokens.Count > MaxBatchSize)
        {
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["proposalTokens"] = [$"A tétel-lista mérete 1 és {MaxBatchSize} között kell legyen."],
            });
        }

        var results = new List<ConfirmToolCallBatchItemResultDto>(request.ProposalTokens.Count);
        foreach (var token in request.ProposalTokens)
        {
            try
            {
                var result = await sender.Send(new ConfirmToolCallCommand(token), cancellationToken);
                results.Add(new ConfirmToolCallBatchItemResultDto(
                    token, true, result.ResultType, result.ResultId, result.Summary, null));
            }
            catch (DomainException ex)
            {
                results.Add(new ConfirmToolCallBatchItemResultDto(token, false, null, null, null, ex.UserMessage));
            }
        }

        return results;
    }
}
