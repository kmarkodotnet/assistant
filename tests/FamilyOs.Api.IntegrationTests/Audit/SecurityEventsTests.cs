using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests.Audit;

/// <summary>
/// BUG-14 (docs/qa/bugs-2026-12-28.md): a GET /api/v1/audit-log/security-events minden
/// hívásra 500-at adott, mert a szűrő tömbön hívott Contains a C# 14 first-class span
/// feloldással a MemoryExtensions.Contains-ra kötődött, amit az EF Core nem tud SQL-re
/// fordítani. Ez a teszt a végpontot valódi Postgres ellen hajtja végre, így a LINQ→SQL
/// fordítás ténylegesen lefut.
/// </summary>
[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class SecurityEventsTests(FamilyOsTestFixture fixture)
{
    [Fact]
    public async Task SecurityEvents_AsAdmin_Returns200_WithLoginEventIncluded()
    {
        // Arrange — the Google login itself writes a Login audit event, so the list is non-empty.
        var login = await fixture.Client.PostAsJsonAsync("/api/v1/auth/login/google", new { idToken = "admin-token" });
        login.EnsureSuccessStatusCode();

        // Act
        var resp = await fixture.Client.GetAsync("/api/v1/audit-log/security-events");

        // Assert
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        body.ValueKind.Should().Be(JsonValueKind.Array);
        body.EnumerateArray()
            .Select(e => e.GetProperty("action").GetString())
            .Should().Contain("Login");
    }

    [Fact]
    public async Task SecurityEvents_WithDateWindow_Returns200()
    {
        var login = await fixture.Client.PostAsJsonAsync("/api/v1/auth/login/google", new { idToken = "admin-token" });
        login.EnsureSuccessStatusCode();

        var from = DateTime.UtcNow.AddDays(-1).ToString("O");
        var to = DateTime.UtcNow.AddMinutes(5).ToString("O");
        var resp = await fixture.Client.GetAsync($"/api/v1/audit-log/security-events?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}");

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
