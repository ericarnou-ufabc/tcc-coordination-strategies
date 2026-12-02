using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using Datagen;
using Fines.Infrastructure.Clients;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Rentals.Api.Persistence;
using Testcontainers.PostgreSql;
using TestSupport;
using Users.Api.Persistence;
using Vehicles.Api.Persistence;

namespace Fines.IntegrationTests;

/// <summary>
/// The v0 stack in process on one PostgreSQL container: Vehicle, Rental and User services with their own
/// databases loaded by datagen, and two Fine Service hosts with <c>STRATEGY=E1</c>:
/// <list type="bullet">
/// <item><see cref="Run"/>: receives the whole generated load through <c>POST /intake</c> once, at startup, and is drained;</item>
/// <item><see cref="Steps"/>: an empty fine database for step-level tests.</item>
/// </list>
/// Mandatory on CI; <see cref="Available"/> is false only off CI without Docker.
/// </summary>
public sealed class FineStackFixture : IAsyncLifetime
{
    public static readonly GeneratorOptions Options = new(Seed: 11, Fines: 1100)
    {
        Vehicles = 60,
        Drivers = 90,
        Rentals = 300,
        InfractionTypes = 6,
        Variant = NoRentalVariant.Mixed(0.5m),
    };

    public static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(180);

    private readonly List<IDisposable> _hosts = [];
    private PostgreSqlContainer? _container;
    private string _dataDir = "";
    private Func<HttpMessageHandler>? _vehicleHandler;
    private Func<HttpMessageHandler>? _rentalHandler;
    private Func<HttpMessageHandler>? _userHandler;

    public bool Available { get; private set; }

    public GeneratedData Data { get; } = DataSetGenerator.Generate(Options);

    public FineHost Run { get; private set; } = null!;

    public FineHost Steps { get; private set; } = null!;

    /// <summary>fineId of each line of fines.jsonl, from the 202 body of POST /intake (V0.md contract 1).</summary>
    public IReadOnlyList<Guid> RunFineIds { get; private set; } = [];

    /// <summary>Request counts per auxiliary route caused by the run (after minus before).</summary>
    public IReadOnlyDictionary<string, long> RunRequestCounts { get; private set; } = new Dictionary<string, long>();

    public TimeSpan RunDrainTime { get; private set; }

    public HttpClient VehicleService { get; private set; } = null!;

    public HttpClient RentalService { get; private set; } = null!;

    public HttpClient UserService { get; private set; } = null!;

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
        _dataDir = Directory.CreateTempSubdirectory("fine-stack-").FullName;
        Generator.Generate(Options, _dataDir);

        (VehicleService, _vehicleHandler) = await StartAuxiliary<VehicleDbContext>("vehicle_service_db", "VehicleServiceDb", "vehicle");
        (RentalService, _rentalHandler) = await StartAuxiliary<RentalDbContext>("rental_service_db", "RentalServiceDb", "rental");
        (UserService, _userHandler) = await StartAuxiliary<UserDbContext>("user_service_db", "UserServiceDb", "user");

        Run = await StartFine("fine_run_db", concurrency: 4);
        Steps = await StartFine("fine_steps_db", concurrency: 1);

