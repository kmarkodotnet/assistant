using FamilyOs.Application.Abstractions.Auth;
using Microsoft.Extensions.Configuration;

namespace FamilyOs.Infrastructure.Auth;

public sealed class AllowlistService : IAllowlistService
{
    private readonly HashSet<string> _allowedEmails;

    public AllowlistService(IConfiguration configuration)
    {
        var section = configuration.GetSection("Auth:AllowedEmails");

        // Indexed child keys (Auth:AllowedEmails:0, :1, ...) bind correctly via Get<string[]>().
        var indexed = section.Get<string[]>() ?? Array.Empty<string>();

        // A single scalar value (e.g. docker-compose's `Auth__AllowedEmails: a,b,c`) does NOT
        // bind as an array — ConfigurationBinder only builds arrays from indexed child keys.
        // Fall back to splitting the raw scalar on comma/semicolon so the documented
        // .env.example format (comma-separated list in one env var) also works.
        var raw = section.Value;
        var fromScalar = string.IsNullOrWhiteSpace(raw)
            ? Array.Empty<string>()
            : raw.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        var bootstrap = configuration["Auth:BootstrapAdmin"];

        _allowedEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var email in indexed.Concat(fromScalar))
        {
            _allowedEmails.Add(email.Trim().ToLowerInvariant());
        }
        if (!string.IsNullOrWhiteSpace(bootstrap))
            _allowedEmails.Add(bootstrap.Trim().ToLowerInvariant());
    }

    public bool IsEmailAllowed(string email)
        => !string.IsNullOrWhiteSpace(email) && _allowedEmails.Contains(email.Trim().ToLowerInvariant());
}
