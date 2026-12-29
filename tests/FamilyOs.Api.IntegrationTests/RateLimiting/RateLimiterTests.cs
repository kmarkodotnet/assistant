using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests.RateLimiting;

[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class RateLimiterTests(FamilyOsTestFixture fixture)
{
    private static async Task LoginAsync(HttpClient client)
    {
        var resp = await client.PostAsJsonAsync("/api/v1/auth/login/google", new { idToken = "admin-token" });
        resp.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task ExceedingGlobalLimit_Returns429_WithRetryAfterHeader()
    {
        // Arrange — a tiny global limit so the test doesn't need 100 real requests
        using var client = fixture.CreateClientWithRateLimiting(globalPermitLimit: 2, aiPermitLimit: 100);
        await LoginAsync(client);

        // Act — the global limiter covers every endpoint, including plain heartbeat
        HttpResponseMessage? last = null;
        for (var i = 0; i < 3; i++)
            last = await client.GetAsync("/api/v1/system/heartbeat");

        // Assert
        last!.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        last.Headers.RetryAfter.Should().NotBeNull();

        var body = await last.Content.ReadAsStringAsync();
        body.Should().Contain("too-many-requests");
    }

    [Fact]
    public async Task AiPartition_IsStricterThanGlobalLimit()
    {
        // Arrange — global limit generous, AI-specific limit tiny
        using var client = fixture.CreateClientWithRateLimiting(globalPermitLimit: 100, aiPermitLimit: 2);
        await LoginAsync(client);

        // Act — POST /api/v1/search carries the "ai" policy
        HttpResponseMessage? last = null;
        for (var i = 0; i < 3; i++)
        {
            last = await client.PostAsJsonAsync(
                "/api/v1/search",
                new { query = "test", mode = "Qa" });
        }

        // Assert — rejected by the stricter AI partition well before the global limit
        last!.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task NonAiEndpoint_NotAffectedByAiPartitionLimit()
    {
        // Arrange — AI limit tiny, but this test never calls an AI-tagged endpoint
        using var client = fixture.CreateClientWithRateLimiting(globalPermitLimit: 100, aiPermitLimit: 1);
        await LoginAsync(client);

        // Act
        HttpResponseMessage? last = null;
        for (var i = 0; i < 5; i++)
            last = await client.GetAsync("/api/v1/system/heartbeat");

        // Assert — the AI partition's low limit never applies to this endpoint
        last!.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
