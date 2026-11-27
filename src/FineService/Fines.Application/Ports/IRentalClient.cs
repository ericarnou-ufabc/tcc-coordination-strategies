namespace Fines.Application.Ports;

/// <summary>Rental Service over HTTP via ALB (ADR 0004), Step 3.</summary>
public interface IRentalClient
{
    /// <returns>
    /// The rental of <paramref name="vehicleId"/> active at <paramref name="at"/>
    /// (<c>start_at ≤ at &lt; end_at</c>, open end = ongoing; R7), or <c>null</c>.
    /// </returns>
    Task<RentalDto?> GetActiveRentalAsync(Guid vehicleId, DateTimeOffset at, CancellationToken ct);
}

public sealed record RentalDto(Guid Id, Guid VehicleId, Guid DriverId, DateTimeOffset StartAt, DateTimeOffset? EndAt);
