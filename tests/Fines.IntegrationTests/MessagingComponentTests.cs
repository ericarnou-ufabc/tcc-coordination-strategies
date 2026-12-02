using System.Collections.Concurrent;
using Amazon.SQS.Model;
using Fines.Application.Messaging;
using Fines.Application.Pipeline;
using Fines.Application.Ports;
using Fines.Infrastructure.Messaging;
using Fines.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Fines.IntegrationTests;

/// <summary>Outbox, OutboxPublisher, Inbox and the generic SqsConsumer against PostgreSQL and LocalStack (v0 slice 3a).</summary>
[Collection(MessagingGroup.Name)]
public sealed class MessagingComponentTests(MessagingFixture messaging)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Outbox_rows_are_published_with_message_id_equal_to_outbox_id_and_marked_published()
    {
        SkipUnlessAvailable();
        await using var provider = Services(concurrency: 2);
        var fineIds = Enumerable.Range(0, 23).Select(_ => Guid.NewGuid()).ToList();
        await InsertFines(fineIds);
        await using (var scope = provider.CreateAsyncScope())
        {
            var publisher = scope.ServiceProvider.GetRequiredService<IEventPublisher>();
            foreach (var fineId in fineIds)
            {
                await publisher.PublishAsync(new OutgoingMessage(MessageTypes.Command(PipelineStep.Capture), fineId, null), Ct);
            }

            await scope.ServiceProvider.GetRequiredService<FinesDbContext>().SaveChangesAsync(Ct);
        }

        var outbox = await OutboxRows(fineIds);
        Assert.Equal(23, outbox.Count);
        Assert.All(outbox, row => Assert.Null(row.PublishedAt));

        var hosted = provider.GetRequiredService<OutboxPublisher>();
        await hosted.StartAsync(Ct);
        try
        {
            await WaitUntil(async () => (await OutboxRows(fineIds)).All(r => r.PublishedAt is not null), TimeSpan.FromSeconds(30));
        }
        finally
        {
            await hosted.StopAsync(Ct);
        }

        var received = await Drain("cmd-step-1", 23);
        var byId = (await OutboxRows(fineIds)).ToDictionary(r => r.Id);
        Assert.Equal(byId.Keys.Order(), received.Select(e => e.MessageId).Order());
        foreach (var envelope in received)
        {
            var row = byId[envelope.MessageId];
            Assert.Equal(row.FineId, envelope.FineId);
            Assert.Equal("Command.Step1", envelope.Type);
            Assert.Null(envelope.Step);
            Assert.Equal(row.CreatedAt, envelope.OccurredAt);
        }
    }

    [Fact]
    public async Task Step_result_travels_in_the_envelope()
    {
        SkipUnlessAvailable();
        await using var provider = Services(concurrency: 1);
        var fineId = Guid.NewGuid();
        await InsertFines([fineId]);
        await using (var scope = provider.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IEventPublisher>().PublishAsync(
                new OutgoingMessage(MessageTypes.Response(PipelineStep.DeadlineCheck), fineId, new StepResult(PipelineStep.DeadlineCheck, "NearDeadline")), Ct);
            await scope.ServiceProvider.GetRequiredService<FinesDbContext>().SaveChangesAsync(Ct);
        }

        var hosted = provider.GetRequiredService<OutboxPublisher>();
        await hosted.StartAsync(Ct);
        var envelope = Assert.Single(await Drain("orchestrator-responses", 1));
        await hosted.StopAsync(Ct);

        Assert.Equal(fineId, envelope.FineId);
        Assert.Equal(new StepResult(PipelineStep.DeadlineCheck, "NearDeadline"), envelope.Result);
    }

    [Fact]
    public async Task Inbox_accepts_a_message_once_and_records_its_fine()
    {
        SkipUnlessAvailable();
        await using var provider = Services(concurrency: 1);
        var fineId = Guid.NewGuid();
        await InsertFines([fineId]);
        var envelope = new MessageEnvelope(Guid.NewGuid(), fineId, "Command.Step2", null, null, DateTimeOffset.UtcNow, null);

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FinesDbContext>();

        Assert.True(await Inbox.TryAcceptAsync(db, envelope, Ct));
        Assert.False(await Inbox.TryAcceptAsync(db, envelope, Ct));
        Assert.Equal(fineId, await db.Inbox.Where(i => i.MessageId == envelope.MessageId).Select(i => i.FineId).SingleAsync(Ct));
    }

    [Fact]
    public async Task Consumer_handles_every_message_once_with_at_most_N_in_parallel_and_deletes_them()
    {
        SkipUnlessAvailable();
        const int concurrency = 3;
        var handler = new RecordingHandler(TimeSpan.FromMilliseconds(300));
        await using var provider = Services(concurrency, services => services
            .AddSingleton(handler)
            .AddSqsConsumer<RecordingHandler>("cmd-step-2"));
        var sent = await Put("Command.Step2", 15);

        var consumers = provider.GetServices<IHostedService>().OfType<SqsConsumer<RecordingHandler>>().ToList();
        var consumer = Assert.Single(consumers);
        await consumer.StartAsync(Ct);
        try
        {
            await WaitUntil(() => Task.FromResult(sent.All(handler.Handled.ContainsKey)), TimeSpan.FromSeconds(60));
            await WaitUntil(async () => await QueueDepth("cmd-step-2") == 0, TimeSpan.FromSeconds(20));
        }
        finally
        {
            await consumer.StopAsync(Ct);
        }

        Assert.All(sent, id => Assert.Equal(1, handler.Handled[id]));
        Assert.InRange(handler.MaxConcurrent, 2, concurrency);
    }

    [Fact]
    public async Task Failed_message_is_not_deleted_and_comes_back_later()
    {
        SkipUnlessAvailable();
        var handler = new RecordingHandler(TimeSpan.Zero, fail: true);
        await using var provider = Services(1, services => services
            .AddSingleton(handler)
            .AddSqsConsumer<RecordingHandler>("cmd-step-3"));
        var sent = Assert.Single(await Put("Command.Step3", 1));

        var consumer = provider.GetServices<IHostedService>().OfType<SqsConsumer<RecordingHandler>>().Single();
        await consumer.StartAsync(Ct);
        try
        {
            await WaitUntil(() => Task.FromResult(handler.Handled.ContainsKey(sent)), TimeSpan.FromSeconds(30));
        }
        finally
        {
            await consumer.StopAsync(Ct);
        }

        Assert.Equal(1, await QueueDepth("cmd-step-3")); // in flight until the 30 s visibility timeout, then retried (DLQ after 3)
        await Purge("cmd-step-3");
    }

    private ServiceProvider Services(int concurrency, Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddFineServicePersistence(messaging.FineServiceDb)
            .AddFineServiceMessaging(new MessagingOptions(concurrency, TimeSpan.FromMilliseconds(10), "fines-bus"));
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private async Task InsertFines(IEnumerable<Guid> fineIds)
    {
        await using var connection = new NpgsqlConnection(messaging.FineServiceDb);
        await connection.OpenAsync(Ct);
        foreach (var fineId in fineIds)
        {
            await using var insert = new NpgsqlCommand("INSERT INTO fine (id, raw_payload) VALUES (@id, '{}')", connection);
            insert.Parameters.AddWithValue("id", fineId);
            await insert.ExecuteNonQueryAsync(Ct);
        }
    }

    private async Task<List<OutboxRow>> OutboxRows(List<Guid> fineIds)
    {
        await using var provider = Services(1);
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FinesDbContext>().Outbox.AsNoTracking()
            .Where(o => fineIds.Contains(o.FineId)).ToListAsync(Ct);
    }

    private static async Task<List<Guid>> Put(string detailType, int count)
    {
        using var events = MessagingFixture.EventBridge();
        var ids = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();
        foreach (var chunk in ids.Chunk(10))
        {
            var response = await events.PutEventsAsync(new Amazon.EventBridge.Model.PutEventsRequest
            {
                Entries = [.. chunk.Select(id => new Amazon.EventBridge.Model.PutEventsRequestEntry
                {
                    EventBusName = "fines-bus",
                    Source = MessageTypes.Source,
                    DetailType = detailType,
                    Detail = System.Text.Json.JsonSerializer.Serialize(
                        new MessageEnvelope(id, Guid.NewGuid(), detailType, null, null, DateTimeOffset.UtcNow, null),
                        BuildingBlocks.Serialization.JsonDefaults.Options),
                })],
            }, Ct);
            Assert.Equal(0, response.FailedEntryCount ?? 0);
        }

        return ids;
    }

    private static async Task<List<MessageEnvelope>> Drain(string queue, int expected)
    {
        using var sqs = MessagingFixture.Sqs();
        var url = await MessagingFixture.QueueUrlAsync(queue);
        var envelopes = new List<MessageEnvelope>();
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (envelopes.Count < expected && DateTime.UtcNow < deadline)
        {
            var received = await sqs.ReceiveMessageAsync(new ReceiveMessageRequest { QueueUrl = url, MaxNumberOfMessages = 10, WaitTimeSeconds = 2 }, Ct);
            foreach (var message in received.Messages ?? [])
            {
                envelopes.Add(MessageEnvelope.FromEventBridgeSqsBody(message.Body));
                await sqs.DeleteMessageAsync(url, message.ReceiptHandle, Ct);
            }
        }

        return envelopes;
    }

    private static async Task<int> QueueDepth(string queue)
    {
        using var sqs = MessagingFixture.Sqs();
        var attributes = await sqs.GetQueueAttributesAsync(
            await MessagingFixture.QueueUrlAsync(queue), ["ApproximateNumberOfMessages", "ApproximateNumberOfMessagesNotVisible"], Ct);
        return attributes.ApproximateNumberOfMessages + attributes.ApproximateNumberOfMessagesNotVisible;
    }

    private static async Task Purge(string queue)
    {
        using var sqs = MessagingFixture.Sqs();
        await sqs.PurgeQueueAsync(await MessagingFixture.QueueUrlAsync(queue), Ct);
    }

    private static async Task WaitUntil(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition not reached in time");
            await Task.Delay(100, Ct);
        }
    }

    private void SkipUnlessAvailable() =>
        Assert.SkipUnless(messaging.Available, "LocalStack (Docker + LOCALSTACK_AUTH_TOKEN) is not available on this machine (runs on CI).");

    /// <summary>Records every handled message id and the peak concurrency; optionally fails every message.</summary>
    public sealed class RecordingHandler(TimeSpan work, bool fail = false) : IMessageHandler
    {
        private int _current;
        private int _max;

        public ConcurrentDictionary<Guid, int> Handled { get; } = new();

        public int MaxConcurrent => Volatile.Read(ref _max);

        public async Task HandleAsync(MessageEnvelope envelope, CancellationToken ct)
        {
            var now = Interlocked.Increment(ref _current);
            InterlockedMax(ref _max, now);
            try
            {
                Handled.AddOrUpdate(envelope.MessageId, 1, (_, n) => n + 1);
                await Task.Delay(work, ct);
                if (fail)
                {
                    throw new InvalidOperationException("planned failure");
                }
            }
            finally
            {
                Interlocked.Decrement(ref _current);
            }
        }

        private static void InterlockedMax(ref int target, int value)
        {
            int seen;
            while ((seen = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, seen) != seen)
            {
            }
        }
    }
}
