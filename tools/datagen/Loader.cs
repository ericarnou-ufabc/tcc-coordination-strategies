using Npgsql;

namespace Datagen;

/// <summary>
/// Bulk-loads one generated CSV into its table: <c>TRUNCATE</c> then <c>COPY ... FROM STDIN</c>
/// (text CSV with header), in one transaction, so a failed load leaves the previous data in place.
/// </summary>
public static class Loader
{
    /// <returns>Number of rows in the table after the load.</returns>
    public static async Task<long> LoadAsync(LoadPlan plan, string connectionString, string inDir, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var path = Path.Combine(inDir, plan.File);
        if (!File.Exists(path))
        {
            throw new ArgumentException($"Input file '{path}' not found.", nameof(inDir));
        }

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await using (var truncate = new NpgsqlCommand(plan.TruncateSql, connection, transaction))
        {
            await truncate.ExecuteNonQueryAsync(ct);
        }

        using (var source = File.OpenText(path))
        await using (var copy = await connection.BeginTextImportAsync(plan.CopySql, ct))
        {
            var buffer = new char[64 * 1024];
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await copy.WriteAsync(buffer.AsMemory(0, read), ct);
            }
        }

        long rows;
        await using (var count = new NpgsqlCommand($"SELECT count(*) FROM {plan.Table}", connection, transaction))
        {
            rows = (long)(await count.ExecuteScalarAsync(ct))!;
        }

        await transaction.CommitAsync(ct);
        return rows;
    }
}
