using Datagen;

namespace Equivalence.Tests.Harness;

/// <summary>
/// The single v0 equivalence load (docs/tasks/V0.md, Tech Lead decision 2026-11-28), used locally and in CI:
/// <c>datagen generate --seed 20261127 --fines 2000 --no-rental-variant mixed:0.5</c>, other options default.
/// 2 000 because the ADR 0012 item 2 duplicate gap (≥ 1 000 lines) makes a 1 000-fine load with duplicates
/// impossible; <c>mixed:0.5</c> so the no-driver path (3 HTTP calls) is exercised. The measurement campaign keeps
/// the default variant (no-rental).
/// </summary>
public static class V0Load
{
    public const ulong Seed = 20_261_127;

    public const int Fines = 2_000;

    /// <summary>Drain timeout for this load (V0.md contract 5); the actual time is recorded.</summary>
    public static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(240);

    public static GeneratorOptions Options() => new(Seed, Fines) { Variant = NoRentalVariant.Mixed(0.5m) };
}
