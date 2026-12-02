using BuildingBlocks.Web;
using Microsoft.EntityFrameworkCore;
using Vehicles.Api;
using Vehicles.Api.Persistence;

// Vehicle Service (M2-SD-01). Own database only (ADR 0005): connection string "VehicleServiceDb".
var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("VehicleServiceDb") is { Length: > 0 } configured
    ? configured
    : throw new InvalidOperationException("Missing connection string 'VehicleServiceDb' (ConnectionStrings__VehicleServiceDb).");
builder.Services.AddDbContext<VehicleDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddRequestCounting();
builder.Services.AddHealthChecks().AddDbContextCheck<VehicleDbContext>();

var app = builder.Build();

// Migrations are applied at startup only when configured (development Compose, tests); see DEV_REPORT §3.5.
if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<VehicleDbContext>().Database.MigrateAsync();
}

app.UseRequestCounting();
app.MapHealthChecks("/health");
app.MapVehicleEndpoints();

await app.RunAsync();
