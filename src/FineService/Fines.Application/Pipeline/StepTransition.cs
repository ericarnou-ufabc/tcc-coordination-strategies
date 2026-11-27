namespace Fines.Application.Pipeline;

/// <summary>
/// Transition table of ADR 0010, R10: next step for each (step, outcome). Early outcomes
/// (Duplicate, NotInFleet, NoActiveRental) jump to Routing. The single table used by the E1 and E2
/// orchestrators and by the E3 consumers to choose the event type.
/// </summary>
public static class StepTransition
{
    /// <returns>The next step, or <c>null</c> when the pipeline ends.</returns>
    /// <exception cref="ArgumentException">The (step, outcome) pair is not in the table.</exception>
    public static PipelineStep? Next(StepResult result) => (result.Step, result.Outcome) switch
    {
        (PipelineStep.Capture, "Registered") => PipelineStep.VehicleIdentification,
        (PipelineStep.Capture, "Duplicate") => PipelineStep.Routing,
        (PipelineStep.VehicleIdentification, "Identified") => PipelineStep.DriverIdentification,
        (PipelineStep.VehicleIdentification, "NotInFleet") => PipelineStep.Routing,
        (PipelineStep.DriverIdentification, "Identified") => PipelineStep.Classification,
        (PipelineStep.DriverIdentification, "NoActiveRental") => PipelineStep.Routing,
        (PipelineStep.Classification, "Classified") => PipelineStep.DeadlineCheck,
        (PipelineStep.DeadlineCheck, "WithinDeadline" or "NearDeadline" or "Expired") => PipelineStep.Routing,
        (PipelineStep.Routing, "DriverNomination" or "Billing" or "ManualReview") => null,
        _ => throw new ArgumentException(
            $"No transition for step {result.Step} with outcome '{result.Outcome}'.", nameof(result)),
    };
}
