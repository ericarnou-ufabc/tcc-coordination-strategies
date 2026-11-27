using FluentValidation;
using FluentValidation.Results;

namespace BuildingBlocks.Commands;

/// <summary>
/// Runs every registered <see cref="IValidator{T}"/> of the command before the handler; on any
/// failure throws <see cref="ValidationException"/> with all failures and does not call the handler.
/// Handlers never validate by hand (SENIOR_DEVELOPER.md §4.1).
/// </summary>
public sealed class ValidationCommandHandlerDecorator<TCommand, TResult>(
    ICommandHandler<TCommand, TResult> inner,
    IEnumerable<IValidator<TCommand>> validators)
    : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    private readonly IValidator<TCommand>[] _validators = [.. validators];

    /// <summary>The decorated handler (exposed for composition tests).</summary>
    public ICommandHandler<TCommand, TResult> Inner { get; } = inner;

    public async Task<TResult> HandleAsync(TCommand command, CancellationToken ct)
    {
        if (_validators.Length > 0)
        {
            List<ValidationFailure>? failures = null;
            foreach (var validator in _validators)
            {
                var result = await validator.ValidateAsync(command, ct);
                if (!result.IsValid)
                {
                    (failures ??= []).AddRange(result.Errors);
                }
            }

            if (failures is not null)
            {
                throw new ValidationException(failures);
            }
        }

        return await Inner.HandleAsync(command, ct);
    }
}
