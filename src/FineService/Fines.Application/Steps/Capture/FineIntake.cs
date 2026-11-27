namespace Fines.Application.Steps.Capture;

/// <summary>
/// Raw intake payload of ADR 0010, R1, as received by <c>/intake</c> and stored with the fine.
/// Every member is nullable because it is validated, not trusted (<see cref="FineIntakeValidator"/>).
/// </summary>
public sealed record FineIntake(
    string? NoticeNumber,
    string? IssuingAuthority,
    string? LicensePlate,
    string? InfractionCode,
    DateTimeOffset? OccurredAt,
    string? Location,
    DateTimeOffset? NotifiedAt,
    DateTimeOffset? DeliveredAt);
