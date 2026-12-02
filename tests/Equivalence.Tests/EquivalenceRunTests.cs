using Datagen;
using Equivalence.Tests.Comparison;
using Equivalence.Tests.Harness;
using Equivalence.Tests.Snapshots;

namespace Equivalence.Tests;

/// <summary>
/// v0 acceptance (docs/tasks/V0.md items 2 and 3): the v0 load (<see cref="V0Load"/>) through E1, E2 and E3, each on
/// a clean <c>docker-compose.dev.yml</c> stack; then QA's comparator (outcomes, routing, executed steps, message counts,
/// V-03), QA's HTTP-calls check against QA's independent classifier, and the drain criterion.
/// Runs only when <c>EQUIVALENCE=true</c> (the separate <c>equivalence</c> CI job); needs Docker and
/// <c>LOCALSTACK_AUTH_TOKEN</c>. <c>EQUIVALENCE_REPORT</c> (optional) receives a markdown report, and
/// <c>compose-logs-&lt;strategy&gt;.txt</c> is written next to it when a strategy fails or does not drain.
/// </summary>
public sealed class EquivalenceRunTests
{
    [Fact]
    public async Task V0_load_is_equivalent_across_E1_E2_E3()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("EQUIVALENCE") == "true", "Equivalence run: set EQUIVALENCE=true (CI job 'equivalence').");
        Assert.False(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LOCALSTACK_AUTH_TOKEN")), "LOCALSTACK_AUTH_TOKEN is required.");

        var ct = TestContext.Current.CancellationToken;
        var stack = new ComposeEnvironment(ComposeEnvironment.RepositoryRoot(), Environment.GetEnvironmentVariable("EQUIVALENCE_HOST") ?? "localhost");
        var dataDir = Directory.CreateTempSubdirectory("v0-equivalence-").FullName;
        var findings = new List<Finding>();
        var snapshots = new Dictionary<Strategy, RunSnapshot>();
        var totals = new Dictionary<Strategy, IReadOnlyDictionary<AuxiliaryService, long>>();
        var report = new List<string>();
        PathCounts paths;
        try
        {
            Generator.Generate(V0Load.Options(), dataDir);
            paths = ExpectedPaths.From(dataDir);
            report.Add($"load: seed {V0Load.Seed}, {V0Load.Fines} fines, mixed:0.5; paths {paths}");

            foreach (var strategy in Enum.GetValues<Strategy>())
            {
                try
                {
                    await stack.UpAsync(strategy, ct);
                    await LoadReferenceData(stack, dataDir, ct);

                    using var fineService = new HttpClient { BaseAddress = stack.FineService, Timeout = TimeSpan.FromSeconds(30) };
                    var lineByFineId = await LoadDriver.SendAsync(fineService, Path.Combine(dataDir, DataSetWriter.Fines), ct);

                    using var queues = strategy == Strategy.E1 ? null : new SqsQueueProbe(stack.LocalStack);
                    var drain = await StackProbes.WaitForDrainAsync(stack.FineServiceDb, queues, V0Load.DrainTimeout, ct);
                    report.Add($"{strategy}: drained={drain.Drained} in {drain.Elapsed.TotalSeconds:F1} s (timeout {V0Load.DrainTimeout.TotalSeconds:F0} s)");
                    if (!drain.Drained)
                    {
                        findings.Add(new("drain (V0.md contract 5)", 0,
                            $"{strategy}: pending {drain.Pending}, unpublished {drain.Unpublished}, non-empty queues " +
                            string.Join(", ", drain.NonEmptyQueues.Select(q => $"{q.Key}={q.Value}"))));
                        await SaveLogs(stack, strategy);
                    }

                    totals[strategy] = await HttpTotals(stack, ct);
                    snapshots[strategy] = await SnapshotReader.ReadAsync(strategy, stack.FineServiceDb, lineByFineId, ct);
                }
                catch
                {
                    await SaveLogs(stack, strategy);
                    throw;
                }
            }
        }
        finally
        {
            await stack.DownAsync(CancellationToken.None);
            Directory.Delete(dataDir, recursive: true);
        }

        findings.AddRange(EquivalenceComparator.Check(snapshots[Strategy.E1], snapshots[Strategy.E2], snapshots[Strategy.E3], V0Load.Fines));
        findings.AddRange(HttpCallsCheck.Check(paths, totals));
        foreach (var (strategy, perService) in totals)
        {
            report.Add($"{strategy} HTTP calls: " + string.Join(", ", perService.Select(p => $"{p.Key}={p.Value}")));
        }

        report.Add($"findings: {findings.Count}");
        foreach (var line in report)
        {
            TestContext.Current.TestOutputHelper?.WriteLine(line);
        }

        await WriteReport(report, findings);
        Assert.True(findings.Count == 0, string.Join('\n', report.Concat(findings.Take(40).Select(f => f.ToString()))));
    }

    /// <summary>Markdown report for the CI step summary and artifact (path from <c>EQUIVALENCE_REPORT</c>).</summary>
    private static async Task WriteReport(List<string> report, List<Finding> findings)
    {
        if (Environment.GetEnvironmentVariable("EQUIVALENCE_REPORT") is not { Length: > 0 } path)
        {
            return;
        }

        var lines = new List<string> { "## v0 equivalence (E1 = E2 = E3)", "" };
        lines.AddRange(report.Select(line => "- " + line));
        if (findings.Count > 0)
        {
            lines.Add("");
            lines.Add("### Findings (first 200)");
            lines.AddRange(findings.Take(200).Select(f => "- " + f));
        }

        await File.WriteAllLinesAsync(path, lines);
    }

    /// <summary>Saves the stack's container logs before it is torn down (evidence of a failed or undrained run).</summary>
    private static async Task SaveLogs(ComposeEnvironment stack, Strategy strategy)
    {
        var directory = Path.GetDirectoryName(Environment.GetEnvironmentVariable("EQUIVALENCE_REPORT")) is { Length: > 0 } reportDir
            ? reportDir
            : Directory.GetCurrentDirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, $"compose-logs-{strategy}.txt"), await stack.LogsAsync(CancellationToken.None));
        }
#pragma warning disable CA1031 // Evidence collection must never hide the original failure.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    private static async Task LoadReferenceData(ComposeEnvironment stack, string dataDir, CancellationToken ct)
    {
        await Loader.LoadAsync(LoadPlan.For("vehicle"), stack.VehicleServiceDb, dataDir, ct);
        await Loader.LoadAsync(LoadPlan.For("rental"), stack.RentalServiceDb, dataDir, ct);
        await Loader.LoadAsync(LoadPlan.For("user"), stack.UserServiceDb, dataDir, ct);
        await Loader.LoadAsync(LoadPlan.For("fine-reference"), stack.FineServiceDb, dataDir, ct);
    }

    private static async Task<IReadOnlyDictionary<AuxiliaryService, long>> HttpTotals(ComposeEnvironment stack, CancellationToken ct)
    {
        var totals = new Dictionary<AuxiliaryService, long>();
        foreach (var (service, uri) in new[]
        {
            (AuxiliaryService.Vehicle, stack.VehicleService),
            (AuxiliaryService.Rental, stack.RentalService),
            (AuxiliaryService.User, stack.UserService),
        })
        {
            using var client = new HttpClient { BaseAddress = uri };
            totals[service] = HttpCallsCheck.PipelineTotal(await StackProbes.RequestCountsAsync(client, ct));
        }

        return totals;
    }
}
