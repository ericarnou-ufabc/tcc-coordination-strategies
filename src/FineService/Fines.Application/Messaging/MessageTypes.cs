using System.Globalization;
using Fines.Application.Pipeline;

namespace Fines.Application.Messaging;

/// <summary>
/// EventBridge <c>source</c> and <c>detail-type</c> values (SENIOR_DEVELOPER.md §4.8). The LocalStack init
/// script (and later Terraform) routes by these exact strings.
/// </summary>
public static class MessageTypes
{
    public const string Source = "fine-service";
    public const string FineReceived = "Event.FineReceived";
    public const string EarlyTermination = "Event.EarlyTermination";

    /// <summary>E2: the orchestrator asks step <paramref name="step"/> to run.</summary>
    public static string Command(PipelineStep step) => "Command.Step" + Number(step);

    /// <summary>E2: step <paramref name="step"/> answers the orchestrator.</summary>
    public static string Response(PipelineStep step) => "Response.Step" + Number(step);

    /// <summary>E3: step <paramref name="step"/> finished and the next step continues.</summary>
    public static string StepCompleted(PipelineStep step) => $"Event.Step{Number(step)}Completed";

    private static string Number(PipelineStep step) => ((int)step).ToString(CultureInfo.InvariantCulture);
}
