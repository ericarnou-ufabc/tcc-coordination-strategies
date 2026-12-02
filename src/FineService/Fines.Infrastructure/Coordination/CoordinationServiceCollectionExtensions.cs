using System.Threading.Channels;
using Fines.Application.Pipeline;
using Fines.Infrastructure.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Fines.Infrastructure.Coordination;

/// <summary>Registrations of the coordination building blocks. Which strategy is used is decided only in Fines.Api/Composition.</summary>
public static class CoordinationServiceCollectionExtensions
{
    /// <summary>The <see cref="StepExecutor"/>, shared by E1, E2 and E3.</summary>
    public static IServiceCollection AddStepExecution(this IServiceCollection services) =>
        services
            .AddSingleton<StepExecutor>()
            .AddSingleton<IStepExecutor>(provider => provider.GetRequiredService<StepExecutor>());

    /// <summary>E2: <see cref="AsyncOrchestrator"/>, one consumer per <c>cmd-step-N</c> and the response consumer.</summary>
    public static IServiceCollection AddAsyncOrchestration(this IServiceCollection services)
    {
        services.AddSingleton<IPipelineCoordinator, AsyncOrchestrator>();
        services.AddScoped<E2ResponseHandler>();
        foreach (var step in Enum.GetValues<PipelineStep>())
        {
            services.AddSqsConsumer(QueueNames.Command(step), provider => new E2CommandHandler(step, provider.GetRequiredService<StepExecutor>()));
        }

        services.AddSqsConsumer<E2ResponseHandler>(QueueNames.OrchestratorResponses);
        return services;
    }

    /// <summary>E3: <see cref="ChoreographyStarter"/> and one consumer per <c>evt-step-N</c>.</summary>
    public static IServiceCollection AddChoreography(this IServiceCollection services)
    {
        services.AddSingleton<IPipelineCoordinator, ChoreographyStarter>();
        foreach (var step in Enum.GetValues<PipelineStep>())
        {
            services.AddSqsConsumer(QueueNames.Event(step), provider => new E3StepHandler(step, provider.GetRequiredService<StepExecutor>()));
        }

        return services;
    }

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
