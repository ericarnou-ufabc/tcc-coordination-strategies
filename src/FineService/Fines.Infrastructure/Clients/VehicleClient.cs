using Fines.Application.Ports;
using Fines.Domain;

namespace Fines.Infrastructure.Clients;

/// <summary>Step 2: <c>GET /vehicles?plate={normalized}</c> on the Vehicle Service.</summary>
public sealed class VehicleClient(HttpClient http) : IVehicleClient
{
    public Task<VehicleDto?> FindByPlateAsync(LicensePlate plate, CancellationToken ct) =>
        JsonGet.OrNullAsync<VehicleDto>(http, $"vehicles?plate={Uri.EscapeDataString(plate.Value)}", ct);
}
