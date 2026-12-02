using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Fines.IntegrationTests;

/// <summary>Composition root (Fines.Api/Composition): the strategy and N must be configured; no database needed.</summary>
public sealed class CompositionTests
{
    private static readonly Dictionary<string, string?> Valid = new()
    {
        ["ConnectionStrings:FineServiceDb"] = "Host=127.0.0.1;Port=1;Database=none;Username=x;Password=x;Timeout=1",
        ["STRATEGY"] = "E1",
        ["Pipeline:Concurrency"] = "2",
        ["Clients:VehicleService:BaseUrl"] = "http://vehicle-service",
        ["Clients:RentalService:BaseUrl"] = "http://rental-service",
        ["Clients:UserService:BaseUrl"] = "http://user-service",
    };

    [Fact]
    public void E1_starts_with_a_valid_configuration()
    {
        using var host = new Host(Valid);

        using var client = host.CreateClient();

        Assert.NotNull(client);
    }

    [Theory]
    [InlineData("STRATEGY", null, "STRATEGY")]
    [InlineData("STRATEGY", "E9", "STRATEGY")]
    [InlineData("Pipeline:Concurrency", null, "Pipeline:Concurrency")]
    [InlineData("Pipeline:Concurrency", "0", "Pipeline:Concurrency")]
    [InlineData("ConnectionStrings:FineServiceDb", null, "FineServiceDb")]
    [InlineData("Clients:RentalService:BaseUrl", null, "Clients:RentalService:BaseUrl")]
    public void Startup_fails_naming_the_missing_or_invalid_setting(string key, string? value, string expected)
    {
        var settings = new Dictionary<string, string?>(Valid) { [key] = value };
        using var host = new Host(settings);

        var error = Assert.ThrowsAny<Exception>(() => host.CreateClient());

        Assert.Contains(expected, error.ToString(), StringComparison.Ordinal);
    }

    private sealed class Host(IReadOnlyDictionary<string, string?> settings) : WebApplicationFactory<Fines.Api.IntakeAccepted>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }
        }
    }
}
