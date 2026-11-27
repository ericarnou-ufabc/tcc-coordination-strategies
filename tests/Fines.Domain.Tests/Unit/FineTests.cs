using static Fines.Domain.Tests.Unit.FineTestData;

namespace Fines.Domain.Tests.Unit;

public sealed class FineTests
{
    // ---------- Receive ----------

    [Fact]
    public void Receive_keeps_payload_and_starts_with_no_step_decided()
    {
        var fine = NewFine();

        Assert.Equal(FineId, fine.Id);
        Assert.Equal(Notice(), fine.Notice);
        Assert.Equal(Plate(), fine.Plate);
        Assert.Equal(InfractionCode, fine.InfractionCode);
        Assert.Equal(OccurredAt, fine.OccurredAt);
        Assert.Equal("Av. Paulista, 1000", fine.Location);
        Assert.Equal(NotifiedAt, fine.NotifiedAt);
        Assert.Equal(DeliveredWithinDeadline, fine.DeliveredAt);
        Assert.Null(fine.CaptureOutcome);
        Assert.Null(fine.VehicleIdentificationOutcome);
        Assert.Null(fine.DriverIdentificationOutcome);
        Assert.Null(fine.ClassificationOutcome);
        Assert.Null(fine.DeadlineCheckOutcome);
        Assert.Null(fine.RoutingDecision);
        Assert.Null(fine.VehicleId);
        Assert.Null(fine.RentalId);
        Assert.Null(fine.DriverId);
        Assert.Null(fine.Severity);
        Assert.Null(fine.Points);
        Assert.Null(fine.Amount);
    }

    [Fact]
    public void Receive_accepts_equal_instants()
    {
        var fine = Fine.Receive(FineId, Notice(), Plate(), InfractionCode, OccurredAt, "Rua A", OccurredAt, OccurredAt);

        Assert.Equal(OccurredAt, fine.DeliveredAt);
    }

    [Fact]
    public void Receive_rejects_empty_id()
    {
        Assert.Throws<ArgumentException>(() => Fine.Receive(
            Guid.Empty, Notice(), Plate(), InfractionCode, OccurredAt, "Rua A", NotifiedAt, DeliveredWithinDeadline));
    }

    [Fact]
    public void Receive_rejects_null_notice()
    {
        Assert.Throws<ArgumentNullException>(() => Fine.Receive(
            FineId, null!, Plate(), InfractionCode, OccurredAt, "Rua A", NotifiedAt, DeliveredWithinDeadline));
    }

