using FamilyOs.Application.Abstractions.Auth;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Auth.Commands;
using FamilyOs.Application.Auth.Dtos;
using FamilyOs.Application.Auth.Options;
using FamilyOs.Application.Auth.Queries;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Users.Commands;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace FamilyOs.Api.Endpoints;

public static class AuthModule
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth");

        // Public endpoint — returns the Google Client ID for the frontend login page
        group.MapGet("/config", (IConfiguration config) =>
            Results.Ok(new { googleClientId = config["Auth:GoogleClientId"] ?? string.Empty }))
            .AllowAnonymous();

        group.MapPost("/login/google", async (LoginGoogleRequest req, ISender sender, HttpContext ctx) =>
        {
            var dto = await sender.Send(new LoginGoogleCommand(req.IdToken));

            var jti = Guid.NewGuid().ToString();
            var claims = new List<Claim>
            {
                new("sub", dto.UserAccountId.ToString()),
                new("family_member_id", dto.FamilyMemberId?.ToString() ?? string.Empty),
                new(ClaimTypes.Role, dto.Role),
                new("jti", jti),
                new(ClaimTypes.Email, dto.Email),
                new(ClaimTypes.Name, dto.DisplayName),
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            await ctx.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties { IsPersistent = true });

            return Results.Ok(dto);
        });

        group.MapPost("/logout", async (ISender sender, HttpContext ctx) =>
        {
            await sender.Send(new LogoutCommand());
            await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).RequireAuthorization("RequireAuthenticated");

        group.MapGet("/me", async (ISender sender) =>
        {
            var dto = await sender.Send(new GetCurrentUserQuery());
            return Results.Ok(dto);
        }).RequireAuthorization("RequireAuthenticated");

        group.MapMethods("/me/preferences", ["PATCH"], async (UpdatePreferencesRequest req, ISender sender) =>
        {
            await sender.Send(new UpdatePreferencesCommand(req.EmailEnabled, req.QuietHoursStart, req.QuietHoursEnd));
            return Results.NoContent();
        }).RequireAuthorization("RequireAuthenticated");

        // DEV-ONLY: test-login endpoint for E2E tests. See ADR-0018 (2026-12-28 kiegészítés).
        // Unconditionally 404 in Production, and 404 unless ALL of: the host environment is
        // Development (not just "!IsProduction" — e.g. Staging must also 404),
        // Auth:TestLogin:Enabled == true, a >=32-char Auth:TestLogin:Secret is configured, and
        // the caller sent a matching X-Test-Login-Secret header. This closes the CRITICAL gap
        // where knowing the bootstrap admin's email alone was enough to impersonate an existing
        // Admin account in any shared non-Production environment.
        group.MapPost("/test-login", async (
            TestLoginRequest req,
            IWebHostEnvironment env,
            IConfiguration configuration,
            IOptions<TestLoginOptions> testLoginOptions,
            IAllowlistService allowlistService,
            IFamilyOsDbContext db,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var options = testLoginOptions.Value;
            var configuredSecret = options.Secret ?? string.Empty;
            var providedSecret = ctx.Request.Headers["X-Test-Login-Secret"].ToString();

            var gateOpen = env.IsDevelopment()
                && options.Enabled
                && configuredSecret.Length >= 32
                && SecretMatches(configuredSecret, providedSecret);

            // Never reveal whether the endpoint "exists but is misconfigured" vs. "doesn't
            // exist" — both paths return the same 404.
            if (!gateOpen)
                return Results.NotFound();

            if (string.IsNullOrWhiteSpace(req.Email))
                return Results.BadRequest("Email is required.");

            var email = req.Email.ToLowerInvariant().Trim();

            // Same allowlist gate as the real Google login — test-login must not be an
            // unrestricted account-creation backdoor in shared (non-Production) environments.
            if (!allowlistService.IsEmailAllowed(email))
                throw new ForbiddenException("A megadott e-mail cím nincs az engedélyezési listán.");

            // The caller can never request Admin directly; only the configured bootstrap
            // admin email may receive it (mirrors LoginGoogleCommandHandler's bootstrap check).
            if (string.Equals(req.Role, nameof(UserRole.Admin), StringComparison.OrdinalIgnoreCase))
            {
                throw new ValidationException(new Dictionary<string, string[]>
                {
                    ["role"] = ["Admin role nem kérhető a test-login végponton."],
                });
            }

            var role = Enum.TryParse<UserRole>(req.Role, ignoreCase: true, out var parsedRole)
                ? parsedRole
                : UserRole.Child;

            var displayName = string.IsNullOrWhiteSpace(req.DisplayName)
                ? email
                : req.DisplayName.Trim();

            var bootstrapAdmin = configuration["Auth:BootstrapAdmin"];
            var isBootstrapEmail = !string.IsNullOrWhiteSpace(bootstrapAdmin)
                && string.Equals(bootstrapAdmin.Trim(), email, StringComparison.OrdinalIgnoreCase);

            // Find or create the user account
            var existingAccount = await db.UserAccounts
                .Include(u => u.FamilyMember)
                .FirstOrDefaultAsync(u => u.Email == email, ct);

            UserAccount account;
            if (existingAccount is not null)
            {
                // An existing Admin account may only be impersonated through test-login if its
                // email is the configured bootstrap admin — otherwise this would let anyone who
                // knows an admin's email address log in as them (the CRITICAL finding this
                // endpoint hardening fixes). Every other existing Admin account: 403.
                if (existingAccount.Role == UserRole.Admin && !isBootstrapEmail)
                {
                    throw new ForbiddenException(
                        "Meglévő admin fiókkal csak a konfigurált bootstrap admin e-mail címmel lehet bejelentkezni a test-login végponton.");
                }

                existingAccount.RecordLogin();
                await db.SaveChangesAsync(ct);
                account = existingAccount;
            }
            else
            {
                var effectiveRole = isBootstrapEmail ? UserRole.Admin : role;

                var familyMember = FamilyMember.Create(
                    displayName: displayName,
                    relation: Relation.Self);
                db.FamilyMembers.Add(familyMember);

                // Use email as a synthetic GoogleSubject for test accounts
                account = UserAccount.Create(
                    familyMemberId: familyMember.Id,
                    googleSubject: $"test|{email}",
                    email: email,
                    displayName: displayName,
                    role: effectiveRole);

                account.RecordLogin();
                db.UserAccounts.Add(account);
                await db.SaveChangesAsync(ct);
            }

            var jti = Guid.NewGuid().ToString();
            var claims = new List<Claim>
            {
                new("sub", account.Id.ToString()),
                new("family_member_id", account.FamilyMemberId.ToString()),
                new(ClaimTypes.Role, account.Role.ToString()),
                new("jti", jti),
                new(ClaimTypes.Email, account.Email),
                new(ClaimTypes.Name, account.DisplayName),
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            await ctx.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties { IsPersistent = true });

            return Results.Ok(new CurrentUserDto(
                UserAccountId: account.Id,
                FamilyMemberId: account.FamilyMemberId,
                DisplayName: account.DisplayName,
                Email: account.Email,
                Role: account.Role.ToString(),
                Preferences: new UserPreferencesDto(
                    EmailEnabled: account.EmailEnabled,
                    QuietHoursStart: account.QuietHoursStart,
                    QuietHoursEnd: account.QuietHoursEnd)));
        }).AllowAnonymous();
    }

    /// <summary>
    /// Constant-time comparison of the configured test-login secret against the caller-supplied
    /// header value, so a timing side-channel can't be used to brute-force the secret
    /// character-by-character. Returns false (without leaking length information beyond what a
    /// length mismatch already implies) when either value is empty or the lengths differ.
    /// </summary>
    private static bool SecretMatches(string configuredSecret, string? providedSecret)
    {
        if (string.IsNullOrEmpty(configuredSecret) || string.IsNullOrEmpty(providedSecret))
            return false;

        var configuredBytes = Encoding.UTF8.GetBytes(configuredSecret);
        var providedBytes = Encoding.UTF8.GetBytes(providedSecret);

        return configuredBytes.Length == providedBytes.Length
            && CryptographicOperations.FixedTimeEquals(configuredBytes, providedBytes);
    }
}

public record LoginGoogleRequest(string IdToken);
public record UpdatePreferencesRequest(bool EmailEnabled, string? QuietHoursStart, string? QuietHoursEnd);
public record TestLoginRequest(string Email, string Role, string DisplayName);
