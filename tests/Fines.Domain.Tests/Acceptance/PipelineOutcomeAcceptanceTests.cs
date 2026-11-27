using static Fines.Domain.Tests.Acceptance.AcceptanceFixtures;

namespace Fines.Domain.Tests.Acceptance;

/// <summary>
/// F-01..F-06 (QA.md 4.1) and the R8 routing table (ADR 0010) as sequences of <see cref="Fine"/> calls in the
/// order every coordinator must follow. Each test also asserts the set of executed steps, because the
/// equivalence check (QA.md 5) compares exactly that set across E1, E2 and E3.
/// </summary>
public sealed class PipelineOutcomeAcceptanceTests
{
    private static readonly int[] FullPath = [1, 2, 3, 4, 5, 6];
    private static readonly int[] DuplicatePath = [1, 6];
    private static readonly int[] NotInFleetPath = [1, 2, 6];
    private static readonly int[] NoActiveRentalPath = [1, 2, 3, 6];

    [Fact]
    public void F01_valid_fine_in_fleet_with_active_rental_within_deadline_is_nominated()
    {
        var fine = NewFine(TimeSpan.FromDays(2));

        Assert.Equal(CaptureOutcome.Registered, fine.Capture(earlierFineWithSameNoticeExists: false));
        Assert.Equal(VehicleIdentificationOutcome.Identified, fine.IdentifyVehicle(VehicleId));
        Assert.Equal(DriverIdentificationOutcome.Identified, fine.IdentifyDriver(RentalId, DriverId));
        Assert.Equal(ClassificationOutcome.Classified, fine.Classify(Type(Severity.Serious, 1)));
        Assert.Equal(DeadlineCheckOutcome.WithinDeadline, fine.CheckDeadline());
        Assert.Equal(RoutingDecision.DriverNomination, fine.Route());

        Assert.Equal(FullPath, ExecutedSteps(fine));
        Assert.Equal(VehicleId, fine.VehicleId);
        Assert.Equal(RentalId, fine.RentalId);
        Assert.Equal(DriverId, fine.DriverId);
        Assert.Equal(Severity.Serious, fine.Severity);
        Assert.Equal(5, fine.Points);
        Assert.Equal(195.23m, fine.Amount);
    }

    [Fact]
    public void F02_near_deadline_is_detected_in_step_5_and_still_nominated()
    {
        var fine = RunFullPath(deliveredAfterNotice: TimeSpan.FromDays(27)); // 3 days left

        Assert.Equal(DeadlineCheckOutcome.NearDeadline, fine.DeadlineCheckOutcome);
        Assert.Equal(RoutingDecision.DriverNomination, fine.RoutingDecision);
        Assert.Equal(FullPath, ExecutedSteps(fine));
    }

    [Fact]
    public void F03_expired_deadline_is_detected_in_step_5_and_billed()
    {
        var fine = RunFullPath(deliveredAfterNotice: TimeSpan.FromDays(31)); // 1 day late

        Assert.Equal(DeadlineCheckOutcome.Expired, fine.DeadlineCheckOutcome);
        Assert.Equal(RoutingDecision.Billing, fine.RoutingDecision);
        Assert.Equal(FullPath, ExecutedSteps(fine));
    }

    [Fact]
    public void F04_duplicate_notice_skips_to_step_6_for_manual_review_without_other_effects()
    {
        var fine = NewFine();

        Assert.Equal(CaptureOutcome.Duplicate, fine.Capture(earlierFineWithSameNoticeExists: true));
        Assert.Equal(RoutingDecision.ManualReview, fine.Route());

        Assert.Equal(DuplicatePath, ExecutedSteps(fine));
        AssertNoEnrichment(fine);
        Assert.Throws<InvalidOperationException>(() => fine.IdentifyVehicle(VehicleId));
    }

    [Fact]
    public void F05_plate_not_in_fleet_skips_to_step_6_for_manual_review()
    {
        var fine = NewFine();
        fine.Capture(earlierFineWithSameNoticeExists: false);

        Assert.Equal(VehicleIdentificationOutcome.NotInFleet, fine.IdentifyVehicle(vehicleId: null));
        Assert.Equal(RoutingDecision.ManualReview, fine.Route());

        Assert.Equal(NotInFleetPath, ExecutedSteps(fine));
        AssertNoEnrichment(fine);
        Assert.Throws<InvalidOperationException>(() => fine.IdentifyDriver(RentalId, DriverId));
    }

