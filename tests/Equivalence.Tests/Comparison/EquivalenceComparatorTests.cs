namespace Equivalence.Tests.Comparison;

/// <summary>
/// The comparator decides whether v0 passes, so it gets a few direct cases: an equivalent load passes, and each
/// criterion reports a planted difference (one negative case per criterion, V0.md process rule).
/// </summary>
public sealed class EquivalenceComparatorTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Equivalent_runs_with_ADR_0013_counts_pass()
    {
        var findings = EquivalenceComparator.Check(Run(Strategy.E1), Run(Strategy.E2), Run(Strategy.E3), expectedFines: 2);

        Assert.Empty(findings);
    }

    [Fact]
    public void Different_routing_and_outcome_in_one_strategy_is_reported()
    {
        var e3 = Run(Strategy.E3, mutate: f => f.Line == 1
            ? f with { Steps = [.. f.Steps.Where(s => s.Step != 6), Step(6, "Billing", 5)] }
            : f);

        var findings = EquivalenceComparator.Check(Run(Strategy.E1), Run(Strategy.E2), e3, 2);

        Assert.Contains(findings, f => f.Criterion == "same final routing" && f.Line == 1);
        Assert.Contains(findings, f => f.Criterion == "same outcome per step" && f.Line == 1);
    }

    [Fact]
    public void Different_set_of_executed_steps_is_reported()
    {
        var e2 = Run(Strategy.E2, mutate: f => f.Line == 2
            ? f with { Steps = [Step(1, "Registered", 0), Step(2, "NotInFleet", 1), Step(6, "ManualReview", 2)], Publications = 6, Deliveries = 6 }
            : f);

        var findings = EquivalenceComparator.Check(Run(Strategy.E1), e2, Run(Strategy.E3), 2);

        Assert.Contains(findings, f => f.Criterion == "same executed steps" && f.Line == 2);
    }

    [Theory]
    [InlineData(Strategy.E1, 1, 0)] // E1 must not publish
    [InlineData(Strategy.E2, 11, 12)] // one publication lost on a complete path
    [InlineData(Strategy.E3, 6, 7)] // one extra delivery
    public void Message_counts_off_ADR_0013_are_reported(Strategy strategy, int publications, int deliveries)
    {
        RunSnapshot Patched(Strategy s) => Run(s, mutate: f => s == strategy && f.Line == 1
            ? f with { Publications = publications, Deliveries = deliveries }
            : f);

        var findings = EquivalenceComparator.Check(Patched(Strategy.E1), Patched(Strategy.E2), Patched(Strategy.E3), 2);

        Assert.Contains(findings, f => f.Criterion.StartsWith("message counts", StringComparison.Ordinal) && f.Line == 1);
    }

    [Fact]
    public void V03_completed_at_different_from_finished_at_6_is_reported()
    {
        var e1 = Run(Strategy.E1, mutate: f => f.Line == 1 ? f with { CompletedAt = f.CompletedAt!.Value.AddTicks(-10) } : f);

        var findings = EquivalenceComparator.Check(e1, Run(Strategy.E2), Run(Strategy.E3), 2);

        Assert.Contains(findings, f => f.Criterion == "V-03 temporal coherence" && f.Line == 1 && f.Detail.Contains("completed_at", StringComparison.Ordinal));
    }

    [Fact]
    public void V03_step_starting_before_previous_step_finished_is_reported()
    {
        var e2 = Run(Strategy.E2, mutate: f => f.Line == 1
            ? f with { Steps = [.. f.Steps.Select(s => s.Step == 3 ? s with { StartedAt = T0.AddSeconds(1) } : s)] }
            : f);

        var findings = EquivalenceComparator.Check(Run(Strategy.E1), e2, Run(Strategy.E3), 2);

        Assert.Contains(findings, f => f.Criterion == "V-03 temporal coherence" && f.Detail.Contains("started_at(3)", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_fine_in_one_run_is_reported()
    {
        var e3 = new RunSnapshot(Strategy.E3, Run(Strategy.E3).Fines.Where(kv => kv.Key != 2).ToDictionary());

        var findings = EquivalenceComparator.Check(Run(Strategy.E1), Run(Strategy.E2), e3, 2);

        Assert.Contains(findings, f => f.Criterion == "completeness" && f.Line == 2);
    }

    /// <summary>Line 1: complete path (DriverNomination). Line 2: Duplicate → Routing. Counts per ADR 0013 §3.</summary>
    private static RunSnapshot Run(Strategy strategy, Func<FineSnapshot, FineSnapshot>? mutate = null)
    {
        FineSnapshot Fine(int line, StepRecord[] steps)
        {
            var (p, d) = EquivalenceComparator.ExpectedMessages(strategy, steps.Length);
            return new(line, Guid.NewGuid(), T0, steps[^1].FinishedAt, steps, p, d);
        }

        var complete = Fine(1, [Step(1, "Registered", 0), Step(2, "Identified", 1), Step(3, "Identified", 2),
            Step(4, "Classified", 3), Step(5, "WithinDeadline", 4), Step(6, "DriverNomination", 5)]);
        var duplicate = Fine(2, [Step(1, "Duplicate", 0), Step(6, "ManualReview", 1)]);
        var fines = new[] { complete, duplicate }.Select(mutate ?? (f => f));
        return new RunSnapshot(strategy, fines.ToDictionary(f => f.Line));
    }

    private static StepRecord Step(int step, string outcome, int slot) =>
        new(step, outcome, T0.AddSeconds((2 * slot) + 1), T0.AddSeconds((2 * slot) + 2));
}
