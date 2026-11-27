using Fines.Domain;

namespace Fines.Application.Ports;

/// <summary>Vehicle Service over HTTP via ALB (ADR 0004), Step 2.</summary>
public interface IVehicleClient
{
    /// <returns>The fleet vehicle with <paramref name="plate"/>, or <c>null</c> (not in fleet).</returns>
    Task<VehicleDto?> FindByPlateAsync(LicensePlate plate, CancellationToken ct);
}

public sealed record VehicleDto(Guid Id, string Plate);
