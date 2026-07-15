namespace FamilyOs.Infrastructure.Ai.Options;

public sealed class OllamaOptions
{
    public const string Section = "Ai:Ollama";
    public string BaseUrl { get; set; } = "http://ollama:11434";
    public string DefaultModel { get; set; } = "llama3.2:3b";
    public int TimeoutSeconds { get; set; } = 120;
    /// <summary>Semicolon-separated ISO 639-1 codes (06-ai-minoseg-vegrehajtasi-terv F8). More
    /// than one entry makes DetectLanguageJobRunner actually run
    /// <see cref="Application.Abstractions.Ai.ILanguageDetector"/> instead of assuming the sole
    /// configured language for every document. Stays single-language ("hu") for now: NTextCat's
    /// bundled Core14.profile.xml has no Hungarian model at all (confirmed via the profile's own
    /// language list and empirically — real Hungarian text never classifies as "hu"), so enabling
    /// detection here would mistag the majority of real documents instead of correctly assuming
    /// Hungarian. Revisit once a Hungarian-capable classifier/profile is adopted (see backlog).</summary>
    public string SupportedLanguages { get; set; } = "hu";

    /// <summary>Caps concurrent Ollama HTTP requests from THIS process (06-ai-minoseg-
    /// vegrehajtasi-terv F7). Per-process, not global — API and Workers each enforce their own
    /// limit, so the combined cross-process concurrency can exceed this; the Hangfire "ai" queue
    /// worker-count cap (Workers/Program.cs) is the other half of bounding total load on Ollama.</summary>
    public int MaxConcurrentRequests { get; set; } = 2;

    /// <summary>Inference params used when a PromptId has no entry in <see cref="Tasks"/>.</summary>
    public OllamaInferenceOptions Defaults { get; set; } = new();

    /// <summary>
    /// Per-task inference overrides, keyed by normalized PromptId (see
    /// <see cref="OllamaInferenceOptions.NormalizePromptId"/> — "extract-deadlines.v1.txt" →
    /// "extract-deadlines"). Keying on PromptId rather than call site means callers never need to
    /// pass anything extra — <see cref="FamilyOs.Application.Abstractions.Ai.AiPrompt"/> already
    /// carries PromptId on every call.
    /// </summary>
    public Dictionary<string, OllamaInferenceOptions> Tasks { get; set; } = new();

    public string[] GetSupportedLanguages() =>
        SupportedLanguages.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>
/// Ollama inference parameters (num_ctx, temperature, format, seed, keep_alive). The 8192 default
/// num_ctx matters most: Ollama's own default is 2048, which silently truncates half of a typical
/// 12k-char extracted document before the model ever sees it (06-ai-minoseg-vegrehajtasi-terv F1).
/// </summary>
public sealed class OllamaInferenceOptions
{
    /// <summary>Per-task model override (06-ai-minoseg-vegrehajtasi-terv F6); null = use
    /// <see cref="OllamaOptions.DefaultModel"/>. Resolved by <see cref="OllamaAiProvider"/> the
    /// same way as the other inference params — keyed by normalized PromptId.</summary>
    public string? Model { get; set; }
    public int NumCtx { get; set; } = 8192;
    public double Temperature { get; set; } = 0.1;

    /// <summary>Per-task HTTP timeout override (06-ai-minoseg-vegrehajtasi-terv F7); null =
    /// <see cref="OllamaOptions.TimeoutSeconds"/>. Summarize on a large document can legitimately
    /// run past the 120s global default; short structured extractions don't need that much.</summary>
    public int? TimeoutSeconds { get; set; }

    /// <summary>Fixed per eval run for reproducibility (F2); null lets Ollama pick at random.</summary>
    public int? Seed { get; set; }
    public string KeepAlive { get; set; } = "30m";
    public bool JsonMode { get; set; } = true;

    /// <summary>"extract-deadlines.v1.txt" → "extract-deadlines" — strips the version segment and
    /// extension so a prompt-version bump doesn't silently drop its <see cref="OllamaOptions.Tasks"/>
    /// override.</summary>
    public static string NormalizePromptId(string promptId)
    {
        var withoutExtension = System.IO.Path.GetFileNameWithoutExtension(promptId);
        var lastDot = withoutExtension.LastIndexOf('.');
        if (lastDot < 0) return withoutExtension;

        var versionSegment = withoutExtension[(lastDot + 1)..];
        return versionSegment.Length > 1 && versionSegment[0] == 'v' && versionSegment[1..].All(char.IsDigit)
            ? withoutExtension[..lastDot]
            : withoutExtension;
    }
}
