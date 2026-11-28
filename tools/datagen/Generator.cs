using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Datagen;

/// <summary>Result of a generation run, also written as <c>manifest.json</c>.</summary>
public sealed record Manifest(
    string GeneratorVersion,
    GeneratorOptions Options,
    IReadOnlyDictionary<FineClass, int> Counts,
    IReadOnlyDictionary<string, string> Sha256);

/// <summary>Entry point of <c>datagen generate</c>, also callable in process (QA, M2-QA-04).</summary>
public static class Generator
{
    public const string ManifestFile = "manifest.json";

    /// <summary>Hours kept from every R6/R7 boundary when placing instants.</summary>
    public const int BoundaryMarginHours = 1;

    /// <summary>Generates every file into <paramref name="outDir"/> (created if needed; files overwritten) and returns the manifest.</summary>
    public static Manifest Generate(GeneratorOptions options, string outDir)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(outDir);

        var data = DataSetGenerator.Generate(options);
        var files = DataSetWriter.Serialize(data);

        Directory.CreateDirectory(outDir);
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, bytes) in files)
        {
            File.WriteAllBytes(Path.Combine(outDir, name), bytes);
            hashes[name] = Convert.ToHexStringLower(SHA256.HashData(bytes));
        }

        var manifest = new Manifest(Version(), options, data.ClassCounts, hashes);
        File.WriteAllBytes(Path.Combine(outDir, ManifestFile), ManifestBytes(manifest));
        return manifest;
    }

    /// <summary>Assembly informational version; includes the git commit when built from a repository (SourceLink).</summary>
    public static string Version() =>
        typeof(Generator).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    private static byte[] ManifestBytes(Manifest manifest)
    {
        var options = manifest.Options;
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            json.WriteStartObject();
            json.WriteString("generatorVersion", manifest.GeneratorVersion);

            json.WriteStartObject("parameters");
            json.WriteNumber("seed", options.Seed);
            json.WriteNumber("fines", options.Fines);
            json.WriteNumber("vehicles", options.Vehicles);
            json.WriteNumber("drivers", options.Drivers);
            json.WriteNumber("rentals", options.Rentals);
            json.WriteNumber("infractionTypes", options.InfractionTypes);
            json.WriteString("baseDate", DataSetWriter.Instant(options.BaseDate));
            json.WriteStartObject("composition");
            json.WriteNumber("withinDeadline", options.Composition.WithinDeadline);
            json.WriteNumber("nearDeadline", options.Composition.NearDeadline);
            json.WriteNumber("expired", options.Composition.Expired);
            json.WriteNumber("noRental", options.Composition.NoRental);
            json.WriteNumber("notInFleet", options.Composition.NotInFleet);
            json.WriteNumber("duplicate", options.Composition.Duplicate);
            json.WriteEndObject();
            json.WriteString("noRentalVariant", options.Variant.ToString());
            json.WriteNumber("nominationPeriodDays", options.NominationPeriodDays);
            json.WriteNumber("nearDeadlineDays", options.NearDeadlineDays);
            json.WriteNumber("duplicateGap", DataSetGenerator.DuplicateGap);
            json.WriteNumber("boundaryMarginHours", BoundaryMarginHours);
            json.WriteEndObject();

            json.WriteStartObject("counts");
            foreach (var fineClass in Enum.GetValues<FineClass>())
            {
                json.WriteNumber(fineClass.ToString(), manifest.Counts[fineClass]);
            }

            json.WriteEndObject();

            json.WriteStartObject("sha256");
            foreach (var (file, hash) in manifest.Sha256)
            {
                json.WriteString(file, hash);
            }

            json.WriteEndObject();
            json.WriteEndObject();
        }

        buffer.WriteByte((byte)'\n');
        return buffer.ToArray();
    }
}
