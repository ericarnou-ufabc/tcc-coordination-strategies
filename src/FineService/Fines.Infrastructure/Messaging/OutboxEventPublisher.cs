using System.Text.Json;
using BuildingBlocks.Serialization;
using Fines.Application.Ports;
using Fines.Infrastructure.Persistence;

namespace Fines.Infrastructure.Messaging;

/// <summary>Step and outcome carried by an outbox row.</summary>
internal sealed record OutboxPayload(int? Step, string? Outcome);

/// <summary>
/// <see cref="IEventPublisher"/> = an <c>outbox</c> row added to the current <see cref="FinesDbContext"/>; it is
/// committed with the caller's effect (no dual write). The producer assigns the message id here.
/// </summary>
public sealed class OutboxEventPublisher(FinesDbContext db) : IEventPublisher
{
    public Task PublishAsync(OutgoingMessage message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        db.Outbox.Add(new OutboxRow
        {
            Id = Guid.NewGuid(),
            FineId = message.FineId,
            DetailType = message.Type,
            Payload = JsonSerializer.Serialize(
                new OutboxPayload(message.Result is { } result ? (int)result.Step : null, message.Result?.Outcome), JsonDefaults.Options),
        });
        return Task.CompletedTask;
    }
}
