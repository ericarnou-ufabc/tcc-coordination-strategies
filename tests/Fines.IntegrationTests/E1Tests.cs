using System.Net;
using System.Text.Json;
using Datagen;
using Fines.Application.Pipeline;
using Fines.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fines.IntegrationTests;

/// <summary>Expected step outcomes per generated class (ADR 0010 R8, R10; ADR 0013 §3 paths).</summary>
internal static class ExpectedPath
{
    public static IReadOnlyList<(int Step, string Outcome)> For(FineClass fineClass) => fineClass switch
    {
        FineClass.WithinDeadline => [(1, "Registered"), (2, "Identified"), (3, "Identified"), (4, "Classified"), (5, "WithinDeadline"), (6, "DriverNomination")],
        FineClass.NearDeadline => [(1, "Registered"), (2, "Identified"), (3, "Identified"), (4, "Classified"), (5, "NearDeadline"), (6, "DriverNomination")],
        FineClass.Expired => [(1, "Registered"), (2, "Identified"), (3, "Identified"), (4, "Classified"), (5, "Expired"), (6, "Billing")],
        FineClass.NoRental or FineClass.NoDriver => [(1, "Registered"), (2, "Identified"), (3, "NoActiveRental"), (6, "ManualReview")],
        FineClass.NotInFleet => [(1, "Registered"), (2, "NotInFleet"), (6, "ManualReview")],
        FineClass.Duplicate => [(1, "Duplicate"), (6, "ManualReview")],
        _ => throw new ArgumentOutOfRangeException(nameof(fineClass)),
    };

    /// <summary>The R1 payload of a generated fine, as datagen writes it to fines.jsonl.</summary>
    public static string Payload(GeneratedFine fine, string? noticeNumber = null, string? issuingAuthority = null, string? plate = null) =>
        JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["noticeNumber"] = noticeNumber ?? fine.NoticeNumber,
            ["issuingAuthority"] = issuingAuthority ?? fine.IssuingAuthority,
            ["licensePlate"] = plate ?? fine.LicensePlate,
            ["infractionCode"] = fine.InfractionCode,
            ["occurredAt"] = DataSetWriter.Instant(fine.OccurredAt),
            ["location"] = fine.Location,
            ["notifiedAt"] = DataSetWriter.Instant(fine.NotifiedAt),
            ["deliveredAt"] = DataSetWriter.Instant(fine.DeliveredAt),
        });
}

/// <summary>The whole generated load through E1 (v0 definition items 2 and 3, for E1).</summary>
[Collection(FineStackGroup.Name)]
public sealed class E1RunTests(FineStackFixture stack)
{
    [Fact]
    public async Task Every_fine_follows_the_path_of_its_class()
    {
        SkipWithoutDocker();
        var recorded = await History();

        for (var line = 0; line < stack.Data.Fines.Count; line++)
        {
            var fine = stack.Data.Fines[line];
            var actual = recorded.GetValueOrDefault(stack.RunFineIds[line]) ?? [];
            Assert.True(ExpectedPath.For(fine.Class).SequenceEqual(actual), $"line {line} ({fine.Class}): {string.Join(", ", actual)}");
        }
    }

    [Fact]
    public async Task V03_instants_are_ordered_without_nulls_and_completed_at_equals_finished_at_of_step_6()
    {
        SkipWithoutDocker();

        Assert.Equal(0L, await stack.Run.ScalarAsync<long>(
            """
            WITH h AS (
                SELECT fine_id, step, started_at, finished_at,
                       lag(finished_at) OVER (PARTITION BY fine_id ORDER BY step) AS previous_finished,
                       row_number() OVER (PARTITION BY fine_id ORDER BY step) AS position
                FROM processing_history)
            SELECT count(*) FROM h JOIN fine f ON f.id = h.fine_id
            WHERE h.finished_at IS NULL
               OR h.started_at > h.finished_at
               OR (h.position = 1 AND f.received_at > h.started_at)
               OR (h.position > 1 AND h.previous_finished > h.started_at)
               OR (h.step = 6 AND h.finished_at IS DISTINCT FROM f.completed_at)
            """));
        Assert.Equal((long)stack.Data.Fines.Count, await stack.Run.ScalarAsync<long>(
            "SELECT count(*) FROM fine f JOIN processing_history h ON h.fine_id = f.id AND h.step = 6 WHERE f.completed_at = h.finished_at"));
    }

    [Fact]
    public async Task Orchestration_state_records_the_last_transition_of_every_fine()
    {
        SkipWithoutDocker();

        Assert.Equal((long)stack.Data.Fines.Count, await stack.Run.ScalarAsync<long>(
            "SELECT count(*) FROM orchestration_state WHERE last_step = 6 AND next_step IS NULL"));
    }

