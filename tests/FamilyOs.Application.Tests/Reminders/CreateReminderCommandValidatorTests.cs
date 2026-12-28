using FamilyOs.Application.Abstractions.Recurrence;
using FamilyOs.Application.Reminders;
using FamilyOs.Domain.Enums;
using NSubstitute;

namespace FamilyOs.Application.Tests.Reminders;

/// <summary>
/// BUG-8 (docs/qa/bugs-2026-12-28.md, REQ-REM-07) — an invalid RRULE expression must be
/// rejected (400) at reminder-creation time instead of being accepted (201) and only failing
/// later, silently, in the background dispatcher. The real Ical.Net-backed parsing is covered
/// by FamilyOs.Infrastructure.Tests.Recurrence.RecurrenceRuleValidatorTests; here the validator
/// dependency is mocked so the rule itself (When/Must wiring) is covered independent of that.
/// </summary>
public sealed class CreateReminderCommandValidatorTests
{
    private static CreateReminderCommand BuildCommand(string? rrule) => new(
        TaskId: null,
        DeadlineId: null,
        TargetUserAccountId: Guid.NewGuid(),
        Channel: NotificationChannel.InApp,
        TriggerUtc: DateTime.UtcNow.AddHours(1),
        RruleExpression: rrule,
        CreatedByUserId: Guid.NewGuid());

    [Fact]
    public void Validate_NoRrule_StandaloneReminder_Passes()
    {
        var recurrenceRuleValidator = Substitute.For<IRecurrenceRuleValidator>();
        var validator = new CreateReminderCommandValidator(recurrenceRuleValidator);

        var result = validator.Validate(BuildCommand(rrule: null));

        Assert.True(result.IsValid);
        recurrenceRuleValidator.DidNotReceive().IsValid(Arg.Any<string>());
    }

    [Fact]
    public void Validate_ValidRrule_Passes()
    {
        var recurrenceRuleValidator = Substitute.For<IRecurrenceRuleValidator>();
        recurrenceRuleValidator.IsValid("FREQ=WEEKLY;BYDAY=MO").Returns(true);
        var validator = new CreateReminderCommandValidator(recurrenceRuleValidator);

        var result = validator.Validate(BuildCommand("FREQ=WEEKLY;BYDAY=MO"));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_InvalidRrule_FailsWithHungarianMessage()
    {
        var recurrenceRuleValidator = Substitute.For<IRecurrenceRuleValidator>();
        recurrenceRuleValidator.IsValid("EZ-NEM-EGY-ERVENYES-RRULE-KIFEJEZES").Returns(false);
        var validator = new CreateReminderCommandValidator(recurrenceRuleValidator);

        var result = validator.Validate(BuildCommand("EZ-NEM-EGY-ERVENYES-RRULE-KIFEJEZES"));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e =>
            e.PropertyName == nameof(CreateReminderCommand.RruleExpression)
            && e.ErrorMessage == "Érvénytelen ismétlési szabály (RRULE kifejezés).");
    }
}
