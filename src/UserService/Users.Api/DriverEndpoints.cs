using BuildingBlocks.Serialization;
using Microsoft.EntityFrameworkCore;
using Users.Api.Persistence;

namespace Users.Api;

/// <summary>Response of <c>GET /drivers/{id}</c>; same shape as the Fine Service port DTO (<c>DriverDto</c>).</summary>
public sealed record DriverResponse(Guid Id, string Name);

public static class DriverEndpoints
{
    /// <summary><c>GET /drivers/{id}</c> → 200 <see cref="DriverResponse"/> or 404.</summary>
    public static IEndpointRouteBuilder MapDriverEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/drivers/{id:guid}", async (Guid id, UserDbContext db, CancellationToken ct) =>
        {
            var driver = await db.Drivers.AsNoTracking()
                .Where(d => d.Id == id)
                .Select(d => new DriverResponse(d.Id, d.Name))
                .SingleOrDefaultAsync(ct);

            return driver is null ? Results.NotFound() : Results.Json(driver, JsonDefaults.Options);
        });

        return app;
    }
}
