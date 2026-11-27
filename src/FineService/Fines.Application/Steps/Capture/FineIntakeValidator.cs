using Fines.Domain;
using FluentValidation;

namespace Fines.Application.Steps.Capture;

/// <summary>
/// Syntactic validation of the intake payload (ADR 0010, R1, R2, R3): the same validator runs at
/// <c>/intake</c> and in Step 1. Synchronous and format-only: no database access, so <c>/intake</c>
/// does no read before <c>received_at</c>. Formats are delegated to the domain value objects so the
/// rule exists in one place.
/// </summary>
public sealed class FineIntakeValidator : AbstractValidator<FineIntake>
{
    public const int MaxLocationLength = 200;

    public FineIntakeValidator()
    {
        RuleFor(intake => intake.NoticeNumber)
            .Must(InfractionNotice.IsValidNoticeNumber)
            .WithMessage("Notice number must have 1-20 characters of [A-Z0-9].");

        RuleFor(intake => intake.IssuingAuthority)
            .Must(InfractionNotice.IsValidIssuingAuthority)
            .WithMessage("Issuing authority must have 1-10 characters of [A-Z0-9].");

        RuleFor(intake => intake.LicensePlate)
            .Must(plate => Domain.LicensePlate.TryParse(plate, out _))
            .WithMessage("License plate must be in the ABC1234 or ABC1D23 format.");

        RuleFor(intake => intake.InfractionCode)
            .Must(InfractionType.IsValidCode)
            .WithMessage("Infraction code must be in the NNNN-N format.");

        RuleFor(intake => intake.Location)
            .NotEmpty()
            .MaximumLength(MaxLocationLength);

        RuleFor(intake => intake.OccurredAt).NotNull();
        RuleFor(intake => intake.NotifiedAt).NotNull();
        RuleFor(intake => intake.DeliveredAt).NotNull();

        RuleFor(intake => intake.NotifiedAt)
            .GreaterThanOrEqualTo(intake => intake.OccurredAt)
            .When(intake => intake.OccurredAt is not null && intake.NotifiedAt is not null)
            .WithMessage("notifiedAt must not be earlier than occurredAt.");

        RuleFor(intake => intake.DeliveredAt)
            .GreaterThanOrEqualTo(intake => intake.NotifiedAt)
            .When(intake => intake.NotifiedAt is not null && intake.DeliveredAt is not null)
            .WithMessage("deliveredAt must not be earlier than notifiedAt.");
    }
}
