namespace FamilyOs.Application.Search.Dtos;

public sealed class SearchResponse
{
    public IReadOnlyList<SearchHit> Hits { get; set; } = [];
    public int TotalCount { get; set; }
    public SearchMode ModeUsed { get; set; }
    public string? Answer { get; set; } // Q&A mode
    public string[]? AnswerSources { get; set; } // cited chunk IDs
    public double? Confidence { get; set; }
    public ToolCallProposalDto? ToolCallProposal { get; set; } // Command mode (ADR-0011)

    // Command-módú batch-javaslat (07-llm-melyebb-integracio C2) — akkor jelenik meg, ha a
    // planner 2-3 összefüggő tool-hívást javasol egyszerre. Egyszerre csak ez VAGY a fenti
    // ToolCallProposal van kitöltve, sosem mindkettő.
    public ToolCallBatchProposalDto? ToolCallProposalBatch { get; set; }

    // Command mode clarify (07-llm-melyebb-integracio B3) — set together, ToolCallProposal null.
    public string? ClarifyQuestion { get; set; }
    public IReadOnlyList<ClarifyOptionDto>? ClarifyOptions { get; set; }
}
