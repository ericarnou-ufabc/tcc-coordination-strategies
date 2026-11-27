using BuildingBlocks.Commands;
using Fines.Application.Pipeline;
using Fines.Application.Ports;

namespace Fines.Application.Steps.Classification;

/// <summary>Step 4 (R5): severity, points and amount from the infraction type.</summary>
public sealed class ClassificationCommandHandler(IFineRepository fines, IInfractionTypeRepository types, IUnitOfWork uow)
    : ICommandHandler<ClassificationCommand, StepResult>
{
    public async Task<StepResult> HandleAsync(ClassificationCommand command, CancellationToken ct)
    {
        var fine = await fines.GetAsync(command.FineId, ct);
        var type = await types.FindAsync(fine.InfractionCode, ct)
            ?? throw new InvalidOperationException($"Fine {fine.Id}: unknown infraction code '{fine.InfractionCode}'.");

        var outcome = fine.Classify(type);

        await uow.CommitAsync(ct);
        return StepResult.From(PipelineStep.Classification, outcome);
    }
}
