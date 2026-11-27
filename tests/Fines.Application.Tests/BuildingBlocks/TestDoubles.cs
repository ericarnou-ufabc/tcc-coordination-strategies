using BuildingBlocks.Commands;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace Fines.Application.Tests.BuildingBlocks;

internal sealed record Ping(string Text) : ICommand<string>;

internal sealed record Other(int Value) : ICommand<int>;

/// <summary>Records every call so tests can assert whether and how the handler ran.</summary>
internal sealed class CallLog
{
    public List<string> Entries { get; } = [];
}

internal sealed class PingHandler(CallLog calls) : ICommandHandler<Ping, string>
{
    public Task<string> HandleAsync(Ping command, CancellationToken ct)
    {
        calls.Entries.Add($"handler:{command.Text}");
        return Task.FromResult($"pong:{command.Text}");
    }
}

internal sealed class OtherHandler : ICommandHandler<Other, int>
{
    public Task<int> HandleAsync(Other command, CancellationToken ct) => Task.FromResult(command.Value * 2);
}

internal sealed class FailingPingHandler : ICommandHandler<Ping, string>
{
    public Task<string> HandleAsync(Ping command, CancellationToken ct) =>
        throw new InvalidOperationException("handler failed");
}

internal sealed class CancellationAwarePingHandler : ICommandHandler<Ping, string>
{
    public Task<string> HandleAsync(Ping command, CancellationToken ct) =>
        Task.FromResult(ct.IsCancellationRequested ? "cancelled" : "not cancelled");
}

internal sealed class PingNotEmptyValidator : AbstractValidator<Ping>
{
    public PingNotEmptyValidator() => RuleFor(ping => ping.Text).NotEmpty();
}

internal sealed class PingMaxLengthValidator : AbstractValidator<Ping>
{
    public PingMaxLengthValidator() => RuleFor(ping => ping.Text).MaximumLength(3);
}

internal sealed record LogEntry(LogLevel Level, string Category, string Message);

internal sealed class LogSink
{
    public LogLevel MinimumLevel { get; set; } = LogLevel.Trace;

    public List<LogEntry> Entries { get; } = [];
}

internal sealed class ListLogger<T>(LogSink sink) : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= sink.MinimumLevel;

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel))
        {
            sink.Entries.Add(new LogEntry(logLevel, typeof(T).Name, formatter(state, exception)));
        }
    }
}
