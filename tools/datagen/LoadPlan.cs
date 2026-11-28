namespace Datagen;

/// <summary>
/// Which file goes to which table for each <c>datagen load --target</c> (docs/tasks/M2.md). Each
/// auxiliary service owns its database; the Fine Service receives only <c>infraction_type</c>.
/// Column lists equal the CSV headers, in order.
/// </summary>
public sealed record LoadPlan(string Target, string Table, string File, IReadOnlyList<string> Columns)
{
    public string TruncateSql => $"TRUNCATE TABLE {Table}";

    public string CopySql => $"COPY {Table} ({string.Join(", ", Columns)}) FROM STDIN (FORMAT csv, HEADER true)";

    /// <exception cref="FormatException">Unknown target.</exception>
    public static LoadPlan For(string target) => target switch
    {
        "vehicle" => new(target, "vehicle", DataSetWriter.Vehicles, ["id", "plate"]),
        "rental" => new(target, "rental", DataSetWriter.Rentals, ["id", "vehicle_id", "driver_id", "start_at", "end_at"]),
        "user" => new(target, "driver", DataSetWriter.Drivers, ["id", "name"]),
        "fine-reference" => new(target, "infraction_type", DataSetWriter.InfractionTypes, ["code", "description", "severity", "multiplier"]),
        _ => throw new FormatException($"--target must be vehicle, rental, user or fine-reference, got '{target}'."),
    };
}
