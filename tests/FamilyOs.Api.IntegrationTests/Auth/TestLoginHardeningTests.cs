using System.Net;
using System.Net.Http.Json;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests.Auth;

/// <summary>
/// Hardening tests for the dev-only POST /api/v1/auth/test-login endpoint (ADR-0018, updated
/// 2026-12-28 after a CRITICAL code-review finding: knowing an existing admin's email alone was
/// enough to impersonate that account in any shared non-Production environment). Covers both
/// the "does the endpoint even respond" gate (environment + Enabled flag + secret header) and
/// the "can this request impersonate an existing Admin" gate.
/// </summary>
[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class TestLoginHardeningTests(FamilyOsTestFixture fixture)
{
    private static HttpRequestMessage BuildRequest(object body, string? secret)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/test-login")
        {
            Content = JsonContent.Create(body),
        };
        if (secret is not null)
            request.Headers.Add("X-Test-Login-Secret", secret);
        return request;
    }

    [Fact]
    public async Task TestLogin_InProduction_Returns404_Unconditionally()
    {
        // Arrange — a separate host instance with the environment forced to Production, even
        // with a correct secret header: the environment gate alone must still block it.
        using var prodClient = fixture.CreateClientWithEnvironment("Production");

        // Act
        var resp = await prodClient.SendAsync(BuildRequest(
            new { email = "admin@test.com", role = "Adult", displayName = "Prod Attempt" },
            FamilyOsTestFixture.TestLoginSecret));

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task TestLogin_StagingEnvironment_Returns404()
    {
        // Arrange — Staging is neither Production nor Development; the gate requires
        // IsDevelopment() specifically, so a shared Staging environment must also 404.
        using var stagingClient = fixture.CreateClientWithEnvironment("Staging");

        // Act
        var resp = await stagingClient.SendAsync(BuildRequest(
            new { email = "admin@test.com", role = "Adult", displayName = "Staging Attempt" },
            FamilyOsTestFixture.TestLoginSecret));

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task TestLogin_Disabled_Returns404()
    {
        // Arrange — Development + correct secret, but Auth:TestLogin:Enabled = false.
        using var disabledClient = fixture.CreateClientWithTestLoginDisabled();

        // Act
        var resp = await disabledClient.SendAsync(BuildRequest(
            new { email = "admin@test.com", role = "Adult", displayName = "Disabled Attempt" },
            FamilyOsTestFixture.TestLoginSecret));

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task TestLogin_MissingSecretHeader_Returns404()
    {
        // Act — no X-Test-Login-Secret header at all.
        var resp = await fixture.Client.SendAsync(BuildRequest(
            new { email = "admin@test.com", role = "Adult", displayName = "No Secret" },
            secret: null));

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task TestLogin_WrongSecretHeader_Returns404()
    {
        // Act
        var resp = await fixture.Client.SendAsync(BuildRequest(
            new { email = "admin@test.com", role = "Adult", displayName = "Wrong Secret" },
            secret: "this-is-not-the-configured-secret-but-is-also-32chars"));

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task TestLogin_EmailNotOnAllowlist_Returns403()
    {
        // Act
        var resp = await fixture.Client.SendAsync(BuildRequest(
            new { email = "not-allowed@test.com", role = "Adult", displayName = "Nobody" },
            FamilyOsTestFixture.TestLoginSecret));

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TestLogin_RequestsAdminRole_Returns400()
    {
        // Act
        var resp = await fixture.Client.SendAsync(BuildRequest(
            new { email = "admin@test.com", role = "Admin", displayName = "Sneaky Admin" },
            FamilyOsTestFixture.TestLoginSecret));

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task TestLogin_ExistingNonBootstrapAdmin_Returns403()
    {
        // Arrange — seed an existing Admin account directly in the DB whose email is on the
        // allowlist but does NOT match Auth:BootstrapAdmin ("admin@test.com" per the fixture).
        // This is the exact scenario the CRITICAL finding covered: a pre-existing admin account
        // reachable by email alone. It must be rejected even though the allowlist and secret
        // gates both pass.
        const string rogueAdminEmail = "rogueadmin@test.local";
        var db = fixture.ResolveService<IFamilyOsDbContext>();

        var familyMember = FamilyMember.Create(displayName: "Rogue Admin", relation: Relation.Self);
        db.FamilyMembers.Add(familyMember);

        var rogueAdmin = UserAccount.Create(
            familyMemberId: familyMember.Id,
            googleSubject: $"google_{Guid.NewGuid():N}",
            email: rogueAdminEmail,
            displayName: "Rogue Admin",
            role: UserRole.Admin);
        db.UserAccounts.Add(rogueAdmin);
        await db.SaveChangesAsync(CancellationToken.None);

        // Act
        var resp = await fixture.Client.SendAsync(BuildRequest(
            new { email = rogueAdminEmail, role = "Adult", displayName = "Impersonation Attempt" },
            FamilyOsTestFixture.TestLoginSecret));

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TestLogin_ConfiguredSecretShorterThan32Chars_Returns404()
    {
        // Arrange — Development + Enabled=true, but the CONFIGURED secret is too short. Even a
        // caller who knows and sends that exact short value must get 404: weak secrets are
        // refused outright rather than accepted.
        const string shortSecret = "too-short-secret";
        using var weakClient = fixture.CreateClientWithTestLoginSecret(shortSecret);

        // Act
        var resp = await weakClient.SendAsync(BuildRequest(
            new { email = "admin@test.com", role = "Adult", displayName = "Weak Secret" },
            shortSecret));

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task TestLogin_ExistingBootstrapAdmin_ReturnsOk_WithAdminRole()
    {
        // Arrange — make sure the bootstrap admin account already EXISTS as Admin (the real
        // Google login path creates it with the fixture's "admin-token"). This is the positive
        // branch of the existing-Admin rule: the configured bootstrap e-mail is the one Admin
        // identity test-login may still sign in as, and the stored Admin role must be kept.
        var googleLogin = await fixture.Client.PostAsJsonAsync(
            "/api/v1/auth/login/google", new { idToken = "admin-token" });
        googleLogin.EnsureSuccessStatusCode();

        // Act
        var resp = await fixture.Client.SendAsync(BuildRequest(
            new { email = "admin@test.com", role = "Adult", displayName = "Bootstrap Admin" },
            FamilyOsTestFixture.TestLoginSecret));

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await resp.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        body.GetProperty("role").GetString().Should().Be("Admin");
    }

    [Fact]
    public async Task TestLogin_ValidSecretAndAllowlistedAdult_ReturnsOk()
    {
        // Act — correct Development environment, Enabled=true, correct secret, allowlisted
        // non-Admin email, non-Admin role requested.
        var resp = await fixture.Client.SendAsync(BuildRequest(
            new { email = "admin@test.com", role = "Adult", displayName = "Test User" },
            FamilyOsTestFixture.TestLoginSecret));

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
