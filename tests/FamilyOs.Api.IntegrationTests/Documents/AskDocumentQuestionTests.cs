using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests.Documents;

/// <summary>
/// Endpoint-integration coverage for POST /api/v1/documents/{id}/ask
/// (07-llm-melyebb-integracio A3) — focuses on RBAC (private/foreign document → 403,
/// unknown id → 404) and the RBAC-allowed path, not LLM answer quality (that needs a real
/// Ollama + processed chunks, covered by the eval harness instead).
/// </summary>
[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class AskDocumentQuestionTests(FamilyOsTestFixture fixture)
{
    private static async Task<string> LoginAsync(HttpClient client, string idToken)
    {
        var resp = await client.PostAsJsonAsync("/api/v1/auth/login/google", new { idToken });
        resp.EnsureSuccessStatusCode();
        return resp.Headers.GetValues("Set-Cookie").First().Split(';')[0];
    }

    private static async Task<Guid> UploadAsync(HttpClient client, string sessionCookie, bool isPrivate)
    {
        // Egyedi tartalom: a SHA256-alapú dedupe miatt nem ütközhet más tesztek "%PDF-1.x" fejlécű fájljaival (korábban véletlen byte, 1/9 eséllyel 409).
        using var ms = new MemoryStream([0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34, .. Guid.NewGuid().ToByteArray()]);
        using var form = new MultipartFormDataContent();
        form.Add(new StreamContent(ms), "file", $"ask-test-{Guid.NewGuid():N}.pdf");
        form.Add(new StringContent(isPrivate.ToString()), "isPrivate");

        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/documents") { Content = form };
        req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        req.Headers.Add("Cookie", sessionCookie);

        var resp = await client.SendAsync(req);
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<UploadResponse>();
        return body!.Id;
    }

    private static HttpRequestMessage AskRequest(string sessionCookie, Guid documentId, string question) => new(
        HttpMethod.Post, $"/api/v1/documents/{documentId}/ask")
    {
        Content = JsonContent.Create(new { question }),
        Headers = { { "Cookie", sessionCookie } },
    };

    [Fact]
    public async Task Ask_OwnDocument_ReturnsOk()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();
        var sessionCookie = await LoginAsync(client, "admin-token");
        var documentId = await UploadAsync(client, sessionCookie, isPrivate: false);

        var resp = await client.SendAsync(AskRequest(sessionCookie, documentId, "Mennyi az önrész?"));

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Ask_ForeignPrivateDocument_ReturnsForbidden()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();
        var ownerCookie = await LoginAsync(client, "admin-token");
        var documentId = await UploadAsync(client, ownerCookie, isPrivate: true);

        var otherCookie = await LoginAsync(client, "nonadmin-token"); // different user, role Child
        var resp = await client.SendAsync(AskRequest(otherCookie, documentId, "Mennyi az önrész?"));

        resp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Ask_UnknownDocumentId_ReturnsNotFound()
    {
        using var client = fixture.CreateClientWithoutCookieHandling();
        var sessionCookie = await LoginAsync(client, "admin-token");

        var resp = await client.SendAsync(AskRequest(sessionCookie, Guid.NewGuid(), "Mennyi az önrész?"));

        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private sealed record UploadResponse(Guid Id);
}
