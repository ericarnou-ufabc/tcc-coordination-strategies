using System.Text.Json;
using Fines.Application.Ports;
using Fines.Domain;
using Fines.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Fines.IntegrationTests;

/// <summary>Repositories, intake store and intake reader against <c>fine_service_db</c> (v0 slice 2).</summary>
[Collection(PostgresGroup.Name)]
public sealed class PersistenceTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset OccurredAt = new(2026, 2, 1, 8, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public async Task Intake_row_gets_received_at_from_the_database_raw_payload_and_normalized_key()
    {
        SkipWithoutDocker();
        var before = await db.ScalarAsync<DateTime>("SELECT clock_timestamp()");

        var fineId = await Intake("""{"issuingAuthority":" detrsp ","noticeNumber":"ab123"}""");

        var after = await db.ScalarAsync<DateTime>("SELECT clock_timestamp()");
        var receivedAt = await db.ScalarAsync<DateTime>("SELECT received_at FROM fine WHERE id = @p0", fineId);
        Assert.InRange(receivedAt, before, after);
        Assert.Equal("DETRSP", await db.ScalarAsync<string>("SELECT issuing_authority FROM fine WHERE id = @p0", fineId));
        Assert.Equal("AB123", await db.ScalarAsync<string>("SELECT notice_number FROM fine WHERE id = @p0", fineId));
        Assert.Equal(" detrsp ", await db.ScalarAsync<string>("SELECT raw_payload->>'issuingAuthority' FROM fine WHERE id = @p0", fineId));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM fine WHERE id = @p0 AND completed_at IS NOT NULL", fineId));
    }

    [Theory]
    [InlineData("""{"issuingAuthority":"DET-SP","noticeNumber":"A1"}""")]
    [InlineData("""{"noticeNumber":"A1"}""")]
    [InlineData("""{"issuingAuthority":7,"noticeNumber":"A1"}""")]
    [InlineData("""{}""")]
    public async Task Intake_stores_a_null_key_when_the_notice_does_not_normalize(string json)
    {
        SkipWithoutDocker();

        var fineId = await Intake(json);

        Assert.Equal(1L, await db.ScalarAsync<long>(
            "SELECT count(*) FROM fine WHERE id = @p0 AND issuing_authority IS NULL AND notice_number IS NULL", fineId));
    }

    [Fact]
    public async Task Earlier_fine_with_the_same_key_is_found_by_received_at_then_id()
    {
        SkipWithoutDocker();
        var key = UniqueNotice();
        var first = await Intake(Payload(key));
        var second = await Intake(Payload(key));
        var other = await Intake(Payload(UniqueNotice()));

        await using var provider = db.Services();
        await using var scope = provider.CreateAsyncScope();
        var fines = scope.ServiceProvider.GetRequiredService<IFineRepository>();

        Assert.False(await fines.ExistsEarlierWithSameNoticeAsync(first, key, Ct));
        Assert.True(await fines.ExistsEarlierWithSameNoticeAsync(second, key, Ct));
        Assert.False(await fines.ExistsEarlierWithSameNoticeAsync(other, UniqueNotice(), Ct));
    }

    [Fact]
    public async Task Differently_spelled_notices_compare_equal_because_intake_stores_them_normalized()
    {
        SkipWithoutDocker();
        var key = UniqueNotice();
        var first = await Intake($$"""{"issuingAuthority":"{{key.IssuingAuthority.ToLowerInvariant()}}","noticeNumber":"  {{key.NoticeNumber}} "}""");
        var second = await Intake(Payload(key));

        await using var provider = db.Services();
        await using var scope = provider.CreateAsyncScope();
        var fines = scope.ServiceProvider.GetRequiredService<IFineRepository>();

        Assert.False(await fines.ExistsEarlierWithSameNoticeAsync(first, key, Ct));
        Assert.True(await fines.ExistsEarlierWithSameNoticeAsync(second, key, Ct));
    }

    [Fact]
    public async Task A_fine_with_a_null_key_is_never_the_earlier_fine()
    {
        SkipWithoutDocker();
        var key = UniqueNotice();
        await Intake("""{"issuingAuthority":"BAD-KEY","noticeNumber":"X"}""");
        var later = await Intake(Payload(key));

        await using var provider = db.Services();
        await using var scope = provider.CreateAsyncScope();

        Assert.False(await scope.ServiceProvider.GetRequiredService<IFineRepository>().ExistsEarlierWithSameNoticeAsync(later, key, Ct));
    }

    [Fact]
    public async Task Registered_fine_round_trips_with_every_outcome_and_steps_update_it()
    {
        SkipWithoutDocker();
        var key = UniqueNotice();
        var fineId = await Intake(Payload(key));
        var vehicleId = Guid.NewGuid();

        await using var provider = db.Services();
        await using (var scope = provider.CreateAsyncScope())
        {
            var fine = NewFine(fineId, key);
            fine.Capture(earlierFineWithSameNoticeExists: false);
            scope.ServiceProvider.GetRequiredService<IFineRepository>().Register(fine);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(Ct);
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var fine = await scope.ServiceProvider.GetRequiredService<IFineRepository>().GetAsync(fineId, Ct);
            Assert.Equal(CaptureOutcome.Registered, fine.CaptureOutcome);
            fine.IdentifyVehicle(vehicleId);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(Ct);
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var reloaded = await scope.ServiceProvider.GetRequiredService<IFineRepository>().GetAsync(fineId, Ct);
            var expected = NewFine(fineId, key);
            expected.Capture(earlierFineWithSameNoticeExists: false);
            expected.IdentifyVehicle(vehicleId);
            Assert.Equal(expected.ToSnapshot(), reloaded.ToSnapshot());
        }
    }

    [Fact]
    public async Task Register_never_writes_the_duplicate_key()
    {
        SkipWithoutDocker();
        var key = UniqueNotice();
        var fineId = await Intake("""{"issuingAuthority":"BAD-KEY","noticeNumber":"X"}"""); // intake key NULL

        await using var provider = db.Services();
        await using (var scope = provider.CreateAsyncScope())
        {
            var fine = NewFine(fineId, key);
            fine.Capture(earlierFineWithSameNoticeExists: false);
            scope.ServiceProvider.GetRequiredService<IFineRepository>().Register(fine);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(Ct);
        }

        Assert.Equal(1L, await db.ScalarAsync<long>(
            "SELECT count(*) FROM fine WHERE id = @p0 AND issuing_authority IS NULL AND notice_number IS NULL AND capture_outcome = 'Registered'", fineId));
    }

    [Fact]
    public async Task Get_of_a_missing_or_not_yet_captured_fine_is_a_defect()
    {
        SkipWithoutDocker();
        var intakeOnly = await Intake(Payload(UniqueNotice()));

        await using var provider = db.Services();
        await using var scope = provider.CreateAsyncScope();
        var fines = scope.ServiceProvider.GetRequiredService<IFineRepository>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => fines.GetAsync(Guid.NewGuid(), Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fines.GetAsync(intakeOnly, Ct));
    }

    [Fact]
    public async Task Intake_reader_returns_the_raw_payload_as_fine_intake()
    {
        SkipWithoutDocker();
        var fineId = await Intake(
            """{"noticeNumber":"A1","issuingAuthority":"DETRSP","licensePlate":"abc-1d23","infractionCode":"7455-0","occurredAt":"2026-02-01T08:00:00-03:00","location":"Rua A","notifiedAt":"2026-02-02T08:00:00-03:00","deliveredAt":"2026-02-03T08:00:00-03:00","extra":1}""");

        await using var provider = db.Services();
        await using var scope = provider.CreateAsyncScope();
        var intake = await scope.ServiceProvider.GetRequiredService<IFineIntakeReader>().GetAsync(fineId, Ct);

        Assert.Equal("abc-1d23", intake.LicensePlate);
        Assert.Equal(OccurredAt, intake.OccurredAt);
        Assert.Equal("Rua A", intake.Location);
    }

    [Fact]
    public async Task Intake_reader_of_a_payload_with_wrong_json_types_throws()
    {
        SkipWithoutDocker();
        var fineId = await Intake("""{"occurredAt":12}""");

        await using var provider = db.Services();
        await using var scope = provider.CreateAsyncScope();

        await Assert.ThrowsAsync<JsonException>(() => scope.ServiceProvider.GetRequiredService<IFineIntakeReader>().GetAsync(fineId, Ct));
    }

    [Fact]
    public async Task Infraction_type_reference_data_is_read_as_domain_type()
    {
        SkipWithoutDocker();
        await db.ExecuteAsync(
            "INSERT INTO infraction_type (code, description, severity, multiplier) VALUES ('9001-1', 'Speeding', 'VerySerious', 3) ON CONFLICT DO NOTHING");

        await using var provider = db.Services();
        await using var scope = provider.CreateAsyncScope();
        var types = scope.ServiceProvider.GetRequiredService<IInfractionTypeRepository>();

        var type = await types.FindAsync("9001-1", Ct);
        Assert.NotNull(type);
        Assert.Equal(Severity.VerySerious, type.Severity);
        Assert.Equal(880.41m, type.Amount);
        Assert.Null(await types.FindAsync("0000-0", Ct));
    }

    private async Task<Guid> Intake(string json)
    {
        await using var provider = db.Services();
        await using var scope = provider.CreateAsyncScope();
        using var document = JsonDocument.Parse(json);
        return await scope.ServiceProvider.GetRequiredService<FineIntakeStore>().InsertAsync(document.RootElement, Ct);
    }

    private static Fine NewFine(Guid id, InfractionNotice key) => Fine.Receive(
        id, key, LicensePlate.Parse("ABC1D23"), "7455-0", OccurredAt, "Rua A", OccurredAt.AddDays(1), OccurredAt.AddDays(2));

    private static string Payload(InfractionNotice key) =>
        $$"""{"issuingAuthority":"{{key.IssuingAuthority}}","noticeNumber":"{{key.NoticeNumber}}"}""";

    private static InfractionNotice UniqueNotice() => Notice("N" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant());

    private static InfractionNotice Notice(string number)
    {
        InfractionNotice.TryCreate("DETRSP", number, out var notice);
        return notice!;
    }

    private void SkipWithoutDocker() =>
        Assert.SkipUnless(db.Available, "Docker is not available on this machine (integration test runs on CI).");
}
