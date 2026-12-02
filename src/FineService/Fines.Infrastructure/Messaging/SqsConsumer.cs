using Amazon.SQS;
using Amazon.SQS.Model;
using Fines.Application.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fines.Infrastructure.Messaging;

/// <summary>
/// The generic SQS consumer, the same for every E2/E3 queue (SENIOR_DEVELOPER.md §4.7): long polling
/// (<see cref="MessagingOptions.ReceiveWaitTimeSeconds"/>), batches of <see cref="MessagingOptions.BatchSize"/>,
/// at most <see cref="MessagingOptions.Concurrency"/> messages handled at once (<see cref="SemaphoreSlim"/>,
/// the same N as E1, EQ2), and <c>DeleteMessageBatch</c> of the handled messages after their commit. A failed
/// message is not deleted (logged at Error).
/// </summary>
public sealed partial class SqsConsumer<THandler>(
    string queueName,
    Func<IServiceProvider, THandler> handlerFactory,
    IAmazonSQS sqs,
    IServiceScopeFactory scopes,
    MessagingOptions options,
    ILogger<SqsConsumer<THandler>> logger)
    : BackgroundService
    where THandler : IMessageHandler
{
    private readonly SemaphoreSlim _slots = new(options.Concurrency, options.Concurrency);

    public string QueueName { get; } = queueName;

    public override void Dispose()
    {
        _slots.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        string url;
        try
        {
            url = (await sqs.GetQueueUrlAsync(QueueName, stoppingToken)).QueueUrl;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        var deletions = new List<Task>();
        while (!stoppingToken.IsCancellationRequested)
        {
            List<Message> messages;
            try
            {
                var received = await sqs.ReceiveMessageAsync(new ReceiveMessageRequest
                {
                    QueueUrl = url,
                    MaxNumberOfMessages = MessagingOptions.BatchSize,
                    WaitTimeSeconds = MessagingOptions.ReceiveWaitTimeSeconds,
                }, stoppingToken);
                messages = received.Messages ?? [];
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
#pragma warning disable CA1031 // Receive errors must not stop the consumer.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogReceiveFailed(QueueName, exception);
                continue;
            }

            var handled = new List<Task<Message?>>(messages.Count);
            foreach (var message in messages)
            {
                try
                {
                    await _slots.WaitAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                handled.Add(HandleAsync(message, stoppingToken));
            }

            deletions.RemoveAll(task => task.IsCompleted);
            deletions.Add(DeleteWhenHandledAsync(url, handled));
        }

        await Task.WhenAll(deletions);
    }

    private async Task<Message?> HandleAsync(Message message, CancellationToken ct)
    {
        try
        {
            var envelope = MessageEnvelope.FromEventBridgeSqsBody(message.Body);
            await using var scope = scopes.CreateAsyncScope();
            await handlerFactory(scope.ServiceProvider).HandleAsync(envelope, ct);
            return message;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
#pragma warning disable CA1031 // A failed message stays in the queue (visibility timeout, then DLQ).
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogHandlingFailed(QueueName, message.MessageId, exception);
            return null;
        }
        finally
        {
            _slots.Release();
        }
    }

    private async Task DeleteWhenHandledAsync(string url, List<Task<Message?>> handled)
    {
        var done = (await Task.WhenAll(handled)).OfType<Message>().ToList();
        if (done.Count == 0)
        {
            return;
        }

        try
        {
            // Not cancelled on shutdown: these messages are committed and must not be redelivered.
            await sqs.DeleteMessageBatchAsync(new DeleteMessageBatchRequest
            {
                QueueUrl = url,
                Entries = [.. done.Select((message, i) => new DeleteMessageBatchRequestEntry(i.ToString(System.Globalization.CultureInfo.InvariantCulture), message.ReceiptHandle))],
            }, CancellationToken.None);
        }
#pragma warning disable CA1031 // A failed delete only causes a redelivery, which the Inbox discards.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogDeleteFailed(QueueName, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Receive from {Queue} failed")]
    private partial void LogReceiveFailed(string queue, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Message {MessageId} from {Queue} failed; not deleted (retried, then DLQ)")]
    private partial void LogHandlingFailed(string queue, string messageId, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "DeleteMessageBatch on {Queue} failed; the Inbox will discard the redeliveries")]
    private partial void LogDeleteFailed(string queue, Exception exception);
}