    [Fact]
    public void Receive_rejects_default_plate()
    {
        Assert.Throws<ArgumentException>(() => Fine.Receive(
            FineId, Notice(), default, InfractionCode, OccurredAt, "Rua A", NotifiedAt, DeliveredWithinDeadline));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Receive_rejects_blank_infraction_code(string? code)
    {
        Assert.ThrowsAny<ArgumentException>(() => Fine.Receive(
            FineId, Notice(), Plate(), code!, OccurredAt, "Rua A", NotifiedAt, DeliveredWithinDeadline));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Receive_rejects_blank_location(string? location)
    {
        Assert.ThrowsAny<ArgumentException>(() => Fine.Receive(
            FineId, Notice(), Plate(), InfractionCode, OccurredAt, location!, NotifiedAt, DeliveredWithinDeadline));
    }

    [Fact]
    public void Receive_rejects_notification_before_occurrence()
    {
        Assert.Throws<ArgumentException>(() => Fine.Receive(
            FineId, Notice(), Plate(), InfractionCode, OccurredAt, "Rua A", OccurredAt.AddTicks(-1), DeliveredWithinDeadline));
    }

    [Fact]
    public void Receive_rejects_delivery_before_notification()
    {
        Assert.Throws<ArgumentException>(() => Fine.Receive(
            FineId, Notice(), Plate(), InfractionCode, OccurredAt, "Rua A", NotifiedAt, NotifiedAt.AddTicks(-1)));
    }

    // ---------- Step 1: Capture ----------

    [Fact]
    public void Capture_without_earlier_fine_with_same_notice_is_registered()
    {
        var fine = NewFine();

        var outcome = fine.Capture(earlierFineWithSameNoticeExists: false);

        Assert.Equal(CaptureOutcome.Registered, outcome);
        Assert.Equal(CaptureOutcome.Registered, fine.CaptureOutcome);
    }

    [Fact]
    public void Capture_with_earlier_fine_with_same_notice_is_duplicate()
    {
        var fine = NewFine();

        var outcome = fine.Capture(earlierFineWithSameNoticeExists: true);

        Assert.Equal(CaptureOutcome.Duplicate, outcome);
        Assert.Equal(CaptureOutcome.Duplicate, fine.CaptureOutcome);
    }

    [Fact]
    public void Capture_is_not_reentrant()
    {
        var fine = Registered();

        Assert.Throws<InvalidOperationException>(() => fine.Capture(earlierFineWithSameNoticeExists: true));
        Assert.Equal(CaptureOutcome.Registered, fine.CaptureOutcome);
    }

    // ---------- Step 2: VehicleIdentification ----------

    [Fact]
    public void IdentifyVehicle_with_vehicle_is_identified()
    {
        var fine = Registered();

        var outcome = fine.IdentifyVehicle(VehicleId);

        Assert.Equal(VehicleIdentificationOutcome.Identified, outcome);
        Assert.Equal(VehicleIdentificationOutcome.Identified, fine.VehicleIdentificationOutcome);
        Assert.Equal(VehicleId, fine.VehicleId);
    }

    [Fact]
    public void IdentifyVehicle_without_vehicle_is_not_in_fleet()
    {
        var fine = Registered();

        var outcome = fine.IdentifyVehicle(null);

        Assert.Equal(VehicleIdentificationOutcome.NotInFleet, outcome);
        Assert.Equal(VehicleIdentificationOutcome.NotInFleet, fine.VehicleIdentificationOutcome);
        Assert.Null(fine.VehicleId);
    }

    [Fact]
    public void IdentifyVehicle_rejects_empty_vehicle_id()
    {
        var fine = Registered();

        Assert.Throws<ArgumentException>(() => fine.IdentifyVehicle(Guid.Empty));
        Assert.Null(fine.VehicleIdentificationOutcome);
    }

    [Fact]
    public void IdentifyVehicle_before_capture_is_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => NewFine().IdentifyVehicle(VehicleId));
    }

    [Fact]
    public void IdentifyVehicle_after_duplicate_is_rejected()
    {
        var fine = NewFine();
        fine.Capture(earlierFineWithSameNoticeExists: true);

        Assert.Throws<InvalidOperationException>(() => fine.IdentifyVehicle(VehicleId));
    }

    [Fact]
    public void IdentifyVehicle_is_not_reentrant()
    {
        var fine = VehicleIdentified();

        Assert.Throws<InvalidOperationException>(() => fine.IdentifyVehicle(null));
        Assert.Equal(VehicleId, fine.VehicleId);
    }

    // ---------- Step 3: DriverIdentification ----------

    [Fact]
    public void IdentifyDriver_with_rental_and_driver_is_identified()
    {
        var fine = VehicleIdentified();

        var outcome = fine.IdentifyDriver(RentalId, DriverId);

        Assert.Equal(DriverIdentificationOutcome.Identified, outcome);
        Assert.Equal(DriverIdentificationOutcome.Identified, fine.DriverIdentificationOutcome);
        Assert.Equal(RentalId, fine.RentalId);
        Assert.Equal(DriverId, fine.DriverId);
    }

    [Fact]
    public void IdentifyDriver_without_rental_is_no_active_rental()
    {
        var fine = VehicleIdentified();

        var outcome = fine.IdentifyDriver(null, null);

        Assert.Equal(DriverIdentificationOutcome.NoActiveRental, outcome);
        Assert.Equal(DriverIdentificationOutcome.NoActiveRental, fine.DriverIdentificationOutcome);
        Assert.Null(fine.RentalId);
        Assert.Null(fine.DriverId);
    }

