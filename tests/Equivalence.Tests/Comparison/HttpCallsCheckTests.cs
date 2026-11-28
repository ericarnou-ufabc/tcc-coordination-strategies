namespace Equivalence.Tests.Comparison;

public sealed class HttpCallsCheckTests
{
    // 1 000 fines with the default composition (no-rental variant): 900 complete, 20 duplicate, 30 not in fleet, 50 no rental.
    private static readonly PathCounts Paths = new(Complete: 900, Duplicate: 20, NotInFleet: 30, NoRental: 50, NoDriver: 0);

    [Fact]
    public void Expected_totals_follow_ADR_0013_per_path()
    {
        var expected = HttpCallsCheck.Expected(Paths);

        Assert.Equal(980, expected[AuxiliaryService.Vehicle]); // everything except duplicates
        Assert.Equal(950, expected[AuxiliaryService.Rental]); // complete + no rental
        Assert.Equal(900, expected[AuxiliaryService.User]); // complete only
    }

    [Fact]
    public void Operational_routes_are_excluded_from_pipeline_totals()
    {
        var counts = new Dictionary<string, long> { ["/vehicles"] = 980, ["/health"] = 12, ["/internal/request-counts"] = 1 };

        Assert.Equal(980, HttpCallsCheck.PipelineTotal(counts));
    }

    [Fact]
    public void Matching_totals_pass_and_one_extra_call_in_one_strategy_is_reported_twice()
    {
        var ok = HttpCallsCheck.Expected(Paths);
        var plusOne = new Dictionary<AuxiliaryService, long>(ok) { [AuxiliaryService.User] = ok[AuxiliaryService.User] + 1 };

        Assert.Empty(HttpCallsCheck.Check(Paths, Totals(ok, ok, ok)));

        var findings = HttpCallsCheck.Check(Paths, Totals(ok, plusOne, ok));
        Assert.Contains(findings, f => f.Criterion.StartsWith("HTTP calls (ADR", StringComparison.Ordinal) && f.Detail.Contains("E2 User", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.Criterion == "HTTP calls equal across strategies");
    }

    private static Dictionary<Strategy, IReadOnlyDictionary<AuxiliaryService, long>> Totals(
        IReadOnlyDictionary<AuxiliaryService, long> e1, IReadOnlyDictionary<AuxiliaryService, long> e2, IReadOnlyDictionary<AuxiliaryService, long> e3) =>
        new() { [Strategy.E1] = e1, [Strategy.E2] = e2, [Strategy.E3] = e3 };
}
