using FluentValidation;

namespace Fines.Application.Steps;

/// <summary>Rule shared by every step command: a non-empty fine id.</summary>
public abstract class FineStepCommandValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : IFineStepCommand
{
    protected FineStepCommandValidator() => RuleFor(command => command.FineId).NotEmpty();
}
