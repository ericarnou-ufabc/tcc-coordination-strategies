using Npgsql;
using Testcontainers.PostgreSql;
using TestSupport;

namespace Datagen.Tests;

/// <summary>
/// <c>datagen load</c> against real PostgreSQL (Testcontainers). Mandatory on CI; skipped only when
/// not on CI and no Docker daemon is reachable (developer machine with Docker Desktop stopped).
/// The tables mirror the auxiliary-service schemas (vehicle, rental, driver, infraction_type).
/// </summary>
public sealed class LoadIntegrationTests : IAsyncLifetime
{
    // The rental table carries the ADR 0014 exclusion constraint, so a generated overlap fails the load.
    private const string Schema =
        """
        CREATE EXTENSION IF NOT EXISTS btree_gist;
        CREATE TABLE vehicle (id uuid PRIMARY KEY, plate varchar(7) NOT NULL UNIQUE);
        CREATE TABLE driver (id uuid PRIMARY KEY, name text NOT NULL);
        CREATE TABLE rental (id uuid PRIMARY KEY, vehicle_id uuid NOT NULL, driver_id uuid NOT NULL,
                             start_at timestamptz NOT NULL, end_at timestamptz NULL,
                             EXCLUDE USING gist (vehicle_id WITH =, tstzrange(start_at, end_at, '[)') WITH &&));
        CREATE TABLE infraction_type (code varchar(6) PRIMARY KEY, description text NOT NULL,
                                      severity text NOT NULL, multiplier int NOT NULL);
        """;

    private static readonly GeneratorOptions Options = new(Seed: 3, Fines: 1200)
    {
        Vehicles = 40,
        Drivers = 60,
        Rentals = 200,
        InfractionTypes = 8,
    };

    private PostgreSqlContainer? _container;
    private readonly string _dir = Directory.CreateTempSubdirectory("datagen-load-it-").FullName;
    private bool _available;

    private PostgreSqlContainer Postgres => _container ?? throw new InvalidOperationException("Container not started.");

    public async ValueTask InitializeAsync()
    {
        try
        {
            _container = new PostgreSqlBuilder(TestImages.Postgres).Build();
            await _container.StartAsync(TestContext.Current.CancellationToken);
            _available = true;
        }
        catch (Exception) when (Environment.GetEnvironmentVariable("CI") != "true")
        {
            _available = false; // no Docker on this machine; CI must never take this branch
            return;
        }

        await using var connection = new NpgsqlConnection(Postgres.GetConnectionString());
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(Schema, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        Generator.Generate(Options, _dir);
    }

    public async ValueTask DisposeAsync()
    {
        if (_available)
        {
            await _container!.DisposeAsync();
        }

        Directory.Delete(_dir, recursive: true);
    }

    [Theory]
    [InlineData("vehicle", "vehicle", 40)]
    [InlineData("user", "driver", 60)]
    [InlineData("rental", "rental", 200)]
    [InlineData("fine-reference", "infraction_type", 8)]
    public async Task Load_copies_every_row_of_the_target_file(string target, string table, long expected)
    {
        Assert.SkipUnless(_available, "Docker is not available on this machine (integration test runs on CI).");

        await Load(target);

        Assert.Equal(expected, await Scalar<long>($"SELECT count(*) FROM {table}"));
    }

    [Fact]
    public async Task Load_truncates_first_so_it_can_be_repeated()
    {
        Assert.SkipUnless(_available, "Docker is not available on this machine (integration test runs on CI).");

        await Load("vehicle");
        await Load("vehicle");

        Assert.Equal(40L, await Scalar<long>("SELECT count(*) FROM vehicle"));
    }

    [Fact]
    public async Task Ongoing_rentals_load_with_null_end_and_instants_keep_their_value()
    {
        Assert.SkipUnless(_available, "Docker is not available on this machine (integration test runs on CI).");

        await Load("rental");
        var data = DataSetGenerator.Generate(Options);

        Assert.Equal((long)data.Rentals.Count(r => r.EndAt is null), await Scalar<long>("SELECT count(*) FROM rental WHERE end_at IS NULL"));
        var first = data.Rentals[0];
        Assert.Equal(first.StartAt.UtcDateTime, await Scalar<DateTime>($"SELECT start_at FROM rental WHERE id = '{first.Id}'"));
    }

    [Fact]
    public async Task Exclusion_constraint_rejects_an_overlap_so_the_rental_load_proves_none_was_generated()
    {
        Assert.SkipUnless(_available, "Docker is not available on this machine (integration test runs on CI).");

        var error = await Assert.ThrowsAsync<PostgresException>(() => Scalar<int>(
            """
            INSERT INTO rental VALUES
              ('00000000-0000-4000-8000-000000000001', '00000000-0000-4000-8000-0000000000aa', '00000000-0000-4000-8000-0000000000bb', '2026-01-05T00:00:00Z', '2026-01-06T00:00:00Z'),
              ('00000000-0000-4000-8000-000000000002', '00000000-0000-4000-8000-0000000000aa', '00000000-0000-4000-8000-0000000000bb', '2026-01-05T12:00:00Z', NULL);
            SELECT 1;
            """));

        Assert.Equal(PostgresErrorCodes.ExclusionViolation, error.SqlState);
    }

    private async Task Load(string target)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var exit = await Cli.RunAsync(["load", "--target", target, "--connection", Postgres.GetConnectionString(), "--in", _dir], stdout, stderr, TestContext.Current.CancellationToken);
        Assert.True(exit == 0, stderr.ToString());
    }

    private async Task<T> Scalar<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(Postgres.GetConnectionString());
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
