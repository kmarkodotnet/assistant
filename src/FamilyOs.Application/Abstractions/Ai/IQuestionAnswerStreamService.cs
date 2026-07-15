namespace FamilyOs.Application.Abstractions.Ai;

/// <summary>One item of a streamed Q&amp;A response (07-llm-melyebb-integracio A2): either a text
/// delta as it's generated, or the terminal event carrying the complete, already-parsed result
/// (citations + confidence) once the underlying JSON response is fully assembled — structured
/// fields are only known at the end, never mid-stream.</summary>
public abstract record AnswerStreamEvent;
public sealed record AnswerTextDelta(string Text) : AnswerStreamEvent;

/// <summary><paramref name="ParseFailed"/> is true when the final JSON couldn't be parsed at all —
/// <paramref name="Result"/> is already a fallback in that case, and the caller must NOT re-run
/// <c>HallucinationGuard</c> against it (there are no real citations to check). When false, the
/// caller still needs to run the guard itself — this event carries the raw, not-yet-validated
/// result.</summary>
public sealed record AnswerStreamDone(AnswerResult Result, bool ParseFailed) : AnswerStreamEvent;

public interface IQuestionAnswerStreamService
{
    IAsyncEnumerable<AnswerStreamEvent> StreamAnswerAsync(
        string question,
        IReadOnlyList<(string chunkId, string content)> sources,
        CancellationToken ct = default);
}
