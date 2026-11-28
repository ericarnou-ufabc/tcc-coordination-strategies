namespace Equivalence.Tests.Comparison;

/// <summary>A violated v0 criterion for one fine (or one run when <see cref="Line"/> is 0).</summary>
public sealed record Finding(string Criterion, int Line, string Detail)
{
    public override string ToString() => Line == 0 ? $"[{Criterion}] {Detail}" : $"[{Criterion}] line {Line}: {Detail}";
}

/// <summary>
/// v0 acceptance (docs/tasks/V0.md items 2 and 3) over three drained runs of the same load:
/// equivalence of outcomes, routing and executed steps (ADR 0012 item 6); per-fine message counts against
/// ADR 0013 §3; V-03 temporal coherence with <c>completed_at = finished_at(6)</c> (ADR 0013 §1).
/// </summary>
public static class EquivalenceComparator
{
    /// <summary>Runs every check. An empty result means the load passed.</summary>
    public static IReadOnlyList<Finding> Check(RunSnapshot e1, RunSnapshot e2, RunSnapshot e3, int expectedFines)
    {
        var runs = new[] { e1, e2, e3 };
        var findings = new List<Finding>();

        foreach (var run in runs)
        {
            if (run.Fines.Count != expectedFines)
            {
                findings.Add(new("completeness", 0, $"{run.Strategy}: {run.Fines.Count} fines recorded, expected {expectedFines}"));
            }
        }

        var lines = runs.SelectMany(r => r.Fines.Keys).Distinct().Order();
        foreach (var line in lines)
        {
            var fines = runs.Select(r => (r.Strategy, Fine: r.Fines.GetValueOrDefault(line))).ToList();
            var missing = fines.Where(f => f.Fine is null).Select(f => f.Strategy).ToList();
            if (missing.Count > 0)
            {
                findings.Add(new("completeness", line, $"missing in {string.Join(", ", missing)}"));
                continue;
            }

            Compare(findings, "same executed steps", line, fines, f => f.ExecutedSteps);
            Compare(findings, "same outcome per step", line, fines, f => f.Outcomes);
            Compare(findings, "same final routing", line, fines, f => f.Routing ?? "(none)");

            foreach (var (strategy, fine) in fines)
            {
                CheckMessageCounts(findings, strategy, fine!);
                CheckTemporal(findings, strategy, fine!);
            }
        }

        return findings;
    }

    /// <summary>ADR 0013 §3: E1 = 0; E2 = 2 publications and 2 deliveries per executed step; E3 = 1 and 1.</summary>
    public static (int Publications, int Deliveries) ExpectedMessages(Strategy strategy, int executedSteps) => strategy switch
    {
        Strategy.E1 => (0, 0),
        Strategy.E2 => (2 * executedSteps, 2 * executedSteps),
        Strategy.E3 => (executedSteps, executedSteps),
        _ => throw new ArgumentOutOfRangeException(nameof(strategy)),
    };

    private static void Compare(
        List<Finding> findings, string criterion, int line,
        IReadOnlyList<(Strategy Strategy, FineSnapshot? Fine)> fines, Func<FineSnapshot, string> value)
    {
        var values = fines.Select(f => (f.Strategy, Value: value(f.Fine!))).ToList();
        if (values.Select(v => v.Value).Distinct(StringComparer.Ordinal).Count() > 1)
        {
            findings.Add(new(criterion, line, string.Join(" | ", values.Select(v => $"{v.Strategy}={v.Value}"))));
        }
    }

    private static void CheckMessageCounts(List<Finding> findings, Strategy strategy, FineSnapshot fine)
    {
        var (publications, deliveries) = ExpectedMessages(strategy, fine.Steps.Count);
        if (fine.Publications != publications || fine.Deliveries != deliveries)
        {
            findings.Add(new("message counts (ADR 0013 §3)", fine.Line,
                $"{strategy}, {fine.Steps.Count} steps: publications {fine.Publications}/{publications}, " +
                $"deliveries {fine.Deliveries}/{deliveries} (actual/expected)"));
        }
    }

    /// <summary>
    /// V-03: received_at ≤ started_at(first) ≤ finished_at(first) ≤ started_at(next) ≤ … ≤ finished_at(last)
    /// = completed_at, with no NULL. Equality is allowed between consecutive instants (clock_timestamp() is
    /// microsecond-resolution and monotonic per connection, but two connections may record the same value).
    /// </summary>
    private static void CheckTemporal(List<Finding> findings, Strategy strategy, FineSnapshot fine)
    {
        const string criterion = "V-03 temporal coherence";
        var steps = fine.Steps.OrderBy(s => s.Step).ToList();
        if (fine.ReceivedAt is null || fine.CompletedAt is null || steps.Count == 0
            || steps.Any(s => s.StartedAt is null || s.FinishedAt is null || s.Outcome is null))
        {
            findings.Add(new(criterion, fine.Line, $"{strategy}: NULL instant or outcome"));
            return;
        }

        var previous = fine.ReceivedAt.Value;
        var previousLabel = "received_at";
        foreach (var s in steps)
        {
            if (s.StartedAt!.Value < previous)
            {
                findings.Add(new(criterion, fine.Line, $"{strategy}: started_at({s.Step}) < {previousLabel}"));
            }

            if (s.FinishedAt!.Value < s.StartedAt.Value)
            {
                findings.Add(new(criterion, fine.Line, $"{strategy}: finished_at({s.Step}) < started_at({s.Step})"));
            }

            previous = s.FinishedAt.Value;
            previousLabel = $"finished_at({s.Step})";
        }

        if (steps[^1].Step != 6)
        {
            findings.Add(new(criterion, fine.Line, $"{strategy}: last executed step is {steps[^1].Step}, not 6 (Routing)"));
        }

        if (fine.CompletedAt.Value != previous)
        {
            findings.Add(new(criterion, fine.Line, $"{strategy}: completed_at != {previousLabel} (ADR 0013 §1)"));
        }
    }
}
