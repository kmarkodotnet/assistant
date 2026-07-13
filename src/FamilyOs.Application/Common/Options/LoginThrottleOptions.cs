namespace FamilyOs.Application.Common.Options;

/// <summary>Bound from "RateLimiting:Login" (security-privacy.md §3.4).</summary>
public sealed class LoginThrottleOptions
{
    public bool Enabled { get; set; } = true;
    public int MaxFailedAttempts { get; set; } = 5;
    public int WindowMinutes { get; set; } = 10;
    public int LockoutMinutes { get; set; } = 15;
}
