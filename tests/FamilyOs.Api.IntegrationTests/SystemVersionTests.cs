using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests;

[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class SystemVersionTests(FamilyOsTestFixture fixture)
{
    [Fact]
    public async Task GetVersion_Anonymous_ReturnsUnauthorized()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();

        var resp = await client.GetAsync("/api/v1/system/version");

        resp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetVersion_Authenticated_ReturnsOkWithNonEmptyVersion()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();

        var loginResp = await client.PostAsJsonAsync(
            "/api/v1/auth/login/google", new { idToken = "admin-token" });
        loginResp.EnsureSuccessStatusCode();
        var sessionCookie = loginResp.Headers.GetValues("Set-Cookie").First().Split(';')[0];

        var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/system/version");
        req.Headers.Add("Cookie", sessionCookie);
        var resp = await client.SendAsync(req);

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await resp.Content.ReadFromJsonAsync<VersionResponse>();
        body.Should().NotBeNull();
        body!.Version.Should().NotBeNullOrWhiteSpace();
    }

    private sealed record VersionResponse(string? Version, string? Commit);
}
