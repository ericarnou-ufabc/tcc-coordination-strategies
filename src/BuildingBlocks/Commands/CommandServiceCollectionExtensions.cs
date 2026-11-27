using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace BuildingBlocks.Commands;

/// <summary>Explicit registration of the dispatcher and of each handler (no assembly scanning).</summary>
public static class CommandServiceCollectionExtensions
{
    /// <summary>Registers the scoped <see cref="ICommandDispatcher"/>.</summary>
    public static IServiceCollection AddCommandDispatcher(this IServiceCollection services)
    {
        services.TryAddScoped<ICommandDispatcher, CommandDispatcher>();
        return services;
    }

    /// <summary>
    /// Registers <typeparamref name="THandler"/> (scoped) for <typeparamref name="TCommand"/>, decorated as
    /// Logging → Validation → handler. Validators are registered separately as <c>IValidator&lt;TCommand&gt;</c>.
    /// </summary>
    public static IServiceCollection AddCommandHandler<TCommand, TResult, THandler>(this IServiceCollection services)
        where TCommand : ICommand<TResult>
        where THandler : class, ICommandHandler<TCommand, TResult>
    {
        services.AddScoped<THandler>();
        services.AddScoped<ICommandHandler<TCommand, TResult>>(provider =>
            new LoggingCommandHandlerDecorator<TCommand, TResult>(
                new ValidationCommandHandlerDecorator<TCommand, TResult>(
                    provider.GetRequiredService<THandler>(),
                    provider.GetServices<FluentValidation.IValidator<TCommand>>()),
                provider.GetRequiredService<ILogger<LoggingCommandHandlerDecorator<TCommand, TResult>>>()));
        services.AddSingleton<CommandRoute, CommandRoute<TCommand, TResult>>();
        return services;
    }
}
