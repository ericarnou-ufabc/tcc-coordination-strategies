using BuildingBlocks.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Web;

/// <summary>
/// Request counting for the auxiliary services: every request matched to an endpoint is counted by
/// its route pattern (e.g. <c>/drivers/{id:guid}</c>), whatever the response status. <c>/health</c> and
/// <c>/internal/*</c> are not counted. Counts are exposed at <c>GET /internal/request-counts</c>.
/// </summary>
public static class RequestCountingExtensions
{
    public const string CountsPath = "/internal/request-counts";

    public static IServiceCollection AddRequestCounting(this IServiceCollection services) =>
        services.AddSingleton<RequestCounter>();

    /// <summary>Adds the counting middleware (after routing) and the counts endpoint.</summary>
    public static WebApplication UseRequestCounting(this WebApplication app)
    {
        var counter = app.Services.GetRequiredService<RequestCounter>();
        app.Use(async (context, next) =>
        {
            try
            {
                await next(context);
            }
            finally
            {
                // Counted even when the handler throws: a failed call is still an HTTP call.
                if (context.GetEndpoint() is RouteEndpoint { RoutePattern.RawText: { } route } && IsCounted(route))
                {
                    counter.Increment(route);
                }
            }
        });

        app.MapGet(CountsPath, () => Results.Json(counter.Snapshot(), JsonDefaults.Options));
        return app;
    }

    private static bool IsCounted(string route) =>
        !route.StartsWith("/health", StringComparison.Ordinal) && !route.StartsWith("/internal/", StringComparison.Ordinal);
}
