namespace Fines.Domain.Tests.Unit;

/// <summary>Builders for <see cref="Fine"/> in a given pipeline state.</summary>
internal static class FineTestData
{
    public const string InfractionCode = "7455-0";

    public static readonly DateTimeOffset OccurredAt = new(2026, 10, 1, 8, 0, 0, TimeSpan.FromHours(-3));
    public static readonly DateTimeOffset NotifiedAt = OccurredAt.AddDays(10);

    /// <summary>Delivered 1 day after notification: 29 days remaining, WithinDeadline.</summary>
    public static readonly DateTimeOffset DeliveredWithinDeadline = NotifiedAt.AddDays(1);

    public static readonly Guid FineId = Guid.Parse("0f7a1f44-5d4e-4c1a-9b1e-000000000001");
    public static readonly Guid VehicleId = Guid.Parse("0f7a1f44-5d4e-4c1a-9b1e-000000000002");
    public static readonly Guid RentalId = Guid.Parse("0f7a1f44-5d4e-4c1a-9b1e-000000000003");
    public static readonly Guid DriverId = Guid.Parse("0f7a1f44-5d4e-4c1a-9b1e-000000000004");

    public static InfractionNotice Notice()
    {
        InfractionNotice.TryCreate("DETRSP", "A123456", out var notice);
        return notice!;
    }

    public static LicensePlate Plate() => LicensePlate.Parse("ABC1D23");

    public static InfractionType MatchingType() =>
        InfractionType.Create(InfractionCode, "Speeding up to 20%", Severity.Medium, 1);

    public static Fine NewFine(DateTimeOffset? deliveredAt = null) => Fine.Receive(
        FineId, Notice(), Plate(), InfractionCode, OccurredAt, "Av. Paulista, 1000", NotifiedAt,
        deliveredAt ?? DeliveredWithinDeadline);

    public static Fine Registered(DateTimeOffset? deliveredAt = null)
    {
        var fine = NewFine(deliveredAt);
        fine.Capture(earlierFineWithSameNoticeExists: false);
        return fine;
    }

    public static Fine VehicleIdentified(DateTimeOffset? deliveredAt = null)
    {
        var fine = Registered(deliveredAt);
        fine.IdentifyVehicle(VehicleId);
        return fine;
    }

    public static Fine DriverIdentified(DateTimeOffset? deliveredAt = null)
    {
        var fine = VehicleIdentified(deliveredAt);
        fine.IdentifyDriver(RentalId, DriverId);
        return fine;
    }

    public static Fine Classified(DateTimeOffset? deliveredAt = null)
    {
        var fine = DriverIdentified(deliveredAt);
        fine.Classify(MatchingType());
        return fine;
    }

    public static Fine DeadlineChecked(DateTimeOffset? deliveredAt = null)
    {
        var fine = Classified(deliveredAt);
        fine.CheckDeadline();
        return fine;
    }
}
