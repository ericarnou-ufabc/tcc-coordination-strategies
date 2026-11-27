using BuildingBlocks.Commands;
using Fines.Application.Pipeline;
using Fines.Application.Ports;

namespace Fines.Application.Steps.DriverIdentification;

/// <summary>
/// Step 3 (R7): rental active at the infraction instant (Rental Service), then its driver (User
/// Service, only when a rental exists). Both over HTTP; records Identified/NoActiveRental.
/// </summary>
public sealed class DriverIdentificationCommandHandler(
    IFineRepository fines, IRentalClient rentals, IUserClient users, IUnitOfWork uow)
    : ICommandHandler<DriverIdentificationCommand, StepResult>
{
    public async Task<StepResult> HandleAsync(DriverIdentificationCommand command, CancellationToken ct)
    {
        var fine = await fines.GetAsync(command.FineId, ct);
        var vehicleId = fine.VehicleId
            ?? throw new InvalidOperationException($"Fine {fine.Id}: driver identification before vehicle identification.");

        var rental = await rentals.GetActiveRentalAsync(vehicleId, fine.OccurredAt, ct);
        var driver = rental is null ? null : await users.FindDriverAsync(rental.DriverId, ct);

        var outcome = fine.IdentifyDriver(rental?.Id, driver?.Id);

        await uow.CommitAsync(ct);
        return StepResult.From(PipelineStep.DriverIdentification, outcome);
    }
}
