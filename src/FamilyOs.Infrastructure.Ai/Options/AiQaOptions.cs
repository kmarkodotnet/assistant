namespace FamilyOs.Infrastructure.Ai.Options;

public sealed class AiQaOptions
{
    public const string Section = "Ai:Qa";

    /// <summary>
    /// Per-source snippet truncation length fed into the Q&amp;A prompt. Raised from 500 to 1500
    /// (06-ai-minoseg-vegrehajtasi-terv F5) — 8 sources × 1500 chars is roughly 4.5k tokens, which
    /// still fits the 8192 NumCtx default (F1) alongside the prompt itself.
    /// </summary>
    public int SnippetChars { get; set; } = 1500;
}
