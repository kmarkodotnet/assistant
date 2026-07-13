using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests.Reminders;

[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class RemindersIntegrationTests(FamilyOsTestFixture fixture)
{
    private sealed record LoginResponse(Guid UserAccountId);
    private sealed record ReminderResponse(Guid Id, string Status, Guid TargetUserAccountId);

    private static async Task<(string SessionCookie, Guid UserAccountId)> LoginAsync(HttpClient client, string idToken)
    {
        var resp = await client.PostAsJsonAsync("/api/v1/auth/login/google", new { idToken });
        resp.EnsureSuccessStatusCode();
        var cookie = resp.Headers.GetValues("Set-Cookie").First().Split(';')[0];
        var user = await resp.Content.ReadFromJsonAsync<LoginResponse>();
        return (cookie, user!.UserAccountId);
    }

    private static HttpRequestMessage WithCookie(HttpRequestMessage req, string cookie)
    {
        req.Headers.Add("Cookie", cookie);
        return req;
    }

    [Fact]
    public async Task CreateListAcknowledge_GoldenPath()
    {
        // Arrange
        using var client = fixture.CreateClientWithoutCookieHandling();
        var (cookie, userId) = await LoginAsync(client, "admin-token");

        // Act — create a standalone reminder
        var createReq = WithCookie(
            new HttpRequestMessage(HttpMethod.Post, "/api/v1/reminders")
            {
                Content = JsonContent.Create(new
                {
                    taskId = (Guid?)null,
                    deadlineId = (Guid?)null,
                    targetUserAccountId = userId,
                    channel = "InApp",
                    triggerUtc = DateTime.UtcNow.AddDays(1),
                    rruleExpression = (string?)null,
                }),
            }, cookie);
        var createResp = await client.SendAsync(createReq);
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createResp.Content.ReadFromJsonAsync<ReminderResponse>();

        // Act — list
        var listResp = await client.SendAsync(WithCookie(
            new HttpRequestMessage(HttpMethod.Get, "/api/v1/reminders"), cookie));
        listResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var listJson = await listResp.Content.ReadAsStringAsync();
        listJson.Should().Contain(created!.Id.ToString());

        // Act — acknowledge
        var ackResp = await client.SendAsync(WithCookie(
            new HttpRequestMessage(HttpMethod.Post, $"/api/v1/reminders/{created.Id}/acknowledge"), cookie));
        ackResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // Assert — status transitioned
        var getResp = await client.SendAsync(WithCookie(
            new HttpRequestMessage(HttpMethod.Get, $"/api/v1/reminders/{created.Id}"), cookie));
        var final = await getResp.Content.ReadFromJsonAsync<ReminderResponse>();
        final!.Status.Should().Be("Acknowledged");
    }

    [Fact]
    public async Task Acknowledge_AnotherUsersReminder_ReturnsNotFound()
    {
        // Arrange — admin creates a reminder targeted at themself
        using var adminClient = fixture.CreateClientWithoutCookieHandling();
        var (adminCookie, adminId) = await LoginAsync(adminClient, "admin-token");

        var createResp = await adminClient.SendAsync(WithCookie(
            new HttpRequestMessage(HttpMethod.Post, "/api/v1/reminders")
            {
                Content = JsonContent.Create(new
                {
                    taskId = (Guid?)null,
                    deadlineId = (Guid?)null,
                    targetUserAccountId = adminId,
                    channel = "InApp",
                    triggerUtc = DateTime.UtcNow.AddDays(1),
                    rruleExpression = (string?)null,
                }),
            }, adminCookie));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createResp.Content.ReadFromJsonAsync<ReminderResponse>();

        // Act — a different, unrelated user tries to acknowledge admin's reminder
        using var otherClient = fixture.CreateClientWithoutCookieHandling();
        var (otherCookie, _) = await LoginAsync(otherClient, "nonadmin-token");

        var ackResp = await otherClient.SendAsync(WithCookie(
            new HttpRequestMessage(HttpMethod.Post, $"/api/v1/reminders/{created!.Id}/acknowledge"), otherCookie));

        // Assert — the query scopes by TargetUserAccountId == requesting user, so this is a 404,
        // not a 403 (matches AcknowledgeReminderCommandHandler's actual behavior, not guessed).
        ackResp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_WithPastTriggerUtc_ReturnsBadRequest()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();
        var (cookie, userId) = await LoginAsync(client, "admin-token");

        var createResp = await client.SendAsync(WithCookie(
            new HttpRequestMessage(HttpMethod.Post, "/api/v1/reminders")
            {
                Content = JsonContent.Create(new
                {
                    taskId = (Guid?)null,
                    deadlineId = (Guid?)null,
                    targetUserAccountId = userId,
                    channel = "InApp",
                    triggerUtc = DateTime.UtcNow.AddDays(-1),
                    rruleExpression = (string?)null,
                }),
            }, cookie));

        createResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await createResp.Content.ReadAsStringAsync();
        // ProblemDetails JSON escapes non-ASCII, so assert on the field name rather than the
        // (Hungarian, accented) message text — CreateReminderCommandValidator rejects TriggerUtc.
        body.Should().Contain("\"TriggerUtc\"");
        body.Should().Contain("validation");
    }
}
