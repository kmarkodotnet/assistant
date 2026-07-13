using FamilyOs.Application.Abstractions.Security;
using Microsoft.AspNetCore.DataProtection;

namespace FamilyOs.Infrastructure.Security;

public sealed class DataProtectionSourceConfigProtector : ISourceConfigProtector
{
    private readonly IDataProtector _protector;

    public DataProtectionSourceConfigProtector(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("FamilyOs.Sources.ConfigJson");
    }

    public string Protect(string plaintext) => _protector.Protect(plaintext);

    public string Unprotect(string protectedText) => _protector.Unprotect(protectedText);
}
