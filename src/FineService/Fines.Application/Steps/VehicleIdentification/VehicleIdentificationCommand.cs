namespace Fines.Application.Steps.VehicleIdentification;

public sealed record VehicleIdentificationCommand(Guid FineId) : IFineStepCommand;
