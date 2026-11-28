using System.Globalization;
using Fines.Application.Ports;

namespace Fines.Infrastructure.Clients;

/// <summary>Step 3: <c>GET /rentals/active?vehicleId=&amp;at=</c> on the Rental Service (instant sent round-trip with its offset).</summary>
public sealed class RentalClient(HttpClient http) : IRentalClient
{
    public Task<RentalDto?> GetActiveRentalAsync(Guid vehicleId, DateTimeOffset at, CancellationToken ct) =>
        JsonGet.OrNullAsync<RentalDto>(
            http,
            $"rentals/active?vehicleId={vehicleId.ToString("D", CultureInfo.InvariantCulture)}&at={Uri.EscapeDataString(at.ToString("O", CultureInfo.InvariantCulture))}",
            ct);
}
