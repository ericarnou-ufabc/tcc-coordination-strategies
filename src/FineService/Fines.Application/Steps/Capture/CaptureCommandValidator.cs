using FluentValidation;

namespace Fines.Application.Steps.Capture;

/// <summary>Fine id plus the same <see cref="FineIntakeValidator"/> used by <c>/intake</c> (R2).</summary>
public sealed class CaptureCommandValidator : FineStepCommandValidator<CaptureCommand>
{
    public CaptureCommandValidator() =>
        RuleFor(command => command.Intake).NotNull().SetValidator(new FineIntakeValidator());
}
