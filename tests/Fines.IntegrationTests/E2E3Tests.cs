using System.Net;
using System.Text.Json;
using Amazon.SQS.Model;
using BuildingBlocks.Serialization;
using Datagen;
using Fines.Application.Messaging;

namespace Fines.IntegrationTests;

/// <summary>E2 and E3 end to end on the same load (v0 slice 3b; V0.md contracts 2–5; ADR 0013 §3).</summary>
[Collection(StrategiesGroup.Name)]
public sealed class E2E3RunTests(StrategiesFixture stack)
{
    public static TheoryData<string> Strategies() => ["E2", "E3"];

    [Theory]
    [MemberData(nameof(Strategies))]
    public async Task Every_fine_follows_the_path_of_its_class(string strategy)
    {
        SkipUnlessAvailable();
        var run = stack.Runs[strategy];
        var recorded = await History(run.Host);

        for (var line = 0; line < stack.Data.Fines.Count; line++)
        {
            var fine = stack.Data.Fines[line];
            var actual = recorded.GetValueOrDefault(run.FineIds[line]) ?? [];
            Assert.True(ExpectedPath.For(fine.Class).SequenceEqual(actual), $"{strategy} line {line} ({fine.Class}): {string.Join(", ", actual)}");
        }
    }

    [Theory]
    [MemberData(nameof(Strategies))]
    public async Task V03_holds_and_completed_at_equals_finished_at_of_step_6(string strategy)
    {
        SkipUnlessAvailable();
        var host = stack.Runs[strategy].Host;

        Assert.Equal(0L, await host.ScalarAsync<long>(
            """
            WITH h AS (
                SELECT fine_id, step, started_at, finished_at,
                       lag(finished_at) OVER (PARTITION BY fine_id ORDER BY step) AS previous_finished,
                       row_number() OVER (PARTITION BY fine_id ORDER BY step) AS position
                FROM processing_history)
            SELECT count(*) FROM h JOIN fine f ON f.id = h.fine_id
            WHERE h.finished_at IS NULL OR h.started_at > h.finished_at
               OR (h.position = 1 AND f.received_at > h.started_at)
               OR (h.position > 1 AND h.previous_finished > h.started_at)
               OR (h.step = 6 AND h.finished_at IS DISTINCT FROM f.completed_at)
            """));
        Assert.Equal((long)stack.Data.Fines.Count, await host.ScalarAsync<long>(
            "SELECT count(*) FROM fine f JOIN processing_history h ON h.fine_id = f.id AND h.step = 6 WHERE f.completed_at = h.finished_at"));
    }

    [Theory]
    [InlineData("E2", 2)]
    [InlineData("E3", 1)]
    public async Task Publications_and_deliveries_per_fine_are_the_ADR_0013_counts(string strategy, int perStep)
    {
        SkipUnlessAvailable();
        var run = stack.Runs[strategy];
        var published = await CountsPerFine(run.Host, "SELECT fine_id, count(*) FROM outbox WHERE published_at IS NOT NULL GROUP BY fine_id");
        var delivered = await CountsPerFine(run.Host, "SELECT fine_id, count(*) FROM inbox GROUP BY fine_id");

        for (var line = 0; line < stack.Data.Fines.Count; line++)
        {
            var expected = perStep * ExpectedPath.For(stack.Data.Fines[line].Class).Count;
            var fineId = run.FineIds[line];
            Assert.Equal(expected, published.GetValueOrDefault(fineId));
            Assert.Equal(expected, delivered.GetValueOrDefault(fineId));
        }
    }

    [Fact]
    public async Task Only_E2_keeps_central_state()
    {
        SkipUnlessAvailable();

        Assert.Equal((long)stack.Data.Fines.Count, await stack.Runs["E2"].Host.ScalarAsync<long>(
            "SELECT count(*) FROM orchestration_state WHERE last_step = 6 AND next_step IS NULL"));
        Assert.Equal(0L, await stack.Runs["E3"].Host.ScalarAsync<long>("SELECT count(*) FROM orchestration_state"));
    }

    [Theory]
    [MemberData(nameof(Strategies))]
    public void Http_calls_per_auxiliary_route_match_the_paths(string strategy)
    {
        SkipUnlessAvailable();
        var counts = stack.Runs[strategy].RequestCounts;
        var classes = stack.Data.Fines.GroupBy(f => f.Class).ToDictionary(g => g.Key, g => (long)g.Count());
        long Count(FineClass c) => classes.GetValueOrDefault(c);
        var complete = Count(FineClass.WithinDeadline) + Count(FineClass.NearDeadline) + Count(FineClass.Expired);

        Assert.Equal(stack.Data.Fines.Count - Count(FineClass.Duplicate), counts.GetValueOrDefault("/vehicles"));
        Assert.Equal(complete + Count(FineClass.NoRental) + Count(FineClass.NoDriver), counts.GetValueOrDefault("/rentals/active"));
        Assert.Equal(complete + Count(FineClass.NoDriver), counts.GetValueOrDefault("/drivers/{id:guid}"));
    }

