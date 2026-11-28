using System.Net;
using Datagen;
using Fines.Application.Ports;
using Fines.Domain;
using Fines.Infrastructure.Clients;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AuxiliaryServices.Tests;

/// <summary>
/// Fine Service clients (Fines.Infrastructure/Clients) against the real auxiliary services hosted in
/// process with PostgreSQL loaded by datagen. No mocks of the services (v0 slice 1).
/// </summary>
public sealed class HttpClientTests(AuxiliaryStackFixture stack) : IClassFixture<AuxiliaryStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Vehicle_client_finds_fleet_vehicle_and_returns_null_outside_the_fleet()
    {
        SkipWithoutDocker();
        using var provider = Clients();
        var client = provider.GetRequiredService<IVehicleClient>();
        var vehicle = stack.Data.Vehicles[3];
        var outside = stack.Data.Fines.First(f => f.Class == FineClass.NotInFleet).LicensePlate;

        Assert.Equal(new VehicleDto(vehicle.Id, vehicle.Plate), await client.FindByPlateAsync(LicensePlate.Parse(vehicle.Plate), Ct));
        Assert.Null(await client.FindByPlateAsync(LicensePlate.Parse(outside), Ct));
    }

    [Fact]
    public async Task Rental_client_returns_the_active_rental_or_null()
    {
        SkipWithoutDocker();
        using var provider = Clients();
        var client = provider.GetRequiredService<IRentalClient>();
        var plateToVehicle = stack.Data.Vehicles.ToDictionary(v => v.Plate, v => v.Id);
        var complete = stack.Data.Fines.First(f => f.Class == FineClass.WithinDeadline);
        var noRental = stack.Data.Fines.First(f => f.Class == FineClass.NoRental);
        var vehicleId = plateToVehicle[complete.LicensePlate];
        var expected = stack.Data.Rentals.Single(r =>
            r.VehicleId == vehicleId && r.StartAt <= complete.OccurredAt && (r.EndAt is null || complete.OccurredAt < r.EndAt));

        var active = await client.GetActiveRentalAsync(vehicleId, complete.OccurredAt, Ct);

        Assert.Equal(new RentalDto(expected.Id, expected.VehicleId, expected.DriverId, expected.StartAt, expected.EndAt), active);
        Assert.Null(await client.GetActiveRentalAsync(plateToVehicle[noRental.LicensePlate], noRental.OccurredAt, Ct));
    }

    [Fact]
    public async Task User_client_returns_driver_or_null_for_a_missing_driver()
    {
        SkipWithoutDocker();
        using var provider = Clients();
        var client = provider.GetRequiredService<IUserClient>();
        var driver = stack.Data.Drivers[7];
        var known = stack.Data.Drivers.Select(d => d.Id).ToHashSet();
        var orphan = stack.Data.Rentals.First(r => !known.Contains(r.DriverId)).DriverId;

        Assert.Equal(new DriverDto(driver.Id, driver.Name), await client.FindDriverAsync(driver.Id, Ct));
        Assert.Null(await client.FindDriverAsync(orphan, Ct));
    }

    private ServiceProvider Clients()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Clients:VehicleService:BaseUrl"] = "http://localhost/",
            ["Clients:RentalService:BaseUrl"] = "http://localhost/",
            ["Clients:UserService:BaseUrl"] = "http://localhost/",
        }).Build();

        var services = new ServiceCollection();
        var builders = services.AddAuxiliaryServiceClients(configuration);
        builders.Vehicle.ConfigurePrimaryHttpMessageHandler(stack.VehicleHandler);
        builders.Rental.ConfigurePrimaryHttpMessageHandler(stack.RentalHandler);
        builders.User.ConfigurePrimaryHttpMessageHandler(stack.UserHandler);
        return services.BuildServiceProvider();
    }

    private void SkipWithoutDocker() =>
        Assert.SkipUnless(stack.Available, "Docker is not available on this machine (integration test runs on CI).");
}

/// <summary>Client configuration and the shared retry policy (no Docker needed).</summary>
public sealed class HttpClientConfigurationTests
{
    [Fact]
    public void Every_client_has_the_same_5_second_timeout()
    {
        using var provider = Provider(new Dictionary<string, string?>
        {
            ["Clients:VehicleService:BaseUrl"] = "http://vehicle-service:8080",
            ["Clients:RentalService:BaseUrl"] = "http://rental-service:8080/",
            ["Clients:UserService:BaseUrl"] = "http://user-service:8080",
        });
        var factory = provider.GetRequiredService<IHttpClientFactory>();

        foreach (var name in AuxiliaryServiceClients.Names)
        {
            var client = factory.CreateClient(name);
            Assert.Equal(TimeSpan.FromSeconds(5), client.Timeout);
            Assert.EndsWith("/", client.BaseAddress!.AbsoluteUri, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("Clients:VehicleService:BaseUrl")]
    [InlineData("Clients:RentalService:BaseUrl")]
    [InlineData("Clients:UserService:BaseUrl")]
    public void Missing_base_url_fails_fast_naming_the_key(string missing)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Clients:VehicleService:BaseUrl"] = "http://vehicle-service:8080",
            ["Clients:RentalService:BaseUrl"] = "http://rental-service:8080",
            ["Clients:UserService:BaseUrl"] = "http://user-service:8080",
        };
        settings.Remove(missing);

        var error = Assert.Throws<InvalidOperationException>(() => Provider(settings));

        Assert.Contains(missing, error.Message, StringComparison.Ordinal);
    }

