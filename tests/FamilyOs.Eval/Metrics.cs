namespace FamilyOs.Eval;

public static class Metrics
{
    /// <summary>Token-overlap (Jaccard) similarity, used as the "fuzzy ≥ 0.8" title match for
    /// deadline-extraction scoring — cheap to compute and order-independent, unlike edit distance.</summary>
    public static double TitleSimilarity(string a, string b)
    {
        var tokensA = Tokenize(a);
        var tokensB = Tokenize(b);
        if (tokensA.Count == 0 || tokensB.Count == 0) return 0.0;

        var intersection = tokensA.Intersect(tokensB).Count();
        var union = tokensA.Union(tokensB).Count();
        return union == 0 ? 0.0 : (double)intersection / union;
    }

    private static HashSet<string> Tokenize(string s) =>
        s.ToLowerInvariant()
            .Split([' ', ',', '.', ':', ';'], StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet();

    public static (double Precision, double Recall, double F1) PrecisionRecallF1(int truePositives, int predicted, int expected)
    {
        var precision = predicted == 0 ? 0.0 : (double)truePositives / predicted;
        var recall = expected == 0 ? 0.0 : (double)truePositives / expected;
        var f1 = (precision + recall) == 0 ? 0.0 : 2 * precision * recall / (precision + recall);
        return (precision, recall, f1);
    }

    public static bool ContainsKeyword(string haystack, string keyword) =>
        Normalize(haystack).Contains(Normalize(keyword), StringComparison.Ordinal);

    // The dataset mixes accented and unaccented Hungarian spellings deliberately (matching real
    // documents), so keyword matching strips diacritics on both sides rather than requiring exact
    // accent parity between a golden keyword and whatever spelling the model happens to produce.
    private static string Normalize(string s) =>
        new string(s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
                != System.Globalization.UnicodeCategory.NonSpacingMark)
            .ToArray());
}
