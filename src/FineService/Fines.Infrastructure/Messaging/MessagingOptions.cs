namespace Fines.Infrastructure.Messaging;

/// <summary>
/// Messaging settings of E2 and E3, one instance for both (EQ2, EQ5, EQ6):
/// <see cref="Concurrency"/> = <c>Pipeline:Concurrency</c> (the same N as the E1 workers),
/// <see cref="OutboxPollingInterval"/> = <c>Outbox:PollingInterval</c> (10 ms initially),
/// <see cref="EventBusName"/> = <c>Messaging:EventBusName</c>. Queue attributes live only in the
/// LocalStack init script (later Terraform); the client-side receive settings are the constants below.
/// </summary>
public sealed record MessagingOptions(int Concurrency, TimeSpan OutboxPollingInterval, string EventBusName)
{
    /// <summary>SQS long polling.</summary>
    public const int ReceiveWaitTimeSeconds = 20;

    /// <summary>SQS receive batch and EventBridge PutEvents batch.</summary>
    public const int BatchSize = 10;
}
