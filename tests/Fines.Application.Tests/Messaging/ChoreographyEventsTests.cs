using Fines.Application.Messaging;
using Fines.Application.Pipeline;

namespace Fines.Application.Tests.Messaging;

/// <summary>
/// E3 chooses the event it publishes from <see cref="StepTransition"/> (ADR 0012 item 5): the next step in
/// sequence → <c>Event.StepNCompleted</c>; a jump to Routing → <c>Event.EarlyTermination</c>; the end → nothing.
/// </summary>
public sealed class ChoreographyEventsTests
{
    public static TheoryData<PipelineStep, string, string?> Table() => new()
    {
        { PipelineStep.Capture, "Registered", "Event.Step1Completed" },
        { PipelineStep.Capture, "Duplicate", "Event.EarlyTermination" },
        { PipelineStep.VehicleIdentification, "Identified", "Event.Step2Completed" },
        { PipelineStep.VehicleIdentification, "NotInFleet", "Event.EarlyTermination" },
        { PipelineStep.DriverIdentification, "Identified", "Event.Step3Completed" },
        { PipelineStep.DriverIdentification, "NoActiveRental", "Event.EarlyTermination" },
        { PipelineStep.Classification, "Classified", "Event.Step4Completed" },
        { PipelineStep.DeadlineCheck, "WithinDeadline", "Event.Step5Completed" },
        { PipelineStep.DeadlineCheck, "NearDeadline", "Event.Step5Completed" },
        { PipelineStep.DeadlineCheck, "Expired", "Event.Step5Completed" },
        { PipelineStep.Routing, "DriverNomination", null },
        { PipelineStep.Routing, "Billing", null },
        { PipelineStep.Routing, "ManualReview", null },
    };

    [Theory]
    [MemberData(nameof(Table))]
    public void Next_event_follows_the_transition_table(PipelineStep step, string outcome, string? expected)
    {
        Assert.Equal(expected, ChoreographyEvents.Next(new StepResult(step, outcome)));
    }

    [Fact]
    public void Unknown_pair_is_rejected_like_the_transition_table()
    {
        Assert.Throws<ArgumentException>(() => ChoreographyEvents.Next(new StepResult(PipelineStep.Capture, "Identified")));
    }
}
