using Fines.Application.Pipeline;
using Fines.Domain;

namespace Fines.Application.Tests.Pipeline;

public sealed class StepTransitionTests
{
    /// <summary>ADR 0010, R10, written out independently of the implementation.</summary>
    public static TheoryData<PipelineStep, string, PipelineStep?> TransitionTable() => new()
    {
        { PipelineStep.Capture, "Registered", PipelineStep.VehicleIdentification },
        { PipelineStep.Capture, "Duplicate", PipelineStep.Routing },
        { PipelineStep.VehicleIdentification, "Identified", PipelineStep.DriverIdentification },
        { PipelineStep.VehicleIdentification, "NotInFleet", PipelineStep.Routing },
        { PipelineStep.DriverIdentification, "Identified", PipelineStep.Classification },
        { PipelineStep.DriverIdentification, "NoActiveRental", PipelineStep.Routing },
        { PipelineStep.Classification, "Classified", PipelineStep.DeadlineCheck },
        { PipelineStep.DeadlineCheck, "WithinDeadline", PipelineStep.Routing },
        { PipelineStep.DeadlineCheck, "NearDeadline", PipelineStep.Routing },
        { PipelineStep.DeadlineCheck, "Expired", PipelineStep.Routing },
        { PipelineStep.Routing, "DriverNomination", null },
        { PipelineStep.Routing, "Billing", null },
        { PipelineStep.Routing, "ManualReview", null },
    };

    [Theory]
    [MemberData(nameof(TransitionTable))]
    public void Next_follows_R10(PipelineStep step, string outcome, PipelineStep? expected)
    {
        Assert.Equal(expected, StepTransition.Next(new StepResult(step, outcome)));
    }

    [Fact]
    public void Table_covers_every_outcome_of_every_step()
    {
        var outcomesPerStep = new Dictionary<PipelineStep, string[]>
        {
            [PipelineStep.Capture] = Enum.GetNames<CaptureOutcome>(),
            [PipelineStep.VehicleIdentification] = Enum.GetNames<VehicleIdentificationOutcome>(),
            [PipelineStep.DriverIdentification] = Enum.GetNames<DriverIdentificationOutcome>(),
            [PipelineStep.Classification] = Enum.GetNames<ClassificationOutcome>(),
            [PipelineStep.DeadlineCheck] = Enum.GetNames<DeadlineCheckOutcome>(),
            [PipelineStep.Routing] = Enum.GetNames<RoutingDecision>(),
        };
        var expected = outcomesPerStep.SelectMany(pair => pair.Value.Select(outcome => (pair.Key, outcome))).Order();
        var tested = TransitionTable().Select(row => (row.Data.Item1, row.Data.Item2)).Order();

        Assert.Equal(expected, tested);
    }

    [Fact]
    public void Next_works_on_results_built_with_From()
    {
        Assert.Equal(
            PipelineStep.Routing,
            StepTransition.Next(StepResult.From(PipelineStep.Capture, CaptureOutcome.Duplicate)));
    }

    [Theory]
    [InlineData(PipelineStep.Capture, "Identified")] // outcome of another step
    [InlineData(PipelineStep.Routing, "Expired")]
    [InlineData(PipelineStep.Classification, "classified")] // outcome names are case-sensitive
    [InlineData(PipelineStep.DeadlineCheck, "")]
    [InlineData((PipelineStep)7, "Registered")] // undefined step
    public void Next_rejects_unknown_step_outcome_pair(PipelineStep step, string outcome)
    {
        Assert.Throws<ArgumentException>(() => StepTransition.Next(new StepResult(step, outcome)));
    }

    [Fact]
    public void Next_rejects_default_result()
    {
        Assert.Throws<ArgumentException>(() => StepTransition.Next(default));
    }
}
