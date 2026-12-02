using System.Diagnostics;
using Equivalence.Tests.Comparison;

namespace Equivalence.Tests.Harness;

/// <summary>
/// The v0 stack (<c>docker-compose.dev.yml</c>) driven per strategy: a clean stack for every run
/// (<c>down -v</c>, then <c>up --build --wait</c> with <c>STRATEGY</c>). Host ports are the Compose defaults;
/// <see cref="Host"/> is where they are published (<c>EQUIVALENCE_HOST</c>, default localhost).
/// </summary>
public sealed class ComposeEnvironment(string repositoryRoot, string host)
{
    public const string ProjectName = "fines-v0-equivalence";

    public string Host { get; } = host;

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
        await DownAsync(ct);
        await ComposeAsync(strategy, ct, "up", "-d", "--build", "--wait", "--wait-timeout", "300");
        foreach (var service in new[] { FineService, VehicleService, RentalService, UserService })
        {
            await WaitHealthyAsync(service, ct);
        }
    }

    public Task DownAsync(CancellationToken ct) => ComposeAsync(Strategy.E1, ct, "down", "-v", "--remove-orphans");

    /// <summary>Logs of every container of the running stack (kept as evidence when a run fails).</summary>
    public Task<string> LogsAsync(CancellationToken ct) => ComposeAsync(Strategy.E1, ct, "logs", "--no-color");

    private string Database(int port, string name) =>
        $"Host={Host};Port={port};Database={name};Username=fines;Password=fines";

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
