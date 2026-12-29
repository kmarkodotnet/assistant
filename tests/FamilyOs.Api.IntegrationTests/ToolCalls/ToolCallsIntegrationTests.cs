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

    private static HttpRequestMessage ConfirmBatchRequest(string sessionCookie, IReadOnlyList<string> proposalTokens)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/tool-calls/confirm-batch")
        {
            Content = JsonContent.Create(new { proposalTokens }),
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

    // 07-llm-melyebb-integracio C2 — /tool-calls/confirm-batch

    [Fact]
    public async Task ConfirmBatch_TwoValidProposals_ExecutesBothIndependently()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();
        var (sessionCookie, userId) = await LoginAsync(client, "admin-token");

        var tokenService = fixture.ResolveService<IToolCallTokenService>();
        var (token1, _) = tokenService.CreateToken(
            "create_reminder", BuildStandaloneReminderArgs(userId, DateTime.UtcNow.AddDays(3)), userId);
        var (token2, _) = tokenService.CreateToken(
            "create_reminder", BuildStandaloneReminderArgs(userId, DateTime.UtcNow.AddDays(4)), userId);

        var resp = await client.SendAsync(ConfirmBatchRequest(sessionCookie, [token1, token2]));

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var results = await resp.Content.ReadFromJsonAsync<List<BatchItemResponse>>();
        results.Should().NotBeNull();
        results.Should().HaveCount(2);
        results!.Should().OnlyContain(r => r.Executed);
        results!.Select(r => r.ResultId).Distinct().Should().HaveCount(2); // two DISTINCT reminders created
    }

    [Fact]
    public async Task ConfirmBatch_SecondTokenAlreadyConsumed_FirstStillExecutes_SecondReportsErrorNotException()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();
        var (sessionCookie, userId) = await LoginAsync(client, "admin-token");

        var tokenService = fixture.ResolveService<IToolCallTokenService>();
        var (freshToken, _) = tokenService.CreateToken(
            "create_reminder", BuildStandaloneReminderArgs(userId, DateTime.UtcNow.AddDays(5)), userId);
        var (alreadyConsumedToken, _) = tokenService.CreateToken(
            "create_reminder", BuildStandaloneReminderArgs(userId, DateTime.UtcNow.AddDays(6)), userId);
        (await client.SendAsync(ConfirmRequest(sessionCookie, alreadyConsumedToken))).EnsureSuccessStatusCode();

        // No transactional merge / no rollback (C2 "Tilos") — a batch that mixes one fresh and
        // one already-consumed token must still be a 200 OK with a PER-ITEM failure, not a
        // whole-request 409/500.
        var resp = await client.SendAsync(ConfirmBatchRequest(sessionCookie, [freshToken, alreadyConsumedToken]));

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var results = await resp.Content.ReadFromJsonAsync<List<BatchItemResponse>>();
        results![0].Executed.Should().BeTrue();
        results[1].Executed.Should().BeFalse();
        results[1].Error.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ConfirmBatch_SameBatchSubmittedTwice_ReplayGuardFiresPerItemOnSecondSubmission()
    {
        // Acceptance criterion (C2): "replay-védelem tételenként bizonyított" — proves there is
        // NO shared batch-level token/replay state: re-submitting the SAME two tokens rejects
        // BOTH independently, exactly like two separate single-item replays would.
        using var client = fixture.CreateClientWithoutCookieHandling();
        var (sessionCookie, userId) = await LoginAsync(client, "admin-token");

        var tokenService = fixture.ResolveService<IToolCallTokenService>();
        var (token1, _) = tokenService.CreateToken(
            "create_reminder", BuildStandaloneReminderArgs(userId, DateTime.UtcNow.AddDays(7)), userId);
        var (token2, _) = tokenService.CreateToken(
            "create_reminder", BuildStandaloneReminderArgs(userId, DateTime.UtcNow.AddDays(8)), userId);

        var first = await client.SendAsync(ConfirmBatchRequest(sessionCookie, [token1, token2]));
        first.StatusCode.Should().Be(HttpStatusCode.OK);

        var second = await client.SendAsync(ConfirmBatchRequest(sessionCookie, [token1, token2]));

        second.StatusCode.Should().Be(HttpStatusCode.OK);
        var results = await second.Content.ReadFromJsonAsync<List<BatchItemResponse>>();
        results.Should().OnlyContain(r => !r.Executed);
    }

    [Fact]
    public async Task ConfirmBatch_MoreThanMaxBatchSize_ReturnsBadRequest()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();
        var (sessionCookie, _) = await LoginAsync(client, "admin-token");

        var resp = await client.SendAsync(ConfirmBatchRequest(sessionCookie, ["a", "b", "c", "d"]));

        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private sealed record BatchItemResponse(
        string ProposalToken, bool Executed, string? ResultType, Guid? ResultId, string? Summary, string? Error);
}
