using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Rentals.Api.Persistence;
using Testcontainers.PostgreSql;
using TestSupport;
using Users.Api.Persistence;
using Vehicles.Api.Persistence;

namespace AuxiliaryServices.Tests;

/// <summary>One row per auxiliary service: entry-point marker, connection-string key, own database, own tables.</summary>
public sealed record ServiceUnderTest(string Name, Type Marker, string ConnectionStringKey, string Database, string[] Tables)
{
    public static readonly ServiceUnderTest Vehicle = new("vehicle", typeof(VehicleDbContext), "VehicleServiceDb", "vehicle_service_db", ["vehicle"]);
    public static readonly ServiceUnderTest Rental = new("rental", typeof(RentalDbContext), "RentalServiceDb", "rental_service_db", ["rental"]);
    public static readonly ServiceUnderTest User = new("user", typeof(UserDbContext), "UserServiceDb", "user_service_db", ["driver"]);

    public static TheoryData<string> Names() => ["vehicle", "rental", "user"];

    public static ServiceUnderTest ByName(string name) => name switch
    {
        "vehicle" => Vehicle,
        "rental" => Rental,
        "user" => User,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    public override string ToString() => Name;
}

/// <summary>Hosts one auxiliary service in process with the given configuration.</summary>
internal static class ServiceHost
{
    public static IDisposableHost Start(ServiceUnderTest service, IReadOnlyDictionary<string, string?> settings) =>
        service.Name switch
        {
            "vehicle" => new Host<VehicleDbContext>(settings),
            "rental" => new Host<RentalDbContext>(settings),
            "user" => new Host<UserDbContext>(settings),
            _ => throw new ArgumentOutOfRangeException(nameof(service)),
        };

    internal interface IDisposableHost : IDisposable
    {
        HttpClient CreateClient();

        /// <summary>Handler that sends requests to the in-process server (for the Fine Service clients under test).</summary>
        HttpMessageHandler CreateHandler();
    }

    private sealed class Host<TMarker>(IReadOnlyDictionary<string, string?> settings) : WebApplicationFactory<TMarker>, IDisposableHost
        where TMarker : class
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }
        }

        public HttpMessageHandler CreateHandler() => Server.CreateHandler();
    }
}

/// <summary>Host behavior that needs no database.</summary>
public sealed class ServiceHostWithoutDatabaseTests
{
    [Theory]
    [MemberData(nameof(ServiceUnderTest.Names), MemberType = typeof(ServiceUnderTest))]
    public async Task Health_is_503_when_the_database_is_unreachable(string name)
    {
        var service = ServiceUnderTest.ByName(name);
        using var host = ServiceHost.Start(service, new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{service.ConnectionStringKey}"] = "Host=127.0.0.1;Port=1;Database=none;Username=x;Password=x;Timeout=1",
        });
        using var client = host.CreateClient();

        var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(ServiceUnderTest.Names), MemberType = typeof(ServiceUnderTest))]
    public void Startup_fails_without_its_own_connection_string(string name)
    {
        var service = ServiceUnderTest.ByName(name);
        using var host = ServiceHost.Start(service, new Dictionary<string, string?>());

        var error = Assert.ThrowsAny<Exception>(() => host.CreateClient());

        Assert.Contains(service.ConnectionStringKey, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Connection_string_keys_are_distinct_per_service()
    {
        string[] keys = [ServiceUnderTest.Vehicle.ConnectionStringKey, ServiceUnderTest.Rental.ConnectionStringKey, ServiceUnderTest.User.ConnectionStringKey];

        Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
    }
}

/// <summary>Host against real PostgreSQL (Testcontainers): migrations and health. Mandatory on CI.</summary>
public sealed class ServiceHostWithDatabaseTests : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private bool _available;

    public async ValueTask InitializeAsync()
    {
        try
        {
            _container = new PostgreSqlBuilder(TestImages.Postgres).Build();
            await _container.StartAsync(TestContext.Current.CancellationToken);
            _available = true;
        }
        catch (Exception) when (Environment.GetEnvironmentVariable("CI") != "true")
        {
            _available = false; // no Docker on this machine; CI must never take this branch
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_available)
        {
            await _container!.DisposeAsync();
        }
    }

    [Theory]
    [MemberData(nameof(ServiceUnderTest.Names), MemberType = typeof(ServiceUnderTest))]
    public async Task Migrations_create_the_service_tables_and_health_is_200(string name)
    {
        Assert.SkipUnless(_available, "Docker is not available on this machine (integration test runs on CI).");
        var service = ServiceUnderTest.ByName(name);
        var connectionString = await CreateDatabase(service.Database);

        using var host = ServiceHost.Start(service, new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{service.ConnectionStringKey}"] = connectionString,
            ["Database:ApplyMigrationsOnStartup"] = "true",
        });
        using var client = host.CreateClient();

        var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        foreach (var table in service.Tables)
        {
            Assert.Equal(1L, await Scalar<long>(connectionString, $"SELECT count(*) FROM information_schema.tables WHERE table_name = '{table}'"));
        }
    }

    [Fact]
    public async Task Rental_migration_creates_the_overlap_exclusion_constraint()
    {
        Assert.SkipUnless(_available, "Docker is not available on this machine (integration test runs on CI).");
        var connectionString = await CreateDatabase("rental_service_db_exclusion");

        using (var host = ServiceHost.Start(ServiceUnderTest.Rental, new Dictionary<string, string?>
        {
            ["ConnectionStrings:RentalServiceDb"] = connectionString,
            ["Database:ApplyMigrationsOnStartup"] = "true",
        }))
        {
            using var client = host.CreateClient();
            await client.GetAsync("/health", TestContext.Current.CancellationToken);
        }

        var error = await Assert.ThrowsAsync<PostgresException>(() => Scalar<int>(connectionString,
            """
            INSERT INTO rental (id, vehicle_id, driver_id, start_at, end_at) VALUES
              ('00000000-0000-4000-8000-000000000001', '00000000-0000-4000-8000-0000000000aa', '00000000-0000-4000-8000-0000000000bb', '2026-01-05T00:00:00Z', '2026-01-06T00:00:00Z'),
              ('00000000-0000-4000-8000-000000000002', '00000000-0000-4000-8000-0000000000aa', '00000000-0000-4000-8000-0000000000bb', '2026-01-05T12:00:00Z', NULL);
            SELECT 1;
            """));
        Assert.Equal(PostgresErrorCodes.ExclusionViolation, error.SqlState);

        // Back-to-back is legal (ADR 0014 item 2).
        Assert.Equal(1, await Scalar<int>(connectionString,
            """
            INSERT INTO rental (id, vehicle_id, driver_id, start_at, end_at) VALUES
              ('00000000-0000-4000-8000-000000000003', '00000000-0000-4000-8000-0000000000aa', '00000000-0000-4000-8000-0000000000bb', '2026-01-05T00:00:00Z', '2026-01-06T00:00:00Z'),
              ('00000000-0000-4000-8000-000000000004', '00000000-0000-4000-8000-0000000000aa', '00000000-0000-4000-8000-0000000000bb', '2026-01-06T00:00:00Z', NULL);
            SELECT 1;
            """));
    }

    private async Task<string> CreateDatabase(string database)
    {
        await using (var connection = new NpgsqlConnection(_container!.GetConnectionString()))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = new NpgsqlCommand($"CREATE DATABASE {database}", connection);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        return new NpgsqlConnectionStringBuilder(_container!.GetConnectionString()) { Database = database }.ConnectionString;
    }

    private static async Task<T> Scalar<T>(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
