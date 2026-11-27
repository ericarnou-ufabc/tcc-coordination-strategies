namespace Fines.Application.Steps.DriverIdentification;

public sealed record DriverIdentificationCommand(Guid FineId) : IFineStepCommand;
