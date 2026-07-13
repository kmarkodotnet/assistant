using System.Collections.Concurrent;
using FamilyOs.Application.Abstractions.Auth;
using FamilyOs.Application.Common.Options;
using Microsoft.Extensions.Options;

namespace FamilyOs.Application.Auth;

/// <summary>
/// Registered as a singleton — deliberately a plain ConcurrentDictionary rather than
/// IMemoryCache (same rationale as ToolCallReplayGuard): small, short-lived state, no need
/// for a new dependency. TimeProvider is injected so tests can fast-forward the lockout
/// window deterministically instead of sleeping.
/// </summary>
public sealed class FailedLoginThrottle(TimeProvider timeProvider, IOptions<LoginThrottleOptions> options)
    : IFailedLoginThrottle
{
    private sealed class Entry
    {
        public int Count;
        public DateTimeOffset WindowStartUtc;
        public DateTimeOffset? LockedUntilUtc;
    }

    private readonly ConcurrentDictionary<string, Entry> _entries = new();

    public bool IsLockedOut(string email, string ipAddress)
    {
        if (!_entries.TryGetValue(BuildKey(email, ipAddress), out var entry))
            return false;

        return entry.LockedUntilUtc is { } lockedUntil && lockedUntil > timeProvider.GetUtcNow();
    }

    public void RecordFailure(string email, string ipAddress)
    {
        var opts = options.Value;
        var now = timeProvider.GetUtcNow();
        var window = TimeSpan.FromMinutes(opts.WindowMinutes);

        var entry = _entries.AddOrUpdate(
            BuildKey(email, ipAddress),
            _ => new Entry { Count = 1, WindowStartUtc = now },
            (_, existing) =>
            {
                if (now - existing.WindowStartUtc > window)
                {
                    // Previous window expired — start counting fresh.
                    existing.Count = 1;
                    existing.WindowStartUtc = now;
                }
                else
                {
                    existing.Count++;
                }

                return existing;
            });

        if (entry.Count >= opts.MaxFailedAttempts)
            entry.LockedUntilUtc = now.AddMinutes(opts.LockoutMinutes);
    }

    public void RecordSuccess(string email, string ipAddress)
        => _entries.TryRemove(BuildKey(email, ipAddress), out _);

    private static string BuildKey(string email, string ipAddress)
        => $"{email.Trim().ToLowerInvariant()}:{ipAddress}";
}
