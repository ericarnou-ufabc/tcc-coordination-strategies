using System.Globalization;

namespace Datagen;

/// <summary>Command line of <c>datagen</c>: <c>generate</c> and <c>load</c>.</summary>
public static class Cli
{
    public const string Usage =
        """
        usage:
          datagen generate --seed <n> --fines <n> --out <dir>
                           [--vehicles 10000] [--drivers 40000] [--rentals 200000] [--infraction-types 50]
                           [--base-date 2026-01-05T00:00:00-03:00]
                           [--within-deadline 0.85] [--near-deadline 0.05] [--expired 0.00]
                           [--no-rental 0.05] [--not-in-fleet 0.03] [--duplicate 0.02]
                           [--nomination-period-days 30] [--near-deadline-days 5]
                           [--no-rental-variant no-rental|no-driver|mixed:<p>]
          datagen load --target vehicle|rental|user|fine-reference --connection <cs> [--in .]
        """;

    /// <returns>0 on success, 2 on a usage or parameter error (message on <paramref name="stderr"/>).</returns>
    public static async Task<int> RunAsync(string[] args, TextWriter stdout, TextWriter stderr, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        try
        {
            switch (args)
            {
                case ["generate", .. var rest]:
                    var generate = ParseGenerate(rest);
                    var manifest = Generator.Generate(generate.Options, generate.OutDir);
                    var manifestHash = Convert.ToHexStringLower(
                        System.Security.Cryptography.SHA256.HashData(
                            await File.ReadAllBytesAsync(Path.Combine(generate.OutDir, Generator.ManifestFile), ct)));
                    foreach (var (file, hash) in manifest.Sha256.Append(new(Generator.ManifestFile, manifestHash)))
                    {
                        await stdout.WriteAsync($"{hash}  {file}\n");
                    }

                    return 0;

                case ["load", .. var rest]:
                    var load = ParseLoad(rest);
                    var rows = await Loader.LoadAsync(load.Plan, load.ConnectionString, load.InDir, ct);
                    await stdout.WriteAsync($"{load.Plan.Table}: {rows} rows\n");
                    return 0;

                default:
                    await stderr.WriteLineAsync(Usage);
                    return 2;
            }
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            await stderr.WriteLineAsync($"datagen: {exception.Message}");
            await stderr.WriteLineAsync(Usage);
            return 2;
        }
    }

    /// <exception cref="FormatException">Unknown option, missing value, missing required option or unknown target.</exception>
    public static LoadCommand ParseLoad(IReadOnlyList<string> args)
    {
        var values = ParseOptions(args, LoadOptionNames);
        return new LoadCommand(
            LoadPlan.For(Required(values, "--target")),
            Required(values, "--connection"),
            values.GetValueOrDefault("--in", "."));
    }

    private static readonly string[] LoadOptionNames = ["--target", "--connection", "--in"];

    /// <exception cref="FormatException">Unknown option, missing value, missing required option or bad format.</exception>
    public static GenerateCommand ParseGenerate(IReadOnlyList<string> args)
    {
        var values = ParseOptions(args, GenerateOptionNames);
        var composition = FineComposition.Default with
        {
            WithinDeadline = Share(values, "--within-deadline", FineComposition.Default.WithinDeadline),
            NearDeadline = Share(values, "--near-deadline", FineComposition.Default.NearDeadline),
            Expired = Share(values, "--expired", FineComposition.Default.Expired),
            NoRental = Share(values, "--no-rental", FineComposition.Default.NoRental),
            NotInFleet = Share(values, "--not-in-fleet", FineComposition.Default.NotInFleet),
            Duplicate = Share(values, "--duplicate", FineComposition.Default.Duplicate),
        };

        var defaults = new GeneratorOptions(0, 0);
        var options = new GeneratorOptions(Seed(Required(values, "--seed")), Int(Required(values, "--fines"), "--fines"))
        {
            Vehicles = Int(values, "--vehicles", defaults.Vehicles),
            Drivers = Int(values, "--drivers", defaults.Drivers),
            Rentals = Int(values, "--rentals", defaults.Rentals),
            InfractionTypes = Int(values, "--infraction-types", defaults.InfractionTypes),
            BaseDate = values.TryGetValue("--base-date", out var baseDate) ? Instant(baseDate) : defaults.BaseDate,
            Composition = composition,
            Variant = values.TryGetValue("--no-rental-variant", out var variant) ? NoRentalVariant.Parse(variant) : defaults.Variant,
            NominationPeriodDays = Int(values, "--nomination-period-days", defaults.NominationPeriodDays),
            NearDeadlineDays = Int(values, "--near-deadline-days", defaults.NearDeadlineDays),
        };

        return new GenerateCommand(options, Required(values, "--out"));
    }

    private static readonly string[] GenerateOptionNames =
    [
        "--seed", "--fines", "--out", "--vehicles", "--drivers", "--rentals", "--infraction-types", "--base-date",
        "--within-deadline", "--near-deadline", "--expired", "--no-rental", "--not-in-fleet", "--duplicate",
        "--nomination-period-days", "--near-deadline-days", "--no-rental-variant",
    ];

    internal static Dictionary<string, string> ParseOptions(IReadOnlyList<string> args, IReadOnlyCollection<string> allowed)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Count; i += 2)
        {
            var name = args[i];
            if (!allowed.Contains(name))
            {
                throw new FormatException($"Unknown option '{name}'.");
            }

            if (i + 1 >= args.Count)
            {
                throw new FormatException($"Option '{name}' needs a value.");
            }

            if (!values.TryAdd(name, args[i + 1]))
            {
                throw new FormatException($"Option '{name}' given twice.");
            }
        }

        return values;
    }

    internal static string Required(Dictionary<string, string> values, string name) =>
        values.TryGetValue(name, out var value) ? value : throw new FormatException($"Missing required option '{name}'.");

    private static ulong Seed(string text) =>
        ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var seed)
            ? seed
            : throw new FormatException($"--seed must be a non-negative integer, got '{text}'.");

    private static int Int(string text, string name) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException($"{name} must be a non-negative integer, got '{text}'.");

    private static int Int(Dictionary<string, string> values, string name, int fallback) =>
        values.TryGetValue(name, out var text) ? Int(text, name) : fallback;

    private static decimal Share(Dictionary<string, string> values, string name, decimal fallback) =>
        !values.TryGetValue(name, out var text)
            ? fallback
            : decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var share)
                ? share
                : throw new FormatException($"{name} must be a decimal share such as 0.05, got '{text}'.");

    private static DateTimeOffset Instant(string text) =>
        DateTimeOffset.TryParseExact(
            text, ["yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss'Z'"], CultureInfo.InvariantCulture,
            text.EndsWith('Z') ? DateTimeStyles.AssumeUniversal : DateTimeStyles.None, out var instant)
            ? instant
            : throw new FormatException($"--base-date must be ISO-8601 with an offset (e.g. 2026-01-05T00:00:00-03:00), got '{text}'.");
}

/// <summary>Parsed <c>datagen generate</c> arguments.</summary>
public sealed record GenerateCommand(GeneratorOptions Options, string OutDir);

/// <summary>Parsed <c>datagen load</c> arguments.</summary>
public sealed record LoadCommand(LoadPlan Plan, string ConnectionString, string InDir);
