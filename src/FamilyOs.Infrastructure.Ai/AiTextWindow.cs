namespace FamilyOs.Infrastructure.Ai;

/// <summary>
/// Head+tail truncation for long document text before it goes to the LLM
/// (06-ai-minoseg-vegrehajtasi-terv F3) — replaces a plain head-only <c>text[..12000]</c> cut,
/// which silently drops content at the END of a document even though deadlines/amounts are
/// frequently near the end (a school letter's due date, an invoice's total).
/// </summary>
public static class AiTextWindow
{
    public static string HeadTail(string text, int headChars, int tailChars, string separator)
    {
        if (text.Length <= headChars + tailChars)
            return text;

        return string.Concat(text.AsSpan(0, headChars), separator, text.AsSpan(text.Length - tailChars));
    }
}
