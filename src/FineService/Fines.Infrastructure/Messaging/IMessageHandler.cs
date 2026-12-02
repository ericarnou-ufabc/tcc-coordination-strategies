using Fines.Application.Messaging;

namespace Fines.Infrastructure.Messaging;

/// <summary>
/// Handles one delivered envelope inside its own DI scope. Returning normally = the message is deleted
/// (after the handler's commit); throwing = it is not deleted, comes back after the visibility timeout and
/// reaches the DLQ after <c>maxReceiveCount</c> receives.
/// </summary>
public interface IMessageHandler
{
    Task HandleAsync(MessageEnvelope envelope, CancellationToken ct);
}
