using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests;

[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class OpenApiRouteTests(FamilyOsTestFixture fixture)
{
    [Fact]
    public async Task GetOpenApiJson_Anonymous_ReturnsUnauthorized()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();

        var resp = await client.GetAsync("/openapi/v1.json");

        resp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetOpenApiJson_Admin_ReturnsOk()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();

        var loginResp = await client.PostAsJsonAsync(
            "/api/v1/auth/login/google", new { idToken = "admin-token" });
        loginResp.EnsureSuccessStatusCode();
        var sessionCookie = loginResp.Headers.GetValues("Set-Cookie").First().Split(';')[0];

        var req = new HttpRequestMessage(HttpMethod.Get, "/openapi/v1.json");
        req.Headers.Add("Cookie", sessionCookie);
        var resp = await client.SendAsync(req);

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetOpenApiJson_NonAdmin_ReturnsForbidden()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();

        var loginResp = await client.PostAsJsonAsync(
            "/api/v1/auth/login/google", new { idToken = "nonadmin-token" });
        loginResp.EnsureSuccessStatusCode();
        var sessionCookie = loginResp.Headers.GetValues("Set-Cookie").First().Split(';')[0];

        var req = new HttpRequestMessage(HttpMethod.Get, "/openapi/v1.json");
        req.Headers.Add("Cookie", sessionCookie);
        var resp = await client.SendAsync(req);

        resp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetOpenApiJson_AvailableInProductionEnvironment_NotJustDevelopment()
    {
        // The JSON route must NOT be Development-only (only Swagger UI is) — verified
        // against a host explicitly forced into Production, per the card's decision.
        using var client = fixture.CreateClientWithEnvironment("Production");

        var loginResp = await client.PostAsJsonAsync(
            "/api/v1/auth/login/google", new { idToken = "admin-token" });
        loginResp.EnsureSuccessStatusCode();

        var resp = await client.GetAsync("/openapi/v1.json");

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
