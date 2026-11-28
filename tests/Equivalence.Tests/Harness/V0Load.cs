namespace Equivalence.Tests.Harness;

/// <summary>
/// The single v0 load (docs/tasks/V0.md item 2), used locally and in CI. 2 000 instead of 1 000 because the
/// ADR 0012 item 2 duplicate gap (≥ 1 000 lines) makes a 1 000-fine load with duplicates impossible
/// (proposed by QA on 2026-11-28, pending Tech Lead decision).
/// </summary>
public static class V0Load
{
    public const ulong Seed = 20_261_127;

    public const int Fines = 2_000;
}
