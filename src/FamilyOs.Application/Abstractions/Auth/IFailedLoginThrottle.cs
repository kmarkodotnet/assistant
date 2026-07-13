namespace FamilyOs.Application.Abstractions.Auth;

/// <summary>
/// In-memory, best-effort failed-login throttle (security-privacy.md §3.4): 5 failed
/// attempts within a rolling window locks out the (email, ipAddress) pair for a fixed
/// duration. Only failed attempts count — this is not the general request-rate limiter.
/// </summary>
public interface IFailedLoginThrottle
{
    bool IsLockedOut(string email, string ipAddress);

    void RecordFailure(string email, string ipAddress);

    void RecordSuccess(string email, string ipAddress);
}
