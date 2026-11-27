using Fines.Domain;

namespace Datagen;

/// <summary>Row of <c>vehicles.csv</c>: fleet vehicle with its normalized plate.</summary>
public sealed record VehicleRow(Guid Id, string Plate);

/// <summary>Row of <c>drivers.csv</c>.</summary>
public sealed record DriverRow(Guid Id, string Name);

/// <summary>Row of <c>rentals.csv</c>; active at t iff StartAt ≤ t &lt; EndAt (EndAt null = ongoing).</summary>
public sealed record RentalRow(Guid Id, Guid VehicleId, Guid DriverId, DateTimeOffset StartAt, DateTimeOffset? EndAt);

/// <summary>Row of <c>infraction_types.csv</c>.</summary>
public sealed record InfractionTypeRow(string Code, string Description, Severity Severity, int Multiplier);

/// <summary>
/// One line of <c>fines.jsonl</c> (the R1 intake payload) plus generation metadata: zero-based
/// <see cref="Line"/>, intended <see cref="Class"/>, and for duplicates the line of the original.
/// </summary>
public sealed record GeneratedFine(
    int Line,
    FineClass Class,
    string NoticeNumber,
    string IssuingAuthority,
    string LicensePlate,
    string InfractionCode,
    DateTimeOffset OccurredAt,
    string Location,
    DateTimeOffset NotifiedAt,
    DateTimeOffset DeliveredAt,
    int? OriginalLine);

/// <summary>Everything generated for one seed and parameter set.</summary>
public sealed record GeneratedData(
    IReadOnlyList<VehicleRow> Vehicles,
    IReadOnlyList<DriverRow> Drivers,
    IReadOnlyList<RentalRow> Rentals,
    IReadOnlyList<InfractionTypeRow> InfractionTypes,
    IReadOnlyList<GeneratedFine> Fines,
    IReadOnlyDictionary<FineClass, int> ClassCounts);
