namespace Fines.Application.Pipeline;

/// <summary>
/// Runs one step for one fine and records <c>processing_history</c> (<c>started_at</c>,
/// <c>finished_at</c> via <c>clock_timestamp()</c>) in the same transaction as the handler
/// (SENIOR_DEVELOPER.md §4.3). Shared by the three strategies; the only writer of the history.
/// Implementation in M3. (Parameter is <c>pipelineStep</c> because <c>Step</c> is a VB keyword, CA1716.)
/// </summary>
public interface IStepExecutor
{
    Task<StepResult> ExecuteAsync(PipelineStep pipelineStep, Guid fineId, CancellationToken ct);
}
