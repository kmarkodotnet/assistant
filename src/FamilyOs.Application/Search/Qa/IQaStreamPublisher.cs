namespace FamilyOs.Application.Search.Qa;

/// <summary>Pushes a streaming Q&amp;A response to the client that requested it
/// (07-llm-melyebb-integracio A2) — connection-scoped, not broadcast: the frontend passes its
/// SignalR connection id in the search request, so replies only ever reach the requester.</summary>
public interface IQaStreamPublisher
{
    Task PushChunkAsync(string connectionId, string requestId, string text, CancellationToken ct = default);

    /// <summary>Terminal event. <paramref name="fallback"/> is true when <c>HallucinationGuard</c>
    /// rejected the answer OR the final JSON parse failed — in both cases the frontend must
    /// DISCARD whatever text it buffered from PushChunkAsync and show <paramref name="answer"/>
    /// (the fallback message) instead.</summary>
    Task PushDoneAsync(
        string connectionId,
        string requestId,
        string answer,
        IReadOnlyList<string> citedSourceIds,
        double confidence,
        bool fallback,
        CancellationToken ct = default);
}
