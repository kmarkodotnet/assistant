using FamilyOs.Application.Auth;
using FamilyOs.Application.Common.Options;
using Microsoft.Extensions.Options;

namespace FamilyOs.Application.Tests.Auth;

public sealed class FailedLoginThrottleTests
{
    private sealed class FakeTimeProvider : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    private const string Email = "user@test.com";
    private const string Ip = "10.0.0.1";

    private static (FailedLoginThrottle Throttle, FakeTimeProvider Clock) Build(
        int maxFailedAttempts = 5, int windowMinutes = 10, int lockoutMinutes = 15)
    {
        var clock = new FakeTimeProvider();
        var options = Options.Create(new LoginThrottleOptions
        {
            MaxFailedAttempts = maxFailedAttempts,
            WindowMinutes = windowMinutes,
            LockoutMinutes = lockoutMinutes,
        });
        return (new FailedLoginThrottle(clock, options), clock);
    }

    [Fact]
    public void IsLockedOut_BeforeAnyFailures_ReturnsFalse()
    {
        var (throttle, _) = Build();
        throttle.IsLockedOut(Email, Ip).Should().BeFalse();
    }

    [Fact]
    public void RecordFailure_FewerThanThreshold_DoesNotLockOut()
    {
        var (throttle, _) = Build(maxFailedAttempts: 5);

        for (var i = 0; i < 4; i++)
            throttle.RecordFailure(Email, Ip);

        throttle.IsLockedOut(Email, Ip).Should().BeFalse();
    }

    [Fact]
    public void RecordFailure_ReachesThreshold_LocksOut()
    {
        var (throttle, _) = Build(maxFailedAttempts: 5);

        for (var i = 0; i < 5; i++)
            throttle.RecordFailure(Email, Ip);

        throttle.IsLockedOut(Email, Ip).Should().BeTrue();
    }

    [Fact]
    public void IsLockedOut_AfterLockoutWindowElapses_ReturnsFalseAgain()
    {
        var (throttle, clock) = Build(maxFailedAttempts: 5, lockoutMinutes: 15);

        for (var i = 0; i < 5; i++)
            throttle.RecordFailure(Email, Ip);
        throttle.IsLockedOut(Email, Ip).Should().BeTrue();

        clock.UtcNow = clock.UtcNow.AddMinutes(15).AddSeconds(1);

        throttle.IsLockedOut(Email, Ip).Should().BeFalse();
    }

    [Fact]
    public void RecordSuccess_ClearsCounterAndLockout()
    {
        var (throttle, _) = Build(maxFailedAttempts: 5);

        for (var i = 0; i < 5; i++)
            throttle.RecordFailure(Email, Ip);
        throttle.IsLockedOut(Email, Ip).Should().BeTrue();

        throttle.RecordSuccess(Email, Ip);

        throttle.IsLockedOut(Email, Ip).Should().BeFalse();
        // And the counter really reset — another 4 failures (below threshold) still don't lock out.
        for (var i = 0; i < 4; i++)
            throttle.RecordFailure(Email, Ip);
        throttle.IsLockedOut(Email, Ip).Should().BeFalse();
    }

    [Fact]
    public void RecordFailure_DifferentIpSameEmail_TracksIndependently()
    {
        var (throttle, _) = Build(maxFailedAttempts: 5);

        for (var i = 0; i < 5; i++)
            throttle.RecordFailure(Email, "10.0.0.1");

        throttle.IsLockedOut(Email, "10.0.0.1").Should().BeTrue();
        throttle.IsLockedOut(Email, "10.0.0.2").Should().BeFalse();
    }

    [Fact]
    public void RecordFailure_OutsideWindow_ResetsCountInsteadOfAccumulating()
    {
        var (throttle, clock) = Build(maxFailedAttempts: 5, windowMinutes: 10);

        for (var i = 0; i < 4; i++)
            throttle.RecordFailure(Email, Ip);

        // Window elapses without reaching the threshold.
        clock.UtcNow = clock.UtcNow.AddMinutes(10).AddSeconds(1);

        // A single new failure should count as "1 in a fresh window", not "5th in the old one".
        throttle.RecordFailure(Email, Ip);

        throttle.IsLockedOut(Email, Ip).Should().BeFalse();
    }
}
