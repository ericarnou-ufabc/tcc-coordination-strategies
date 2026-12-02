using System.Net.Http.Json;
using System.Text.Json;
using Datagen;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using Fines.Infrastructure.Clients;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Rentals.Api.Persistence;
using Testcontainers.LocalStack;
using Testcontainers.PostgreSql;
using TestSupport;
using Users.Api.Persistence;
using Vehicles.Api.Persistence;

namespace Fines.IntegrationTests;

/// <summary>
/// E2 and E3 end to end (v0 slice 3b): LocalStack running the repository's messaging init script, PostgreSQL, the
/// auxiliary services and one Fine Service host per strategy, all in process. The same datagen load goes through
/// <c>POST /intake</c> of E2, is drained, then through E3 (sequentially, so HTTP counts are per strategy).
/// Mandatory on CI; skipped off CI without Docker or <c>LOCALSTACK_AUTH_TOKEN</c>.
/// </summary>
public sealed class StrategiesFixture : IAsyncLifetime
{
    public static readonly GeneratorOptions Options = new(Seed: 13, Fines: 150)
    {
        Vehicles = 40,
        Drivers = 60,
        Rentals = 200,
        InfractionTypes = 6,
        Variant = NoRentalVariant.Mixed(0.5m),
        Composition = new FineComposition(WithinDeadline: 0.80m, NearDeadline: 0.05m, Expired: 0.05m, NoRental: 0.05m, NotInFleet: 0.05m, Duplicate: 0m),
    };

    public static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(240);

    private readonly List<IDisposable> _hosts = [];
    private LocalStackContainer? _localStack;
    private PostgreSqlContainer? _postgres;
    private string _dataDir = "";
    private Func<HttpMessageHandler>? _vehicleHandler;
    private Func<HttpMessageHandler>? _rentalHandler;
    private Func<HttpMessageHandler>? _userHandler;
    private HttpClient[] _auxiliary = [];

    public bool Available { get; private set; }

    public GeneratedData Data { get; } = DataSetGenerator.Generate(Options);

    public Dictionary<string, StrategyRun> Runs { get; } = new(StringComparer.Ordinal);

    public async ValueTask InitializeAsync()
    {
        var token = Environment.GetEnvironmentVariable("LOCALSTACK_AUTH_TOKEN");
        var onCi = Environment.GetEnvironmentVariable("CI") == "true";
        if (string.IsNullOrEmpty(token))
        {
            if (onCi)
            {
                throw new InvalidOperationException("LOCALSTACK_AUTH_TOKEN is required on CI.");
            }

            return;
        }

        var initScript = await File.ReadAllBytesAsync(Path.Combine(RepositoryRoot(), MessagingFixture.InitScript));
        try
        {
            _localStack = new LocalStackBuilder(TestImages.LocalStack)
                .WithEnvironment("LOCALSTACK_AUTH_TOKEN", token)
                .WithResourceMapping(initScript, FilePath.Of("/etc/localstack/init/ready.d/10-messaging.sh"), 0, 0, UnixFileModes.UserRead | UnixFileModes.UserWrite | UnixFileModes.UserExecute | UnixFileModes.GroupRead | UnixFileModes.GroupExecute | UnixFileModes.OtherRead | UnixFileModes.OtherExecute)
                .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged(MessagingFixture.InitDoneMarker))
                .Build();
            _postgres = new PostgreSqlBuilder(TestImages.Postgres).Build();
            await Task.WhenAll(_localStack.StartAsync(), _postgres.StartAsync());
        }
        catch (Exception) when (!onCi)
        {
            return; // no Docker on this machine; CI must never take this branch
        }

        Available = true;
        Environment.SetEnvironmentVariable("AWS_ENDPOINT_URL", _localStack.GetConnectionString());
        Environment.SetEnvironmentVariable("AWS_REGION", "us-east-1");
        Environment.SetEnvironmentVariable("AWS_ACCESS_KEY_ID", "test");
        Environment.SetEnvironmentVariable("AWS_SECRET_ACCESS_KEY", "test");

        _dataDir = Directory.CreateTempSubdirectory("strategies-").FullName;
        Generator.Generate(Options, _dataDir);
        HttpClient vehicles, rentals, users;
        (vehicles, _vehicleHandler) = await StartAuxiliary<VehicleDbContext>("vehicle_service_db", "VehicleServiceDb", "vehicle");
        (rentals, _rentalHandler) = await StartAuxiliary<RentalDbContext>("rental_service_db", "RentalServiceDb", "rental");
        (users, _userHandler) = await StartAuxiliary<UserDbContext>("user_service_db", "UserServiceDb", "user");
        _auxiliary = [vehicles, rentals, users];

