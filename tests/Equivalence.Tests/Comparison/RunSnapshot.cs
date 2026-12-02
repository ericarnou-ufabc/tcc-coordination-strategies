namespace Equivalence.Tests.Comparison;

/// <summary>Coordination strategy of a run (TECH_LEAD.md §1).</summary>
public enum Strategy
{
    E1,
    E2,
    E3,
}

/// <summary>One row of <c>processing_history</c> (SENIOR_DEVELOPER.md §4.3).</summary>
public sealed record StepRecord(int Step, string? Outcome, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt);

/// <summary>
/// Everything recorded for one fine after a drained run. <paramref name="Line"/> is the 1-based line of
/// <c>fines.jsonl</c>; it is the only key that is stable across runs (fine ids are assigned by /intake).
/// </summary>
public sealed record FineSnapshot(
    int Line,
    Guid FineId,
    DateTimeOffset? ReceivedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<StepRecord> Steps,
    int Publications,
    int Deliveries)
{
    /// <summary>Executed steps in step order, e.g. "1,2,6".</summary>
    public string ExecutedSteps => string.Join(',', Steps.OrderBy(s => s.Step).Select(s => s.Step));

    /// <summary>Outcome of every executed step, e.g. "1:Registered 2:NotInFleet 6:ManualReview".</summary>
    public string Outcomes => string.Join(' ', Steps.OrderBy(s => s.Step).Select(s => $"{s.Step}:{s.Outcome}"));

    /// <summary>Final routing = outcome of Step 6 (Routing), or null if Step 6 did not run.</summary>
    public string? Routing => Steps.FirstOrDefault(s => s.Step == 6)?.Outcome;
}

/// <summary>A drained run of one strategy over one load, keyed by line of <c>fines.jsonl</c>.</summary>
public sealed record RunSnapshot(Strategy Strategy, IReadOnlyDictionary<int, FineSnapshot> Fines);
