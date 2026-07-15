using System.Text;
using System.Text.RegularExpressions;

namespace FamilyOs.Infrastructure.Ai.Tasks;

/// <summary>
/// Incrementally extracts the <c>"answer"</c> string field's content out of a growing raw JSON
/// buffer, as Ollama streams it token-by-token in <c>format:"json"</c> mode (07-llm-melyebb-
/// integracio A2). The full response is <c>{"answer": "...", "citedSourceIds": [...], "confidence":
/// ...}</c> (qa-magyar.v1.txt) — citations/confidence are only meaningful once the whole document is
/// parseable, but the answer TEXT can be shown to the user as it's typed. Handles the common JSON
/// escapes (\", \\, \n, \t, \r, \/) and escape sequences split across two <see cref="Feed"/> calls;
/// does not decode \uXXXX (rare in normal Hungarian sentences — left as-is if it ever appears).
/// </summary>
public sealed class AnswerFieldStreamExtractor
{
    private static readonly Regex KeyPattern = new("\"answer\"\\s*:\\s*\"", RegexOptions.Compiled);

    private enum State { SeekingKey, InsideValue, Done }

    private State _state = State.SeekingKey;
    private readonly StringBuilder _raw = new();
    private int _scanPos;
    private int _emitted;
    private bool _escapeNext;

    /// <summary>Feed the next raw delta; returns the newly-revealed, unescaped answer text (may be
    /// empty — e.g. while still inside the JSON preamble before the "answer" key appears).</summary>
    public string Feed(string delta)
    {
        _raw.Append(delta);
        if (_state == State.Done) return string.Empty;

        if (_state == State.SeekingKey)
        {
            var match = KeyPattern.Match(_raw.ToString(), _scanPos);
            if (!match.Success)
            {
                // Keep a small overlap unscanned in case the key straddles this delta boundary.
                _scanPos = Math.Max(0, _raw.Length - 20);
                return string.Empty;
            }

            _emitted = match.Index + match.Length;
            _state = State.InsideValue;
        }

        var raw = _raw.ToString();
        var sb = new StringBuilder();
        var i = _emitted;
        for (; i < raw.Length; i++)
        {
            var c = raw[i];
            if (_escapeNext)
            {
                sb.Append(Unescape(c));
                _escapeNext = false;
                continue;
            }
            if (c == '\\') { _escapeNext = true; continue; }
            if (c == '"') { _state = State.Done; i++; break; }
            sb.Append(c);
        }

        _emitted = i;
        return sb.ToString();
    }

    private static char Unescape(char c) => c switch
    {
        'n' => '\n',
        't' => '\t',
        'r' => '\r',
        '"' => '"',
        '\\' => '\\',
        '/' => '/',
        _ => c,
    };
}
