using Fines.Application.Messaging;
using Fines.Application.Pipeline;
using Fines.Application.Ports;
using Fines.Infrastructure.Messaging;
using Fines.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Fines.Infrastructure.Coordination;

/// <summary>
/// E3 coordinator (SENIOR_DEVELOPER.md §4.5): <see cref="StartAsync"/> only writes <c>Event.FineReceived</c> to the
/// outbox. There is no central state; the order of the steps lives in the EventBridge rules.
/// </summary>
public sealed class ChoreographyStarter(IServiceScopeFactory scopes) : IPipelineCoordinator
{
    public async Task StartAsync(Guid fineId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IEventPublisher>()
            .PublishAsync(new OutgoingMessage(MessageTypes.FineReceived, fineId, null), ct);
        await scope.ServiceProvider.GetRequiredService<FinesDbContext>().SaveChangesAsync(ct);
    }
}

/// <summary>
/// E3, queue <c>evt-step-N</c>: Inbox → <see cref="StepExecutor"/> for step N → the event chosen by
/// <see cref="ChoreographyEvents.Next"/> (from <see cref="StepTransition"/>) to the outbox, in the step's transaction.
/// </summary>
public sealed class E3StepHandler(PipelineStep step, StepExecutor executor) : IMessageHandler
{
    public Task HandleAsync(MessageEnvelope envelope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        return executor.ExecuteAsync(step, envelope.FineId, new StepHooks(
            (db, token) => Inbox.TryAcceptAsync(db, envelope, token),
            (services, result, token) => ChoreographyEvents.Next(result) is { } type
                ? services.GetRequiredService<IEventPublisher>().PublishAsync(new OutgoingMessage(type, envelope.FineId, result), token)
                : Task.CompletedTask), ct);
    }
}
