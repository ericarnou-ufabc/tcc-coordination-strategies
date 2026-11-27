namespace BuildingBlocks.Commands;

/// <summary>Handles one command type. Business outcomes are results, never exceptions.</summary>
public interface ICommandHandler<in TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    Task<TResult> HandleAsync(TCommand command, CancellationToken ct);
}
