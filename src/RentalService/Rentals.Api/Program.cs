using BuildingBlocks.Web;
using Microsoft.EntityFrameworkCore;
using Rentals.Api;
using Rentals.Api.Persistence;

// Rental Service (M2-SD-01). Own database only (ADR 0005): connection string "RentalServiceDb".
var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("RentalServiceDb") is { Length: > 0 } configured
    ? configured
    : throw new InvalidOperationException("Missing connection string 'RentalServiceDb' (ConnectionStrings__RentalServiceDb).");
builder.Services.AddDbContext<RentalDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddRequestCounting();
builder.Services.AddHealthChecks().AddDbContextCheck<RentalDbContext>();

var app = builder.Build();

// Migrations are applied at startup only when configured (development Compose, tests); see DEV_REPORT §3.5.
if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<RentalDbContext>().Database.MigrateAsync();
}

app.UseRequestCounting();
app.MapHealthChecks("/health");
app.MapRentalEndpoints();

await app.RunAsync();
