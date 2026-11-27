using BuildingBlocks.Commands;
using Fines.Application.Pipeline;
using Fines.Application.Ports;

namespace Fines.Application.Steps.Routing;

/// <summary>
/// Step 6 (R8, R9): routing decided from the fine's recorded outcomes; <c>completed_at</c> is set
/// with <c>clock_timestamp()</c> in the same transaction.
/// </summary>
public sealed class RoutingCommandHandler(IFineRepository fines, IUnitOfWork uow)
    : ICommandHandler<RoutingCommand, StepResult>
{
    public async Task<StepResult> HandleAsync(RoutingCommand command, CancellationToken ct)
    {
        var fine = await fines.GetAsync(command.FineId, ct);

        var decision = fine.Route();
        await fines.MarkCompletedAsync(fine.Id, ct);

        await uow.CommitAsync(ct);
        return StepResult.From(PipelineStep.Routing, decision);
    }
}
