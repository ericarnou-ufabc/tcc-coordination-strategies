using System.Net;
using System.Text.Json;
using BuildingBlocks.Web;

namespace AuxiliaryServices.Tests;

public sealed class RequestCounterTests
{
    [Fact]
    public void Concurrent_increments_are_not_lost()
    {
        var counter = new RequestCounter();

        Parallel.For(0, 10_000, i => counter.Increment(i % 2 == 0 ? "/a" : "/b"));

        Assert.Equal(new Dictionary<string, long> { ["/a"] = 5_000, ["/b"] = 5_000 }, counter.Snapshot());
    }

    [Fact]
    public void Snapshot_is_ordered_by_route_and_starts_empty()
    {
        var counter = new RequestCounter();
        Assert.Empty(counter.Snapshot());

        counter.Increment("/z");
        counter.Increment("/a");

        Assert.Equal(["/a", "/z"], counter.Snapshot().Keys);
    }
}

/// <summary>GET /internal/request-counts (V0.md, contracts for the equivalence test). No database needed.</summary>
public sealed class RequestCountEndpointTests
{
    private const string Unreachable = "Host=127.0.0.1;Port=1;Database=none;Username=x;Password=x;Timeout=1";

    [Theory]
    [InlineData("vehicle", "/vehicles", "/vehicles")]
    [InlineData("rental", "/rentals/active", "/rentals/active")]
    [InlineData("user", "/drivers/00000000-0000-4000-8000-000000000001", "/drivers/{id:guid}")]
    public async Task Each_request_to_a_read_endpoint_is_counted_by_route_pattern(string name, string url, string route)
    {
        var service = ServiceUnderTest.ByName(name);
        using var host = ServiceHost.Start(service, new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{service.ConnectionStringKey}"] = Unreachable,
        });
        using var client = host.CreateClient();

        for (var i = 0; i < 3; i++)
        {
            using var _ = await client.GetAsync(url, TestContext.Current.CancellationToken); // status irrelevant: every call is counted
        }

        var counts = await Counts(client);

        Assert.Equal(new Dictionary<string, long> { [route] = 3 }, counts);
    }

    [Fact]
    public async Task Health_unknown_routes_and_the_counts_endpoint_itself_are_not_counted()
    {
        using var host = ServiceHost.Start(ServiceUnderTest.Vehicle, new Dictionary<string, string?>
        {
            ["ConnectionStrings:VehicleServiceDb"] = Unreachable,
        });
        using var client = host.CreateClient();

        using (await client.GetAsync("/health", TestContext.Current.CancellationToken))
        using (await client.GetAsync("/does-not-exist", TestContext.Current.CancellationToken))
        {
        }

        await Counts(client);

        Assert.Empty(await Counts(client));
    }

    private static async Task<Dictionary<string, long>> Counts(HttpClient client)
    {
        var response = await client.GetAsync("/internal/request-counts", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonSerializer.Deserialize<Dictionary<string, long>>(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;
    }
}
