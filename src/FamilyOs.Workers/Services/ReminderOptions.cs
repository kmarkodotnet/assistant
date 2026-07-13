namespace FamilyOs.Workers.Services;

/// <summary>
/// Configuration for <see cref="DueReminderDispatcher"/>. Bound from the "Reminders"
/// appsettings section; overridable via <c>Reminders__*</c> env vars per the project
/// convention (see DailyDigestOptions).
/// </summary>
public sealed class ReminderOptions
{
    /// <summary>
    /// On startup, catch up on reminders that were due while the process was down, but only
    /// if they went due within this many days — older ones are considered stale and skipped
    /// rather than fired all at once. Default matches the previous hardcoded behavior.
    /// </summary>
    public int CatchUpMaxAgeDays { get; set; } = 14;
}
