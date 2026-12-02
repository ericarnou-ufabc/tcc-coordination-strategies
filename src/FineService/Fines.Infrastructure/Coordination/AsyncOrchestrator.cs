using Fines.Application.Messaging;
using Fines.Application.Pipeline;
using Fines.Application.Ports;
using Fines.Infrastructure.Messaging;
using Fines.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Fines.Infrastructure.Coordination;

/// <summary>
/// E2 coordinator (SENIOR_DEVELOPER.md §4.5): <see cref="StartAsync"/> writes the start of
/// <c>orchestration_state</c> and <c>Command.Step1</c> to the outbox in one transaction.
/// </summary>
public sealed class AsyncOrchestrator(IServiceScopeFactory scopes) : IPipelineCoordinator
{
    public async Task StartAsync(Guid fineId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FinesDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await OrchestrationState.RecordStartAsync(db, fineId, ct);
        await scope.ServiceProvider.GetRequiredService<IEventPublisher>()
            .PublishAsync(new OutgoingMessage(MessageTypes.Command(PipelineStep.Capture), fineId, null), ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}

/// <summary>
/// E2, queue <c>cmd-step-N</c>: Inbox → <see cref="StepExecutor"/> → <c>Response.StepN</c> to the outbox, in the
/// step's transaction.
/// </summary>
public sealed class E2CommandHandler(PipelineStep step, StepExecutor executor) : IMessageHandler
{
    public Task HandleAsync(MessageEnvelope envelope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        return executor.ExecuteAsync(step, envelope.FineId, new StepHooks(
            (db, token) => Inbox.TryAcceptAsync(db, envelope, token),
            (services, result, token) => services.GetRequiredService<IEventPublisher>()
                .PublishAsync(new OutgoingMessage(MessageTypes.Response(step), envelope.FineId, result), token)), ct);
    }
}

/// <summary>
/// E2, queue <c>orchestrator-responses</c>: Inbox → <c>orchestration_state</c> (the same
/// <see cref="OrchestrationState"/> path as E1) → <c>Command.Step{next}</c> from <see cref="StepTransition"/>,
/// in one transaction. After Routing nothing is sent.
/// </summary>
public sealed class E2ResponseHandler(FinesDbContext db, IEventPublisher publisher) : IMessageHandler
{
    public async Task HandleAsync(MessageEnvelope envelope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var result = envelope.Result
            ?? throw new InvalidOperationException($"Response {envelope.MessageId} carries no step result.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await Inbox.TryAcceptAsync(db, envelope, ct))
        {
            var next = StepTransition.Next(result);
            await OrchestrationState.RecordAsync(db, envelope.FineId, result, next, ct);
            if (next is { } step)
            {
                await publisher.PublishAsync(new OutgoingMessage(MessageTypes.Command(step), envelope.FineId, null), ct);
            }

            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }
}
