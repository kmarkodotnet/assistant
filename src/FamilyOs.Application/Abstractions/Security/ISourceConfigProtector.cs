namespace FamilyOs.Application.Abstractions.Security;

/// <summary>
/// Encrypts/decrypts a <c>Source.ConfigJson</c> blob (e.g. the Gmail refresh token) at rest.
/// Kept as an Application-layer abstraction so handlers stay unit-testable without pulling in
/// ASP.NET Core Data Protection.
/// </summary>
public interface ISourceConfigProtector
{
    string Protect(string plaintext);

    string Unprotect(string protectedText);
}
