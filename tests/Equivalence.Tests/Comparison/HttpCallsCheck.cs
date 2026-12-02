namespace Equivalence.Tests.Comparison;

/// <summary>Auxiliary service, as counted by its <c>GET /internal/request-counts</c> (V0.md contract 4).</summary>
public enum AuxiliaryService
{
    Vehicle,
    Rental,
    User,
}

/// <summary>Number of fines per path of ADR 0013 §3, from QA's independent datagen classifier.</summary>
public sealed record PathCounts(int Complete, int Duplicate, int NotInFleet, int NoRental, int NoDriver)
{
    public int Total => Complete + Duplicate + NotInFleet + NoRental + NoDriver;
}

/// <summary>
/// HTTP calls to the auxiliary services (V0.md contract 4, ADR 0013 §3). Per path: complete 3 (vehicle, rental,
/// user), Duplicate 0, NotInFleet 1 (vehicle), no rental 2 (vehicle, rental), no driver 3 (vehicle, rental, user).
/// Totals per service must equal the sum over the paths and be identical in E1, E2 and E3.
/// </summary>
public static class HttpCallsCheck
{
    /// <summary>Routes that are not part of the pipeline and are excluded from the totals.</summary>
    private static readonly string[] OperationalRoutes = ["/health", "/internal/request-counts"];

    public static IReadOnlyDictionary<AuxiliaryService, long> Expected(PathCounts paths) => new Dictionary<AuxiliaryService, long>
    {
        [AuxiliaryService.Vehicle] = paths.Complete + paths.NotInFleet + paths.NoRental + paths.NoDriver,
        [AuxiliaryService.Rental] = paths.Complete + paths.NoRental + paths.NoDriver,
        [AuxiliaryService.User] = paths.Complete + paths.NoDriver,
    };

    /// <summary>Sums a service's route counters, excluding health and the counter endpoint itself.</summary>
    public static long PipelineTotal(IReadOnlyDictionary<string, long> routeCounts) =>
        routeCounts
            .Where(kv => !OperationalRoutes.Any(r => kv.Key.StartsWith(r, StringComparison.OrdinalIgnoreCase)))
            .Sum(kv => kv.Value);

    public static IReadOnlyList<Finding> Check(
        PathCounts paths, IReadOnlyDictionary<Strategy, IReadOnlyDictionary<AuxiliaryService, long>> totals)
    {
        var expected = Expected(paths);
        var findings = new List<Finding>();
        foreach (var (strategy, perService) in totals.OrderBy(kv => kv.Key))
        {
            foreach (var (service, want) in expected)
            {
                var got = perService.GetValueOrDefault(service);
                if (got != want)
                {
                    findings.Add(new("HTTP calls (ADR 0013 §3)", 0, $"{strategy} {service} Service: {got} calls, expected {want}"));
                }
            }
        }

        foreach (var service in Enum.GetValues<AuxiliaryService>())
        {
            var values = totals.OrderBy(kv => kv.Key).Select(kv => (kv.Key, kv.Value.GetValueOrDefault(service))).ToList();
            if (values.Select(v => v.Item2).Distinct().Count() > 1)
            {
                findings.Add(new("HTTP calls equal across strategies", 0,
                    $"{service} Service: " + string.Join(" | ", values.Select(v => $"{v.Key}={v.Item2}"))));
            }
        }

        return findings;
    }
}
