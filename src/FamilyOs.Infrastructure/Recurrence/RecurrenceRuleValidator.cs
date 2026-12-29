using FamilyOs.Application.Abstractions.Recurrence;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;

namespace FamilyOs.Infrastructure.Recurrence;

/// <summary>
/// BUG-8 (docs/qa/bugs-2026-12-28.md) — syntax-validates an RRULE expression using the same
/// Ical.Net parser as <see cref="IcalRecurrenceEvaluator"/>, so an invalid expression is
/// rejected at reminder-creation time (400) instead of only failing later, silently, in
/// FamilyOs.Workers' DueReminderDispatcher.
/// </summary>
public sealed class RecurrenceRuleValidator : IRecurrenceRuleValidator
{
    public bool IsValid(string rruleExpression)
    {
        if (string.IsNullOrWhiteSpace(rruleExpression))
            return false;

        try
        {
            var calendarEvent = new CalendarEvent
            {
                Start = new CalDateTime(DateTime.UtcNow),
                RecurrenceRules = [new RecurrencePattern(rruleExpression)],
            };

            // RecurrencePattern's constructor accepts some syntactically malformed strings
            // without throwing — only GetOccurrences actually parses FREQ/BYxxx and friends,
            // so force evaluation here to surface the real parse error.
            _ = calendarEvent.GetOccurrences(DateTime.UtcNow, DateTime.UtcNow.AddYears(2)).FirstOrDefault();
            return true;
        }
        catch
        {
            return false;
        }
    }
}
