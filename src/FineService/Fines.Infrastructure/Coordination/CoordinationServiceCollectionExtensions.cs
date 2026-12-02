using System.Threading.Channels;
using Fines.Application.Pipeline;
using Microsoft.Extensions.DependencyInjection;

namespace Fines.Infrastructure.Coordination;

/// <summary>Registrations of the coordination building blocks. Which strategy is used is decided only in Fines.Api/Composition.</summary>
public static class CoordinationServiceCollectionExtensions
{
    /// <summary>The <see cref="StepExecutor"/>, shared by E1, E2 and E3.</summary>
    public static IServiceCollection AddStepExecution(this IServiceCollection services) =>
        services.AddSingleton<IStepExecutor, StepExecutor>();

    /// <summary>E1: <see cref="SyncOrchestrator"/> and its N workers.</summary>
    public static IServiceCollection AddSyncOrchestration(this IServiceCollection services, SyncOrchestrationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Concurrency, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.ChannelCapacity, 1);

        services.AddSingleton(options);
        services.AddSingleton(Channel.CreateBounded<Guid>(new BoundedChannelOptions(options.ChannelCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = false,
            SingleWriter = false,
        }));
        services.AddSingleton<IPipelineCoordinator, SyncOrchestrator>();
        services.AddHostedService<SyncOrchestratorWorkers>();
        return services;
    }
}
