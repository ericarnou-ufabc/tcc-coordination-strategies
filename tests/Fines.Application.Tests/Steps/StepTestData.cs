using Fines.Application.Steps.Capture;
using Fines.Domain;

namespace Fines.Application.Tests.Steps;

/// <summary>Shared valid inputs for step tests.</summary>
internal static class StepTestData
{
    public const string InfractionCode = "7455-0";

    public static readonly DateTimeOffset OccurredAt = new(2026, 10, 1, 8, 0, 0, TimeSpan.FromHours(-3));
    public static readonly DateTimeOffset NotifiedAt = OccurredAt.AddDays(10);
    public static readonly DateTimeOffset DeliveredAt = NotifiedAt.AddDays(1);

    public static readonly Guid FineId = Guid.Parse("8b0d7e52-1c55-4a9e-8f0e-000000000001");
    public static readonly Guid VehicleId = Guid.Parse("8b0d7e52-1c55-4a9e-8f0e-000000000002");
    public static readonly Guid RentalId = Guid.Parse("8b0d7e52-1c55-4a9e-8f0e-000000000003");
    public static readonly Guid DriverId = Guid.Parse("8b0d7e52-1c55-4a9e-8f0e-000000000004");

    public static FineIntake ValidIntake() => new(
        NoticeNumber: "A123456",
        IssuingAuthority: "DETRSP",
        LicensePlate: "ABC1D23",
        InfractionCode: InfractionCode,
        OccurredAt: OccurredAt,
        Location: "Av. Paulista, 1000",
        NotifiedAt: NotifiedAt,
        DeliveredAt: DeliveredAt);

    public static InfractionType MatchingType() =>
        InfractionType.Create(InfractionCode, "Speeding up to 20%", Severity.Medium, 1);

    public static InfractionNotice Notice()
    {
        InfractionNotice.TryCreate("DETRSP", "A123456", out var notice);
        return notice!;
    }

    /// <summary>A fine received from <see cref="ValidIntake"/>, with no step decided.</summary>
    public static Fine NewFine(DateTimeOffset? deliveredAt = null) => Fine.Receive(
        FineId, Notice(), Domain.LicensePlate.Parse("ABC1D23"), InfractionCode, OccurredAt, "Av. Paulista, 1000",
        NotifiedAt, deliveredAt ?? DeliveredAt);
}
