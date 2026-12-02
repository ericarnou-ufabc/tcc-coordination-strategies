using System.Diagnostics;
using System.Net.Http.Json;
using Npgsql;

namespace Equivalence.Tests.Harness;

/// <summary>Queue state for the drain criterion of E2/E3 (implemented with the SQS client once slice 3 lands).</summary>
public interface IQueueProbe
{
    /// <summary>Visible + in-flight messages in every work queue and every DLQ of the stack.</summary>
    Task<IReadOnlyDictionary<string, long>> MessagesPerQueueAsync(CancellationToken ct);
}

/// <summary>Result of waiting for a run to drain (V0.md contract 5).</summary>
public sealed record DrainResult(bool Drained, TimeSpan Elapsed, long Pending, long Unpublished, IReadOnlyDictionary<string, long> NonEmptyQueues);

/// <summary>Probes of a running stack: drain (contract 5) and HTTP request counters (contract 4).</summary>
public static class StackProbes
{
    /// <summary>
    /// Waits until every accepted fine has <c>completed_at</c>, no outbox row is unpublished and (E2/E3) every queue
    /// and DLQ is empty, or until <paramref name="timeout"/>. Records the time actually taken.
    /// </summary>
    public static async Task<DrainResult> WaitForDrainAsync(
        string fineServiceDb, IQueueProbe? queues, TimeSpan timeout, CancellationToken ct)
    {
        await using var dataSource = NpgsqlDataSource.Create(fineServiceDb);
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var pending = await ScalarAsync(dataSource, "SELECT COUNT(*) FROM fine WHERE completed_at IS NULL", ct);
            var unpublished = await ScalarAsync(dataSource, "SELECT COUNT(*) FROM outbox WHERE published_at IS NULL", ct);
            var nonEmpty = queues is null
                ? new Dictionary<string, long>()
                : (await queues.MessagesPerQueueAsync(ct)).Where(q => q.Value > 0).ToDictionary();

            if (pending == 0 && unpublished == 0 && nonEmpty.Count == 0)
            {
                return new DrainResult(true, clock.Elapsed, 0, 0, nonEmpty);
            }

            if (clock.Elapsed >= timeout)
            {
                return new DrainResult(false, clock.Elapsed, pending, unpublished, nonEmpty);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
        }
    }

    /// <summary>Reads <c>GET /internal/request-counts</c> of an auxiliary service: <c>{ "&lt;route&gt;": count }</c>.</summary>
    public static async Task<IReadOnlyDictionary<string, long>> RequestCountsAsync(HttpClient auxiliaryService, CancellationToken ct) =>
        await auxiliaryService.GetFromJsonAsync<Dictionary<string, long>>(new Uri("internal/request-counts", UriKind.Relative), ct)
            ?? throw new InvalidOperationException("empty /internal/request-counts body");

    private static async Task<long> ScalarAsync(NpgsqlDataSource dataSource, string sql, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(sql);
        return Convert.ToInt64(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
    }
}
