using Fines.Domain;

namespace Fines.Application.Pipeline;

/// <summary>
/// Outcome of one step. <see cref="Outcome"/> is the outcome enum member name; it is the value
/// written to <c>processing_history.outcome</c> and carried in messages (EQ3), identical in E1/E2/E3.
/// </summary>
public readonly record struct StepResult(PipelineStep Step, string Outcome)
{
    /// <exception cref="ArgumentException">
    /// <typeparamref name="TOutcome"/> is not the outcome enum of <paramref name="step"/>, or the value is undefined.
    /// </exception>
    public static StepResult From<TOutcome>(PipelineStep step, TOutcome outcome)
        where TOutcome : struct, Enum
    {
        var expected = OutcomeTypeOf(step);
        if (typeof(TOutcome) != expected)
        {
            throw new ArgumentException(
                $"Step {step} expects outcome type {expected.Name}, not {typeof(TOutcome).Name}.", nameof(outcome));
        }

        if (!Enum.IsDefined(outcome))
        {
            throw new ArgumentException($"Undefined {typeof(TOutcome).Name} value '{outcome}'.", nameof(outcome));
        }

        return new StepResult(step, outcome.ToString());
    }

    private static Type OutcomeTypeOf(PipelineStep step) => step switch
    {
        PipelineStep.Capture => typeof(CaptureOutcome),
        PipelineStep.VehicleIdentification => typeof(VehicleIdentificationOutcome),
        PipelineStep.DriverIdentification => typeof(DriverIdentificationOutcome),
        PipelineStep.Classification => typeof(ClassificationOutcome),
        PipelineStep.DeadlineCheck => typeof(DeadlineCheckOutcome),
        PipelineStep.Routing => typeof(RoutingDecision),
        _ => throw new ArgumentException($"Undefined pipeline step '{step}'.", nameof(step)),
    };
}
