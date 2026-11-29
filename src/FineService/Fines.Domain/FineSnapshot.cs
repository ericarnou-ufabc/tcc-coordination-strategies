namespace Fines.Domain;

/// <summary>
/// Complete state of a <see cref="Fine"/>, for persistence only (ADR 0013; M1 review: rehydration must
/// keep every recorded outcome exact). <see cref="Fine.Restore"/> rebuilds the entity from it without
/// re-running <see cref="Fine.Receive"/>, because the state was valid when it was saved.
/// </summary>
public sealed record FineSnapshot(
    Guid Id,
    InfractionNotice Notice,
    LicensePlate Plate,
    string InfractionCode,
    DateTimeOffset OccurredAt,
    string Location,
    DateTimeOffset NotifiedAt,
    DateTimeOffset DeliveredAt,
    Guid? VehicleId,
    Guid? RentalId,
    Guid? DriverId,
    Severity? Severity,
    int? Points,
    decimal? Amount,
    CaptureOutcome? CaptureOutcome,
    VehicleIdentificationOutcome? VehicleIdentificationOutcome,
    DriverIdentificationOutcome? DriverIdentificationOutcome,
    ClassificationOutcome? ClassificationOutcome,
    DeadlineCheckOutcome? DeadlineCheckOutcome,
    RoutingDecision? RoutingDecision);
