namespace Fines.Application.Steps.Routing;

public sealed record RoutingCommand(Guid FineId) : IFineStepCommand;
