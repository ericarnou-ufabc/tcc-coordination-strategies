namespace Fines.Application.Steps.DeadlineCheck;

public sealed record DeadlineCheckCommand(Guid FineId) : IFineStepCommand;