    [Fact]
    public void Http_calls_per_auxiliary_route_match_the_paths()
    {
        SkipWithoutDocker();
        var classes = stack.Data.Fines.GroupBy(f => f.Class).ToDictionary(g => g.Key, g => (long)g.Count());
        long Count(FineClass c) => classes.GetValueOrDefault(c);
        var complete = Count(FineClass.WithinDeadline) + Count(FineClass.NearDeadline) + Count(FineClass.Expired);

        Assert.Equal(stack.Data.Fines.Count - Count(FineClass.Duplicate), stack.RunRequestCounts.GetValueOrDefault("/vehicles"));
        Assert.Equal(complete + Count(FineClass.NoRental) + Count(FineClass.NoDriver), stack.RunRequestCounts.GetValueOrDefault("/rentals/active"));
        Assert.Equal(complete + Count(FineClass.NoDriver), stack.RunRequestCounts.GetValueOrDefault("/drivers/{id:guid}"));
    }

    [Fact]
    public void The_load_drained_within_the_timeout()
    {
        SkipWithoutDocker();

        Assert.True(stack.RunDrainTime < FineStackFixture.DrainTimeout);
        Assert.Equal(stack.Data.Fines.Count, stack.RunFineIds.Distinct().Count());
    }

    private async Task<Dictionary<Guid, List<(int, string)>>> History() =>
        (await stack.Run.ListAsync(
            "SELECT fine_id, step, outcome FROM processing_history ORDER BY fine_id, step",
            reader => (FineId: reader.GetGuid(0), Step: reader.GetInt32(1), Outcome: reader.GetString(2))))
        .GroupBy(row => row.FineId)
        .ToDictionary(g => g.Key, g => g.Select(row => (row.Step, row.Outcome)).ToList());

    private void SkipWithoutDocker() =>
        Assert.SkipUnless(stack.Available, "Docker is not available on this machine (integration test runs on CI).");
}