    [Fact]
    public void F06_no_active_rental_skips_to_step_6_for_manual_review()
    {
        var fine = NewFine();
        fine.Capture(earlierFineWithSameNoticeExists: false);
        fine.IdentifyVehicle(VehicleId);

        Assert.Equal(DriverIdentificationOutcome.NoActiveRental, fine.IdentifyDriver(rentalId: null, driverId: null));
        Assert.Equal(RoutingDecision.ManualReview, fine.Route());

        Assert.Equal(NoActiveRentalPath, ExecutedSteps(fine));
        Assert.Null(fine.RentalId);
        Assert.Null(fine.DriverId);
        Assert.Null(fine.Severity);
        Assert.Throws<InvalidOperationException>(() => fine.Classify(Type()));
    }

    [Fact]
    public void F06_rental_without_driver_in_user_service_is_no_active_rental_and_keeps_rental_id()
    {
        // ADR 0010 R7 + clarification 2026-11-27: data inconsistency, routed to manual review.
        var fine = NewFine();
        fine.Capture(earlierFineWithSameNoticeExists: false);
        fine.IdentifyVehicle(VehicleId);

        Assert.Equal(DriverIdentificationOutcome.NoActiveRental, fine.IdentifyDriver(RentalId, driverId: null));
        Assert.Equal(RoutingDecision.ManualReview, fine.Route());

        Assert.Equal(NoActiveRentalPath, ExecutedSteps(fine));
        Assert.Equal(RentalId, fine.RentalId);
        Assert.Null(fine.DriverId);
    }

    public static TheoryData<string, RoutingDecision, int[]> R8Table() => new()
    {
        { "Duplicate", RoutingDecision.ManualReview, DuplicatePath },
        { "NotInFleet", RoutingDecision.ManualReview, NotInFleetPath },
        { "NoActiveRental", RoutingDecision.ManualReview, NoActiveRentalPath },
        { "WithinDeadline", RoutingDecision.DriverNomination, FullPath },
        { "NearDeadline", RoutingDecision.DriverNomination, FullPath },
        { "Expired", RoutingDecision.Billing, FullPath },
    };

    /// <summary>ADR 0010 R8, every row: the decisive state, the routing and the steps that ran.</summary>
    [Theory]
    [MemberData(nameof(R8Table))]
    public void R8_routing_table(string decisiveState, RoutingDecision expected, int[] expectedSteps)
    {
        var fine = decisiveState switch
        {
            "Duplicate" => Run(f => f.Capture(true)),
            "NotInFleet" => Run(f => f.Capture(false), f => f.IdentifyVehicle(null)),
            "NoActiveRental" => Run(f => f.Capture(false), f => f.IdentifyVehicle(VehicleId), f => f.IdentifyDriver(null, null)),
            "WithinDeadline" => RunFullPath(TimeSpan.FromDays(10)),
            "NearDeadline" => RunFullPath(TimeSpan.FromDays(25)),
            "Expired" => RunFullPath(TimeSpan.FromDays(30)),
            _ => throw new ArgumentOutOfRangeException(nameof(decisiveState)),
        };

        if (fine.RoutingDecision is null)
        {
            fine.Route();
        }

        Assert.Equal(expected, fine.RoutingDecision);
        Assert.Equal(expectedSteps, ExecutedSteps(fine));
    }

    [Fact]
    public void R11_no_step_runs_after_routing_and_routing_is_not_reentrant()
    {
        var fine = RunFullPath(TimeSpan.FromDays(2));

        Assert.Throws<InvalidOperationException>(() => fine.Route());
        Assert.Throws<InvalidOperationException>(() => fine.CheckDeadline());
        Assert.Throws<InvalidOperationException>(() => fine.Capture(false));
        Assert.Equal(RoutingDecision.DriverNomination, fine.RoutingDecision);
    }

    [Fact]
    public void R11_routing_requires_an_early_outcome_or_a_completed_deadline_check()
    {
        var fine = NewFine();
        fine.Capture(false);
        fine.IdentifyVehicle(VehicleId);
        fine.IdentifyDriver(RentalId, DriverId);

        Assert.Throws<InvalidOperationException>(() => fine.Route());
        Assert.Null(fine.RoutingDecision);
    }

    private static Fine RunFullPath(TimeSpan deliveredAfterNotice)
    {
        var fine = NewFine(deliveredAfterNotice);
        fine.Capture(false);
        fine.IdentifyVehicle(VehicleId);
        fine.IdentifyDriver(RentalId, DriverId);
        fine.Classify(Type());
        fine.CheckDeadline();
        fine.Route();
        return fine;
    }

    private static Fine Run(params Action<Fine>[] steps)
    {
        var fine = NewFine();
        foreach (var step in steps)
        {
            step(fine);
        }

        return fine;
    }

    private static void AssertNoEnrichment(Fine fine)
    {
        Assert.Null(fine.RentalId);
        Assert.Null(fine.DriverId);
        Assert.Null(fine.Severity);
        Assert.Null(fine.Points);
        Assert.Null(fine.Amount);
        Assert.Null(fine.DeadlineCheckOutcome);
    }
}
