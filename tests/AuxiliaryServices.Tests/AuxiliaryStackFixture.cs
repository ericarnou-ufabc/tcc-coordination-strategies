using Datagen;
using Npgsql;
using Testcontainers.PostgreSql;
using TestSupport;

namespace AuxiliaryServices.Tests;

/// <summary>
/// One PostgreSQL container with the three service databases, each service hosted in process with
/// its migrations applied, and reference data generated and loaded by <c>datagen</c> (v0 slice 1).
/// Mandatory on CI; <see cref="Available"/> is false only off CI without Docker.
/// </summary>
public sealed class AuxiliaryStackFixture : IAsyncLifetime
{
    public static readonly GeneratorOptions Options = new(Seed: 5, Fines: 1200)
    {
        Vehicles = 40,
        Drivers = 60,
        Rentals = 200,
        InfractionTypes = 5,
        Variant = NoRentalVariant.Mixed(0.5m), // includes no-driver rentals (driver missing from User Service)
    };

    private readonly List<ServiceHost.IDisposableHost> _hosts = [];
    private PostgreSqlContainer? _container;
    private string? _dataDir;

    public bool Available { get; private set; }

    public GeneratedData Data { get; } = DataSetGenerator.Generate(Options);

    public HttpClient Vehicles { get; private set; } = null!;

    public HttpClient Rentals { get; private set; } = null!;

    public HttpClient Users { get; private set; } = null!;

    public Func<HttpMessageHandler> VehicleHandler { get; private set; } = null!;

    public Func<HttpMessageHandler> RentalHandler { get; private set; } = null!;

    public Func<HttpMessageHandler> UserHandler { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        try
        {
            _container = new PostgreSqlBuilder(TestImages.Postgres).Build();
            await _container.StartAsync();
        }
        catch (Exception) when (Environment.GetEnvironmentVariable("CI") != "true")
        {
            return; // no Docker on this machine; CI must never take this branch
        }

        Available = true;
        _dataDir = Directory.CreateTempSubdirectory("aux-stack-").FullName;
        Generator.Generate(Options, _dataDir);

        (Vehicles, VehicleHandler) = await StartAndLoad(ServiceUnderTest.Vehicle, "vehicle");
        (Rentals, RentalHandler) = await StartAndLoad(ServiceUnderTest.Rental, "rental");
        (Users, UserHandler) = await StartAndLoad(ServiceUnderTest.User, "user");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var host in _hosts)
        {
            host.Dispose();
        }

        if (_container is not null && Available)
        {
            await _container.DisposeAsync();
        }

        if (_dataDir is not null)
        {
            Directory.Delete(_dataDir, recursive: true);
        }
    }

    private async Task<(HttpClient Client, Func<HttpMessageHandler> Handler)> StartAndLoad(ServiceUnderTest service, string target)
    {
        await using (var admin = new NpgsqlConnection(_container!.GetConnectionString()))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE {service.Database}", admin);
            await create.ExecuteNonQueryAsync();
        }

        var connectionString = new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = service.Database }.ConnectionString;
        var host = ServiceHost.Start(service, new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{service.ConnectionStringKey}"] = connectionString,
            ["Database:ApplyMigrationsOnStartup"] = "true",
        });
        _hosts.Add(host);
        var client = host.CreateClient(); // starts the host: migrations applied

        // Load into the schema created by the service's own migration (the real target of datagen load).
        await Loader.LoadAsync(LoadPlan.For(target), connectionString, _dataDir!, CancellationToken.None);
        return (client, host.CreateHandler);
    }
}
