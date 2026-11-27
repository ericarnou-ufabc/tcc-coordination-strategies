namespace Fines.Application.Pipeline;

/// <summary>
/// Starts the pipeline for a fine accepted by <c>/intake</c>. The only abstraction that varies by
/// strategy: E1 <c>SyncOrchestrator</c>, E2 <c>AsyncOrchestrator</c>, E3 <c>ChoreographyStarter</c>,
/// chosen at composition time from <c>STRATEGY</c>.
/// </summary>
public interface IPipelineCoordinator
{
    Task StartAsync(Guid fineId, CancellationToken ct);
}