    private static ServiceProvider Provider(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddAuxiliaryServiceClients(configuration);
        return services.BuildServiceProvider();
    }
}

public sealed class TransientRetryHandlerTests
{
    [Fact]
    public async Task Retries_a_transient_status_and_returns_the_first_success()
    {
        var inner = new ScriptedHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);

        var response = await Send(inner);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, inner.Calls);
    }

    [Fact]
    public async Task Gives_up_after_the_configured_retries_and_returns_the_last_response()
    {
        var inner = new ScriptedHandler(HttpStatusCode.BadGateway, HttpStatusCode.BadGateway, HttpStatusCode.GatewayTimeout, HttpStatusCode.OK);

        var response = await Send(inner);

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.Equal(1 + TransientRetryHandler.MaxRetries, inner.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Does_not_retry_non_transient_statuses(HttpStatusCode status)
    {
        var inner = new ScriptedHandler(status, HttpStatusCode.OK);

        Assert.Equal(status, (await Send(inner)).StatusCode);
        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task Retries_a_connection_failure()
    {
        var inner = new ScriptedHandler(null, HttpStatusCode.OK); // null = throw HttpRequestException

        Assert.Equal(HttpStatusCode.OK, (await Send(inner)).StatusCode);
        Assert.Equal(2, inner.Calls);
    }

    [Fact]
    public async Task Does_not_retry_when_cancelled()
    {
        var inner = new ScriptedHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        using var invoker = new HttpMessageInvoker(new TransientRetryHandler { InnerHandler = inner });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://x/"), new CancellationToken(canceled: true)));
    }

    private static async Task<HttpResponseMessage> Send(HttpMessageHandler inner)
    {
        using var invoker = new HttpMessageInvoker(new TransientRetryHandler { InnerHandler = inner });
        return await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://x/"), TestContext.Current.CancellationToken);
    }

    /// <summary>Test double for the network: answers with the scripted statuses in order.</summary>
    private sealed class ScriptedHandler(params HttpStatusCode?[] script) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var status = script[Math.Min(Calls++, script.Length - 1)];
            return status is null
                ? throw new HttpRequestException("connection refused")
                : Task.FromResult(new HttpResponseMessage(status.Value));
        }
    }
}

/// <summary>Status mapping of the clients: 404 → null, other errors throw (network replaced by a scripted handler).</summary>
public sealed class HttpClientStatusMappingTests
{
    [Fact]
    public async Task Not_found_maps_to_null_for_every_client()
    {
        using var provider = Provider(HttpStatusCode.NotFound);

        Assert.Null(await provider.GetRequiredService<IVehicleClient>().FindByPlateAsync(LicensePlate.Parse("ABC1D23"), TestContext.Current.CancellationToken));
        Assert.Null(await provider.GetRequiredService<IRentalClient>().GetActiveRentalAsync(Guid.NewGuid(), DateTimeOffset.UnixEpoch, TestContext.Current.CancellationToken));
        Assert.Null(await provider.GetRequiredService<IUserClient>().FindDriverAsync(Guid.NewGuid(), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Other_error_statuses_throw(HttpStatusCode status)
    {
        using var provider = Provider(status);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            provider.GetRequiredService<IVehicleClient>().FindByPlateAsync(LicensePlate.Parse("ABC1D23"), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            provider.GetRequiredService<IRentalClient>().GetActiveRentalAsync(Guid.NewGuid(), DateTimeOffset.UnixEpoch, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            provider.GetRequiredService<IUserClient>().FindDriverAsync(Guid.NewGuid(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Requests_use_the_service_contract_paths()
    {
        var recorder = new RecordingHandler();
        using var provider = Provider(HttpStatusCode.NotFound, recorder);
        var at = new DateTimeOffset(2026, 1, 5, 10, 30, 0, TimeSpan.FromHours(-3));
        var vehicleId = Guid.Parse("00000000-0000-4000-8000-000000000001");

        await provider.GetRequiredService<IVehicleClient>().FindByPlateAsync(LicensePlate.Parse("abc-1d23"), TestContext.Current.CancellationToken);
        await provider.GetRequiredService<IRentalClient>().GetActiveRentalAsync(vehicleId, at, TestContext.Current.CancellationToken);
        await provider.GetRequiredService<IUserClient>().FindDriverAsync(vehicleId, TestContext.Current.CancellationToken);

        Assert.Equal(
        [
            "http://vehicle-service/vehicles?plate=ABC1D23",
            "http://rental-service/rentals/active?vehicleId=00000000-0000-4000-8000-000000000001&at=2026-01-05T10%3A30%3A00.0000000-03%3A00",
            "http://user-service/drivers/00000000-0000-4000-8000-000000000001",
        ],
        recorder.Urls);
    }

    private static ServiceProvider Provider(HttpStatusCode status, RecordingHandler? recorder = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Clients:VehicleService:BaseUrl"] = "http://vehicle-service",
            ["Clients:RentalService:BaseUrl"] = "http://rental-service",
            ["Clients:UserService:BaseUrl"] = "http://user-service",
        }).Build();
        var services = new ServiceCollection();
        var builders = services.AddAuxiliaryServiceClients(configuration);
        var handler = recorder ?? new RecordingHandler();
        handler.Status = status;
        foreach (var builder in new[] { builders.Vehicle, builders.Rental, builders.User })
        {
            builder.ConfigurePrimaryHttpMessageHandler(() => handler);
        }

        return services.BuildServiceProvider();
    }

    /// <summary>Test double for the network: records request URLs and answers a fixed status.</summary>
    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.NotFound;

        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(Status));
        }
    }
}
