using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using BuildingBlocks.Serialization;
using Fines.Application.Steps.Capture;

namespace Datagen.AcceptanceTests.Support;

/// <summary>The five data files written by the generator, parsed into rows (CSV headers per M2-SD-04).</summary>
public sealed class GeneratedDataset
{
    public static readonly string[] DataFiles =
        ["vehicles.csv", "drivers.csv", "rentals.csv", "infraction_types.csv", "fines.jsonl"];

    private GeneratedDataset(string directory)
    {
        Directory = directory;
        Vehicles = ReadCsv(directory, "vehicles.csv", "id,plate")
            .Select(r => new VehicleRow(Guid.Parse(r[0]), r[1])).ToList();
        Drivers = ReadCsv(directory, "drivers.csv", "id,name")
            .Select(r => new DriverRow(Guid.Parse(r[0]), r[1])).ToList();
        Rentals = ReadCsv(directory, "rentals.csv", "id,vehicle_id,driver_id,start_at,end_at")
            .Select(r => new RentalRow(
                Guid.Parse(r[0]),
                Guid.Parse(r[1]),
                Guid.Parse(r[2]),
                ParseInstant(r[3]),
                r[4].Length == 0 ? null : ParseInstant(r[4])))
            .ToList();
        InfractionTypes = ReadCsv(directory, "infraction_types.csv", "code,description,severity,multiplier")
            .Select(r => new InfractionTypeRow(r[0], r[1], r[2], int.Parse(r[3], CultureInfo.InvariantCulture)))
            .ToList();
        Fines = File.ReadAllLines(Path.Combine(directory, "fines.jsonl"))
            .Select(line => JsonSerializer.Deserialize<FineIntake>(line, JsonDefaults.Options)
                ?? throw new InvalidDataException("null fine line"))
            .ToList();
    }

    public string Directory { get; }

    public IReadOnlyList<VehicleRow> Vehicles { get; }

    public IReadOnlyList<DriverRow> Drivers { get; }

    public IReadOnlyList<RentalRow> Rentals { get; }

    public IReadOnlyList<InfractionTypeRow> InfractionTypes { get; }

    public IReadOnlyList<FineIntake> Fines { get; }

    public static GeneratedDataset Load(string directory) => new(directory);

    public static string Sha256Of(string file) =>
        Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));

    private static DateTimeOffset ParseInstant(string value) =>
        DateTimeOffset.ParseExact(value, "yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    /// <summary>Minimal RFC 4180 reader (quoted fields, doubled quotes); asserts the exact header.</summary>
    private static IEnumerable<string[]> ReadCsv(string directory, string file, string expectedHeader)
    {
        var lines = File.ReadAllLines(Path.Combine(directory, file));
        if (lines.Length == 0 || lines[0] != expectedHeader)
        {
            throw new InvalidDataException($"{file}: header must be '{expectedHeader}'");
        }

        return lines.Skip(1).Select(SplitCsvLine);
    }

    private static string[] SplitCsvLine(string line)
    {
        var fields = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        fields.Add(current.ToString());
        return [.. fields];
    }
}

public sealed record VehicleRow(Guid Id, string Plate);

public sealed record DriverRow(Guid Id, string Name);

public sealed record RentalRow(Guid Id, Guid VehicleId, Guid DriverId, DateTimeOffset StartAt, DateTimeOffset? EndAt)
{
    /// <summary>ADR 0010 R7 / ADR 0014: active iff start_at ≤ t &lt; end_at; NULL end = ongoing.</summary>
    public bool IsActiveAt(DateTimeOffset t) => StartAt <= t && (EndAt is null || t < EndAt);
}

public sealed record InfractionTypeRow(string Code, string Description, string Severity, int Multiplier);
