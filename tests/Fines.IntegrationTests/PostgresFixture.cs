using Fines.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using TestSupport;

namespace Fines.IntegrationTests;

/// <summary>
/// One PostgreSQL container with <c>fine_service_db</c> migrated by the Fine Service's own migration.
/// Mandatory on CI; <see cref="Available"/> is false only off CI without Docker.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;

    public bool Available { get; private set; }

    public string FineServiceDb { get; private set; } = "";

    public async ValueTask InitializeAsync()
    {
        try
        {
            _container = new PostgreSqlBuilder(TestImages.Postgres).Build();
            await _container.StartAsync();
        }
        catch (Exception) when (Environment.GetEnvironmentVariable("CI") != "true")
        {
            return; // no Docker on this machine; CI must never take this branch
        }

        Available = true;
        FineServiceDb = await CreateDatabaseAsync("fine_service_db");
        await using var provider = Services();
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FinesDbContext>().Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null && Available)
        {
            await _container.DisposeAsync();
        }
    }

    /// <summary>Creates an empty database on the container and returns its connection string.</summary>
    public async Task<string> CreateDatabaseAsync(string name)
    {
        await using (var admin = new NpgsqlConnection(_container!.GetConnectionString()))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin);
            await create.ExecuteNonQueryAsync();
        }

        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
    }

    /// <summary>The Fine Service persistence registrations against <c>fine_service_db</c>.</summary>
    public ServiceProvider Services() =>
        new ServiceCollection().AddLogging().AddFineServicePersistence(FineServiceDb).BuildServiceProvider();

    public async Task<T> ScalarAsync<T>(string sql, params object?[] args)
    {
        await using var connection = new NpgsqlConnection(FineServiceDb);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        for (var i = 0; i < args.Length; i++)
        {
            command.Parameters.AddWithValue($"p{i}", args[i] ?? DBNull.Value);
        }

        return (T)(await command.ExecuteScalarAsync())!;
    }

    public async Task ExecuteAsync(string sql, params object?[] args)
    {
        await using var connection = new NpgsqlConnection(FineServiceDb);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        for (var i = 0; i < args.Length; i++)
        {
            command.Parameters.AddWithValue($"p{i}", args[i] ?? DBNull.Value);
        }

        await command.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresGroup : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}
