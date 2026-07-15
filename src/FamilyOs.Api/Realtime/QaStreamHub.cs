using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace FamilyOs.Api.Realtime;

/// <summary>Streamed Q&amp;A channel (07-llm-melyebb-integracio A2) — connection-scoped, not
/// broadcast: the frontend sends its own <c>Context.ConnectionId</c> in the search request body,
/// and the backend replies only to that connection via <c>IHubContext&lt;QaStreamHub&gt;
/// .Clients.Client(connectionId)</c>. No client-callable methods; the hub exists purely to receive
/// the connection and let the server push to it.</summary>
[Authorize]
public sealed class QaStreamHub : Hub
{
    // Server pushes these to the requesting connection only:
    // qaStreamChunk({ requestId, text })
    // qaStreamDone({ requestId, answer, citedSourceIds, confidence, fallback })
}
