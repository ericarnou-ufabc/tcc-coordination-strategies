using System.Collections.Frozen;

namespace BuildingBlocks.Commands;

/// <summary>
/// Dispatcher of explicitly registered commands: one dictionary lookup by command type, then the
/// handler is resolved from the current scope. Scoped, so handlers share the scope's unit of work.
/// </summary>
internal sealed class CommandDispatcher : ICommandDispatcher
{
    private readonly FrozenDictionary<Type, CommandRoute> _routes;
    private readonly IServiceProvider _services;

    public CommandDispatcher(IEnumerable<CommandRoute> routes, IServiceProvider services)
    {
        var byType = new Dictionary<Type, CommandRoute>();
        foreach (var route in routes)
        {
            if (!byType.TryAdd(route.CommandType, route))
            {
                throw new InvalidOperationException($"More than one handler registered for {route.CommandType.Name}.");
            }
        }

        _routes = byType.ToFrozenDictionary();
        _services = services;
    }

    public Task<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!_routes.TryGetValue(command.GetType(), out var route))
        {
            throw new InvalidOperationException($"No handler registered for {command.GetType().Name}.");
        }

        return ((CommandRoute<TResult>)route).InvokeAsync(command, _services, ct);
    }
}
