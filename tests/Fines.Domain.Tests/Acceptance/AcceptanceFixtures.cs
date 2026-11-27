namespace Fines.Domain.Tests.Acceptance;

/// <summary>Reference data and a fine factory shared by the acceptance scenarios.</summary>
internal static class AcceptanceFixtures
{
    public const string InfractionCode = "7455-0";

    /// <summary>Notice instant used by default; deadline = NotifiedAt + 30 days (R6).</summary>
    public static readonly DateTimeOffset NotifiedAt = new(2026, 3, 10, 12, 0, 0, TimeSpan.FromHours(-3));

    public static readonly Guid VehicleId = Guid.Parse("00000000-0000-0000-0000-00000000000a");

    public static readonly Guid RentalId = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    public static readonly Guid DriverId = Guid.Parse("00000000-0000-0000-0000-00000000000c");

    public static InfractionType Type(Severity severity = Severity.Medium, int multiplier = 1) =>
        InfractionType.Create(InfractionCode, "Speeding up to 20%", severity, multiplier);

    /// <summary>A valid fine delivered <paramref name="deliveredAfterNotice"/> after the notice (default: 2 days).</summary>
    public static Fine NewFine(TimeSpan? deliveredAfterNotice = null)
    {
        InfractionNotice.TryCreate("DETRSP", "A123456789", out var notice);
        return Fine.Receive(
            Guid.Parse("00000000-0000-0000-0000-000000000001"),
            notice!,
            LicensePlate.Parse("ABC1D23"),
            InfractionCode,
            NotifiedAt - TimeSpan.FromDays(3),
            "Av. Paulista, 1000",
            NotifiedAt,
            NotifiedAt + (deliveredAfterNotice ?? TimeSpan.FromDays(2)));
    }

    /// <summary>The steps a fine went through, read from its recorded outcomes (1..6).</summary>
    public static int[] ExecutedSteps(Fine fine) =>
        new (int Step, bool Ran)[]
        {
            (1, fine.CaptureOutcome is not null),
            (2, fine.VehicleIdentificationOutcome is not null),
            (3, fine.DriverIdentificationOutcome is not null),
            (4, fine.ClassificationOutcome is not null),
            (5, fine.DeadlineCheckOutcome is not null),
            (6, fine.RoutingDecision is not null),
        }
        .Where(s => s.Ran)
        .Select(s => s.Step)
        .ToArray();
}
