using BuildingBlocks.Web;
using Microsoft.EntityFrameworkCore;
using Users.Api;
using Users.Api.Persistence;

// User Service (M2-SD-01). Own database only (ADR 0005): connection string "UserServiceDb".
var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("UserServiceDb") is { Length: > 0 } configured
    ? configured
    : throw new InvalidOperationException("Missing connection string 'UserServiceDb' (ConnectionStrings__UserServiceDb).");
builder.Services.AddDbContext<UserDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddRequestCounting();
builder.Services.AddHealthChecks().AddDbContextCheck<UserDbContext>();

var app = builder.Build();

// Migrations are applied at startup only when configured (development Compose, tests); see DEV_REPORT §3.5.
if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<UserDbContext>().Database.MigrateAsync();
}

app.UseRequestCounting();
app.MapHealthChecks("/health");
app.MapDriverEndpoints();

await app.RunAsync();
