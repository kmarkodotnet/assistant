namespace FamilyOs.Application.Ai;

public sealed class AiAgentOptions
{
    public const string Section = "Ai:Agent";

    /// <summary>
    /// Kill switch (07-llm-melyebb-integracio C1). Default true; the card explicitly allows
    /// disabling this on weak-hardware profiles if the round-based tool-calling reliability
    /// turns out too low on a small model — see the card's eval note.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Hard cost ceiling (07-llm-melyebb-integracio C1 "Tilos: a körlimit feloldása") — the loop
    /// NEVER makes more than this many round-trip LLM calls for one question, regardless of how
    /// many tool calls the model would like to make.
    /// </summary>
    public int MaxToolRounds { get; set; } = 5;
}
