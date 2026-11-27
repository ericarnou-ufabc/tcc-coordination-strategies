namespace Fines.Application.Steps.Classification;

public sealed record ClassificationCommand(Guid FineId) : IFineStepCommand;
