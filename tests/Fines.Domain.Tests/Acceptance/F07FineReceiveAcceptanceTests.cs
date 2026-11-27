using static Fines.Domain.Tests.Acceptance.AcceptanceFixtures;

namespace Fines.Domain.Tests.Acceptance;

/// <summary>
/// F-07 (QA.md 4.1), entity part: <see cref="Fine.Receive"/> refuses data that the intake validator would reject,
/// so an invalid fine cannot exist in the domain (ADR 0010 R1 ordering, clarification 2026-11-27).
/// </summary>
public sealed class F07FineReceiveAcceptanceTests
{
    private static readonly DateTimeOffset Occurred = NotifiedAt - TimeSpan.FromDays(3);

    [Fact]
    public void F07_instants_out_of_order_are_rejected()
    {
        Assert.ThrowsAny<ArgumentException>(() => Receive(occurredAt: NotifiedAt + TimeSpan.FromTicks(1)));
        Assert.ThrowsAny<ArgumentException>(() => Receive(deliveredAt: NotifiedAt - TimeSpan.FromTicks(1)));
    }

    [Fact]
    public void F07_equal_instants_are_accepted()
    {
        var fine = Receive(occurredAt: NotifiedAt, deliveredAt: NotifiedAt);
        Assert.Equal(fine.NotifiedAt, fine.DeliveredAt);
    }

    [Fact]
    public void F07_unparsed_plate_and_missing_fields_are_rejected()
    {
        Assert.ThrowsAny<ArgumentException>(() => Receive(plate: default(LicensePlate)));
        Assert.ThrowsAny<ArgumentException>(() => Receive(id: Guid.Empty));
        Assert.ThrowsAny<ArgumentException>(() => Receive(code: " "));
        Assert.ThrowsAny<ArgumentException>(() => Receive(location: ""));
    }

    private static Fine Receive(
        Guid? id = null,
        LicensePlate? plate = null,
        string code = InfractionCode,
        DateTimeOffset? occurredAt = null,
        string location = "Av. Paulista, 1000",
        DateTimeOffset? deliveredAt = null)
    {
        InfractionNotice.TryCreate("DETRSP", "A1", out var notice);
        return Fine.Receive(
            id ?? Guid.Parse("00000000-0000-0000-0000-000000000002"),
            notice!,
            plate ?? LicensePlate.Parse("ABC1234"),
            code,
            occurredAt ?? Occurred,
            location,
            NotifiedAt,
            deliveredAt ?? NotifiedAt + TimeSpan.FromDays(1));
    }
}
