using Fines.Application.Pipeline;

namespace Fines.Application.Ports;

/// <summary>
/// Publishes a coordination message (E2/E3) by writing it to the outbox in the current unit of
/// work, never directly to the broker (no dual write, SENIOR_DEVELOPER.md §4.6). The outbox assigns
/// the stable <c>messageId</c> and <c>occurredAt</c> (via <c>clock_timestamp()</c>) at insert time.
/// Not used in E1.
/// </summary>
public interface IEventPublisher
{
    Task PublishAsync(OutgoingMessage message, CancellationToken ct);
}

/// <param name="Type">EventBridge <c>detail-type</c>, e.g. <c>Command.Step3</c>, <c>Event.Step3Completed</c>.</param>
/// <param name="FineId">Fine the message is about.</param>
/// <param name="Result">Step result carried by responses and completion events; null for commands and <c>Event.FineReceived</c>.</param>
public sealed record OutgoingMessage(string Type, Guid FineId, StepResult? Result);