        foreach (var strategy in new[] { "E2", "E3" })
        {
            var host = await StartFine(strategy);
            var before = await AuxiliaryCounts();
            var started = DateTime.UtcNow;
            var fineIds = await PostLoad(host.Client);
            await host.WaitUntilCompletedAsync(fineIds.Count, DrainTimeout);
            await WaitUntilOutboxPublished(host);
            var drain = DateTime.UtcNow - started;
            var after = await AuxiliaryCounts();
            Runs[strategy] = new StrategyRun(
                host,
                fineIds,
                after.ToDictionary(pair => pair.Key, pair => pair.Value - before.GetValueOrDefault(pair.Key)),
                drain);
        }

        await WaitUntilQueuesDrained();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var host in Enumerable.Reverse(_hosts))
        {
            host.Dispose();
        }

        if (Available)
        {
            await _localStack!.DisposeAsync();
            await _postgres!.DisposeAsync();
        }

        if (_dataDir.Length > 0)
        {
            Directory.Delete(_dataDir, recursive: true);
        }
    }

    /// <summary>Visible + in-flight messages of every queue and DLQ.</summary>
    public static async Task<Dictionary<string, int>> QueueDepthsAsync()
    {
        using var sqs = MessagingFixture.Sqs();
        var depths = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var queue in MessagingTopologyTests.Queues.SelectMany(q => new[] { q, q + "-dlq" }))
        {
            var attributes = await sqs.GetQueueAttributesAsync(
                await MessagingFixture.QueueUrlAsync(queue), ["ApproximateNumberOfMessages", "ApproximateNumberOfMessagesNotVisible"]);
            depths[queue] = attributes.ApproximateNumberOfMessages + attributes.ApproximateNumberOfMessagesNotVisible;
        }

        return depths;
    }

    private static async Task WaitUntilOutboxPublished(FineHost host)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (await host.ScalarAsync<long>("SELECT count(*) FROM outbox WHERE published_at IS NULL") > 0)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Outbox not fully published.");
            }

            await Task.Delay(100);
        }
    }

    private static async Task WaitUntilQueuesDrained()
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while ((await QueueDepthsAsync()).Values.Sum() > 0)
        {
            if (DateTime.UtcNow > deadline)
            {
                return; // the test on queue depths reports it
            }

            await Task.Delay(500);
        }
    }

    private async Task<Dictionary<string, long>> AuxiliaryCounts()
    {
        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var client in _auxiliary)
        {
            foreach (var (route, count) in JsonSerializer.Deserialize<Dictionary<string, long>>(await client.GetStringAsync("/internal/request-counts"))!)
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
            ids.Add((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("fineId").GetGuid());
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

    private async Task<FineHost> StartFine(string strategy)
    {
        var connectionString = await CreateDatabaseAsync($"fine_{strategy.ToLowerInvariant()}_db");
        var logs = new LogSink();
        var host = new Host<Fines.Api.IntakeAccepted>(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:FineServiceDb"] = connectionString,
                ["Database:ApplyMigrationsOnStartup"] = "true",
                ["STRATEGY"] = strategy,
                ["Pipeline:Concurrency"] = "4",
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
        var client = host.CreateClient();
        await Loader.LoadAsync(LoadPlan.For("fine-reference"), connectionString, _dataDir, CancellationToken.None);
        return new FineHost(client, host.Services, connectionString, logs);
    }

    private async Task<string> CreateDatabaseAsync(string name)
    {
        await using (var admin = new NpgsqlConnection(_postgres!.GetConnectionString()))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin);
            await create.ExecuteNonQueryAsync();
        }

        return new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Database = name }.ConnectionString;
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CoordinationStrategies.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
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

/// <summary>One strategy's run: its host, the fineId of each line, the HTTP calls it caused, the drain time.</summary>
public sealed record StrategyRun(FineHost Host, IReadOnlyList<Guid> FineIds, IReadOnlyDictionary<string, long> RequestCounts, TimeSpan DrainTime);

// Runs alone (see MessagingGroup): its consumers would otherwise read the topology tests' messages.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class StrategiesGroup : ICollectionFixture<StrategiesFixture>
{
    public const string Name = "strategies";
}
