using FamilyOs.Application.Search.Qa;
using Microsoft.AspNetCore.SignalR;

namespace FamilyOs.Api.Realtime;

public sealed class SignalRQaStreamPublisher : IQaStreamPublisher
{
    private readonly IHubContext<QaStreamHub> _hubContext;

    public SignalRQaStreamPublisher(IHubContext<QaStreamHub> hubContext)
    {
        _hubContext = hubContext;
    }

    public Task PushChunkAsync(string connectionId, string requestId, string text, CancellationToken ct = default)
        => _hubContext.Clients.Client(connectionId).SendAsync(
            "qaStreamChunk", new { requestId, text }, ct);

    public Task PushDoneAsync(
        string connectionId,
        string requestId,
        string answer,
        IReadOnlyList<string> citedSourceIds,
        double confidence,
        bool fallback,
        CancellationToken ct = default)
        => _hubContext.Clients.Client(connectionId).SendAsync(
            "qaStreamDone",
            new { requestId, answer, citedSourceIds, confidence, fallback },
            ct);
}
