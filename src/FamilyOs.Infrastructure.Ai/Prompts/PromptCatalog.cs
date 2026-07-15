namespace FamilyOs.Infrastructure.Ai.Prompts;

public static class PromptCatalog
{
    public const string SysPrefix = "sysprefix.v2.txt";
    public const string Summarize = "summarize.v1.txt";
    public const string Classify = "classify.v2.txt";
    public const string ClassifyEmail = "classify-email.v1.txt"; // v2 rejected — see classify-email.v2.txt header
    public const string ExtractDeadlines = "extract-deadlines.v1.txt"; // v2 rejected — see extract-deadlines.v2.txt header
    public const string ExtractTasks = "extract-tasks.v2.txt";
    public const string ExtractWarranty = "extract-warranty.v1.txt";
    public const string ExtractMedical = "extract-medical.v1.txt";
    public const string ExtractFinancial = "extract-financial.v2.txt";
    public const string QaMagyar = "qa-magyar.v1.txt";
    public const string CondenseQuestion = "condense-question.v4.txt"; // v1 lacked few-shot examples, v2/v3 still had topic-switch/comparative-framing/word-confusion bugs — see backlog.md A1 measurement note

    public static string GetVersion(string resourceName)
    {
        var nameWithoutExt = Path.GetFileNameWithoutExtension(resourceName);
        var parts = nameWithoutExt.Split('.');
        return parts.Length > 1 ? parts[^1] : "v1";
    }
}
