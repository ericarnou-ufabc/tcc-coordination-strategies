using BuildingBlocks.Commands;
using Fines.Application.Pipeline;
using Fines.Application.Ports;
using Fines.Application.Steps.Capture;
using Fines.Application.Steps.Classification;
using Fines.Application.Steps.DeadlineCheck;
using Fines.Application.Steps.DriverIdentification;
using Fines.Application.Steps.Routing;
using Fines.Application.Steps.VehicleIdentification;
using Fines.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fines.Infrastructure.Coordination;

/// <summary>
/// Runs one step for one fine, the same way for E1, E2 and E3 (SENIOR_DEVELOPER.md §4.3), in one
/// database transaction and its own DI scope:
/// <list type="number">
/// <item><c>processing_history</c> row with <c>started_at = clock_timestamp()</c>, <c>ON CONFLICT DO NOTHING</c>;
/// if the step is already finished its recorded result is returned and nothing else runs (idempotency, EQ4);</item>
/// <item>the step command through the dispatcher (validation decorator, handler, unit of work);</item>
/// <item><c>outcome</c> and <c>finished_at = clock_timestamp()</c>; for step 6 the same statement sets
/// <c>fine.completed_at</c> to the same value (ADR 0013 §1).</item>
/// </list>
/// The only writer of <c>processing_history</c> and of <c>completed_at</c>. Any exception rolls the
/// transaction back, so a failed step leaves no history row and no handler effect (ADR 0015 §4).
/// </summary>
public sealed class StepExecutor(IServiceScopeFactory scopes) : IStepExecutor
{
    /// <summary>E1: the step alone.</summary>
    public async Task<StepResult> ExecuteAsync(PipelineStep pipelineStep, Guid fineId, CancellationToken ct) =>
        await ExecuteAsync(pipelineStep, fineId, StepHooks.None, ct) ?? throw new InvalidOperationException("StepHooks.None never rejects a delivery.");

    /// <summary>
    /// E2/E3: the step with the coordination writes of the strategy inside the SAME transaction
    /// (<see cref="StepHooks"/>): Inbox first, outbox messages after the handler.
    /// </summary>
    /// <returns>The step result, or <c>null</c> when <see cref="StepHooks.BeforeStep"/> rejects a redelivery.</returns>
    public async Task<StepResult?> ExecuteAsync(PipelineStep pipelineStep, Guid fineId, StepHooks hooks, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(hooks);
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<FinesDbContext>();
        var step = (int)pipelineStep;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await hooks.BeforeStep(db, ct))
        {
            await transaction.CommitAsync(ct);
            return null;
        }

        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO processing_history (fine_id, step, started_at) VALUES ({fineId}, {step}, clock_timestamp()) ON CONFLICT (fine_id, step) DO NOTHING",
            ct);

        var recorded = await db.ProcessingHistory.AsNoTracking()
            .Where(h => h.FineId == fineId && h.Step == step && h.FinishedAt != null)
            .Select(h => h.Outcome)
            .SingleOrDefaultAsync(ct);
        if (recorded is not null)
        {
            await transaction.CommitAsync(ct);
            return new StepResult(pipelineStep, recorded);
        }

        var command = await CommandForAsync(pipelineStep, fineId, services, ct);
        var result = await services.GetRequiredService<ICommandDispatcher>().SendAsync(command, ct);
        if (result.Step != pipelineStep)
        {
            throw new InvalidOperationException($"Handler of {pipelineStep} returned a result for {result.Step}.");
        }

        await hooks.AfterStep(services, result, ct);
        await db.SaveChangesAsync(ct);

        if (pipelineStep == PipelineStep.Routing)
        {
            // One statement, one clock_timestamp() value for finished_at(6) and completed_at (ADR 0013 §1).
            await db.Database.ExecuteSqlAsync(
                $"""
                WITH closed AS (
                    UPDATE processing_history SET outcome = {result.Outcome}, finished_at = clock_timestamp()
                    WHERE fine_id = {fineId} AND step = {step}
                    RETURNING finished_at)
                UPDATE fine SET completed_at = (SELECT finished_at FROM closed) WHERE id = {fineId}
                """,
                ct);
        }
        else
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE processing_history SET outcome = {result.Outcome}, finished_at = clock_timestamp() WHERE fine_id = {fineId} AND step = {step}",
                ct);
        }

        await transaction.CommitAsync(ct);
        return result;
    }

    private static async Task<ICommand<StepResult>> CommandForAsync(PipelineStep step, Guid fineId, IServiceProvider services, CancellationToken ct) =>
        step switch
        {
            // The raw payload is read inside the step window, the same way in every strategy (DEV_REPORT §3.2.4).
            PipelineStep.Capture => new CaptureCommand(fineId, await services.GetRequiredService<IFineIntakeReader>().GetAsync(fineId, ct)),
            PipelineStep.VehicleIdentification => new VehicleIdentificationCommand(fineId),
            PipelineStep.DriverIdentification => new DriverIdentificationCommand(fineId),
            PipelineStep.Classification => new ClassificationCommand(fineId),
            PipelineStep.DeadlineCheck => new DeadlineCheckCommand(fineId),
            PipelineStep.Routing => new RoutingCommand(fineId),
            _ => throw new ArgumentOutOfRangeException(nameof(step), step, "Undefined pipeline step."),
        };
}
