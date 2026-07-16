namespace FamilyOs.Application.Common.Options;

public sealed class QueryPlannerOptions
{
    public const string Section = "Ai:QueryPlanner";

    /// <summary>Kill switch (07-llm-melyebb-integracio B1). Default true; disabled means
    /// SearchHandler never escalates to the LLM planner, staying on the heuristic result
    /// even at low confidence.</summary>
    public bool Enabled { get; set; } = true;
}
