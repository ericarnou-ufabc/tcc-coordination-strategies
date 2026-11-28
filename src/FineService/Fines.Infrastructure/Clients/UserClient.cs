using System.Globalization;
using Fines.Application.Ports;

namespace Fines.Infrastructure.Clients;

/// <summary>Step 3: <c>GET /drivers/{id}</c> on the User Service.</summary>
public sealed class UserClient(HttpClient http) : IUserClient
{
    public Task<DriverDto?> FindDriverAsync(Guid driverId, CancellationToken ct) =>
        JsonGet.OrNullAsync<DriverDto>(http, $"drivers/{driverId.ToString("D", CultureInfo.InvariantCulture)}", ct);
}
