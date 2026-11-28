using Fines.Application.Ports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Fines.Infrastructure.Clients;

/// <summary>The three typed client builders, returned so a host (or a test) can customize the primary handler.</summary>
public sealed record AuxiliaryServiceClientBuilders(IHttpClientBuilder Vehicle, IHttpClientBuilder Rental, IHttpClientBuilder User);

/// <summary>
/// Registration of the auxiliary-service clients (ADR 0004: queries are always HTTP, in E1, E2 and E3).
/// One configuration for the three: base URL from <c>Clients:&lt;Service&gt;:BaseUrl</c> (scenario A/B:
/// the internal ALB; Compose: each service), the same 5 s timeout and the same retry policy.
/// No caching (SENIOR_DEVELOPER.md §4.9).
/// </summary>
public static class AuxiliaryServiceClients
{
    public const string VehicleService = "VehicleService";
    public const string RentalService = "RentalService";
    public const string UserService = "UserService";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public static IReadOnlyList<string> Names { get; } = [VehicleService, RentalService, UserService];

    /// <exception cref="InvalidOperationException">A base URL is missing or not an absolute URI.</exception>
    public static AuxiliaryServiceClientBuilders AddAuxiliaryServiceClients(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddTransient<TransientRetryHandler>();
        return new AuxiliaryServiceClientBuilders(
            Add<IVehicleClient, VehicleClient>(services, configuration, VehicleService),
            Add<IRentalClient, RentalClient>(services, configuration, RentalService),
            Add<IUserClient, UserClient>(services, configuration, UserService));
    }

    private static IHttpClientBuilder Add<TPort, TClient>(IServiceCollection services, IConfiguration configuration, string name)
        where TPort : class
        where TClient : class, TPort
    {
        var key = $"Clients:{name}:BaseUrl";
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(value.EndsWith('/') ? value : value + "/", UriKind.Absolute, out var baseAddress))
        {
            throw new InvalidOperationException($"Missing or invalid base URL '{key}' (environment: Clients__{name}__BaseUrl).");
        }

        return services
            .AddHttpClient<TPort, TClient>(name, client =>
            {
                client.BaseAddress = baseAddress;
                client.Timeout = Timeout;
            })
            .AddHttpMessageHandler<TransientRetryHandler>();
    }
}
