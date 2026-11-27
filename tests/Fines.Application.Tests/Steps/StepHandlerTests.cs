using Fines.Application.Pipeline;
using Fines.Application.Ports;
using Fines.Application.Steps.Capture;
using Fines.Application.Steps.Classification;
using Fines.Application.Steps.DeadlineCheck;
using Fines.Application.Steps.DriverIdentification;
using Fines.Application.Steps.Routing;
using Fines.Application.Steps.VehicleIdentification;
using Fines.Domain;
using static Fines.Application.Tests.Steps.StepTestData;

namespace Fines.Application.Tests.Steps;

public sealed class StepHandlerTests
{
    private readonly InMemoryFineRepository _fines = new();
    private readonly InMemoryInfractionTypes _types = new();
    private readonly CountingUnitOfWork _uow = new();
    private readonly FakeVehicleClient _vehicles = new();
    private readonly FakeRentalClient _rentals = new();
    private readonly FakeUserClient _users = new();

    public StepHandlerTests() => _types.Types.Add(InfractionCode, MatchingType());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---------- Step 1: Capture ----------

    [Fact]
    public async Task Capture_registers_new_fine_and_commits()
    {
        var result = await Capture(ValidIntake());

        Assert.Equal(new StepResult(PipelineStep.Capture, "Registered"), result);
        var fine = _fines.Fines[FineId];
        Assert.Equal(CaptureOutcome.Registered, fine.CaptureOutcome);
        Assert.Equal(LicensePlate.Parse("ABC1D23"), fine.Plate);
        Assert.Equal(Notice(), fine.Notice);
        Assert.Equal(DeliveredAt, fine.DeliveredAt);
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task Capture_normalizes_payload_through_value_objects()
    {
        await Capture(ValidIntake() with { LicensePlate = "abc-1d23", IssuingAuthority = " detrsp ", NoticeNumber = "a123456" });

        var fine = _fines.Fines[FineId];
        Assert.Equal("ABC1D23", fine.Plate.Value);
        Assert.Equal(Notice(), fine.Notice);
    }

    [Fact]
    public async Task Capture_with_earlier_fine_with_same_notice_is_duplicate()
    {
        _fines.HaveEarlierDuplicate.Add(FineId);

        var result = await Capture(ValidIntake());

        Assert.Equal(new StepResult(PipelineStep.Capture, "Duplicate"), result);
        Assert.Equal(CaptureOutcome.Duplicate, _fines.Fines[FineId].CaptureOutcome);
        Assert.Equal([(FineId, Notice())], _fines.DuplicateLookups);
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task Capture_with_unknown_infraction_code_is_a_defect_and_persists_nothing()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Capture(ValidIntake() with { InfractionCode = "9999-9" }));

        Assert.Empty(_fines.Fines);
        Assert.Equal(0, _uow.Commits);
    }

