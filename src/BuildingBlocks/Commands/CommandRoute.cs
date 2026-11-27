using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Commands;

/// <summary>
/// One registered command type. Created by <see cref="CommandServiceCollectionExtensions.AddCommandHandler"/>
/// with the concrete generic types known at compile time, so dispatch needs no reflection.
/// </summary>
internal abstract class CommandRoute
{
    public abstract Type CommandType { get; }
}

internal abstract class CommandRoute<TResult> : CommandRoute
{
    public abstract Task<TResult> InvokeAsync(ICommand<TResult> command, IServiceProvider services, CancellationToken ct);
}

internal sealed class CommandRoute<TCommand, TResult> : CommandRoute<TResult>
    where TCommand : ICommand<TResult>
{
    public override Type CommandType => typeof(TCommand);

    public override Task<TResult> InvokeAsync(ICommand<TResult> command, IServiceProvider services, CancellationToken ct) =>
        services.GetRequiredService<ICommandHandler<TCommand, TResult>>().HandleAsync((TCommand)command, ct);
}
