using Fines.Application.Pipeline;
using Fines.Domain;

namespace Fines.Application.Tests.Pipeline;

public sealed class StepResultTests
{
    [Fact]
    public void From_uses_enum_member_name_as_outcome()
    {
        var result = StepResult.From(PipelineStep.DeadlineCheck, DeadlineCheckOutcome.NearDeadline);

        Assert.Equal(PipelineStep.DeadlineCheck, result.Step);
        Assert.Equal("NearDeadline", result.Outcome);
    }

    [Fact]
    public void From_accepts_the_outcome_enum_of_each_step()
    {
        Assert.Equal("Registered", StepResult.From(PipelineStep.Capture, CaptureOutcome.Registered).Outcome);
        Assert.Equal("NotInFleet", StepResult.From(PipelineStep.VehicleIdentification, VehicleIdentificationOutcome.NotInFleet).Outcome);
        Assert.Equal("NoActiveRental", StepResult.From(PipelineStep.DriverIdentification, DriverIdentificationOutcome.NoActiveRental).Outcome);
        Assert.Equal("Classified", StepResult.From(PipelineStep.Classification, ClassificationOutcome.Classified).Outcome);
        Assert.Equal("Expired", StepResult.From(PipelineStep.DeadlineCheck, DeadlineCheckOutcome.Expired).Outcome);
        Assert.Equal("Billing", StepResult.From(PipelineStep.Routing, RoutingDecision.Billing).Outcome);
    }

    [Fact]
    public void From_rejects_outcome_enum_of_another_step()
    {
        Assert.Throws<ArgumentException>(() => StepResult.From(PipelineStep.Capture, VehicleIdentificationOutcome.Identified));
        Assert.Throws<ArgumentException>(() => StepResult.From(PipelineStep.Routing, DeadlineCheckOutcome.Expired));
    }

    [Fact]
    public void From_rejects_enum_that_is_not_a_step_outcome()
    {
        Assert.Throws<ArgumentException>(() => StepResult.From(PipelineStep.Classification, Severity.Light));
    }

    [Fact]
    public void From_rejects_undefined_outcome_value()
    {
        Assert.Throws<ArgumentException>(() => StepResult.From(PipelineStep.Capture, (CaptureOutcome)99));
    }

    [Fact]
    public void From_rejects_undefined_step()
    {
        Assert.Throws<ArgumentException>(() => StepResult.From((PipelineStep)7, CaptureOutcome.Registered));
    }

    [Fact]
    public void Pipeline_steps_are_numbered_1_to_6()
    {
        Assert.Equal(
            [1, 2, 3, 4, 5, 6],
            Enum.GetValues<PipelineStep>().Select(step => (int)step));
    }
}
