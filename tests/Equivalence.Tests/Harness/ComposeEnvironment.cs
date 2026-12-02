using System.Diagnostics;
using Equivalence.Tests.Comparison;
using Npgsql;

namespace Equivalence.Tests.Harness;

/// <summary>
/// The v0 stack (<c>docker-compose.dev.yml</c>) driven per strategy: a clean stack for every run
/// (<c>down -v</c>, then <c>up --build --wait</c> with <c>STRATEGY</c>). Host ports are the Compose defaults;
/// <see cref="Host"/> is where they are published (<c>EQUIVALENCE_HOST</c>, default localhost).
/// </summary>
public sealed class ComposeEnvironment(string repositoryRoot, string host)
{
    public const string ProjectName = "fines-v0-equivalence";

    private int _runs;

    public string Host { get; } = host;

    /// <summary>
    /// Npgsql pool key of the current stack: <c>Application Name</c> of every connection string exposed here,
    /// <c>v0-&lt;strategy&gt;-&lt;n&gt;</c>, new for every <see cref="UpAsync"/>. Npgsql keys pools by connection string,
    /// so a connection opened against an earlier stack can never be reused, even without <see cref="DownAsync"/>'s
    /// pool clearing (structural guard required by the Supervisor, PR #53).
    /// </summary>
    public string PoolKey { get; private set; } = "v0-none-0";

    public Uri FineService => new($"http://{Host}:18080/");

    public Uri VehicleService => new($"http://{Host}:18081/");

    public Uri RentalService => new($"http://{Host}:18082/");

    public Uri UserService => new($"http://{Host}:18083/");

    public Uri LocalStack => new($"http://{Host}:4566/");

    public string FineServiceDb => Database(15432, "fine_service_db");

    public string VehicleServiceDb => Database(15433, "vehicle_service_db");

    public string RentalServiceDb => Database(15434, "rental_service_db");

    public string UserServiceDb => Database(15435, "user_service_db");

    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CoordinationStrategies.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    /// <summary>Clean stack for <paramref name="strategy"/>: previous containers and volumes removed first.</summary>
    public async Task UpAsync(Strategy strategy, CancellationToken ct)
    {
        await DownAsync(ct); // also clears every Npgsql pool
        PoolKey = $"v0-{strategy}-{++_runs}";
        await ComposeAsync(strategy, ct, "up", "-d", "--build", "--wait", "--wait-timeout", "300");
        foreach (var service in new[] { FineService, VehicleService, RentalService, UserService })
        {
            await WaitHealthyAsync(service, ct);
        }
    }

    /// <summary>
    /// Removes the stack and clears every Npgsql pool: the connection strings are identical across runs (same host
    /// and ports), so a pooled connection to the removed server would be handed to the next stack and fail with
    /// 57P01 on first use (PR #53, CI run 46872135940).
    /// </summary>
    public async Task DownAsync(CancellationToken ct)
    {
        await ComposeAsync(Strategy.E1, ct, "down", "-v", "--remove-orphans");
        NpgsqlConnection.ClearAllPools();
    }

    /// <summary>Logs of every container of the running stack (kept as evidence when a run fails).</summary>
    public Task<string> LogsAsync(CancellationToken ct) => ComposeAsync(Strategy.E1, ct, "logs", "--no-color");

    private string Database(int port, string name) =>
        $"Host={Host};Port={port};Database={name};Username=fines;Password=fines;Application Name={PoolKey}";

    /// <summary>
    /// Connections on the fine database opened under an earlier stack's pool key (must be 0): the observable side of
    /// <see cref="PoolKey"/>.
    /// </summary>
    public async Task<long> ForeignPoolConnectionsAsync(CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(FineServiceDb);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE application_name LIKE 'v0-%' AND application_name <> @current", connection);
        command.Parameters.AddWithValue("current", PoolKey);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    private async Task<string> ComposeAsync(Strategy strategy, CancellationToken ct, params string[] arguments)
    {
        var start = new ProcessStartInfo("docker")
        {
            WorkingDirectory = repositoryRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[] { "compose", "-f", "docker-compose.dev.yml", "-p", ProjectName }.Concat(arguments))
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["STRATEGY"] = strategy.ToString(); // LOCALSTACK_AUTH_TOKEN is inherited from the environment
        using var process = Process.Start(start) ?? throw new InvalidOperationException("docker could not be started.");
        var output = process.StandardOutput.ReadToEndAsync(ct);
        var error = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"docker compose {string.Join(' ', arguments)} exited with {process.ExitCode}:\n{await output}\n{await error}");
        }

        return await output;
    }

    private static async Task WaitHealthyAsync(Uri service, CancellationToken ct)
    {
        using var client = new HttpClient { BaseAddress = service, Timeout = TimeSpan.FromSeconds(5) };
        var deadline = DateTime.UtcNow.AddMinutes(3);
        while (true)
        {
            try
            {
                using var response = await client.GetAsync(new Uri("health", UriKind.Relative), ct);
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"{service} did not become healthy.");
            }

            await Task.Delay(500, ct);
        }
    }
}
