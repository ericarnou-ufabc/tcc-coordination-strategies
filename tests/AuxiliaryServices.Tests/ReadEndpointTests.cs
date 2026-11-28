using System.Globalization;
using System.Net;
using System.Text.Json;
using BuildingBlocks.Serialization;
using Datagen;

namespace AuxiliaryServices.Tests;

/// <summary>Response shapes of the M1 ports (Fines.Application.Ports DTOs), redeclared here on purpose.</summary>
internal sealed record VehicleBody(Guid Id, string Plate);

internal sealed record RentalBody(Guid Id, Guid VehicleId, Guid DriverId, DateTimeOffset StartAt, DateTimeOffset? EndAt);

internal sealed record DriverBody(Guid Id, string Name);

/// <summary>Read endpoints against PostgreSQL loaded by datagen (v0 slice 1).</summary>
public sealed class ReadEndpointTests(AuxiliaryStackFixture stack) : IClassFixture<AuxiliaryStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Vehicle_by_plate_returns_id_and_plate_in_camel_case()
    {
        SkipWithoutDocker();
        var vehicle = stack.Data.Vehicles[0];

        var response = await stack.Vehicles.GetAsync($"/vehicles?plate={vehicle.Plate}", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal($$"""{"id":"{{vehicle.Id}}","plate":"{{vehicle.Plate}}"}""", json);
    }

    [Fact]
    public async Task Unknown_plate_is_404()
    {
        SkipWithoutDocker();
        var outside = stack.Data.Fines.First(f => f.Class == FineClass.NotInFleet).LicensePlate;

        var response = await stack.Vehicles.GetAsync($"/vehicles?plate={outside}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Active_rental_of_complete_path_fines_is_the_one_containing_the_instant()
    {
        SkipWithoutDocker();
        var plateToVehicle = stack.Data.Vehicles.ToDictionary(v => v.Plate, v => v.Id);

        foreach (var fine in stack.Data.Fines.Where(f => f.Class == FineClass.WithinDeadline).Take(25))
        {
            var vehicleId = plateToVehicle[fine.LicensePlate];
            var expected = stack.Data.Rentals.Single(r =>
                r.VehicleId == vehicleId && r.StartAt <= fine.OccurredAt && (r.EndAt is null || fine.OccurredAt < r.EndAt));

            var body = await Get<RentalBody>(stack.Rentals, ActiveRentalUrl(vehicleId, fine.OccurredAt));

            Assert.Equal(expected.Id, body.Id);
            Assert.Equal(expected.DriverId, body.DriverId);
            Assert.Equal(expected.StartAt, body.StartAt);
            Assert.Equal(expected.EndAt, body.EndAt);
        }
    }

    [Fact]
    public async Task No_rental_fines_get_404()
    {
        SkipWithoutDocker();
        var plateToVehicle = stack.Data.Vehicles.ToDictionary(v => v.Plate, v => v.Id);

        foreach (var fine in stack.Data.Fines.Where(f => f.Class == FineClass.NoRental).Take(25))
        {
            var response = await stack.Rentals.GetAsync(ActiveRentalUrl(plateToVehicle[fine.LicensePlate], fine.OccurredAt), Ct);

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    [Fact]
    public async Task Rental_is_active_at_start_and_not_at_end()
    {
        SkipWithoutDocker();
        var rental = stack.Data.Rentals.First(r => r.EndAt is not null);

        Assert.Equal(rental.Id, (await Get<RentalBody>(stack.Rentals, ActiveRentalUrl(rental.VehicleId, rental.StartAt))).Id);
        var atEnd = await stack.Rentals.GetAsync(ActiveRentalUrl(rental.VehicleId, rental.EndAt!.Value), Ct);
        Assert.NotEqual(rental.Id, atEnd.StatusCode == HttpStatusCode.OK ? (await Read<RentalBody>(atEnd)).Id : Guid.Empty);
    }

    [Fact]
    public async Task Instant_offset_does_not_change_the_answer()
    {
        SkipWithoutDocker();
        var rental = stack.Data.Rentals.First(r => r.EndAt is not null);
        var inside = rental.StartAt.AddMinutes(1);

        var local = await Get<RentalBody>(stack.Rentals, ActiveRentalUrl(rental.VehicleId, inside));
        var utc = await Get<RentalBody>(stack.Rentals, ActiveRentalUrl(rental.VehicleId, inside.ToUniversalTime()));

        Assert.Equal(local, utc);
    }

    [Fact]
    public async Task Driver_by_id_returns_id_and_name()
    {
        SkipWithoutDocker();
        var driver = stack.Data.Drivers[0];

        var body = await Get<DriverBody>(stack.Users, $"/drivers/{driver.Id}");

        Assert.Equal(new DriverBody(driver.Id, driver.Name), body);
    }

    [Fact]
    public async Task Driver_of_a_no_driver_rental_is_404()
    {
        SkipWithoutDocker();
        var known = stack.Data.Drivers.Select(d => d.Id).ToHashSet();
        var orphan = stack.Data.Rentals.First(r => !known.Contains(r.DriverId));

        var response = await stack.Users.GetAsync($"/drivers/{orphan.DriverId}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    internal static string ActiveRentalUrl(Guid vehicleId, DateTimeOffset at) =>
        $"/rentals/active?vehicleId={vehicleId}&at={Uri.EscapeDataString(at.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffffzzz", CultureInfo.InvariantCulture))}";

    private void SkipWithoutDocker() =>
        Assert.SkipUnless(stack.Available, "Docker is not available on this machine (integration test runs on CI).");

    private static async Task<T> Get<T>(HttpClient client, string url)
    {
        var response = await client.GetAsync(url, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await Read<T>(response);
    }

    private static async Task<T> Read<T>(HttpResponseMessage response) =>
        JsonSerializer.Deserialize<T>(await response.Content.ReadAsStringAsync(Ct), JsonDefaults.Options)!;
}

/// <summary>Request validation happens before any database access (no Docker needed).</summary>
public sealed class ReadEndpointValidationTests
{
    private const string Unreachable = "Host=127.0.0.1;Port=1;Database=none;Username=x;Password=x;Timeout=1";

    [Theory]
    [InlineData("/vehicles")]
    [InlineData("/vehicles?plate=")]
    [InlineData("/vehicles?plate=%20")]
    public async Task Vehicle_lookup_without_plate_is_400(string url)
    {
        Assert.Equal(HttpStatusCode.BadRequest, await Status(ServiceUnderTest.Vehicle, url));
    }

    [Theory]
    [InlineData("/rentals/active")]
    [InlineData("/rentals/active?vehicleId=00000000-0000-4000-8000-000000000001")]
    [InlineData("/rentals/active?at=2026-01-05T00:00:00-03:00")]
    [InlineData("/rentals/active?vehicleId=not-a-guid&at=2026-01-05T00:00:00-03:00")]
    [InlineData("/rentals/active?vehicleId=00000000-0000-4000-8000-000000000001&at=yesterday")]
    [InlineData("/rentals/active?vehicleId=00000000-0000-4000-8000-000000000001&at=2026-01-05T00:00:00")] // offset required
    public async Task Active_rental_lookup_with_missing_or_invalid_parameters_is_400(string url)
    {
        Assert.Equal(HttpStatusCode.BadRequest, await Status(ServiceUnderTest.Rental, url));
    }

    [Fact]
    public async Task Driver_lookup_with_non_guid_id_is_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, await Status(ServiceUnderTest.User, "/drivers/not-a-guid"));
    }

    private static async Task<HttpStatusCode> Status(ServiceUnderTest service, string url)
    {
        using var host = ServiceHost.Start(service, new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{service.ConnectionStringKey}"] = Unreachable,
        });
        using var client = host.CreateClient();
        return (await client.GetAsync(url, TestContext.Current.CancellationToken)).StatusCode;
    }
}
