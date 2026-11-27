using Microsoft.Extensions.Logging;

namespace BuildingBlocks.Commands;

/// <summary>
/// Outermost decorator: logs start, end and failure of a command at <see cref="LogLevel.Debug"/>
/// only, so measured runs (Information or above, same in E1/E2/E3) pay no logging cost on the
/// critical path (SENIOR_DEVELOPER.md §2, rule 7). Exceptions are rethrown unchanged.
/// </summary>
public sealed partial class LoggingCommandHandlerDecorator<TCommand, TResult>(
    ICommandHandler<TCommand, TResult> inner,
    ILogger<LoggingCommandHandlerDecorator<TCommand, TResult>> logger)
    : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    /// <summary>The decorated handler (exposed for composition tests).</summary>
    public ICommandHandler<TCommand, TResult> Inner { get; } = inner;

    public async Task<TResult> HandleAsync(TCommand command, CancellationToken ct)
    {
        LogHandling(typeof(TCommand).Name);
        try
        {
            var result = await Inner.HandleAsync(command, ct);
            LogHandled(typeof(TCommand).Name);
            return result;
        }
        catch (Exception exception)
        {
            LogFailed(typeof(TCommand).Name, exception);
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Handling {Command}")]
    private partial void LogHandling(string command);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Handled {Command}")]
    private partial void LogHandled(string command);

    [LoggerMessage(Level = LogLevel.Debug, Message = "{Command} failed")]
    private partial void LogFailed(string command, Exception exception);
}
