using FamilyOs.Application.Abstractions.Auth;
using FamilyOs.Application.Common.Errors;
using Google.Apis.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace FamilyOs.Infrastructure.Auth;

public sealed class GoogleTokenValidator(
    IConfiguration configuration,
    ILogger<GoogleTokenValidator> logger) : IGoogleTokenValidator
{
    private static readonly Action<ILogger, Exception?> LogInvalidToken =
        LoggerMessage.Define(
            LogLevel.Warning,
            new EventId(1, "GoogleTokenValidationFailed"),
            "Google id_token validation failed");

    public async Task<GoogleClaimsResult> ValidateAsync(string idToken)
    {
        var clientId = configuration["Auth:GoogleClientId"]
            ?? throw new InvalidOperationException("Auth:GoogleClientId is not configured.");

        GoogleJsonWebSignature.Payload payload;
        try
        {
            payload = await GoogleJsonWebSignature.ValidateAsync(
                idToken,
                new GoogleJsonWebSignature.ValidationSettings
                {
                    Audience = [clientId],
                });
        }
        catch (InvalidJwtException ex)
        {
            // The detailed reason (expired, bad signature, wrong audience, ...) is an
            // internal/diagnostic detail only — the client gets a generic 401, the reason goes to the log.
            LogInvalidToken(logger, ex);
            throw new UnauthorizedException("Az azonosítási token érvénytelen vagy lejárt.");
        }

        return new GoogleClaimsResult(
            Email: payload.Email,
            GoogleSubject: payload.Subject,
            Name: payload.Name ?? payload.Email);
    }
}
