namespace Fines.Application.Steps.Capture;

/// <summary>Step 1. Carries the raw intake so the validation decorator can re-validate it (R2).</summary>
public sealed record CaptureCommand(Guid FineId, FineIntake Intake) : IFineStepCommand;
