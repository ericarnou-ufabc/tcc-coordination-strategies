using Datagen.AcceptanceTests.Support;

namespace Datagen.AcceptanceTests;

/// <summary>
/// M2-QA-04 composition: the class of every fine, recomputed from the raw files by <see cref="FineClassifier"/>,
/// matches the manifest counts and the requested shares; every generation margin of ADR 0012/0014 holds.
/// </summary>
public sealed class CompositionTests
{
    private static readonly GeneratorOptions DefaultOptions = GeneratedRuns.Default();

    [Fact]
    public void Default_composition_has_the_exact_counts_of_SENIOR_DEVELOPER_section_7()
    {
        var (_, manifest) = GeneratedRuns.Get(DefaultOptions);

        // 10 000 × {0.85, 0.05, 0.05, 0.03, 0.02, 0.00}: exact integers, so no rounding is involved.
        Assert.Equal(8_500, manifest.Counts.GetValueOrDefault(FineClass.WithinDeadline));
        Assert.Equal(500, manifest.Counts.GetValueOrDefault(FineClass.NearDeadline));
        Assert.Equal(500, manifest.Counts.GetValueOrDefault(FineClass.NoRental));
        Assert.Equal(300, manifest.Counts.GetValueOrDefault(FineClass.NotInFleet));
        Assert.Equal(200, manifest.Counts.GetValueOrDefault(FineClass.Duplicate));
        Assert.Equal(0, manifest.Counts.GetValueOrDefault(FineClass.Expired));
        Assert.Equal(0, manifest.Counts.GetValueOrDefault(FineClass.NoDriver)); // default variant: no-rental
    }

    [Fact]
    public void Class_recomputed_from_the_files_matches_the_manifest_for_every_class()
    {
        var (dir, manifest) = GeneratedRuns.Get(DefaultOptions);
        var classified = Classify(dir);

        foreach (var cls in Enum.GetValues<FineClass>())
        {
            Assert.True(
                manifest.Counts.GetValueOrDefault(cls) == classified.Count(f => f.Class == cls),
                $"{cls}: manifest {manifest.Counts.GetValueOrDefault(cls)}, recomputed {classified.Count(f => f.Class == cls)}");
        }
    }

    [Fact]
    public void Every_generation_guarantee_holds_for_every_fine()
    {
        // Duplicate gap ≥ 1 000 (ADR 0012 item 2, T-01); ≥ 1 h from every R6 boundary and from every rental
        // boundary for no-rental fines (M2.md); at most one active rental (ADR 0014).
        var (dir, _) = GeneratedRuns.Get(DefaultOptions);
        var problems = Classify(dir).Where(f => f.Problem is not null).Take(20).ToList();

        Assert.True(problems.Count == 0, string.Join("\n", problems.Select(p => $"line {p.Index + 1}: {p.Problem}")));
    }

    [Fact]
    public void At_least_half_of_the_duplicates_are_spelled_differently_from_their_original()
    {
        var (dir, _) = GeneratedRuns.Get(DefaultOptions);
        var fines = GeneratedDataset.Load(dir).Fines;
        var firstRaw = new Dictionary<Fines.Domain.InfractionNotice, (string?, string?)>();
        int duplicates = 0, respelled = 0;

        foreach (var f in fines)
        {
            Fines.Domain.InfractionNotice.TryCreate(f.IssuingAuthority, f.NoticeNumber, out var key);
            if (firstRaw.TryGetValue(key!, out var raw))
            {
                duplicates++;
                respelled += raw != (f.IssuingAuthority, f.NoticeNumber) ? 1 : 0;
            }
            else
            {
                firstRaw[key!] = (f.IssuingAuthority, f.NoticeNumber);
            }
        }

        Assert.True(duplicates > 0);
        Assert.True(respelled * 2 >= duplicates, $"{respelled} of {duplicates} duplicates respelled");
    }

    [Theory]
    [InlineData(9_999)]
    [InlineData(1_237)]
    public void Largest_remainder_counts_sum_to_the_total_and_stay_within_one_of_the_quota(int total)
    {
        var options = new GeneratorOptions(GeneratedRuns.Seed, total);
        var (_, manifest) = GeneratedRuns.Get(options);
        var shares = new Dictionary<FineClass, decimal>
        {
            [FineClass.WithinDeadline] = 0.85m,
            [FineClass.NearDeadline] = 0.05m,
            [FineClass.NoRental] = 0.05m,
            [FineClass.NotInFleet] = 0.03m,
            [FineClass.Duplicate] = 0.02m,
            [FineClass.Expired] = 0.00m,
        };

        Assert.Equal(total, manifest.Counts.Values.Sum());
        foreach (var (cls, share) in shares)
        {
            var quota = total * share;
            var count = manifest.Counts.GetValueOrDefault(cls);
            Assert.True(Math.Abs(count - quota) < 1m, $"{cls}: count {count}, quota {quota}");
        }
    }

    private static IReadOnlyList<ClassifiedFine> Classify(string dir) =>
        FineClassifier.Classify(GeneratedDataset.Load(dir), nominationPeriodDays: 30, nearDeadlineDays: 5);
}
