using Fines.Application.Pipeline;

namespace Fines.Application.Messaging;

/// <summary>
/// E3: the event a step publishes, chosen from <see cref="StepTransition"/> (the single transition table,
/// ADR 0012 item 5). The routing of each event to the next queue lives in the EventBridge rules.
/// </summary>
public static class ChoreographyEvents
{
    /// <returns>
    /// <c>Event.StepNCompleted</c> when the next step follows in sequence, <c>Event.EarlyTermination</c> when the
    /// pipeline jumps to Routing, or <c>null</c> after Routing (terminal step, nothing published).
    /// </returns>
    /// <exception cref="ArgumentException">The (step, outcome) pair is not in the transition table.</exception>
    public static string? Next(StepResult result) => StepTransition.Next(result) switch
    {
        null => null,
        var next when (int)next == (int)result.Step + 1 => MessageTypes.StepCompleted(result.Step),
        _ => MessageTypes.EarlyTermination,
    };
}
