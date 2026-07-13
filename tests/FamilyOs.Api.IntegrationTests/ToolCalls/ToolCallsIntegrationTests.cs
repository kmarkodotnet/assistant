using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests.ToolCalls;

/// <summary>
/// Endpoint-integration coverage for /api/v1/tool-calls (03-doksik-vs-tesztek TD1). Builds real,
/// signed proposal tokens directly via IToolCallTokenService instead of going through the
/// LLM-backed ToolCallPlanner — this suite tests the confirm/reject pipeline (validation, replay
/// guard, RBAC), not tool resolution, so bypassing Ollama keeps it fast and deterministic.
/// </summary>
[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class ToolCallsIntegrationTests(FamilyOsTestFixture fixture)
{
    private sealed record LoginResponse(Guid UserAccountId);
    private sealed record ConfirmResponse(bool Executed, string ResultType, Guid ResultId, string Summary);

    private static JsonElement BuildStandaloneReminderArgs(Guid userId, DateTime triggerUtc)
    {
        var json = JsonSerializer.Serialize(new
        {
            anchorType = "none",
            triggerUtc,
            channel = "inApp",
            recurrence = (string?)null,
            targetUserAccountId = userId,
            createdByUserId = userId,
        });
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    private static async Task<(string SessionCookie, Guid UserAccountId)> LoginAsync(HttpClient client, string idToken)
    {
        var resp = await client.PostAsJsonAsync("/api/v1/auth/login/google", new { idToken });
        resp.EnsureSuccessStatusCode();
        var cookie = resp.Headers.GetValues("Set-Cookie").First().Split(';')[0];
        var user = await resp.Content.ReadFromJsonAsync<LoginResponse>();
        return (cookie, user!.UserAccountId);
    }

    private static HttpRequestMessage ConfirmRequest(string sessionCookie, string proposalToken)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/tool-calls/confirm")
        {
            Content = JsonContent.Create(new { proposalToken }),
        };
        req.Headers.Add("Cookie", sessionCookie);
        return req;
    }

    [Fact]
    public async Task Confirm_ValidProposal_ExecutesToolAndCreatesReminder()
    {
        // Arrange
        using var client = fixture.CreateClientWithoutCookieHandling();
        var (sessionCookie, userId) = await LoginAsync(client, "admin-token");

        var tokenService = fixture.ResolveService<IToolCallTokenService>();
        var args = BuildStandaloneReminderArgs(userId, DateTime.UtcNow.AddDays(1));
        var (token, _) = tokenService.CreateToken("create_reminder", args, userId);

        // Act
        var confirmResp = await client.SendAsync(ConfirmRequest(sessionCookie, token));

        // Assert
        confirmResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await confirmResp.Content.ReadFromJsonAsync<ConfirmResponse>();
        result!.Executed.Should().BeTrue();
        result.ResultType.Should().Be("Reminder");

        var getReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/reminders/{result.ResultId}");
        getReq.Headers.Add("Cookie", sessionCookie);
        var getResp = await client.SendAsync(getReq);
        getResp.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Confirm_MalformedToken_ReturnsUnauthorized()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();
        var (sessionCookie, _) = await LoginAsync(client, "admin-token");

        var confirmResp = await client.SendAsync(ConfirmRequest(sessionCookie, "not-a-valid-token"));

        confirmResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Confirm_SameTokenTwice_SecondAttemptIsRejectedAsConflict()
    {
        // Arrange
        using var client = fixture.CreateClientWithoutCookieHandling();
        var (sessionCookie, userId) = await LoginAsync(client, "admin-token");

        var tokenService = fixture.ResolveService<IToolCallTokenService>();
        var args = BuildStandaloneReminderArgs(userId, DateTime.UtcNow.AddDays(2));
        var (token, _) = tokenService.CreateToken("create_reminder", args, userId);

        // Act
        var first = await client.SendAsync(ConfirmRequest(sessionCookie, token));
        var second = await client.SendAsync(ConfirmRequest(sessionCookie, token));

        // Assert — first executes, the replay is rejected, not executed again
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Confirm_ChildRole_IsForbidden()
    {
        // RequireAdult gates the whole /tool-calls group — this rejects at the authorization
        // layer before the handler (and therefore the token) is ever inspected.
        using var client = fixture.CreateClientWithoutCookieHandling();
        var (sessionCookie, _) = await LoginAsync(client, "nonadmin-token"); // defaults to role Child

        var confirmResp = await client.SendAsync(ConfirmRequest(sessionCookie, "irrelevant-token-value"));

        confirmResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
