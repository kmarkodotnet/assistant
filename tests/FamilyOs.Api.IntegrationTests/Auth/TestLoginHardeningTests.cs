using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests.Auth;

[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class TestLoginHardeningTests(FamilyOsTestFixture fixture)
{
    [Fact]
    public async Task TestLogin_InProduction_Returns404_Unconditionally()
    {
        // Arrange — a separate host instance with the environment forced to Production
        using var prodClient = fixture.CreateClientWithEnvironment("Production");

        // Act
        var resp = await prodClient.PostAsJsonAsync(
            "/api/v1/auth/test-login",
            new { email = "admin@test.com", role = "Adult", displayName = "Prod Attempt" });

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task TestLogin_EmailNotOnAllowlist_Returns403()
    {
        // Act
        var resp = await fixture.Client.PostAsJsonAsync(
            "/api/v1/auth/test-login",
            new { email = "not-allowed@test.com", role = "Adult", displayName = "Nobody" });

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TestLogin_RequestsAdminRole_Returns400()
    {
        // Act
        var resp = await fixture.Client.PostAsJsonAsync(
            "/api/v1/auth/test-login",
            new { email = "admin@test.com", role = "Admin", displayName = "Sneaky Admin" });

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task TestLogin_ValidNonAdminRequest_ReturnsOk()
    {
        // Act
        var resp = await fixture.Client.PostAsJsonAsync(
            "/api/v1/auth/test-login",
            new { email = "admin@test.com", role = "Adult", displayName = "Test User" });

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
