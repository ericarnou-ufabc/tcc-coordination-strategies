using Fines.Infrastructure.Coordination;
using Fines.Infrastructure.Messaging;

namespace Fines.Api.Composition;

/// <summary>
/// The only place where STRATEGY is read (EQ1, ADR 0006; architecture test A-03). Everything else —
/// steps, StepExecutor, persistence, HTTP clients — is registered identically for E1, E2 and E3.
/// </summary>
public static class CoordinationComposition
{
    public const string StrategyKey = "STRATEGY";
    public const string ConcurrencyKey = "Pipeline:Concurrency";
    public const string ChannelCapacityKey = "Pipeline:ChannelCapacity";
    public const string OutboxPollingIntervalKey = "Outbox:PollingInterval";
    public const string EventBusNameKey = "Messaging:EventBusName";
    public const string DefaultEventBusName = "fines-bus";

    /// <summary>Initial outbox polling interval of E2 and E3 (EQ5).</summary>
    public static readonly TimeSpan DefaultOutboxPollingInterval = TimeSpan.FromMilliseconds(10);

    /// <summary>Default bound of the E1 channel: large enough never to block <c>/intake</c> in the v0/M7 loads.</summary>
    public const int DefaultChannelCapacity = 100_000;

    /// <exception cref="InvalidOperationException">STRATEGY or Pipeline:Concurrency missing or invalid.</exception>
    public static IServiceCollection AddCoordination(this IServiceCollection services, IConfiguration configuration)
    {
        var strategy = configuration[StrategyKey];
        var concurrency = configuration.GetValue<int?>(ConcurrencyKey) is { } n and > 0
            ? n
            : throw new InvalidOperationException($"'{ConcurrencyKey}' (N, EQ2) must be a positive integer.");

        services.AddStepExecution();
        switch (strategy)
        {
            case "E1":
                services.AddSyncOrchestration(new SyncOrchestrationOptions(
                    concurrency, configuration.GetValue(ChannelCapacityKey, DefaultChannelCapacity)));
                break;
            case "E2":
                services.AddFineServiceMessaging(Messaging(configuration, concurrency));
                services.AddAsyncOrchestration();
                break;
            case "E3":
                services.AddFineServiceMessaging(Messaging(configuration, concurrency));
                services.AddChoreography();
                break;
            default:
                throw new InvalidOperationException($"{StrategyKey} must be E1, E2 or E3 (got '{strategy}').");
        }

        return services;
    }

    /// <summary>One messaging configuration for E2 and E3 (EQ2, EQ5): N, outbox polling interval, event bus.</summary>
    private static MessagingOptions Messaging(IConfiguration configuration, int concurrency) => new(
        concurrency,
        configuration.GetValue(OutboxPollingIntervalKey, DefaultOutboxPollingInterval),
        configuration.GetValue(EventBusNameKey, DefaultEventBusName)!);
}
