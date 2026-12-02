using Fines.Application.Pipeline;
using Fines.Infrastructure.Persistence;

namespace Fines.Infrastructure.Coordination;

/// <summary>
/// Coordination writes that E2 and E3 add to a step, run by the <see cref="StepExecutor"/> inside the step's
/// transaction (SENIOR_DEVELOPER.md §4.5–4.6): <see cref="BeforeStep"/> = Inbox (false = redelivery, nothing
/// else runs); <see cref="AfterStep"/> = outbox messages, given the step's scope. E1 uses <see cref="None"/>.
/// </summary>
public sealed record StepHooks(
    Func<FinesDbContext, CancellationToken, Task<bool>> BeforeStep,
    Func<IServiceProvider, StepResult, CancellationToken, Task> AfterStep)
{
    public static StepHooks None { get; } = new((_, _) => Task.FromResult(true), (_, _, _) => Task.CompletedTask);
}
