using static Fines.Domain.Tests.Acceptance.AcceptanceFixtures;

namespace Fines.Domain.Tests.Acceptance;

/// <summary>
/// ADR 0010 R6 boundaries (M1-QA-02): remaining = notifiedAt + 30 days − deliveredAt;
/// Expired if remaining ≤ 0; NearDeadline if 0 &lt; remaining ≤ 5 days; WithinDeadline otherwise.
/// Checked both through <see cref="DeadlinePolicy"/> and end-to-end through <see cref="Fine.CheckDeadline"/>.
/// </summary>
public sealed class R6DeadlineBoundaryAcceptanceTests
{
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);
    private static readonly TimeSpan Tick = TimeSpan.FromTicks(1);

    /// <summary>Case name → remaining time before the deadline at deliveredAt, and the expected outcome.</summary>
    public static TheoryData<string, DeadlineCheckOutcome> Boundaries() => new()
    {
        { "remaining 30 d (delivered at notice)", DeadlineCheckOutcome.WithinDeadline },
        { "remaining 5 d + 1 tick", DeadlineCheckOutcome.WithinDeadline },
        { "remaining 5 d exactly", DeadlineCheckOutcome.NearDeadline },
        { "remaining 1 tick", DeadlineCheckOutcome.NearDeadline },
        { "remaining 0 exactly", DeadlineCheckOutcome.Expired },
        { "remaining -1 tick", DeadlineCheckOutcome.Expired },
        { "remaining -10 d", DeadlineCheckOutcome.Expired },
    };

    [Theory]
    [MemberData(nameof(Boundaries))]
    public void R6_boundary_through_policy_and_through_fine(string caseName, DeadlineCheckOutcome expected)
    {
        var remaining = Remaining(caseName);
        var deliveredAfterNotice = TimeSpan.FromDays(30) - remaining;

        Assert.Equal(expected, DeadlinePolicy.Evaluate(NotifiedAt, NotifiedAt + deliveredAfterNotice));

        var fine = NewFine(deliveredAfterNotice);
        fine.Capture(false);
        fine.IdentifyVehicle(VehicleId);
        fine.IdentifyDriver(RentalId, DriverId);
        fine.Classify(Type());
        Assert.Equal(expected, fine.CheckDeadline());
    }

    [Fact]
    public void R6_constants_match_the_adr()
    {
        Assert.Equal(TimeSpan.FromDays(30), DeadlinePolicy.NominationPeriod);
        Assert.Equal(TimeSpan.FromDays(5), DeadlinePolicy.NearDeadlineThreshold);
    }

    [Theory]
    [InlineData(-3)]
    [InlineData(0)]
    [InlineData(9)]
    public void R6_outcome_depends_on_instants_not_on_utc_offsets(int deliveredOffsetHours)
    {
        // Exactly 5 days left, with deliveredAt expressed in a different offset than notifiedAt.
        var delivered = (NotifiedAt + TimeSpan.FromDays(25)).ToOffset(TimeSpan.FromHours(deliveredOffsetHours));

        Assert.Equal(DeadlineCheckOutcome.NearDeadline, DeadlinePolicy.Evaluate(NotifiedAt, delivered));
    }

    private static TimeSpan Remaining(string caseName) => caseName switch
    {
        "remaining 30 d (delivered at notice)" => 30 * Day,
        "remaining 5 d + 1 tick" => (5 * Day) + Tick,
        "remaining 5 d exactly" => 5 * Day,
        "remaining 1 tick" => Tick,
        "remaining 0 exactly" => TimeSpan.Zero,
        "remaining -1 tick" => -Tick,
        "remaining -10 d" => -10 * Day,
        _ => throw new ArgumentOutOfRangeException(nameof(caseName)),
    };
}
