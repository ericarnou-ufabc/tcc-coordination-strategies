using BuildingBlocks.Commands;
using Fines.Application.Pipeline;
using Fines.Application.Ports;

namespace Fines.Application.Steps.VehicleIdentification;

/// <summary>Step 2: looks up the plate in Vehicle Service (HTTP) and records Identified/NotInFleet.</summary>
public sealed class VehicleIdentificationCommandHandler(IFineRepository fines, IVehicleClient vehicles, IUnitOfWork uow)
    : ICommandHandler<VehicleIdentificationCommand, StepResult>
{
    public async Task<StepResult> HandleAsync(VehicleIdentificationCommand command, CancellationToken ct)
    {
        var fine = await fines.GetAsync(command.FineId, ct);
        var vehicle = await vehicles.FindByPlateAsync(fine.Plate, ct);

        var outcome = fine.IdentifyVehicle(vehicle?.Id);

        await uow.CommitAsync(ct);
        return StepResult.From(PipelineStep.VehicleIdentification, outcome);
    }
}
