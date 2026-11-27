using BuildingBlocks.Commands;
using Fines.Application.Pipeline;
using Fines.Application.Ports;

namespace Fines.Application.Steps.DeadlineCheck;

/// <summary>Step 5 (R6): deadline evaluated by the entity at the payload's deliveredAt.</summary>
public sealed class DeadlineCheckCommandHandler(IFineRepository fines, IUnitOfWork uow)
    : ICommandHandler<DeadlineCheckCommand, StepResult>
{
    public async Task<StepResult> HandleAsync(DeadlineCheckCommand command, CancellationToken ct)
    {
        var fine = await fines.GetAsync(command.FineId, ct);

        var outcome = fine.CheckDeadline();

        await uow.CommitAsync(ct);
        return StepResult.From(PipelineStep.DeadlineCheck, outcome);
    }
}
