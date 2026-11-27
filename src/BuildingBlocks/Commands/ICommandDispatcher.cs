namespace BuildingBlocks.Commands;

/// <summary>Sends a command to its (decorated) handler, resolved from the current DI scope.</summary>
public interface ICommandDispatcher
{
    /// <exception cref="InvalidOperationException">No handler is registered for the command type.</exception>
    Task<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken ct);
}
