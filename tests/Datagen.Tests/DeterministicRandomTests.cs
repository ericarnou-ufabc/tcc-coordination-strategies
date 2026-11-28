namespace Datagen.Tests;

public sealed class DeterministicRandomTests
{
    [Fact]
    public void SplitMix64_matches_the_reference_vector()
    {
        // Reference: Vigna's splitmix64.c with x = 0; first three outputs.
        var state = 0UL;

        Assert.Equal(0xE220A8397B1DCDAFUL, DeterministicRandom.SplitMix64(ref state));
        Assert.Equal(0x6E789E6AA1B965F4UL, DeterministicRandom.SplitMix64(ref state));
        Assert.Equal(0x06C45D188009454FUL, DeterministicRandom.SplitMix64(ref state));
    }

    [Fact]
    public void Same_seed_and_stream_give_the_same_sequence()
    {
        var a = DeterministicRandom.ForStream(42, "fines");
        var b = DeterministicRandom.ForStream(42, "fines");

        Assert.Equal(Take(a, 100), Take(b, 100));
    }

    [Fact]
    public void Different_streams_of_the_same_seed_differ()
    {
        Assert.NotEqual(Take(DeterministicRandom.ForStream(42, "fines"), 10), Take(DeterministicRandom.ForStream(42, "rentals"), 10));
    }

    [Fact]
    public void Different_seeds_differ()
    {
        Assert.NotEqual(Take(DeterministicRandom.ForStream(42, "fines"), 10), Take(DeterministicRandom.ForStream(43, "fines"), 10));
    }

    [Fact]
    public void Stream_derivation_is_pinned()
    {
        // Pins the derivation scheme (FNV-1a of the stream name, SplitMix64 seeding, xoshiro256**):
        // changing it changes every generated file, so it must be a deliberate, recorded change.
        var random = DeterministicRandom.ForStream(1, "pin");

        Assert.Equal(PinnedFirstValue, random.NextUInt64());
    }

    [Fact]
    public void NextInt64_stays_within_bounds_and_hits_both_ends()
    {
        var random = DeterministicRandom.ForStream(7, "range");
        var seen = new HashSet<long>();

        for (var i = 0; i < 10_000; i++)
        {
            var value = random.NextInt64(-2, 3);
            Assert.InRange(value, -2, 2);
            seen.Add(value);
        }

        Assert.Equal([-2, -1, 0, 1, 2], seen.Order());
    }

    [Fact]
    public void NextInt64_rejects_empty_range()
    {
        var random = DeterministicRandom.ForStream(7, "range");

        Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt64(5, 5));
    }

    [Fact]
    public void NextDouble_is_in_unit_interval()
    {
        var random = DeterministicRandom.ForStream(7, "double");

        for (var i = 0; i < 10_000; i++)
        {
            Assert.InRange(random.NextDouble(), 0.0, 0.9999999999999999);
        }
    }

    [Fact]
    public void NextGuid_is_a_version_4_rfc_4122_guid()
    {
        var guid = DeterministicRandom.ForStream(7, "ids").NextGuid();
        var text = guid.ToString("D");

        Assert.Equal('4', text[14]);
        Assert.Contains(text[19], "89ab");
    }

    [Fact]
    public void Shuffle_is_a_deterministic_permutation()
    {
        int[] a = [.. Enumerable.Range(0, 50)];
        int[] b = [.. Enumerable.Range(0, 50)];

        DeterministicRandom.ForStream(9, "shuffle").Shuffle(a);
        DeterministicRandom.ForStream(9, "shuffle").Shuffle(b);

        Assert.Equal(a, b);
        Assert.Equal(Enumerable.Range(0, 50), a.Order());
        Assert.NotEqual(Enumerable.Range(0, 50), a);
    }

    // Characterization value recorded on the first run (2026-11-27); the reference-vector tests
    // (SplitMix64, xoshiro256**) are what prove the algorithm itself.
    private const ulong PinnedFirstValue = 4757802453915304370UL;

    private static ulong[] Take(DeterministicRandom random, int count) =>
        [.. Enumerable.Range(0, count).Select(_ => random.NextUInt64())];
}
