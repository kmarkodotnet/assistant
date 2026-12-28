using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests.Hangfire;

/// <summary>
/// BUG-11 (docs/qa/bugs-2026-12-28.md, REQ-ADMIN-06) — the /hangfire dashboard must be mounted
/// and gated to authenticated Admin users. Anyone else (anonymous, or authenticated but not
/// Admin) must get 404 — never 401/403 — so the route's existence isn't leaked.
/// </summary>
[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class HangfireDashboardTests(FamilyOsTestFixture fixture)
{
    [Fact]
    public async Task GetHangfireDashboard_Anonymous_Returns404()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();

        var resp = await client.GetAsync("/hangfire");

        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetHangfireDashboard_AuthenticatedNonAdmin_Returns404()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();

        var loginResp = await client.PostAsJsonAsync(
            "/api/v1/auth/login/google", new { idToken = "nonadmin-token" });
        loginResp.EnsureSuccessStatusCode();
        var sessionCookie = loginResp.Headers.GetValues("Set-Cookie").First().Split(';')[0];

        var req = new HttpRequestMessage(HttpMethod.Get, "/hangfire");
        req.Headers.Add("Cookie", sessionCookie);
        var resp = await client.SendAsync(req);

        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetHangfireDashboard_Admin_Returns200()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();

        var loginResp = await client.PostAsJsonAsync(
            "/api/v1/auth/login/google", new { idToken = "admin-token" });
        loginResp.EnsureSuccessStatusCode();
        var sessionCookie = loginResp.Headers.GetValues("Set-Cookie").First().Split(';')[0];

        var req = new HttpRequestMessage(HttpMethod.Get, "/hangfire");
        req.Headers.Add("Cookie", sessionCookie);
        var resp = await client.SendAsync(req);

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
