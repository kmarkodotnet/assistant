using FamilyOs.Application.Abstractions.Recurrence;
using FluentValidation;

namespace FamilyOs.Application.Reminders;

public sealed class CreateReminderCommandValidator : AbstractValidator<CreateReminderCommand>
{
    public CreateReminderCommandValidator(IRecurrenceRuleValidator recurrenceRuleValidator)
    {
        RuleFor(x => x.TargetUserAccountId).NotEmpty().WithMessage("A célfelhasználó kötelező.");
        RuleFor(x => x.TriggerUtc).GreaterThan(DateTime.UtcNow.AddMinutes(-5))
            .WithMessage("Az emlékeztető időpontja nem lehet a múltban.");

        // At most one anchor: TaskId, DeadlineId, or neither (standalone). Never both. (ADR-0011 D5)
        RuleFor(x => x)
            .Must(x => !(x.TaskId.HasValue && x.DeadlineId.HasValue))
            .WithName("Target")
            .WithMessage("Egyszerre nem adható meg TaskId és DeadlineId; horgony nélküli emlékeztetőnél mindkettő elhagyható.");

        // BUG-8 (docs/qa/bugs-2026-12-28.md, REQ-REM-07): szintaktikailag érvénytelen RRULE
        // eddig 201-et kapott létrehozáskor, és csak a DueReminderDispatcher kiküldéskori,
        // néma háttérhibájaként derült ki. Most már itt, mentés előtt elutasításra kerül.
        RuleFor(x => x.RruleExpression)
            .Must(rrule => recurrenceRuleValidator.IsValid(rrule!))
            .When(x => !string.IsNullOrWhiteSpace(x.RruleExpression))
            .WithMessage("Érvénytelen ismétlési szabály (RRULE kifejezés).");
    }
}
