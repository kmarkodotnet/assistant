using FamilyOs.Application.Abstractions.Auth;
using FamilyOs.Application.Common.Errors;

namespace FamilyOs.Api.IntegrationTests.Fakes;

public sealed class FakeGoogleTokenValidator : IGoogleTokenValidator
{
    public Task<GoogleClaimsResult> ValidateAsync(string idToken)
    {
        if (idToken == "admin-token")
        {
            return Task.FromResult(new GoogleClaimsResult(
                Email: "admin@test.com",
                GoogleSubject: "google_admin_123",
                Name: "Test Admin"));
        }

        // A validly-signed Google token for an email that is deliberately NOT on the test
        // allowlist — lets tests exercise the allowlist-rejection / login-throttle path
        // (a real ForbiddenException from the token itself doesn't count as a "failed login"
        // per security-privacy.md §3.4; only a rejected-but-authentic token does).
        if (idToken == "not-allowlisted-token")
        {
            return Task.FromResult(new GoogleClaimsResult(
                Email: "not-allowlisted@test.local",
                GoogleSubject: "google_not_allowlisted_999",
                Name: "Not Allowlisted"));
        }

        // An allowlisted, non-admin user — no PendingInvite/BootstrapAdmin match, so
        // LoginGoogleCommandHandler defaults it to role=Child. Lets tests exercise
        // "authenticated but not admin" (403) without touching the admin account.
        if (idToken == "nonadmin-token")
        {
            return Task.FromResult(new GoogleClaimsResult(
                Email: "nonadmin@test.local",
                GoogleSubject: "google_nonadmin_456",
                Name: "Non Admin"));
        }

        // BUG-6: any other token simulates a Google-side validation failure (malformed,
        // bad signature, expired, ...) — the real GoogleTokenValidator converts the SDK's
        // InvalidJwtException into this same UnauthorizedException (401), never a 403/500.
        throw new UnauthorizedException("Az azonosítási token érvénytelen vagy lejárt.");
    }
}