    [Fact]
    public void IdentifyDriver_with_rental_but_no_driver_is_no_active_rental_and_keeps_rental_for_review()
    {
        var fine = VehicleIdentified();

        var outcome = fine.IdentifyDriver(RentalId, null);

        Assert.Equal(DriverIdentificationOutcome.NoActiveRental, outcome);
        Assert.Equal(RentalId, fine.RentalId);
        Assert.Null(fine.DriverId);
    }

    [Fact]
    public void IdentifyDriver_with_driver_but_no_rental_is_rejected()
    {
        var fine = VehicleIdentified();

        Assert.Throws<ArgumentException>(() => fine.IdentifyDriver(null, DriverId));
        Assert.Null(fine.DriverIdentificationOutcome);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IdentifyDriver_rejects_empty_ids(bool emptyRental)
    {
        var fine = VehicleIdentified();
        var rental = emptyRental ? Guid.Empty : RentalId;
        var driver = emptyRental ? DriverId : Guid.Empty;

        Assert.Throws<ArgumentException>(() => fine.IdentifyDriver(rental, driver));
        Assert.Null(fine.DriverIdentificationOutcome);
    }

    [Fact]
    public void IdentifyDriver_before_vehicle_identification_is_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => Registered().IdentifyDriver(RentalId, DriverId));
    }

    [Fact]
    public void IdentifyDriver_after_not_in_fleet_is_rejected()
    {
        var fine = Registered();
        fine.IdentifyVehicle(null);

        Assert.Throws<InvalidOperationException>(() => fine.IdentifyDriver(RentalId, DriverId));
    }

    [Fact]
    public void IdentifyDriver_is_not_reentrant()
    {
        var fine = DriverIdentified();

        Assert.Throws<InvalidOperationException>(() => fine.IdentifyDriver(null, null));
        Assert.Equal(DriverIdentificationOutcome.Identified, fine.DriverIdentificationOutcome);
    }

    // ---------- Step 4: Classification ----------

    [Fact]
    public void Classify_records_severity_points_and_amount_of_the_type()
    {
        var fine = DriverIdentified();
        var type = InfractionType.Create(InfractionCode, "Speeding over 50%", Severity.VerySerious, 3);

        var outcome = fine.Classify(type);

        Assert.Equal(ClassificationOutcome.Classified, outcome);
        Assert.Equal(ClassificationOutcome.Classified, fine.ClassificationOutcome);
        Assert.Equal(Severity.VerySerious, fine.Severity);
        Assert.Equal(7, fine.Points);
        Assert.Equal(880.41m, fine.Amount);
    }

    [Fact]
    public void Classify_rejects_type_with_other_code()
    {
        var fine = DriverIdentified();
        var other = InfractionType.Create("5010-0", "Other", Severity.Light, 1);

        Assert.Throws<ArgumentException>(() => fine.Classify(other));
        Assert.Null(fine.ClassificationOutcome);
    }

    [Fact]
    public void Classify_rejects_null_type()
    {
        Assert.Throws<ArgumentNullException>(() => DriverIdentified().Classify(null!));
    }

    [Fact]
    public void Classify_before_driver_identification_is_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => VehicleIdentified().Classify(MatchingType()));
    }

    [Fact]
    public void Classify_after_no_active_rental_is_rejected()
    {
        var fine = VehicleIdentified();
        fine.IdentifyDriver(null, null);

        Assert.Throws<InvalidOperationException>(() => fine.Classify(MatchingType()));
    }

    [Fact]
    public void Classify_is_not_reentrant()
    {
        var fine = Classified();

        Assert.Throws<InvalidOperationException>(() => fine.Classify(MatchingType()));
    }

    // ---------- Step 5: DeadlineCheck ----------

    [Fact]
    public void CheckDeadline_within_deadline()
    {
        var fine = Classified(DeliveredWithinDeadline);

        Assert.Equal(DeadlineCheckOutcome.WithinDeadline, fine.CheckDeadline());
        Assert.Equal(DeadlineCheckOutcome.WithinDeadline, fine.DeadlineCheckOutcome);
    }

    [Fact]
    public void CheckDeadline_near_deadline()
    {
        var fine = Classified(NotifiedAt.AddDays(25));

        Assert.Equal(DeadlineCheckOutcome.NearDeadline, fine.CheckDeadline());
        Assert.Equal(DeadlineCheckOutcome.NearDeadline, fine.DeadlineCheckOutcome);
    }

    [Fact]
    public void CheckDeadline_expired()
    {
        var fine = Classified(NotifiedAt.AddDays(30));

        Assert.Equal(DeadlineCheckOutcome.Expired, fine.CheckDeadline());
        Assert.Equal(DeadlineCheckOutcome.Expired, fine.DeadlineCheckOutcome);
    }

    [Fact]
    public void CheckDeadline_before_classification_is_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => DriverIdentified().CheckDeadline());
    }

    [Fact]
    public void CheckDeadline_is_not_reentrant()
    {
        Assert.Throws<InvalidOperationException>(() => DeadlineChecked().CheckDeadline());
    }

    // ---------- Step 6: Routing (R8) ----------

    [Fact]
    public void Route_duplicate_goes_to_manual_review()
    {
        var fine = NewFine();
        fine.Capture(earlierFineWithSameNoticeExists: true);

        AssertRoutedTo(RoutingDecision.ManualReview, fine);
    }

    [Fact]
    public void Route_not_in_fleet_goes_to_manual_review()
    {
        var fine = Registered();
        fine.IdentifyVehicle(null);

        AssertRoutedTo(RoutingDecision.ManualReview, fine);
    }

    [Fact]
    public void Route_no_active_rental_goes_to_manual_review()
    {
        var fine = VehicleIdentified();
        fine.IdentifyDriver(RentalId, null);

        AssertRoutedTo(RoutingDecision.ManualReview, fine);
    }

    [Fact]
    public void Route_within_deadline_goes_to_driver_nomination()
    {
        AssertRoutedTo(RoutingDecision.DriverNomination, DeadlineChecked(DeliveredWithinDeadline));
    }

    [Fact]
    public void Route_near_deadline_goes_to_driver_nomination()
    {
        AssertRoutedTo(RoutingDecision.DriverNomination, DeadlineChecked(NotifiedAt.AddDays(25)));
    }

    [Fact]
    public void Route_expired_goes_to_billing()
    {
        AssertRoutedTo(RoutingDecision.Billing, DeadlineChecked(NotifiedAt.AddDays(30)));
    }

    [Fact]
    public void Route_before_any_step_is_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => NewFine().Route());
    }

    [Fact]
    public void Route_in_the_middle_of_the_pipeline_is_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => Registered().Route());
        Assert.Throws<InvalidOperationException>(() => VehicleIdentified().Route());
        Assert.Throws<InvalidOperationException>(() => DriverIdentified().Route());
        Assert.Throws<InvalidOperationException>(() => Classified().Route());
    }

    [Fact]
    public void Route_is_not_reentrant()
    {
        var fine = DeadlineChecked();
        fine.Route();

        Assert.Throws<InvalidOperationException>(() => fine.Route());
        Assert.Equal(RoutingDecision.DriverNomination, fine.RoutingDecision);
    }

    [Fact]
    public void No_step_runs_after_routing()
    {
        var fine = NewFine();
        fine.Capture(earlierFineWithSameNoticeExists: true);
        fine.Route();

        Assert.Throws<InvalidOperationException>(() => fine.IdentifyVehicle(VehicleId));
        Assert.Throws<InvalidOperationException>(() => fine.CheckDeadline());
    }

    private static void AssertRoutedTo(RoutingDecision expected, Fine fine)
    {
        Assert.Equal(expected, fine.Route());
        Assert.Equal(expected, fine.RoutingDecision);
    }
}
