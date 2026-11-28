namespace Datagen.Tests;

public sealed class CliTests : IDisposable
{
    private readonly string _out = Directory.CreateTempSubdirectory("datagen-cli-").FullName;
    private readonly StringWriter _stdout = new();
    private readonly StringWriter _stderr = new();

    public void Dispose()
    {
        _stdout.Dispose();
        _stderr.Dispose();
        Directory.Delete(_out, recursive: true);
    }

    private string[] SmallRun => ["--vehicles", "50", "--drivers", "80", "--rentals", "300", "--infraction-types", "5", "--out", _out];

    [Fact]
    public async Task Generate_writes_files_and_prints_one_sha256_line_per_file()
    {
        var exit = await Run(["generate", "--seed", "11", "--fines", "1200", .. SmallRun]);

        Assert.Equal(0, exit);
        var lines = _stdout.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(6, lines.Length);
        Assert.All(lines, line => Assert.Matches("^[0-9a-f]{64}  [a-z_]+\\.(csv|jsonl|json)$", line));
        Assert.Contains(lines, line => line.EndsWith("  manifest.json", StringComparison.Ordinal));
        Assert.True(File.Exists(Path.Combine(_out, "fines.jsonl")));
    }

    [Fact]
    public async Task Printed_hashes_equal_the_in_process_generator()
    {
        await Run(["generate", "--seed", "11", "--fines", "1200", .. SmallRun]);
        var manifest = Generator.Generate(
            new GeneratorOptions(11, 1200) { Vehicles = 50, Drivers = 80, Rentals = 300, InfractionTypes = 5 },
            Path.Combine(_out, "in-process"));

        foreach (var (file, hash) in manifest.Sha256)
        {
            Assert.Contains($"{hash}  {file}", _stdout.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void All_options_are_parsed_into_generator_options()
    {
        var options = Cli.ParseGenerate(
        [
            "--seed", "5", "--fines", "2000", "--vehicles", "10", "--drivers", "20", "--rentals", "30", "--infraction-types", "4",
            "--base-date", "2026-02-01T08:00:00-03:00",
            "--within-deadline", "0.80", "--near-deadline", "0.05", "--expired", "0.05", "--no-rental", "0.05", "--not-in-fleet", "0.03", "--duplicate", "0.02",
            "--nomination-period-days", "20", "--near-deadline-days", "3", "--no-rental-variant", "mixed:0.5", "--out", _out,
        ]);

        Assert.Equal(
            new GeneratorOptions(5, 2000)
            {
                Vehicles = 10,
                Drivers = 20,
                Rentals = 30,
                InfractionTypes = 4,
                BaseDate = new DateTimeOffset(2026, 2, 1, 8, 0, 0, TimeSpan.FromHours(-3)),
                Composition = new FineComposition(0.80m, 0.05m, 0.05m, 0.05m, 0.03m, 0.02m),
                NominationPeriodDays = 20,
                NearDeadlineDays = 3,
                Variant = NoRentalVariant.Mixed(0.5m),
            },
            options.Options);
        Assert.Equal(_out, options.OutDir);
    }

    [Fact]
    public void Defaults_apply_when_options_are_omitted()
    {
        var parsed = Cli.ParseGenerate(["--seed", "5", "--fines", "2000", "--out", _out]);

        Assert.Equal(new GeneratorOptions(5, 2000), parsed.Options);
    }

    [Theory]
    [InlineData("--fines", "100", "--out", "x")] // missing --seed
    [InlineData("--seed", "1", "--out", "x")] // missing --fines
    [InlineData("--seed", "1", "--fines", "100")] // missing --out
    [InlineData("--seed", "-1", "--fines", "100", "--out", "x")]
    [InlineData("--seed", "1", "--fines", "abc", "--out", "x")]
    [InlineData("--seed", "1", "--fines", "100", "--out", "x", "--unknown", "1")]
    [InlineData("--seed", "1", "--fines", "100", "--out", "x", "--base-date", "2026-01-05")] // offset required
    [InlineData("--seed", "1", "--fines", "100", "--out", "x", "--no-rental-variant", "some")]
    [InlineData("--seed", "1", "--fines", "100", "--out")] // option without value
    public async Task Invalid_generate_arguments_exit_with_2_and_a_message(params string[] args)
    {
        var exit = await Run(["generate", .. args]);

        Assert.Equal(2, exit);
        Assert.NotEmpty(_stderr.ToString());
        Assert.Empty(_stdout.ToString());
    }

    [Fact]
    public async Task Inconsistent_parameters_exit_with_2()
    {
        var exit = await Run(["generate", "--seed", "1", "--fines", "100", "--within-deadline", "0.9", "--out", _out]);

        Assert.Equal(2, exit);
        Assert.Contains("sum to 1", _stderr.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData]
    [InlineData("help")]
    [InlineData("other")]
    public async Task Unknown_or_missing_command_prints_usage_and_exits_with_2(params string[] args)
    {
        Assert.Equal(2, await Run(args));
        Assert.Contains("datagen generate", _stderr.ToString(), StringComparison.Ordinal);
    }

    private Task<int> Run(string[] args) => Cli.RunAsync(args, _stdout, _stderr, TestContext.Current.CancellationToken);
}
