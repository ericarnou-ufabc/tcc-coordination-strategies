namespace Rentals.Domain;

/// <summary>
/// Rental of a vehicle by a driver (Rental Service). Active at t iff <c>StartAt ≤ t &lt; EndAt</c>,
/// <c>EndAt</c> null = ongoing (ADR 0010 R7); rentals of a vehicle never overlap (ADR 0014).
/// Ids of vehicle and driver are logical references to the other services (database per service).
/// </summary>
public sealed class Rental(Guid id, Guid vehicleId, Guid driverId, DateTimeOffset startAt, DateTimeOffset? endAt)
{
    public Guid Id { get; private set; } = id;

    public Guid VehicleId { get; private set; } = vehicleId;

    public Guid DriverId { get; private set; } = driverId;

    public DateTimeOffset StartAt { get; private set; } = startAt;

    public DateTimeOffset? EndAt { get; private set; } = endAt;
}
