using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace BuildingBlocks.Web;

/// <summary>
/// In-memory count of requests per route pattern (V0.md, contracts for the equivalence test: HTTP
/// calls per path). Lock-free: one <see cref="Interlocked"/> increment per request.
/// </summary>
public sealed class RequestCounter
{
    private readonly ConcurrentDictionary<string, StrongBox<long>> _counts = new(StringComparer.Ordinal);

    public void Increment(string route) => Interlocked.Increment(ref _counts.GetOrAdd(route, static _ => new StrongBox<long>()).Value);

    /// <summary>Current counts, ordered by route.</summary>
    public SortedDictionary<string, long> Snapshot() =>
        new(_counts.ToDictionary(pair => pair.Key, pair => Interlocked.Read(ref pair.Value.Value), StringComparer.Ordinal), StringComparer.Ordinal);
}
