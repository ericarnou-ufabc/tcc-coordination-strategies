using BuildingBlocks.Commands;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fines.Application.Tests.BuildingBlocks;

public sealed class CommandDispatcherTests
{
    private readonly CallLog _calls = new();
    private readonly LogSink _logs = new();

    [Fact]
    public async Task SendAsync_dispatches_to_the_registered_handler()
    {
        using var provider = Build(services => services.AddCommandHandler<Ping, string, PingHandler>());

        var result = await Send(provider, new Ping("a"));

        Assert.Equal("pong:a", result);
        Assert.Equal(["handler:a"], _calls.Entries);
    }

    [Fact]
    public async Task SendAsync_routes_each_command_type_to_its_own_handler()
    {
        using var provider = Build(services => services
            .AddCommandHandler<Ping, string, PingHandler>()
            .AddCommandHandler<Other, int, OtherHandler>());
        using var scope = provider.CreateScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<ICommandDispatcher>();

        Assert.Equal("pong:x", await dispatcher.SendAsync(new Ping("x"), TestContext.Current.CancellationToken));
        Assert.Equal(42, await dispatcher.SendAsync(new Other(21), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SendAsync_passes_the_cancellation_token_to_the_handler()
    {
        using var provider = Build(services => services.AddCommandHandler<Ping, string, CancellationAwarePingHandler>());
        using var scope = provider.CreateScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<ICommandDispatcher>();

        var result = await dispatcher.SendAsync(new Ping("a"), new CancellationToken(canceled: true));

        Assert.Equal("cancelled", result);
    }

    [Fact]
    public async Task SendAsync_for_unregistered_command_throws()
    {
        using var provider = Build(services => services.AddCommandHandler<Ping, string, PingHandler>());

        await Assert.ThrowsAsync<InvalidOperationException>(() => Send(provider, new Other(1)));
    }

    [Fact]
    public async Task SendAsync_rejects_null_command()
    {
        using var provider = Build(services => services.AddCommandHandler<Ping, string, PingHandler>());

        await Assert.ThrowsAsync<ArgumentNullException>(() => Send<string>(provider, null!));
    }

    [Fact]
    public void Registering_two_handlers_for_the_same_command_fails_when_the_dispatcher_is_built()
    {
        using var provider = Build(services => services
            .AddCommandHandler<Ping, string, PingHandler>()
            .AddCommandHandler<Ping, string, FailingPingHandler>());
        using var scope = provider.CreateScope();

        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<ICommandDispatcher>());
    }

    // ---------- Validation decorator ----------

    [Fact]
    public async Task Invalid_command_throws_ValidationException_and_handler_is_not_called()
    {
        using var provider = Build(services => services
            .AddCommandHandler<Ping, string, PingHandler>()
            .AddScoped<IValidator<Ping>, PingNotEmptyValidator>());

        var error = await Assert.ThrowsAsync<ValidationException>(() => Send(provider, new Ping("")));

        Assert.Contains(error.Errors, failure => failure.PropertyName == nameof(Ping.Text));
        Assert.Empty(_calls.Entries);
    }

    [Fact]
    public async Task Failures_of_all_validators_are_reported_together()
    {
        using var provider = Build(services => services
            .AddCommandHandler<Ping, string, PingHandler>()
            .AddScoped<IValidator<Ping>, PingNotEmptyValidator>()
            .AddScoped<IValidator<Ping>, PingMaxLengthValidator>());

        var valid = await Send(provider, new Ping("abc"));
        var error = await Assert.ThrowsAsync<ValidationException>(() => Send(provider, new Ping("abcd")));

        Assert.Equal("pong:abc", valid);
        Assert.Single(error.Errors);
        Assert.Equal(["handler:abc"], _calls.Entries);
    }

    [Fact]
    public async Task Command_without_validators_reaches_the_handler()
    {
        using var provider = Build(services => services.AddCommandHandler<Ping, string, PingHandler>());

        Assert.Equal("pong:", await Send(provider, new Ping("")));
    }

    // ---------- Logging decorator and order ----------

    [Fact]
    public async Task Logging_decorator_logs_at_debug_level_only()
    {
        using var provider = Build(services => services.AddCommandHandler<Ping, string, PingHandler>());

        await Send(provider, new Ping("a"));

        Assert.Equal(2, _logs.Entries.Count);
        Assert.All(_logs.Entries, entry => Assert.Equal(LogLevel.Debug, entry.Level));
        Assert.All(_logs.Entries, entry => Assert.Contains(nameof(Ping), entry.Message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Nothing_is_logged_when_debug_is_disabled()
    {
        _logs.MinimumLevel = LogLevel.Information;
        using var provider = Build(services => services.AddCommandHandler<Ping, string, PingHandler>());

        await Send(provider, new Ping("a"));

        Assert.Empty(_logs.Entries);
    }

    [Fact]
    public async Task Logging_wraps_validation_so_validation_failures_are_logged()
    {
        using var provider = Build(services => services
            .AddCommandHandler<Ping, string, PingHandler>()
            .AddScoped<IValidator<Ping>, PingNotEmptyValidator>());

        await Assert.ThrowsAsync<ValidationException>(() => Send(provider, new Ping("")));

        Assert.Equal(2, _logs.Entries.Count);
        Assert.Contains("failed", _logs.Entries[1].Message, StringComparison.Ordinal);
        Assert.All(_logs.Entries, entry => Assert.Equal(LogLevel.Debug, entry.Level));
    }

    [Fact]
    public async Task Handler_exception_is_logged_and_rethrown_unchanged()
    {
        using var provider = Build(services => services.AddCommandHandler<Ping, string, FailingPingHandler>());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Send(provider, new Ping("a")));

        Assert.Equal("handler failed", error.Message);
        Assert.Contains("failed", _logs.Entries[^1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolved_handler_is_logging_over_validation_over_the_handler()
    {
        using var provider = Build(services => services.AddCommandHandler<Ping, string, PingHandler>());
        using var scope = provider.CreateScope();

        var outer = scope.ServiceProvider.GetRequiredService<ICommandHandler<Ping, string>>();

        var logging = Assert.IsType<LoggingCommandHandlerDecorator<Ping, string>>(outer);
        var validation = Assert.IsType<ValidationCommandHandlerDecorator<Ping, string>>(logging.Inner);
        Assert.IsType<PingHandler>(validation.Inner);
    }

    private ServiceProvider Build(Action<IServiceCollection> configure)
    {
        var services = new ServiceCollection();
        services.AddSingleton(_calls);
        services.AddSingleton(_logs);
        services.AddSingleton(typeof(ILogger<>), typeof(ListLogger<>));
        services.AddCommandDispatcher();
        configure(services);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static async Task<TResult> Send<TResult>(ServiceProvider provider, ICommand<TResult> command)
    {
        using var scope = provider.CreateScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<ICommandDispatcher>();
        return await dispatcher.SendAsync(command, TestContext.Current.CancellationToken);
    }
}
