using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fines.Domain;

namespace Datagen.Tests;

public sealed class DataSetWriterTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 5, 0, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Guid V = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid D = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid R1 = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid R2 = Guid.Parse("44444444-4444-4444-8444-444444444444");

    private static readonly GeneratedData Tiny = new(
        Vehicles: [new VehicleRow(V, "ABC1D23")],
        Drivers: [new DriverRow(D, "Ana Lima Dias")],
        Rentals:
        [
            new RentalRow(R1, V, D, T0, T0.AddHours(30)),
            new RentalRow(R2, V, D, T0.AddDays(3), null),
        ],
        InfractionTypes: [new InfractionTypeRow("7455-0", "Medium infraction 7455-0", Severity.Medium, 1)],
        Fines:
        [
            new GeneratedFine(0, FineClass.WithinDeadline, "AB12345678", "DETRSP", "ABC1D23", "7455-0",
                T0.AddHours(2), "Av Paulista, 1000", T0.AddDays(1), T0.AddDays(2), null),
        ],
        ClassCounts: new Dictionary<FineClass, int>());

    private static readonly IReadOnlyDictionary<string, byte[]> Files = DataSetWriter.Serialize(Tiny);

    [Fact]
    public void Writes_the_five_data_files()
    {
        Assert.Equal(
            ["drivers.csv", "fines.jsonl", "infraction_types.csv", "rentals.csv", "vehicles.csv"],
            Files.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Vehicles_csv_has_header_and_rows()
    {
        Assert.Equal("id,plate\n11111111-1111-4111-8111-111111111111,ABC1D23\n", Text("vehicles.csv"));
    }

    [Fact]
    public void Drivers_csv_has_header_and_rows()
    {
        Assert.Equal("id,name\n22222222-2222-4222-8222-222222222222,Ana Lima Dias\n", Text("drivers.csv"));
    }

    [Fact]
    public void Rentals_csv_writes_iso_instants_with_offset_and_empty_end_for_ongoing()
    {
        Assert.Equal(
            "id,vehicle_id,driver_id,start_at,end_at\n"
            + "33333333-3333-4333-8333-333333333333,11111111-1111-4111-8111-111111111111,22222222-2222-4222-8222-222222222222,2026-01-05T00:00:00-03:00,2026-01-06T06:00:00-03:00\n"
            + "44444444-4444-4444-8444-444444444444,11111111-1111-4111-8111-111111111111,22222222-2222-4222-8222-222222222222,2026-01-08T00:00:00-03:00,\n",
            Text("rentals.csv"));
    }

    [Fact]
    public void Infraction_types_csv_writes_severity_name()
    {
        Assert.Equal("code,description,severity,multiplier\n7455-0,Medium infraction 7455-0,Medium,1\n", Text("infraction_types.csv"));
    }

    [Fact]
    public void Fines_jsonl_has_one_r1_payload_per_line_in_fixed_field_order()
    {
        Assert.Equal(
            """{"noticeNumber":"AB12345678","issuingAuthority":"DETRSP","licensePlate":"ABC1D23","infractionCode":"7455-0","occurredAt":"2026-01-05T02:00:00-03:00","location":"Av Paulista, 1000","notifiedAt":"2026-01-06T00:00:00-03:00","deliveredAt":"2026-01-07T00:00:00-03:00"}"""
            + "\n",
            Text("fines.jsonl"));
    }

    [Fact]
    public void Files_are_utf8_without_bom_with_lf_line_endings()
    {
        foreach (var (_, bytes) in Files)
        {
            Assert.False(bytes is [0xEF, 0xBB, 0xBF, ..]);
            Assert.DoesNotContain((byte)'\r', bytes);
            Assert.Equal((byte)'\n', bytes[^1]);
        }
    }

    [Fact]
    public void Csv_value_with_a_separator_is_rejected()
    {
        var bad = Tiny with { Drivers = [new DriverRow(D, "Lima, Ana")] };

        Assert.Throws<InvalidOperationException>(() => DataSetWriter.Serialize(bad));
    }

    private static string Text(string file) => Encoding.UTF8.GetString(Files[file]);
}

public sealed class GeneratorTests : IDisposable
{
    private static readonly GeneratorOptions Options = new(Seed: 7, Fines: 1500)
    {
        Vehicles = 100,
        Drivers = 200,
        Rentals = 800,
        InfractionTypes = 10,
    };

    private static readonly string[] DataFiles = ["vehicles.csv", "drivers.csv", "rentals.csv", "infraction_types.csv", "fines.jsonl"];

    private readonly string _root = Directory.CreateTempSubdirectory("datagen-tests-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Writes_data_files_and_a_manifest_whose_hashes_match_the_bytes()
    {
        var manifest = Generator.Generate(Options, Dir("a"));

        Assert.Equal(DataFiles.Order(StringComparer.Ordinal), manifest.Sha256.Keys.Order(StringComparer.Ordinal));
        foreach (var file in DataFiles)
        {
            Assert.Equal(Sha256Of(Path.Combine(Dir("a"), file)), manifest.Sha256[file]);
        }

        Assert.True(File.Exists(Path.Combine(Dir("a"), "manifest.json")));
    }

    [Fact]
    public void Manifest_records_parameters_counts_version_and_hashes()
    {
        var options = Options with { Variant = NoRentalVariant.Mixed(0.5m), NearDeadlineDays = 4 };
        var manifest = Generator.Generate(options, Dir("a"));

        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Dir("a"), "manifest.json")));
        var root = json.RootElement;
        var parameters = root.GetProperty("parameters");

        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("generatorVersion").GetString()));
        Assert.Equal(7UL, parameters.GetProperty("seed").GetUInt64());
        Assert.Equal(1500, parameters.GetProperty("fines").GetInt32());
        Assert.Equal(100, parameters.GetProperty("vehicles").GetInt32());
        Assert.Equal(200, parameters.GetProperty("drivers").GetInt32());
        Assert.Equal(800, parameters.GetProperty("rentals").GetInt32());
        Assert.Equal(10, parameters.GetProperty("infractionTypes").GetInt32());
        Assert.Equal("2026-01-05T00:00:00-03:00", parameters.GetProperty("baseDate").GetString());
        Assert.Equal(0.85m, parameters.GetProperty("composition").GetProperty("withinDeadline").GetDecimal());
        Assert.Equal(0.00m, parameters.GetProperty("composition").GetProperty("expired").GetDecimal());
        Assert.Equal("mixed:0.5", parameters.GetProperty("noRentalVariant").GetString());
        Assert.Equal(30, parameters.GetProperty("nominationPeriodDays").GetInt32());
        Assert.Equal(4, parameters.GetProperty("nearDeadlineDays").GetInt32());
        Assert.Equal(1000, parameters.GetProperty("duplicateGap").GetInt32());
        Assert.Equal(1, parameters.GetProperty("boundaryMarginHours").GetInt32());

        foreach (var (fineClass, count) in manifest.Counts)
        {
            Assert.Equal(count, root.GetProperty("counts").GetProperty(fineClass.ToString()).GetInt32());
        }

        foreach (var (file, hash) in manifest.Sha256)
        {
            Assert.Equal(hash, root.GetProperty("sha256").GetProperty(file).GetString());
        }
    }

    [Fact]
    public void Same_seed_and_parameters_give_identical_bytes_for_every_file_including_the_manifest()
    {
        Generator.Generate(Options, Dir("a"));
        Generator.Generate(Options, Dir("b"));

        foreach (var file in DataFiles.Append("manifest.json"))
        {
            Assert.Equal(File.ReadAllBytes(Path.Combine(Dir("a"), file)), File.ReadAllBytes(Path.Combine(Dir("b"), file)));
        }
    }

    [Fact]
    public void A_different_seed_changes_every_data_file()
    {
        var a = Generator.Generate(Options, Dir("a"));
        var b = Generator.Generate(Options with { Seed = 8 }, Dir("b"));

        foreach (var file in DataFiles)
        {
            Assert.NotEqual(a.Sha256[file], b.Sha256[file]);
        }
    }

    [Fact]
    public void A_different_parameter_changes_the_fines_hash()
    {
        var a = Generator.Generate(Options, Dir("a"));
        var b = Generator.Generate(Options with { NearDeadlineDays = 4 }, Dir("b"));

        Assert.NotEqual(a.Sha256["fines.jsonl"], b.Sha256["fines.jsonl"]);
    }

    [Fact]
    public void Existing_files_are_overwritten()
    {
        Directory.CreateDirectory(Dir("a"));
        File.WriteAllText(Path.Combine(Dir("a"), "fines.jsonl"), "stale content that is longer than nothing");

        var manifest = Generator.Generate(Options, Dir("a"));

        Assert.Equal(manifest.Sha256["fines.jsonl"], Sha256Of(Path.Combine(Dir("a"), "fines.jsonl")));
    }

    private string Dir(string name) => Path.Combine(_root, name);

    private static string Sha256Of(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}
