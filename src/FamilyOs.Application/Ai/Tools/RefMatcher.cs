using FamilyOs.Application.Abstractions.Ai;

namespace FamilyOs.Application.Ai.Tools;

public enum RefMatchOutcome { NotFound, Ambiguous, Found }

/// <summary>
/// Shared name/title resolution helper for the tools: exact case-insensitive match first,
/// falling back to substring match; ambiguous (&gt;1) or empty (0) never guesses
/// (ai-pipeline.md §11.2: "a resolve soha nem tippel").
/// </summary>
public static class RefMatcher
{
    public static (RefMatchOutcome Outcome, T? Match, IReadOnlyList<T> Candidates) Match<T>(
        IEnumerable<T> candidates, string reference, Func<T, string?> selector)
    {
        var list = candidates.ToList();

        var exact = list.Where(c => string.Equals(selector(c), reference, StringComparison.OrdinalIgnoreCase)).ToList();
        var pool = exact.Count > 0
            ? exact
            : list.Where(c => selector(c) is { } s && s.Contains(reference, StringComparison.OrdinalIgnoreCase)).ToList();

        return pool.Count switch
        {
            0 => (RefMatchOutcome.NotFound, default, (IReadOnlyList<T>)[]),
            1 => (RefMatchOutcome.Found, pool[0], pool),
            _ => (RefMatchOutcome.Ambiguous, default, pool),
        };
    }

    /// <summary>
    /// Shared NotFound/Ambiguous → ToolResolution mapping (07-llm-melyebb-integracio B3):
    /// Ambiguous becomes a "clarify" resolution with one button per candidate (labeled a, b, c…)
    /// instead of a plain failure message the user has to rephrase from scratch.
    /// </summary>
    public static ToolResolution ToFailureOrClarify<T>(
        RefMatchOutcome outcome, IReadOnlyList<T> candidates, Func<T, string> labelSelector, string what, string reference)
    {
        if (outcome == RefMatchOutcome.Ambiguous)
        {
            var question = $"Több {what} is illeszkedik erre: \"{reference}\". Melyikre gondol?";
            var options = candidates
                .Select((c, i) => new ToolClarifyOption(((char)('a' + i)).ToString(), labelSelector(c)))
                .ToList();
            return ToolResolution.Clarify(question, options);
        }

        return ToolResolution.Failure($"Nem található {what} ezzel a névvel: \"{reference}\".");
    }
}
