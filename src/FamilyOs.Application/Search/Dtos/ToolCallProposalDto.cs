namespace FamilyOs.Application.Search.Dtos;

/// <summary>api-design.md §16.1 — Command mode response payload.</summary>
public sealed record ToolCallProposalDto(
    string ProposalToken,
    string ToolName,
    string Summary,
    IReadOnlyList<ToolCallParameterDto> Parameters,
    IReadOnlyList<string> Warnings,
    DateTime ExpiresUtc);

public sealed record ToolCallParameterDto(string Label, string Value);

/// <summary>07-llm-melyebb-integracio C2 — up to 3 independently-tokenized proposals shown as
/// ONE card, approved with ONE click. Each item is still its OWN token/replay-guard scope
/// (ADR-0011 D1); there is no batch-level token.</summary>
public sealed record ToolCallBatchProposalDto(IReadOnlyList<ToolCallProposalDto> Items);

/// <summary>One clarify button (07-llm-melyebb-integracio B3). <see cref="Ref"/> is the exact
/// disambiguating text the client resends as the next `query`, alongside the `conversation`
/// turn describing this clarify round — it is plain text, never an executable reference.</summary>
public sealed record ClarifyOptionDto(string Label, string Ref);
