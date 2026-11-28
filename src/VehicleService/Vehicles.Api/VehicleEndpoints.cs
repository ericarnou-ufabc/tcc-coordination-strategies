using BuildingBlocks.Serialization;
using Microsoft.EntityFrameworkCore;
using Vehicles.Api.Persistence;

namespace Vehicles.Api;

/// <summary>Response of <c>GET /vehicles</c>; same shape as the Fine Service port DTO (<c>VehicleDto</c>).</summary>
public sealed record VehicleResponse(Guid Id, string Plate);

public static class VehicleEndpoints
{
    /// <summary><c>GET /vehicles?plate={normalized}</c> → 200 <see cref="VehicleResponse"/>, 404, or 400 without a plate.</summary>
    public static IEndpointRouteBuilder MapVehicleEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/vehicles", async (string? plate, VehicleDbContext db, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(plate))
            {
                return Results.BadRequest();
            }

            var vehicle = await db.Vehicles.AsNoTracking()
                .Where(v => v.Plate == plate)
                .Select(v => new VehicleResponse(v.Id, v.Plate))
                .SingleOrDefaultAsync(ct);

            return vehicle is null ? Results.NotFound() : Results.Json(vehicle, JsonDefaults.Options);
        });

        return app;
    }
}
