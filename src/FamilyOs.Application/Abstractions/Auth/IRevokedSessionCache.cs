namespace FamilyOs.Application.Abstractions.Auth;

/// <summary>
/// Lets the revocation path (logout, future kill-session) evict a just-revoked jti from
/// RevokedSessionChecker's cache immediately, instead of waiting out its TTL.
/// </summary>
public interface IRevokedSessionCache
{
    void Invalidate(string jti);
}
