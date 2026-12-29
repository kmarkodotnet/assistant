namespace FamilyOs.Application.Abstractions.Recurrence;

/// <summary>
/// Syntax-validates an RRULE expression at the point of acceptance (e.g. reminder creation),
/// so an invalid rule is rejected with 400 ProblemDetails instead of silently failing later
/// when the background dispatcher tries to compute the next occurrence
/// (BUG-8, docs/qa/bugs-2026-12-28.md — REQ-REM-07).
/// </summary>
public interface IRecurrenceRuleValidator
{
    bool IsValid(string rruleExpression);
}