    [Fact]
    public async Task Capture_called_without_the_validation_decorator_on_invalid_notice_is_a_defect()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Capture(ValidIntake() with { NoticeNumber = "A-1" }));

        Assert.Empty(_fines.Fines);
        Assert.Empty(_fines.DuplicateLookups);
        Assert.Equal(0, _uow.Commits);
    }

    // ---------- Step 2: VehicleIdentification ----------

    [Fact]
    public async Task VehicleIdentification_with_fleet_vehicle_is_identified()
    {
        StoreFine(Fixture.Registered);
        _vehicles.Fleet.Add(LicensePlate.Parse("ABC1D23"), new VehicleDto(VehicleId, "ABC1D23"));

        var result = await new VehicleIdentificationCommandHandler(_fines, _vehicles, _uow)
            .HandleAsync(new VehicleIdentificationCommand(FineId), Ct);

        Assert.Equal(new StepResult(PipelineStep.VehicleIdentification, "Identified"), result);
        Assert.Equal(VehicleId, _fines.Fines[FineId].VehicleId);
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task VehicleIdentification_without_fleet_vehicle_is_not_in_fleet()
    {
        StoreFine(Fixture.Registered);

        var result = await new VehicleIdentificationCommandHandler(_fines, _vehicles, _uow)
            .HandleAsync(new VehicleIdentificationCommand(FineId), Ct);

        Assert.Equal(new StepResult(PipelineStep.VehicleIdentification, "NotInFleet"), result);
        Assert.Null(_fines.Fines[FineId].VehicleId);
        Assert.Equal(1, _uow.Commits);
    }

    // ---------- Step 3: DriverIdentification ----------

    [Fact]
    public async Task DriverIdentification_with_active_rental_and_driver_is_identified()
    {
        StoreFine(Fixture.VehicleIdentified);
        _rentals.ActiveRental = new RentalDto(RentalId, VehicleId, DriverId, OccurredAt.AddDays(-1), null);
        _users.Drivers.Add(DriverId, new DriverDto(DriverId, "Maria"));

        var result = await DriverIdentification();

        Assert.Equal(new StepResult(PipelineStep.DriverIdentification, "Identified"), result);
        var fine = _fines.Fines[FineId];
        Assert.Equal(RentalId, fine.RentalId);
        Assert.Equal(DriverId, fine.DriverId);
        Assert.Equal([(VehicleId, OccurredAt)], _rentals.Queries);
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task DriverIdentification_without_active_rental_is_no_active_rental_and_skips_user_service()
    {
        StoreFine(Fixture.VehicleIdentified);

        var result = await DriverIdentification();

        Assert.Equal(new StepResult(PipelineStep.DriverIdentification, "NoActiveRental"), result);
        Assert.Empty(_users.Queries);
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task DriverIdentification_with_rental_but_unknown_driver_is_no_active_rental()
    {
        StoreFine(Fixture.VehicleIdentified);
        _rentals.ActiveRental = new RentalDto(RentalId, VehicleId, DriverId, OccurredAt.AddDays(-1), null);

        var result = await DriverIdentification();

        Assert.Equal(new StepResult(PipelineStep.DriverIdentification, "NoActiveRental"), result);
        Assert.Equal(RentalId, _fines.Fines[FineId].RentalId);
        Assert.Equal([DriverId], _users.Queries);
    }

    [Fact]
    public async Task DriverIdentification_before_vehicle_identification_is_a_defect()
    {
        StoreFine(Fixture.Registered);

        await Assert.ThrowsAsync<InvalidOperationException>(DriverIdentification);

        Assert.Empty(_rentals.Queries);
        Assert.Equal(0, _uow.Commits);
    }

    // ---------- Step 4: Classification ----------

    [Fact]
    public async Task Classification_records_type_attributes()
    {
        StoreFine(Fixture.DriverIdentified);

        var result = await new ClassificationCommandHandler(_fines, _types, _uow)
            .HandleAsync(new ClassificationCommand(FineId), Ct);

        Assert.Equal(new StepResult(PipelineStep.Classification, "Classified"), result);
        var fine = _fines.Fines[FineId];
        Assert.Equal(Severity.Medium, fine.Severity);
        Assert.Equal(4, fine.Points);
        Assert.Equal(130.16m, fine.Amount);
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task Classification_with_missing_type_is_a_defect()
    {
        StoreFine(Fixture.DriverIdentified);
        _types.Types.Clear();

        await Assert.ThrowsAsync<InvalidOperationException>(() => new ClassificationCommandHandler(_fines, _types, _uow)
            .HandleAsync(new ClassificationCommand(FineId), Ct));

        Assert.Equal(0, _uow.Commits);
    }

    // ---------- Step 5: DeadlineCheck ----------

    [Theory]
    [InlineData(1, "WithinDeadline")]
    [InlineData(25, "NearDeadline")]
    [InlineData(30, "Expired")]
    public async Task DeadlineCheck_returns_each_outcome(int deliveredDaysAfterNotification, string expected)
    {
        StoreFine(() => Fixture.Classified(NotifiedAt.AddDays(deliveredDaysAfterNotification)));

        var result = await new DeadlineCheckCommandHandler(_fines, _uow).HandleAsync(new DeadlineCheckCommand(FineId), Ct);

        Assert.Equal(new StepResult(PipelineStep.DeadlineCheck, expected), result);
        Assert.Equal(1, _uow.Commits);
    }

    // ---------- Step 6: Routing ----------

    public static TheoryData<string, string> RoutingCases() => new()
    {
        { "Duplicate", "ManualReview" },
        { "NotInFleet", "ManualReview" },
        { "NoActiveRental", "ManualReview" },
        { "WithinDeadline", "DriverNomination" },
        { "NearDeadline", "DriverNomination" },
        { "Expired", "Billing" },
    };

    [Theory]
    [MemberData(nameof(RoutingCases))]
    public async Task Routing_decides_from_recorded_state_and_marks_fine_completed(string state, string expected)
    {
        StoreFine(() => Fixture.InState(state));

        var result = await new RoutingCommandHandler(_fines, _uow).HandleAsync(new RoutingCommand(FineId), Ct);

        Assert.Equal(new StepResult(PipelineStep.Routing, expected), result);
        Assert.Equal([FineId], _fines.Completed);
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task Routing_before_decision_point_is_a_defect_and_does_not_complete()
    {
        StoreFine(Fixture.Registered);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RoutingCommandHandler(_fines, _uow).HandleAsync(new RoutingCommand(FineId), Ct));

        Assert.Empty(_fines.Completed);
        Assert.Equal(0, _uow.Commits);
    }

    [Fact]
    public async Task Handler_for_missing_fine_is_a_defect()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new DeadlineCheckCommandHandler(_fines, _uow).HandleAsync(new DeadlineCheckCommand(FineId), Ct));
    }

    private Task<StepResult> Capture(FineIntake intake) =>
        new CaptureCommandHandler(_fines, _types, _uow).HandleAsync(new CaptureCommand(FineId, intake), Ct);

    private Task<StepResult> DriverIdentification() =>
        new DriverIdentificationCommandHandler(_fines, _rentals, _users, _uow)
            .HandleAsync(new DriverIdentificationCommand(FineId), Ct);

    private void StoreFine(Func<Fine> build) => _fines.Fines[FineId] = build();

    /// <summary>Fines in each pipeline state, built through the domain API.</summary>
    private static class Fixture
    {
        public static Fine Registered()
        {
            var fine = NewFine();
            fine.Capture(earlierFineWithSameNoticeExists: false);
            return fine;
        }

        public static Fine VehicleIdentified()
        {
            var fine = Registered();
            fine.IdentifyVehicle(VehicleId);
            return fine;
        }

        public static Fine DriverIdentified() => DriverIdentified(null);

        public static Fine Classified(DateTimeOffset deliveredAt)
        {
            var fine = DriverIdentified(deliveredAt);
            fine.Classify(MatchingType());
            return fine;
        }

        public static Fine InState(string state)
        {
            switch (state)
            {
                case "Duplicate":
                    var duplicate = NewFine();
                    duplicate.Capture(earlierFineWithSameNoticeExists: true);
                    return duplicate;
                case "NotInFleet":
                    var notInFleet = Registered();
                    notInFleet.IdentifyVehicle(null);
                    return notInFleet;
                case "NoActiveRental":
                    var noRental = VehicleIdentified();
                    noRental.IdentifyDriver(null, null);
                    return noRental;
                default:
                    var days = state switch { "WithinDeadline" => 1, "NearDeadline" => 25, _ => 30 };
                    var checkedFine = Classified(NotifiedAt.AddDays(days));
                    checkedFine.CheckDeadline();
                    return checkedFine;
            }
        }

        private static Fine DriverIdentified(DateTimeOffset? deliveredAt)
        {
            var fine = NewFine(deliveredAt);
            fine.Capture(earlierFineWithSameNoticeExists: false);
            fine.IdentifyVehicle(VehicleId);
            fine.IdentifyDriver(RentalId, DriverId);
            return fine;
        }
    }
}
