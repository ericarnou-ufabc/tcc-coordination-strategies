using Fines.Domain;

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
        (PipelineStep.Capture, nameof(CaptureOutcome.Registered)) => PipelineStep.VehicleIdentification,
        (PipelineStep.Capture, nameof(CaptureOutcome.Duplicate)) => PipelineStep.Routing,
        (PipelineStep.VehicleIdentification, nameof(VehicleIdentificationOutcome.Identified)) => PipelineStep.DriverIdentification,
        (PipelineStep.VehicleIdentification, nameof(VehicleIdentificationOutcome.NotInFleet)) => PipelineStep.Routing,
        (PipelineStep.DriverIdentification, nameof(DriverIdentificationOutcome.Identified)) => PipelineStep.Classification,
        (PipelineStep.DriverIdentification, nameof(DriverIdentificationOutcome.NoActiveRental)) => PipelineStep.Routing,
        (PipelineStep.Classification, nameof(ClassificationOutcome.Classified)) => PipelineStep.DeadlineCheck,
        (PipelineStep.DeadlineCheck,
            nameof(DeadlineCheckOutcome.WithinDeadline)
            or nameof(DeadlineCheckOutcome.NearDeadline)
            or nameof(DeadlineCheckOutcome.Expired)) => PipelineStep.Routing,
        (PipelineStep.Routing,
            nameof(RoutingDecision.DriverNomination)
            or nameof(RoutingDecision.Billing)
            or nameof(RoutingDecision.ManualReview)) => null,
        _ => throw new ArgumentException(
            $"No transition for step {result.Step} with outcome '{result.Outcome}'.", nameof(result)),
    };
}
