using System.Globalization;
using System.Text.RegularExpressions;
using BuildingBlocks.Serialization;
using Microsoft.EntityFrameworkCore;
using Rentals.Api.Persistence;

namespace Rentals.Api;

/// <summary>Response of <c>GET /rentals/active</c>; same shape as the Fine Service port DTO (<c>RentalDto</c>).</summary>
public sealed record RentalResponse(Guid Id, Guid VehicleId, Guid DriverId, DateTimeOffset StartAt, DateTimeOffset? EndAt);

public static partial class RentalEndpoints
{
    /// <summary>
    /// <c>GET /rentals/active?vehicleId={id}&amp;at={ISO-8601 with offset}</c> → the rental active at
    /// <c>at</c> (ADR 0010 R7, evaluated in SQL: <c>start_at ≤ at AND (end_at IS NULL OR at &lt; end_at)</c>,
    /// then <c>ORDER BY start_at DESC, id LIMIT 1</c> per ADR 0014), 404 if none, 400 for bad parameters.
    /// </summary>
    public static IEndpointRouteBuilder MapRentalEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/rentals/active", async (string? vehicleId, string? at, RentalDbContext db, CancellationToken ct) =>
        {
            if (!Guid.TryParse(vehicleId, CultureInfo.InvariantCulture, out var vehicle) || !TryParseInstant(at, out var instant))
            {
                return Results.BadRequest();
            }

            var utc = instant.ToUniversalTime(); // timestamptz parameters must be UTC (Npgsql)
            var rental = await db.Rentals.AsNoTracking()
                .Where(r => r.VehicleId == vehicle && r.StartAt <= utc && (r.EndAt == null || utc < r.EndAt))
                .OrderByDescending(r => r.StartAt)
                .ThenBy(r => r.Id)
                .Select(r => new RentalResponse(r.Id, r.VehicleId, r.DriverId, r.StartAt, r.EndAt))
                .FirstOrDefaultAsync(ct);

            return rental is null ? Results.NotFound() : Results.Json(rental, JsonDefaults.Options);
        });

        return app;
    }

    /// <summary>ISO-8601 instant with an explicit offset (<c>Z</c> or <c>±hh:mm</c>); local times are ambiguous and rejected.</summary>
    private static bool TryParseInstant(string? text, out DateTimeOffset instant)
    {
        instant = default;
        return text is not null
            && ExplicitOffset().IsMatch(text)
            && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out instant);
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,7})?(Z|[+-]\d{2}:\d{2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExplicitOffset();
}
