using BuildingBlocks.Commands;
using Fines.Application.Pipeline;
using Fines.Application.Ports;

namespace Fines.Application.Steps.Routing;

/// <summary>
/// Step 6 (R8): routing decided from the fine's recorded outcomes only. <c>completed_at</c> is not
/// written here: the <c>StepExecutor</c> sets it when it closes step 6, in the same SQL statement and
/// with the same <c>clock_timestamp()</c> value as <c>finished_at(6)</c> (ADR 0013 §1, superseding R9).
/// </summary>
public sealed class RoutingCommandHandler(IFineRepository fines, IUnitOfWork uow)
    : ICommandHandler<RoutingCommand, StepResult>
{
    public async Task<StepResult> HandleAsync(RoutingCommand command, CancellationToken ct)
    {
        var fine = await fines.GetAsync(command.FineId, ct);

        var decision = fine.Route();

        await uow.CommitAsync(ct);
        return StepResult.From(PipelineStep.Routing, decision);
    }
}
