using System.Globalization;
using Fines.Application.Pipeline;

namespace Fines.Infrastructure.Messaging;

/// <summary>Queue names created by the messaging init script (later Terraform); the consumers subscribe to these.</summary>
public static class QueueNames
{
    public const string OrchestratorResponses = "orchestrator-responses";

    /// <summary>E2: commands for step <paramref name="step"/>.</summary>
    public static string Command(PipelineStep step) => "cmd-step-" + ((int)step).ToString(CultureInfo.InvariantCulture);

    /// <summary>E3: the events that trigger step <paramref name="step"/>.</summary>
    public static string Event(PipelineStep step) => "evt-step-" + ((int)step).ToString(CultureInfo.InvariantCulture);
}
