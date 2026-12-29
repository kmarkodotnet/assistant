using System.Globalization;
using FamilyOs.Application.Abstractions.Notifications;
using FamilyOs.Application.Insights;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using FamilyOs.Infrastructure.Persistence;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FamilyOs.Workers.Services;

/// <summary>
/// Weekly proactive insights (07-llm-melyebb-integracio C3) — a Hangfire RECURRING job (the
/// first one in this codebase; every other AI job is a per-entity <c>BackgroundJob.Enqueue</c>
/// dispatched by <see cref="AiJobScheduler"/>) on the dedicated "ai" queue
/// (06-ai-minoseg-vegrehajtasi-terv F7). Registered once at startup (see Program.cs) via
/// <c>RecurringJob.AddOrUpdate</c>; the <see cref="Insights.WeeklyInsightsOptions.Enabled"/>
/// kill-switch is checked HERE (not by skipping registration) so toggling it is a config-only
/// change, no redeploy needed — "flag-off = semmi nem fut" holds at every poll regardless.
/// Per-user, per-ISO-week idempotency guards against duplicate sends on a manual re-trigger or
/// Hangfire retry, mirroring <see cref="DailyDigestJob"/>'s per-day key.
/// </summary>
public sealed class WeeklyInsightsJob(
    WeeklyInsightsDataGatherer gatherer,
    WeeklyInsightsPlanner planner,
    FamilyOsDbContext db,
    INotificationService notificationService,
    IOptions<WeeklyInsightsOptions> options,
    ILogger<WeeklyInsightsJob> logger)
{
    private static readonly Action<ILogger, Exception?> LogDisabled =
        LoggerMessage.Define(LogLevel.Debug, new EventId(1, nameof(LogDisabled)),
            "WeeklyInsightsJob: Ai:Insights:Enabled=false, skipping.");

    private static readonly Action<ILogger, Guid, int, Exception?> LogInsightsSent =
        LoggerMessage.Define<Guid, int>(LogLevel.Information, new EventId(2, nameof(LogInsightsSent)),
            "WeeklyInsightsJob: sent {Count} insight(s) to user {UserId}.");

    [Queue("ai")]
    public async Task RunAsync(CancellationToken ct)
    {
        if (!options.Value.Enabled)
        {
            LogDisabled(logger, null);
            return;
        }

        var now = DateTime.UtcNow;
        var users = await db.UserAccounts
            .AsNoTracking()
            .Where(u => u.IsActive && u.DeletedUtc == null)
            .ToListAsync(ct);

        foreach (var user in users)
        {
            ct.ThrowIfCancellationRequested();
            await ProcessUserAsync(user, now, ct);
        }
    }

    private async Task ProcessUserAsync(UserAccount user, DateTime now, CancellationToken ct)
    {
        var key = $"weekly-insights-{user.Id}-{ISOWeek.GetYear(now)}-W{ISOWeek.GetWeekOfYear(now):D2}";

        // Prefix match, not exact: 1-3 insight rows may exist under this week's key (one per
        // insight, see below) — any of them existing means this user's week was already
        // processed. No rows at all (empty week, or the model returned nothing citable) is NOT
        // marked as processed, mirroring DailyDigestContent.IsEmpty's "no marker written" rule —
        // a re-run in that case just redundantly (and harmlessly) re-evaluates the same week.
        var already = await db.NotificationFeed
            .AsNoTracking()
            .AnyAsync(n => n.IdempotencyKey != null && n.IdempotencyKey.StartsWith(key), ct);
        if (already)
            return;

        var input = await gatherer.GatherAsync(
            user.Id, user.Role.ToString(), user.FamilyMemberId, now, options.Value.LookbackDays, ct);
        if (input.IsEmpty)
            return;

        var insights = await planner.PlanAsync(input, user.Id, ct);
        if (insights.Count == 0)
            return;

        for (var i = 0; i < insights.Count; i++)
        {
            var insight = insights[i];
            var envelope = new NotificationEnvelope(
                UserId: user.Id,
                Type: "WeeklyInsight",
                Title: "Heti észrevétel",
                Body: insight.Text,
                // A pre-signed proposal token would go stale long before a days-old
                // notification is read — instead this deep-links into the EXISTING
                // Command-mode search flow, where a FRESH token is minted at click-time and
                // the normal confirm-gate applies (07-llm-melyebb-integracio C3: "szigorúan
                // jelzés, sosem cselekvés").
                ActionUrl: insight.SuggestedCommand is { Length: > 0 } cmd
                    ? $"/search?q={Uri.EscapeDataString(cmd)}&mode=Command"
                    : null,
                IdempotencyKey: $"{key}-{i}");

            await notificationService.SendAsync(envelope, NotificationChannel.InApp, ct);
        }

        LogInsightsSent(logger, user.Id, insights.Count, null);
    }
}
