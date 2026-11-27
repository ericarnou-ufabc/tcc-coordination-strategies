namespace Datagen.Tests;

public sealed class XoshiroReferenceTests
{
    [Fact]
    public void Xoshiro256StarStar_matches_hand_computed_reference_from_state_1_2_3_4()
    {
        // result = rotl(s1 * 5, 7) * 9 -> rotl(10, 7) * 9 = 11520; after one state update s1 = 0 -> 0.
        var random = DeterministicRandom.FromState(1, 2, 3, 4);

        Assert.Equal(11520UL, random.NextUInt64());
        Assert.Equal(0UL, random.NextUInt64());
    }

    [Fact]
    public void All_zero_state_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => DeterministicRandom.FromState(0, 0, 0, 0));
    }
}
