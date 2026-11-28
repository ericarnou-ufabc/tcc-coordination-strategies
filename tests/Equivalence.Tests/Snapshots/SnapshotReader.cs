using Equivalence.Tests.Comparison;
using Npgsql;

namespace Equivalence.Tests.Snapshots;

/// <summary>
/// Reads a drained run from <c>fine_service_db</c> into a <see cref="RunSnapshot"/>.
/// Schema: TECH_LEAD.md §6 and SENIOR_DEVELOPER.md §4.3/§4.6, plus the v0 equivalence contracts (docs/tasks/V0.md, decided
/// 2026-11-28, PR #34: outbox.fine_id and inbox.fine_id; step as int; outcome as enum member name). Adjust only the SQL
/// constants below if the agreed schema differs.
/// </summary>
public static class SnapshotReader
{
    public const string FinesSql = "SELECT id, received_at, completed_at FROM fine";

    public const string HistorySql = "SELECT fine_id, step, outcome, started_at, finished_at FROM processing_history";

    /// <summary>Publications = outbox rows actually published (PutEvents accepted).</summary>
    public const string PublicationsSql =
        "SELECT fine_id, COUNT(*) FROM outbox WHERE published_at IS NOT NULL GROUP BY fine_id";

    /// <summary>Deliveries = inbox rows (one per distinct message processed; redeliveries are discarded by the PK).</summary>
    public const string DeliveriesSql = "SELECT fine_id, COUNT(*) FROM inbox GROUP BY fine_id";

    /// <param name="strategy">Strategy the stack was deployed with.</param>
    /// <param name="connectionString">Connection string of the run's <c>fine_service_db</c>.</param>
    /// <param name="lineByFineId">Mapping recorded by the load driver from the 202 responses of /intake.</param>
    /// <param name="ct">Cancellation.</param>
    public static async Task<RunSnapshot> ReadAsync(
        Strategy strategy, string connectionString, IReadOnlyDictionary<Guid, int> lineByFineId, CancellationToken ct)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);

        var history = (await QueryAsync(dataSource, HistorySql, async (r, c) => (
                FineId: r.GetGuid(0),
                Step: new StepRecord(
                    r.GetInt32(1),
                    await NullableAsync<string>(r, 2, c),
                    await NullableStructAsync<DateTimeOffset>(r, 3, c),
                    await NullableStructAsync<DateTimeOffset>(r, 4, c))), ct))
            .GroupBy(x => x.FineId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<StepRecord>)[.. g.Select(x => x.Step)]);

        // E1 does not use outbox/inbox; the tables exist in the shared schema and must stay empty.
        var publications = await CountsAsync(dataSource, PublicationsSql, ct);
        var deliveries = await CountsAsync(dataSource, DeliveriesSql, ct);

        var rows = await QueryAsync(dataSource, FinesSql, async (r, c) => (
            Id: r.GetGuid(0),
            ReceivedAt: await NullableStructAsync<DateTimeOffset>(r, 1, c),
            CompletedAt: await NullableStructAsync<DateTimeOffset>(r, 2, c)), ct);

        var fines = new Dictionary<int, FineSnapshot>();
        foreach (var row in rows)
        {
            // A fine not in this load should not exist on a clean stack; the completeness check reports gaps.
            if (lineByFineId.TryGetValue(row.Id, out var line))
            {
                fines[line] = new FineSnapshot(
                    line, row.Id, row.ReceivedAt, row.CompletedAt,
                    history.GetValueOrDefault(row.Id) ?? [],
                    publications.GetValueOrDefault(row.Id),
                    deliveries.GetValueOrDefault(row.Id));
            }
        }

        return new RunSnapshot(strategy, fines);
    }

    private static async Task<Dictionary<Guid, int>> CountsAsync(NpgsqlDataSource dataSource, string sql, CancellationToken ct) =>
        (await QueryAsync(dataSource, sql, (r, _) => Task.FromResult((r.GetGuid(0), (int)r.GetInt64(1))), ct))
            .ToDictionary(x => x.Item1, x => x.Item2);

    private static async Task<List<T>> QueryAsync<T>(
        NpgsqlDataSource dataSource, string sql, Func<NpgsqlDataReader, CancellationToken, Task<T>> map, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(sql);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<T>();
        while (await reader.ReadAsync(ct))
        {
            result.Add(await map(reader, ct));
        }

        return result;
    }

    private static async Task<T?> NullableAsync<T>(NpgsqlDataReader r, int i, CancellationToken ct)
        where T : class =>
        await r.IsDBNullAsync(i, ct) ? null : await r.GetFieldValueAsync<T>(i, ct);

    private static async Task<T?> NullableStructAsync<T>(NpgsqlDataReader r, int i, CancellationToken ct)
        where T : struct =>
        await r.IsDBNullAsync(i, ct) ? null : await r.GetFieldValueAsync<T>(i, ct);
}
