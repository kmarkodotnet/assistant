using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests;

[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class RevokedSessionCacheTests(FamilyOsTestFixture fixture)
{
    [Fact]
    public async Task Logout_InvalidatesRevokedSessionCacheImmediately()
    {
        // Arrange — a cookie-less client so we fully control the "Cookie" header per request;
        // that way logout's client-side cookie-clearing can't mask whether the *server* still
        // accepts the old jti (which is exactly what the T9 cache-invalidation fix must prevent).
        using var client = fixture.CreateClientWithoutCookieHandling();

        var loginResp = await client.PostAsJsonAsync(
            "/api/v1/auth/login/google", new { idToken = "admin-token" });
        loginResp.EnsureSuccessStatusCode();

        var sessionCookie = loginResp.Headers.GetValues("Set-Cookie").First().Split(';')[0];

        // Sanity check — the session is valid and gets cached (isRevoked=false) by
        // RevokedSessionChecker on this first authenticated call.
        var meReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        meReq.Headers.Add("Cookie", sessionCookie);
        (await client.SendAsync(meReq)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Act — revoke via logout, using the same session
        var logoutReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
        logoutReq.Headers.Add("Cookie", sessionCookie);
        var logoutResp = await client.SendAsync(logoutReq);
        logoutResp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Assert — the very next request with the now-revoked jti is rejected immediately;
        // without cache invalidation this would still read the cached "not revoked" value
        // (30 s TTL) and incorrectly succeed.
        var meAfterLogoutReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        meAfterLogoutReq.Headers.Add("Cookie", sessionCookie);
        var meAfterLogoutResp = await client.SendAsync(meAfterLogoutReq);
        meAfterLogoutResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