    [Fact]
    public async Task Queues_and_dlqs_are_empty_after_the_runs()
    {
        SkipUnlessAvailable();

        Assert.All(await StrategiesFixture.QueueDepthsAsync(), pair => Assert.True(pair.Value == 0, $"{pair.Key}: {pair.Value}"));
    }

    internal static async Task<Dictionary<Guid, List<(int, string)>>> History(FineHost host) =>
        (await host.ListAsync(
            "SELECT fine_id, step, outcome FROM processing_history ORDER BY fine_id, step",
            reader => (FineId: reader.GetGuid(0), Step: reader.GetInt32(1), Outcome: reader.GetString(2))))
        .GroupBy(row => row.FineId)
        .ToDictionary(g => g.Key, g => g.Select(row => (row.Step, row.Outcome)).ToList());

    internal static async Task<Dictionary<Guid, int>> CountsPerFine(FineHost host, string sql) =>
        (await host.ListAsync(sql, reader => (reader.GetGuid(0), (int)reader.GetInt64(1)))).ToDictionary(r => r.Item1, r => r.Item2);

    private void SkipUnlessAvailable() =>
        Assert.SkipUnless(stack.Available, "LocalStack (Docker + LOCALSTACK_AUTH_TOKEN) is not available on this machine (runs on CI).");
}

