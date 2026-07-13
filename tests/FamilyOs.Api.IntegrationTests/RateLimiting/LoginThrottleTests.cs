using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests.RateLimiting;

[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class LoginThrottleTests(FamilyOsTestFixture fixture)
{
    [Fact]
    public async Task SixthFailedLoginAttempt_ReturnsTooManyRequests_WithRetryAfter()
    {
        // Arrange/Act — "not-allowlisted-token" is a validly-signed (fake) Google token for an
        // email that's deliberately absent from the test allowlist, so every attempt is a
        // genuine "failed login" per security-privacy.md §3.4 (default: 5 attempts / 10 min).
        for (var i = 0; i < 5; i++)
        {
            var resp = await fixture.Client.PostAsJsonAsync(
                "/api/v1/auth/login/google", new { idToken = "not-allowlisted-token" });
            resp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        var sixth = await fixture.Client.PostAsJsonAsync(
            "/api/v1/auth/login/google", new { idToken = "not-allowlisted-token" });

        // Assert — locked out, independent of the (disabled-in-tests) global/AI rate limiter
        sixth.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        sixth.Headers.RetryAfter.Should().NotBeNull();
    }
}
