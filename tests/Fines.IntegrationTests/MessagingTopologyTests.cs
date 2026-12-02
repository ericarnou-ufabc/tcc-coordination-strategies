using System.Text.Json;
using Amazon.EventBridge.Model;
using Amazon.SQS.Model;

namespace Fines.IntegrationTests;

/// <summary>The LocalStack init script: queues, DLQs, the shared attribute block, and detail-type routing (V0.md; EQ6).</summary>
[Collection(MessagingGroup.Name)]
public sealed class MessagingTopologyTests(MessagingFixture messaging)
{
    public static readonly string[] Queues =
    [
        "cmd-step-1", "cmd-step-2", "cmd-step-3", "cmd-step-4", "cmd-step-5", "cmd-step-6", "orchestrator-responses",
        "evt-step-1", "evt-step-2", "evt-step-3", "evt-step-4", "evt-step-5", "evt-step-6",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> QueueNames() => [.. Queues];

    [Theory]
    [MemberData(nameof(QueueNames))]
    public async Task Every_queue_has_the_shared_attributes_and_its_own_dlq_after_3_receives(string queue)
    {
        SkipUnlessAvailable();
        using var sqs = MessagingFixture.Sqs();
        var url = await MessagingFixture.QueueUrlAsync(queue);
        var dlqArn = (await sqs.GetQueueAttributesAsync(await MessagingFixture.QueueUrlAsync(queue + "-dlq"), ["QueueArn"], Ct)).QueueARN;

        var attributes = (await sqs.GetQueueAttributesAsync(url, ["All"], Ct)).Attributes;

        Assert.Equal("30", attributes["VisibilityTimeout"]);
        Assert.Equal("20", attributes["ReceiveMessageWaitTimeSeconds"]);
        using var redrive = JsonDocument.Parse(attributes["RedrivePolicy"]);
        Assert.Equal(dlqArn, redrive.RootElement.GetProperty("deadLetterTargetArn").GetString());
        Assert.Equal("3", redrive.RootElement.GetProperty("maxReceiveCount").ToString());
    }

    public static TheoryData<string, string> Routes()
    {
        var routes = new TheoryData<string, string>();
        for (var n = 1; n <= 6; n++)
        {
            routes.Add($"Command.Step{n}", $"cmd-step-{n}");
            routes.Add($"Response.Step{n}", "orchestrator-responses");
        }

        routes.Add("Event.FineReceived", "evt-step-1");
        for (var n = 1; n <= 5; n++)
        {
            routes.Add($"Event.Step{n}Completed", $"evt-step-{n + 1}");
        }

        routes.Add("Event.EarlyTermination", "evt-step-6");
        return routes;
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Each_detail_type_is_routed_to_its_queue(string detailType, string queue)
    {
        SkipUnlessAvailable();
        var marker = Guid.NewGuid();

        await Put(detailType, marker);

        Assert.True(await ReceiveAndDelete(queue, marker), $"{detailType} did not reach {queue}");
    }

    [Fact]
    public async Task Events_from_another_source_are_not_routed()
    {
        SkipUnlessAvailable();
        var marker = Guid.NewGuid();

        await Put("Command.Step1", marker, source: "someone-else");

        Assert.False(await ReceiveAndDelete("cmd-step-1", marker));
    }

    private static async Task Put(string detailType, Guid marker, string source = "fine-service")
    {
        using var events = MessagingFixture.EventBridge();
        var response = await events.PutEventsAsync(new PutEventsRequest
        {
            Entries =
            [
                new PutEventsRequestEntry
                {
                    EventBusName = "fines-bus",
                    Source = source,
                    DetailType = detailType,
                    Detail = JsonSerializer.Serialize(new { marker }),
                },
            ],
        }, Ct);
        Assert.Equal(0, response.FailedEntryCount ?? 0);
    }

    private static async Task<bool> ReceiveAndDelete(string queue, Guid marker)
    {
        using var sqs = MessagingFixture.Sqs();
        var url = await MessagingFixture.QueueUrlAsync(queue);
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < deadline)
        {
            var received = await sqs.ReceiveMessageAsync(new ReceiveMessageRequest { QueueUrl = url, MaxNumberOfMessages = 10, WaitTimeSeconds = 2 }, Ct);
            foreach (var message in received.Messages ?? [])
            {
                if (message.Body.Contains(marker.ToString(), StringComparison.Ordinal))
                {
                    await sqs.DeleteMessageAsync(url, message.ReceiptHandle, Ct);
                    return true;
                }
            }
        }

        return false;
    }

    private void SkipUnlessAvailable() =>
        Assert.SkipUnless(messaging.Available, "LocalStack (Docker + LOCALSTACK_AUTH_TOKEN) is not available on this machine (runs on CI).");
}
