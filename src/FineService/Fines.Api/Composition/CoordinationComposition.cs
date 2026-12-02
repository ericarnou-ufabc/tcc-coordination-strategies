using Fines.Infrastructure.Coordination;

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
            case "E3":
                throw new InvalidOperationException($"{StrategyKey}={strategy} is implemented in v0 slice 3.");
            default:
                throw new InvalidOperationException($"{StrategyKey} must be E1, E2 or E3 (got '{strategy}').");
        }

        return services;
    }
}