        var before = await AuxiliaryCounts();
        var started = DateTime.UtcNow;
        RunFineIds = await PostLoad(Run.Client);
        await Run.WaitUntilCompletedAsync(RunFineIds.Count, DrainTimeout);
        RunDrainTime = DateTime.UtcNow - started;
        var after = await AuxiliaryCounts();
        RunRequestCounts = after.ToDictionary(pair => pair.Key, pair => pair.Value - before.GetValueOrDefault(pair.Key));
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var host in Enumerable.Reverse(_hosts))
        {
            host.Dispose();
        }

        if (_container is not null && Available)
        {
            await _container.DisposeAsync();
        }

        if (_dataDir.Length > 0)
        {
            Directory.Delete(_dataDir, recursive: true);
        }
    }

    private async Task<Dictionary<string, long>> AuxiliaryCounts()
    {
        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var client in new[] { VehicleService, RentalService, UserService })
        {
            var json = await client.GetStringAsync("/internal/request-counts");
            foreach (var (route, count) in JsonSerializer.Deserialize<Dictionary<string, long>>(json)!)
            {
                counts[route] = count;
            }
        }

        return counts;
    }

    private async Task<IReadOnlyList<Guid>> PostLoad(HttpClient client)
    {
        var ids = new List<Guid>();
        foreach (var line in await File.ReadAllLinesAsync(Path.Combine(_dataDir, DataSetWriter.Fines)))
        {
            using var content = new StringContent(line, System.Text.Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(new Uri("/intake", UriKind.Relative), content);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            ids.Add(body.GetProperty("fineId").GetGuid());
        }

        return ids;
    }

    private async Task<(HttpClient, Func<HttpMessageHandler>)> StartAuxiliary<TMarker>(string database, string key, string target)
        where TMarker : class
    {
        var connectionString = await CreateDatabaseAsync(database);
        var host = new Host<TMarker>(new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{key}"] = connectionString,
            ["Database:ApplyMigrationsOnStartup"] = "true",
        });
        _hosts.Add(host);
        var client = host.CreateClient();
        await Loader.LoadAsync(LoadPlan.For(target), connectionString, _dataDir, CancellationToken.None);
        return (client, host.CreateHandler);
    }

    private async Task<FineHost> StartFine(string database, int concurrency)
    {
        var connectionString = await CreateDatabaseAsync(database);
        var logs = new LogSink();
        var host = new Host<Fines.Api.IntakeAccepted>(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:FineServiceDb"] = connectionString,
                ["Database:ApplyMigrationsOnStartup"] = "true",
                ["STRATEGY"] = "E1",
                ["Pipeline:Concurrency"] = concurrency.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Clients:VehicleService:BaseUrl"] = "http://localhost/",
                ["Clients:RentalService:BaseUrl"] = "http://localhost/",
                ["Clients:UserService:BaseUrl"] = "http://localhost/",
            },
            services =>
            {
                services.AddHttpClient(AuxiliaryServiceClients.VehicleService).ConfigurePrimaryHttpMessageHandler(_vehicleHandler!);
                services.AddHttpClient(AuxiliaryServiceClients.RentalService).ConfigurePrimaryHttpMessageHandler(_rentalHandler!);
                services.AddHttpClient(AuxiliaryServiceClients.UserService).ConfigurePrimaryHttpMessageHandler(_userHandler!);
                services.AddSingleton<ILoggerProvider>(new SinkLoggerProvider(logs));
            });
        _hosts.Add(host);
        var client = host.CreateClient(); // starts the host: migrations applied, E1 workers running
        await Loader.LoadAsync(LoadPlan.For("fine-reference"), connectionString, _dataDir, CancellationToken.None);
        return new FineHost(client, host.Services, connectionString, logs);
    }

    private async Task<string> CreateDatabaseAsync(string name)
    {
        await using (var admin = new NpgsqlConnection(_container!.GetConnectionString()))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin);
            await create.ExecuteNonQueryAsync();
        }

        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
    }

    private sealed class Host<TEntry>(IReadOnlyDictionary<string, string?> settings, Action<IServiceCollection>? configure = null)
        : WebApplicationFactory<TEntry>
        where TEntry : class
    {
        public HttpMessageHandler CreateHandler() => Server.CreateHandler();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }

            if (configure is not null)
            {
                builder.ConfigureTestServices(configure);
            }
        }
    }
}

/// <summary>A Fine Service host with its database and captured logs.</summary>
public sealed class FineHost(HttpClient client, IServiceProvider services, string connectionString, LogSink logs)
{
    public HttpClient Client { get; } = client;

    public IServiceProvider Services { get; } = services;

    public string ConnectionString { get; } = connectionString;

    public LogSink Logs { get; } = logs;

    public async Task WaitUntilCompletedAsync(int expected, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (await ScalarAsync<long>("SELECT count(*) FROM fine WHERE completed_at IS NOT NULL") < expected)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Fewer than {expected} fines completed within {timeout}.");
            }

            await Task.Delay(200);
        }
    }

    public async Task<T> ScalarAsync<T>(string sql, params object?[] args)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        for (var i = 0; i < args.Length; i++)
        {
            command.Parameters.AddWithValue($"p{i}", args[i] ?? DBNull.Value);
        }

        return (T)(await command.ExecuteScalarAsync())!;
    }

    public async Task<List<T>> ListAsync<T>(string sql, Func<NpgsqlDataReader, T> read, params object?[] args)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        for (var i = 0; i < args.Length; i++)
        {
            command.Parameters.AddWithValue($"p{i}", args[i] ?? DBNull.Value);
        }

        await using var reader = await command.ExecuteReaderAsync();
        var items = new List<T>();
        while (await reader.ReadAsync())
        {
            items.Add(read(reader));
        }

        return items;
    }
}

public sealed record LogEntry(LogLevel Level, string Category, string Message, Exception? Exception);

public sealed class LogSink
{
    public ConcurrentQueue<LogEntry> Entries { get; } = new();
}

internal sealed class SinkLoggerProvider(LogSink sink) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new SinkLogger(sink, categoryName);

    public void Dispose()
    {
    }

    private sealed class SinkLogger(LogSink sink, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                sink.Entries.Enqueue(new LogEntry(logLevel, category, formatter(state, exception), exception));
            }
        }
    }
}

[CollectionDefinition(Name)]
public sealed class FineStackGroup : ICollectionFixture<FineStackFixture>
{
    public const string Name = "fine-stack";
}
