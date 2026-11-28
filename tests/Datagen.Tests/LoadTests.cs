namespace Datagen.Tests;

public sealed class LoadPlanTests
{
    [Theory]
    [InlineData("vehicle", "vehicle", "vehicles.csv", "id, plate")]
    [InlineData("rental", "rental", "rentals.csv", "id, vehicle_id, driver_id, start_at, end_at")]
    [InlineData("user", "driver", "drivers.csv", "id, name")]
    [InlineData("fine-reference", "infraction_type", "infraction_types.csv", "code, description, severity, multiplier")]
    public void Each_target_loads_its_own_file_into_its_own_table(string target, string table, string file, string columns)
    {
        var plan = LoadPlan.For(target);

        Assert.Equal(table, plan.Table);
        Assert.Equal(file, plan.File);
        Assert.Equal(columns, string.Join(", ", plan.Columns));
    }

    [Fact]
    public void Copy_command_truncates_semantics_are_csv_with_header()
    {
        var plan = LoadPlan.For("vehicle");

        Assert.Equal("TRUNCATE TABLE vehicle", plan.TruncateSql);
        Assert.Equal("COPY vehicle (id, plate) FROM STDIN (FORMAT csv, HEADER true)", plan.CopySql);
    }

    [Theory]
    [InlineData("")]
    [InlineData("fine")]
    [InlineData("Vehicle")]
    public void Unknown_target_is_rejected(string target)
    {
        Assert.Throws<FormatException>(() => LoadPlan.For(target));
    }

    [Fact]
    public void Load_arguments_require_target_connection_and_input_directory()
    {
        var command = Cli.ParseLoad(["--target", "rental", "--connection", "Host=db;Database=rental_service_db", "--in", "data"]);

        Assert.Equal("rental", command.Plan.Target);
        Assert.Equal("Host=db;Database=rental_service_db", command.ConnectionString);
        Assert.Equal("data", command.InDir);
    }

    [Theory]
    [InlineData("--connection", "c", "--in", "d")]
    [InlineData("--target", "user", "--in", "d")]
    [InlineData("--target", "nope", "--connection", "c", "--in", "d")]
    public async Task Invalid_load_arguments_exit_with_2(params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        Assert.Equal(2, await Cli.RunAsync(["load", .. args], stdout, stderr, TestContext.Current.CancellationToken));
        Assert.NotEmpty(stderr.ToString());
    }

    [Fact]
    public void Input_directory_defaults_to_the_current_directory_as_in_the_specification()
    {
        var command = Cli.ParseLoad(["--target", "user", "--connection", "Host=db"]);

        Assert.Equal(".", command.InDir);
    }

    [Fact]
    public async Task Missing_input_file_exits_with_2()
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var empty = Directory.CreateTempSubdirectory("datagen-load-").FullName;

        try
        {
            Assert.Equal(2, await Cli.RunAsync(["load", "--target", "user", "--connection", "Host=localhost", "--in", empty], stdout, stderr, TestContext.Current.CancellationToken));
            Assert.Contains("drivers.csv", stderr.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(empty);
        }
    }
}