/// <summary>StepExecutor and /intake on an empty fine database (ADR 0013, ADR 0015 M3 criteria).</summary>
[Collection(FineStackGroup.Name)]
public sealed class StepExecutorTests(FineStackFixture stack)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_step_records_its_int_step_and_outcome_name_and_step_6_sets_completed_at_to_finished_at()
    {
        SkipWithoutDocker();
        var fine = stack.Data.Fines.First(f => f.Class == FineClass.WithinDeadline);
        var fineId = await Insert(ExpectedPath.Payload(fine, noticeNumber: Unique()));
        var executor = stack.Steps.Services.GetRequiredService<IStepExecutor>();

        PipelineStep? step = PipelineStep.Capture;
        var results = new List<StepResult>();
        while (step is { } current)
        {
            var result = await executor.ExecuteAsync(current, fineId, Ct);
            results.Add(result);
            step = StepTransition.Next(result);
        }

        Assert.Equal(ExpectedPath.For(FineClass.WithinDeadline), results.Select(r => ((int)r.Step, r.Outcome)));
        Assert.Equal(
            ExpectedPath.For(FineClass.WithinDeadline),
            await stack.Steps.ListAsync("SELECT step, outcome FROM processing_history WHERE fine_id = @p0 ORDER BY step", r => (r.GetInt32(0), r.GetString(1)), fineId));
        Assert.Equal(1L, await stack.Steps.ScalarAsync<long>(
            "SELECT count(*) FROM fine f JOIN processing_history h ON h.fine_id = f.id AND h.step = 6 WHERE f.id = @p0 AND f.completed_at = h.finished_at", fineId));
    }

    [Fact]
    public async Task Re_executing_a_finished_step_returns_the_recorded_result_and_changes_nothing()
    {
        SkipWithoutDocker();
        var fine = stack.Data.Fines.First(f => f.Class == FineClass.NotInFleet);
        var fineId = await Insert(ExpectedPath.Payload(fine, noticeNumber: Unique()));
        var executor = stack.Steps.Services.GetRequiredService<IStepExecutor>();

        var first = await executor.ExecuteAsync(PipelineStep.Capture, fineId, Ct);
        var startedAt = await stack.Steps.ScalarAsync<DateTime>("SELECT started_at FROM processing_history WHERE fine_id = @p0 AND step = 1", fineId);
        var again = await executor.ExecuteAsync(PipelineStep.Capture, fineId, Ct);

        Assert.Equal(first, again);
        Assert.Equal(startedAt, await stack.Steps.ScalarAsync<DateTime>("SELECT started_at FROM processing_history WHERE fine_id = @p0 AND step = 1", fineId));
    }

    [Fact]
    public async Task Duplicate_whose_step_1_runs_before_the_original_is_still_the_duplicate_also_when_spelled_differently()
    {
        SkipWithoutDocker();
        var fine = stack.Data.Fines.First(f => f.Class == FineClass.WithinDeadline);
        var number = Unique();
        var original = await Insert(ExpectedPath.Payload(fine, noticeNumber: number));
        var duplicate = await Insert(ExpectedPath.Payload(fine, noticeNumber: $"  {number.ToLowerInvariant()} ", issuingAuthority: fine.IssuingAuthority.ToLowerInvariant()));
        var executor = stack.Steps.Services.GetRequiredService<IStepExecutor>();

        var duplicateResult = await executor.ExecuteAsync(PipelineStep.Capture, duplicate, Ct);
        var originalResult = await executor.ExecuteAsync(PipelineStep.Capture, original, Ct);

        Assert.Equal("Duplicate", duplicateResult.Outcome);
        Assert.Equal("Registered", originalResult.Outcome);
    }

    [Fact]
    public async Task Invalid_payload_fails_step_1_and_leaves_no_history_no_parsed_columns_and_no_completion()
    {
        SkipWithoutDocker();
        var fine = stack.Data.Fines.First(f => f.Class == FineClass.WithinDeadline);
        var fineId = await Insert(ExpectedPath.Payload(fine, noticeNumber: Unique(), plate: "INVALID"));
        var executor = stack.Steps.Services.GetRequiredService<IStepExecutor>();

        await Assert.ThrowsAsync<ValidationException>(() => executor.ExecuteAsync(PipelineStep.Capture, fineId, Ct));

        await AssertNoEffects(fineId);
    }

    [Fact]
    public async Task Invalid_fine_through_E1_is_logged_at_error_and_has_no_effects()
    {
        SkipWithoutDocker();
        var fine = stack.Data.Fines.First(f => f.Class == FineClass.NearDeadline);
        using var content = new StringContent(ExpectedPath.Payload(fine, noticeNumber: Unique(), plate: "INVALID"), System.Text.Encoding.UTF8, "application/json");

        var response = await stack.Steps.Client.PostAsync(new Uri("/intake", UriKind.Relative), content, Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var fineId = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("fineId").GetGuid();
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!stack.Steps.Logs.Entries.Any(e => e.Level == LogLevel.Error && e.Message.Contains(fineId.ToString(), StringComparison.Ordinal)))
        {
            Assert.True(DateTime.UtcNow < deadline, "no Error log for the invalid fine");
            await Task.Delay(100, Ct);
        }

        Assert.Contains(stack.Steps.Logs.Entries, e => e.Level == LogLevel.Error && e.Exception is ValidationException);
        await AssertNoEffects(fineId);
    }

    private async Task AssertNoEffects(Guid fineId)
    {
        Assert.Equal(0L, await stack.Steps.ScalarAsync<long>("SELECT count(*) FROM processing_history WHERE fine_id = @p0", fineId));
        Assert.Equal(1L, await stack.Steps.ScalarAsync<long>(
            """
            SELECT count(*) FROM fine WHERE id = @p0 AND completed_at IS NULL AND capture_outcome IS NULL
              AND license_plate IS NULL AND infraction_code IS NULL AND occurred_at IS NULL AND location IS NULL
            """,
            fineId));
    }

    private async Task<Guid> Insert(string json)
    {
        await using var scope = stack.Steps.Services.CreateAsyncScope();
        using var document = JsonDocument.Parse(json);
        return await scope.ServiceProvider.GetRequiredService<FineIntakeStore>().InsertAsync(document.RootElement, Ct);
    }

    private static string Unique() => "U" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();

    private void SkipWithoutDocker() =>
        Assert.SkipUnless(stack.Available, "Docker is not available on this machine (integration test runs on CI).");
}

/// <summary>POST /intake per ADR 0015 §1 and V0.md contract 1.</summary>
[Collection(FineStackGroup.Name)]
public sealed class IntakeEndpointTests(FineStackFixture stack)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    [InlineData("\"a string\"")]
    [InlineData("")]
    public async Task Body_that_is_not_a_json_object_is_400_and_stores_nothing(string body)
    {
        SkipWithoutDocker();
        var before = await stack.Steps.ScalarAsync<long>("SELECT count(*) FROM fine");

        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        var response = await stack.Steps.Client.PostAsync(new Uri("/intake", UriKind.Relative), content, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await stack.Steps.ScalarAsync<long>("SELECT count(*) FROM fine"));
    }

    [Fact]
    public async Task Json_object_with_invalid_fields_is_202_with_a_row_received_and_a_null_key()
    {
        SkipWithoutDocker();
        using var content = new StringContent("""{"issuingAuthority":"BAD-KEY","licensePlate":"x"}""", System.Text.Encoding.UTF8, "application/json");

        var response = await stack.Steps.Client.PostAsync(new Uri("/intake", UriKind.Relative), content, Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
        Assert.Equal(["fineId"], body.EnumerateObject().Select(p => p.Name));
        var fineId = body.GetProperty("fineId").GetGuid();
        Assert.Equal(1L, await stack.Steps.ScalarAsync<long>(
            "SELECT count(*) FROM fine WHERE id = @p0 AND received_at IS NOT NULL AND issuing_authority IS NULL AND notice_number IS NULL", fineId));
    }

    private void SkipWithoutDocker() =>
        Assert.SkipUnless(stack.Available, "Docker is not available on this machine (integration test runs on CI).");
}
