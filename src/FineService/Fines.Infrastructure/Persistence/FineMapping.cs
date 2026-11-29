using Fines.Domain;

namespace Fines.Infrastructure.Persistence;

/// <summary>Maps <see cref="FineSnapshot"/> to and from <see cref="FineRow"/>. Enums are stored by member name.</summary>
internal static class FineMapping
{
    public static FineSnapshot ToSnapshot(FineRow row)
    {
        InfractionNotice.TryCreate(row.IssuingAuthority, row.NoticeNumber, out var notice);
        return new FineSnapshot(
            row.Id,
            notice ?? throw new InvalidOperationException($"Fine {row.Id} has an invalid notice key."),
            LicensePlate.Parse(Required(row.LicensePlate, row)),
            Required(row.InfractionCode, row),
            Required(row.OccurredAt, row),
            Required(row.Location, row),
            Required(row.NotifiedAt, row),
            Required(row.DeliveredAt, row),
            row.VehicleId,
            row.RentalId,
            row.DriverId,
            Parse<Severity>(row.Severity),
            row.Points,
            row.Amount,
            Parse<CaptureOutcome>(row.CaptureOutcome),
            Parse<VehicleIdentificationOutcome>(row.VehicleIdentificationOutcome),
            Parse<DriverIdentificationOutcome>(row.DriverIdentificationOutcome),
            Parse<ClassificationOutcome>(row.ClassificationOutcome),
            Parse<DeadlineCheckOutcome>(row.DeadlineCheckOutcome),
            Parse<RoutingDecision>(row.RoutingDecision));
    }

    /// <summary>Writes every parsed column and outcome; never the key columns, <c>received_at</c> or <c>completed_at</c>.</summary>
    public static void Apply(FineSnapshot snapshot, FineRow row)
    {
        row.LicensePlate = snapshot.Plate.Value;
        row.InfractionCode = snapshot.InfractionCode;
        row.OccurredAt = snapshot.OccurredAt.ToUniversalTime(); // timestamptz parameters must be UTC (Npgsql)
        row.Location = snapshot.Location;
        row.NotifiedAt = snapshot.NotifiedAt.ToUniversalTime();
        row.DeliveredAt = snapshot.DeliveredAt.ToUniversalTime();
        row.VehicleId = snapshot.VehicleId;
        row.RentalId = snapshot.RentalId;
        row.DriverId = snapshot.DriverId;
        row.Severity = snapshot.Severity?.ToString();
        row.Points = snapshot.Points;
        row.Amount = snapshot.Amount;
        row.CaptureOutcome = snapshot.CaptureOutcome?.ToString();
        row.VehicleIdentificationOutcome = snapshot.VehicleIdentificationOutcome?.ToString();
        row.DriverIdentificationOutcome = snapshot.DriverIdentificationOutcome?.ToString();
        row.ClassificationOutcome = snapshot.ClassificationOutcome?.ToString();
        row.DeadlineCheckOutcome = snapshot.DeadlineCheckOutcome?.ToString();
        row.RoutingDecision = snapshot.RoutingDecision?.ToString();
    }

    private static T Required<T>(T? value, FineRow row)
        where T : class =>
        value ?? throw new InvalidOperationException($"Fine {row.Id} is missing a parsed column.");

    private static T Required<T>(T? value, FineRow row)
        where T : struct =>
        value ?? throw new InvalidOperationException($"Fine {row.Id} is missing a parsed column.");

    private static T? Parse<T>(string? name)
        where T : struct, Enum =>
        name is null ? null : Enum.Parse<T>(name);
}
