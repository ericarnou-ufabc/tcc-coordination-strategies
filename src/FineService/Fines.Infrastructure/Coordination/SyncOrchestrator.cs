using System.Threading.Channels;
using Fines.Application.Pipeline;
using Fines.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fines.Infrastructure.Coordination;

/// <summary>Settings of E1: <c>Pipeline:Concurrency</c> (N, the same N as the E2/E3 consumers, EQ2) and the channel bound.</summary>
public sealed record SyncOrchestrationOptions(int Concurrency, int ChannelCapacity);

/// <summary>
/// E1 coordinator (SENIOR_DEVELOPER.md §4.5): <see cref="StartAsync"/> only writes the fine id to a
/// bounded channel; <see cref="SyncOrchestratorWorkers"/> runs the steps by direct invocation.
/// </summary>
public sealed class SyncOrchestrator(Channel<Guid> channel) : IPipelineCoordinator
{
    public Task StartAsync(Guid fineId, CancellationToken ct) => channel.Writer.WriteAsync(fineId, ct).AsTask();
}

/// <summary>
/// N workers. Each runs one fine at a time: <see cref="IStepExecutor"/> for the step, then
/// <see cref="StepTransition.Next"/> (the only transition table) and <see cref="OrchestrationState"/>
/// for the transition, until the end. A failing fine is logged at Error and the worker moves on (ADR 0015 §4).
/// </summary>
public sealed partial class SyncOrchestratorWorkers(
    Channel<Guid> channel,
    IStepExecutor executor,
    IServiceScopeFactory scopes,
    SyncOrchestrationOptions options,
    ILogger<SyncOrchestratorWorkers> logger)
    : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(Enumerable.Range(0, options.Concurrency).Select(_ => WorkAsync(stoppingToken)));

    private async Task WorkAsync(CancellationToken ct)
    {
        await foreach (var fineId in channel.Reader.ReadAllAsync(ct))
        {
            try
            {
                await RunPipelineAsync(fineId, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // A defect in one fine must not stop the worker (ADR 0015 §4): logged at Error.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogFineFailed(fineId, exception);
            }
        }
    }

    private async Task RunPipelineAsync(Guid fineId, CancellationToken ct)
    {
        PipelineStep? step = PipelineStep.Capture;
        while (step is { } current)
        {
            var result = await executor.ExecuteAsync(current, fineId, ct);
            var next = StepTransition.Next(result);

            await using (var scope = scopes.CreateAsyncScope())
            {
                await OrchestrationState.RecordAsync(scope.ServiceProvider.GetRequiredService<FinesDbContext>(), fineId, result, next, ct);
            }

            step = next;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Fine {FineId} failed in E1; the fine stays incomplete")]
    private partial void LogFineFailed(Guid fineId, Exception exception);
}