/// <summary>Single-fine behaviours of E2/E3: duplicate, redelivery, defect to DLQ (ADR 0013 §2, EQ4, ADR 0015 M4).</summary>
[Collection(StrategiesGroup.Name)]
public sealed class E2E3BehaviourTests(StrategiesFixture stack)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("E2", 4)]
    [InlineData("E3", 2)]
    public async Task Differently_spelled_duplicate_takes_the_duplicate_path_with_its_message_count(string strategy, int messages)
    {
        SkipUnlessAvailable();
        var host = stack.Runs[strategy].Host;
        var fine = stack.Data.Fines.First(f => f.Class == FineClass.WithinDeadline);
        var number = "D" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var original = await Post(host, ExpectedPath.Payload(fine, noticeNumber: number));
        var duplicate = await Post(host, ExpectedPath.Payload(fine, noticeNumber: $" {number.ToLowerInvariant()}  "));

        await WaitCompleted(host, [original, duplicate]);

        var history = await E2E3RunTests.History(host);
        Assert.Equal(ExpectedPath.For(FineClass.Duplicate), history[duplicate]);
        Assert.Equal(ExpectedPath.For(FineClass.WithinDeadline), history[original]);
        var published = await E2E3RunTests.CountsPerFine(host, "SELECT fine_id, count(*) FROM outbox WHERE published_at IS NOT NULL GROUP BY fine_id");
        await WaitUntil(async () => (await E2E3RunTests.CountsPerFine(host, "SELECT fine_id, count(*) FROM inbox GROUP BY fine_id")).GetValueOrDefault(duplicate) == messages);
        Assert.Equal(messages, published[duplicate]);
    }

    [Theory]
    [InlineData("E2")]
    [InlineData("E3")]
    public async Task Redelivered_message_is_discarded_by_the_inbox_without_effects(string strategy)
    {
        SkipUnlessAvailable();
        var host = stack.Runs[strategy].Host;
        var fineId = stack.Runs[strategy].FineIds[0];
        var (messageId, type, step, outcome) = (await host.ListAsync(
            "SELECT id, detail_type, (payload->>'step')::int, payload->>'outcome' FROM outbox WHERE fine_id = @p0 AND detail_type <> 'Event.FineReceived' ORDER BY created_at LIMIT 1",
            r => (r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? (int?)null : r.GetInt32(2), r.IsDBNull(3) ? null : r.GetString(3)),
            fineId)).Single();
        var before = await Snapshot(host, fineId);

        using (var events = MessagingFixture.EventBridge())
        {
            var envelope = new MessageEnvelope(messageId, fineId, type, step, outcome, DateTimeOffset.UtcNow, null);
            await events.PutEventsAsync(new Amazon.EventBridge.Model.PutEventsRequest
            {
                Entries = [new() { EventBusName = "fines-bus", Source = MessageTypes.Source, DetailType = type, Detail = JsonSerializer.Serialize(envelope, JsonDefaults.Options) }],
            }, Ct);
        }

        await WaitUntil(async () => (await StrategiesFixture.QueueDepthsAsync()).Values.Sum() == 0);
        Assert.Equal(before, await Snapshot(host, fineId));
    }

    [Theory]
    [InlineData("E2", "cmd-step-1")]
    [InlineData("E3", "evt-step-1")]
    public async Task Invalid_fine_message_reaches_the_dlq_after_3_receives_without_effects(string strategy, string queue)
    {
        SkipUnlessAvailable();
        var host = stack.Runs[strategy].Host;
        var dlq = queue + "-dlq";

        // Test-only shortcut: this queue's visibility timeout drops to 2 s for this test and is restored after, so the
        // 3 receives take seconds instead of 90 s. maxReceiveCount and the DLQ are the init script's, unchanged.
        using var sqs = MessagingFixture.Sqs();
        var queueUrl = await MessagingFixture.QueueUrlAsync(queue);
        await sqs.SetQueueAttributesAsync(queueUrl, new Dictionary<string, string> { ["VisibilityTimeout"] = "2" }, Ct);
        try
        {
            await AssertReachesDlqWithoutEffects(host, dlq);
        }
        finally
        {
            await sqs.SetQueueAttributesAsync(queueUrl, new Dictionary<string, string> { ["VisibilityTimeout"] = "30" }, Ct);
        }
    }

    private async Task AssertReachesDlqWithoutEffects(FineHost host, string dlq)
    {
        var fine = stack.Data.Fines.First(f => f.Class == FineClass.NearDeadline);
        var fineId = await Post(host, ExpectedPath.Payload(fine, noticeNumber: "X" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(), plate: "INVALID"));

        using var sqs = MessagingFixture.Sqs();
        var url = await MessagingFixture.QueueUrlAsync(dlq);
        Message? dead = null;
        var deadline = DateTime.UtcNow.AddSeconds(60); // 3 receives with the 2 s visibility timeout set above
        while (dead is null && DateTime.UtcNow < deadline)
        {
            var received = await sqs.ReceiveMessageAsync(new ReceiveMessageRequest { QueueUrl = url, MaxNumberOfMessages = 10, WaitTimeSeconds = 5 }, Ct);
            dead = received.Messages?.FirstOrDefault(m => m.Body.Contains(fineId.ToString(), StringComparison.Ordinal));
        }

        Assert.NotNull(dead);
        await sqs.DeleteMessageAsync(url, dead.ReceiptHandle, Ct);
        Assert.Equal(0L, await host.ScalarAsync<long>("SELECT count(*) FROM processing_history WHERE fine_id = @p0", fineId));
        Assert.Equal(0L, await host.ScalarAsync<long>("SELECT count(*) FROM inbox WHERE fine_id = @p0", fineId));
        Assert.Equal(1L, await host.ScalarAsync<long>("SELECT count(*) FROM outbox WHERE fine_id = @p0", fineId)); // only the start message
        Assert.Equal(1L, await host.ScalarAsync<long>(
            "SELECT count(*) FROM fine WHERE id = @p0 AND completed_at IS NULL AND capture_outcome IS NULL AND license_plate IS NULL", fineId));
    }

    private static async Task<(long History, long Outbox, long Inbox, long State)> Snapshot(FineHost host, Guid fineId) => (
        await host.ScalarAsync<long>("SELECT count(*) FROM processing_history WHERE fine_id = @p0", fineId),
        await host.ScalarAsync<long>("SELECT count(*) FROM outbox WHERE fine_id = @p0", fineId),
        await host.ScalarAsync<long>("SELECT count(*) FROM inbox WHERE fine_id = @p0", fineId),
        await host.ScalarAsync<long>("SELECT count(*) FROM orchestration_state WHERE fine_id = @p0", fineId));

    private static async Task<Guid> Post(FineHost host, string json)
    {
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await host.Client.PostAsync(new Uri("/intake", UriKind.Relative), content, Ct);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("fineId").GetGuid();
    }

    private static Task WaitCompleted(FineHost host, Guid[] fineIds) =>
        WaitUntil(async () => await host.ScalarAsync<long>(
            "SELECT count(*) FROM fine WHERE id = ANY(@p0) AND completed_at IS NOT NULL", fineIds) == fineIds.Length);

    private static async Task WaitUntil(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition not reached in time");
            await Task.Delay(200, Ct);
        }
    }

    private void SkipUnlessAvailable() =>
        Assert.SkipUnless(stack.Available, "LocalStack (Docker + LOCALSTACK_AUTH_TOKEN) is not available on this machine (runs on CI).");
}
