namespace FamilyOs.Application.Search;

public sealed class AiMultiQueryOptions
{
    public const string Section = "Ai:Search:MultiQuery";

    /// <summary>
    /// Kill switch (07-llm-melyebb-integracio B2). Default FALSE — latency-érzékeny (egy extra
    /// LLM-hívás + N-szeres embed/keresés kérdésenként), csak recall@10-mérés utáni tudatos
    /// döntéssel kapcsolható be.
    /// </summary>
    public bool Enabled { get; set; }
}
