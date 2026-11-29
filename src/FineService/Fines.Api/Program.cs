using Fines.Api;
using Fines.Api.Composition;
using Fines.Application.Steps;
using Fines.Infrastructure.Clients;
using Fines.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("FineServiceDb") is { Length: > 0 } configured
    ? configured
    : throw new InvalidOperationException("Missing connection string 'FineServiceDb' (ConnectionStrings__FineServiceDb).");

// Identical for E1, E2 and E3: persistence, the six steps, the auxiliary-service clients.
builder.Services.AddFineServicePersistence(connectionString);
builder.Services.AddPipelineSteps();
builder.Services.AddAuxiliaryServiceClients(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<FinesDbContext>();

// Composition root: the strategy (STRATEGY=E1|E2|E3) changes only the coordinator and its consumers (EQ1).
builder.Services.AddCoordination(builder.Configuration);

var app = builder.Build();

// Migrations are applied at startup only when configured (development Compose, tests).
if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<FinesDbContext>().Database.MigrateAsync();
}

app.MapHealthChecks("/health");
app.MapIntake();

await app.RunAsync();

