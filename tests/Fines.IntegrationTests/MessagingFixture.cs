using Amazon.EventBridge;
using Amazon.SQS;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using Fines.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.LocalStack;
using Testcontainers.PostgreSql;
using TestSupport;

namespace Fines.IntegrationTests;

/// <summary>
/// LocalStack (<see cref="TestImages.LocalStack"/>) running the repository's messaging init script, the ONLY
/// queue definition (V0.md), plus PostgreSQL with <c>fine_service_db</c> migrated. The AWS SDK is pointed at
/// LocalStack only through the environment (<c>AWS_ENDPOINT_URL</c>, A-04), exactly as the services are.
/// Mandatory on CI (the token comes from the <c>LOCALSTACK_AUTH_TOKEN</c> secret); skipped off CI without Docker or token.
/// </summary>
public sealed class MessagingFixture : IAsyncLifetime
{
    public const string InitScript = "infra/localstack/init/ready.d/10-messaging.sh";
    public const string InitDoneMarker = "messaging-init: done";

    private LocalStackContainer? _localStack;
    private PostgreSqlContainer? _postgres;

    public bool Available { get; private set; }

    public string FineServiceDb { get; private set; } = "";

    public string AccountQueuePrefix { get; private set; } = "";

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

        var initScript = await File.ReadAllBytesAsync(Path.Combine(RepositoryRoot(), InitScript));
        try
        {
            _localStack = new LocalStackBuilder(TestImages.LocalStack)
                .WithEnvironment("LOCALSTACK_AUTH_TOKEN", token)
                .WithResourceMapping(initScript, FilePath.Of("/etc/localstack/init/ready.d/10-messaging.sh"), 0, 0, UnixFileModes.UserRead | UnixFileModes.UserWrite | UnixFileModes.UserExecute | UnixFileModes.GroupRead | UnixFileModes.GroupExecute | UnixFileModes.OtherRead | UnixFileModes.OtherExecute)
                .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged(InitDoneMarker))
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

        FineServiceDb = await CreateDatabaseAsync("fine_messaging_db");
        await using var provider = new ServiceCollection().AddLogging().AddFineServicePersistence(FineServiceDb).BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FinesDbContext>().Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (Available)
        {
            await _localStack!.DisposeAsync();
            await _postgres!.DisposeAsync();
        }
    }

    /// <summary>A client configured only by the environment, like the services' clients.</summary>
    public static IAmazonSQS Sqs() => new AmazonSQSClient();

    public static IAmazonEventBridge EventBridge() => new AmazonEventBridgeClient();

    public static async Task<string> QueueUrlAsync(string name)
    {
        using var sqs = Sqs();
        return (await sqs.GetQueueUrlAsync(name)).QueueUrl;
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

        return directory?.FullName ?? throw new InvalidOperationException("Repository root (CoordinationStrategies.slnx) not found.");
    }
}

// Runs alone: the LocalStack fixtures set process-wide AWS_* variables, and the E2/E3 hosts of
// StrategiesFixture consume the same queue names, so the two collections must never overlap.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class MessagingGroup : ICollectionFixture<MessagingFixture>
{
    public const string Name = "messaging";
}
