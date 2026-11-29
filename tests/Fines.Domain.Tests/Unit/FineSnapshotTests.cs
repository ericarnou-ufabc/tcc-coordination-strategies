using static Fines.Domain.Tests.Unit.FineTestData;

namespace Fines.Domain.Tests.Unit;

/// <summary>Persistence round trip of <see cref="Fine"/> (ADR 0013; rehydration requirement of the M1 review).</summary>
public sealed class FineSnapshotTests
{
    public static TheoryData<string> States() =>
        ["new", "registered", "duplicate", "vehicle", "notInFleet", "driver", "noRental", "classified", "deadline", "routed"];

    [Theory]
    [MemberData(nameof(States))]
    public void Restore_of_a_snapshot_reproduces_the_exact_state(string state)
    {
        var original = InState(state);

        var restored = Fine.Restore(original.ToSnapshot());

        Assert.Equal(original.ToSnapshot(), restored.ToSnapshot());
    }

    [Fact]
    public void Snapshot_exposes_every_field()
    {
        var fine = DeadlineChecked();
        var snapshot = fine.ToSnapshot();

        Assert.Equal(fine.Id, snapshot.Id);
        Assert.Equal(fine.Notice, snapshot.Notice);
        Assert.Equal(fine.Plate, snapshot.Plate);
        Assert.Equal(fine.InfractionCode, snapshot.InfractionCode);
        Assert.Equal(fine.OccurredAt, snapshot.OccurredAt);
        Assert.Equal(fine.Location, snapshot.Location);
        Assert.Equal(fine.NotifiedAt, snapshot.NotifiedAt);
        Assert.Equal(fine.DeliveredAt, snapshot.DeliveredAt);
        Assert.Equal(VehicleId, snapshot.VehicleId);
        Assert.Equal(RentalId, snapshot.RentalId);
        Assert.Equal(DriverId, snapshot.DriverId);
        Assert.Equal(Severity.Medium, snapshot.Severity);
        Assert.Equal(4, snapshot.Points);
        Assert.Equal(130.16m, snapshot.Amount);
        Assert.Equal(CaptureOutcome.Registered, snapshot.CaptureOutcome);
        Assert.Equal(VehicleIdentificationOutcome.Identified, snapshot.VehicleIdentificationOutcome);
        Assert.Equal(DriverIdentificationOutcome.Identified, snapshot.DriverIdentificationOutcome);
        Assert.Equal(ClassificationOutcome.Classified, snapshot.ClassificationOutcome);
        Assert.Equal(DeadlineCheckOutcome.WithinDeadline, snapshot.DeadlineCheckOutcome);
        Assert.Null(snapshot.RoutingDecision);
    }

    [Fact]
    public void A_restored_fine_continues_the_pipeline_with_the_same_rules()
    {
        var restored = Fine.Restore(Classified(NotifiedAt.AddDays(25)).ToSnapshot());

        Assert.Equal(DeadlineCheckOutcome.NearDeadline, restored.CheckDeadline());
        Assert.Equal(RoutingDecision.DriverNomination, restored.Route());
    }

    [Fact]
    public void A_restored_fine_keeps_the_order_invariants()
    {
        var restored = Fine.Restore(Registered().ToSnapshot());

        Assert.Throws<InvalidOperationException>(() => restored.Capture(earlierFineWithSameNoticeExists: false));
        Assert.Throws<InvalidOperationException>(() => restored.Classify(MatchingType()));
    }

    [Fact]
    public void A_restored_routed_fine_accepts_no_further_step()
    {
        var routed = DeadlineChecked();
        routed.Route();

        var restored = Fine.Restore(routed.ToSnapshot());

        Assert.Throws<InvalidOperationException>(() => restored.Route());
    }

    [Fact]
    public void Restore_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => Fine.Restore(null!));
    }

    private static Fine InState(string state)
    {
        switch (state)
        {
            case "new":
                return NewFine();
            case "registered":
                return Registered();
            case "duplicate":
                var duplicate = NewFine();
                duplicate.Capture(earlierFineWithSameNoticeExists: true);
                return duplicate;
            case "vehicle":
                return VehicleIdentified();
            case "notInFleet":
                var notInFleet = Registered();
                notInFleet.IdentifyVehicle(null);
                return notInFleet;
            case "driver":
                return DriverIdentified();
            case "noRental":
                var noRental = VehicleIdentified();
                noRental.IdentifyDriver(RentalId, null);
                return noRental;
            case "classified":
                return Classified();
            case "deadline":
                return DeadlineChecked();
            default:
                var routed = DeadlineChecked();
                routed.Route();
                return routed;
        }
    }
}
