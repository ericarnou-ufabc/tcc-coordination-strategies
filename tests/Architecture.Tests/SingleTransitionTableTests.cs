using Architecture.Tests.Rules;
using Architecture.Tests.SelfTests;
using Architecture.Tests.Support;

namespace Architecture.Tests;

/// <summary>ADR 0012 item 3: one transition table. Real repository plus the controls of the rule.</summary>
public sealed class SingleTransitionTableTests
{
    private const string TransitionTable = """
        namespace Fines.Application.Pipeline;
        public static class StepTransition
        {
            public static PipelineStep? Next(StepResult r) => (r.Step, r.Outcome) switch
            {
                (PipelineStep.Capture, nameof(CaptureOutcome.Duplicate)) => PipelineStep.Routing,
                _ => null,
            };
        }
        """;

    [Fact]
    public void Only_StepTransition_maps_outcomes_to_steps_in_the_repository() =>
        RuleAssert.NoViolations("ADR-0012-3", SingleTransitionTableRules.OnlyStepTransitionMapsOutcomesToSteps(RepoLayout.Discover()));

    [Fact]
    public void A_second_transition_table_is_detected()
    {
        using var repo = FakeRepo.Clean();
        repo.Write("src/FineService/Fines.Application/Pipeline/StepTransition.cs", TransitionTable);
        repo.Write(
            "src/FineService/Fines.Infrastructure/Coordination/Shortcut.cs",
            """var next = result.Outcome == nameof(CaptureOutcome.Duplicate) ? PipelineStep.Routing : PipelineStep.VehicleIdentification;""");

        var violations = SingleTransitionTableRules.OnlyStepTransitionMapsOutcomesToSteps(repo.Layout).ToList();

        var violation = Assert.Single(violations);
        Assert.Contains("Shortcut.cs", violation.File, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_transition_table_fails_instead_of_passing_vacuously()
    {
        using var repo = FakeRepo.Clean();

        Assert.NotEmpty(SingleTransitionTableRules.OnlyStepTransitionMapsOutcomesToSteps(repo.Layout));
    }
}
