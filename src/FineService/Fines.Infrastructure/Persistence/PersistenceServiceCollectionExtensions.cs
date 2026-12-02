using Fines.Application.Ports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fines.Infrastructure.Persistence;

/// <summary>Fine Service persistence registrations, the same for E1, E2 and E3.</summary>
public static class PersistenceServiceCollectionExtensions
{
    public static IServiceCollection AddFineServicePersistence(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<FinesDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<FineRepository>();
        services.AddScoped<IFineRepository>(provider => provider.GetRequiredService<FineRepository>());
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IFineIntakeReader, FineIntakeReader>();
        services.AddScoped<IInfractionTypeRepository, InfractionTypeRepository>();
        services.AddScoped<FineIntakeStore>();
        return services;
    }
}
