namespace FamilyOs.Application.Auth.Options;

/// <summary>
/// Gates the dev-only POST /api/v1/auth/test-login endpoint (ADR-0018 / ADR-0020).
/// Binds to "Auth:TestLogin" (env: Auth__TestLogin__Enabled, Auth__TestLogin__Secret).
/// Even with Enabled=true and a valid Secret, the endpoint still 404s outside
/// IWebHostEnvironment.IsDevelopment() — see AuthModule.MapAuthEndpoints.
/// </summary>
public sealed class TestLoginOptions
{
    public const string Section = "Auth:TestLogin";

    public bool Enabled { get; set; }
    public string Secret { get; set; } = string.Empty;
}
