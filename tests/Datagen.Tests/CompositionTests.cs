namespace Datagen.Tests;

public sealed class CompositionTests
{
    [Fact]
    public void Default_shares_follow_the_specification()
    {
        var shares = FineComposition.Default;

        Assert.Equal(0.85m, shares.WithinDeadline);
        Assert.Equal(0.05m, shares.NearDeadline);
        Assert.Equal(0.05m, shares.NoRental);
        Assert.Equal(0.03m, shares.NotInFleet);
        Assert.Equal(0.02m, shares.Duplicate);
        Assert.Equal(0.00m, shares.Expired);
    }

    [Fact]
    public void Exact_multiples_give_exact_counts()
    {
        var counts = FineComposition.Default.Allocate(1000, NoRentalVariant.NoRental);

        Assert.Equal(850, counts[FineClass.WithinDeadline]);
        Assert.Equal(50, counts[FineClass.NearDeadline]);
        Assert.Equal(50, counts[FineClass.NoRental]);
        Assert.Equal(0, counts[FineClass.NoDriver]);
        Assert.Equal(30, counts[FineClass.NotInFleet]);
        Assert.Equal(20, counts[FineClass.Duplicate]);
        Assert.Equal(0, counts[FineClass.Expired]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(33)]
    [InlineData(1001)]
    [InlineData(123_457)]
    public void Counts_always_sum_to_the_total(int total)
    {
        var counts = FineComposition.Default.Allocate(total, NoRentalVariant.NoRental);

        Assert.Equal(total, counts.Values.Sum());
    }

    [Fact]
    public void Largest_remainder_gives_leftovers_to_the_largest_fractions_then_class_order()
    {
        // 7 fines: exact quotas 5.95, 0.35, 0.35, 0.21, 0.14, 0 -> floors 5,0,0,0,0,0 (5 assigned).
        // Remainders 0.95, 0.35, 0.35, 0.21, 0.14: the 2 leftovers go to Within (0.95) and to the
        // first of the tied 0.35 in class order (NearDeadline before NoRental).
        var counts = FineComposition.Default.Allocate(7, NoRentalVariant.NoRental);

        Assert.Equal(6, counts[FineClass.WithinDeadline]);
        Assert.Equal(1, counts[FineClass.NearDeadline]);
        Assert.Equal(0, counts[FineClass.NoRental]);
    }

    [Fact]
    public void No_driver_variant_moves_the_whole_no_rental_share()
    {
        var counts = FineComposition.Default.Allocate(1000, NoRentalVariant.NoDriver);

        Assert.Equal(0, counts[FineClass.NoRental]);
        Assert.Equal(50, counts[FineClass.NoDriver]);
    }

    [Fact]
    public void Mixed_variant_splits_the_no_rental_share()
    {
        var counts = FineComposition.Default.Allocate(1000, NoRentalVariant.Mixed(0.3m));

        Assert.Equal(35, counts[FineClass.NoRental]);
        Assert.Equal(15, counts[FineClass.NoDriver]);
    }

    [Fact]
    public void Expired_share_is_honored()
    {
        var shares = FineComposition.Default with { WithinDeadline = 0.80m, Expired = 0.05m };

        Assert.Equal(50, shares.Allocate(1000, NoRentalVariant.NoRental)[FineClass.Expired]);
    }

    [Fact]
    public void Shares_must_sum_to_one()
    {
        var shares = FineComposition.Default with { WithinDeadline = 0.90m };

        Assert.Throws<ArgumentException>(() => shares.Validate());
    }

    [Fact]
    public void Negative_share_is_rejected()
    {
        var shares = FineComposition.Default with { WithinDeadline = 0.87m, Duplicate = -0.02m, NotInFleet = 0.05m };

        Assert.Throws<ArgumentException>(() => shares.Validate());
    }

    [Theory]
    [InlineData("no-rental", 0)]
    [InlineData("no-driver", 1)]
    [InlineData("mixed:0.25", 0.25)]
    public void Variant_parses_from_cli_text(string text, decimal expectedNoDriverShare)
    {
        Assert.Equal(expectedNoDriverShare, NoRentalVariant.Parse(text).NoDriverShare);
    }

    [Theory]
    [InlineData("")]
    [InlineData("mixed")]
    [InlineData("mixed:1.5")]
    [InlineData("mixed:-0.1")]
    [InlineData("other")]
    public void Invalid_variant_is_rejected(string text)
    {
        Assert.Throws<FormatException>(() => NoRentalVariant.Parse(text));
    }

    [Fact]
    public void Variant_text_round_trips()
    {
        Assert.Equal("no-rental", NoRentalVariant.NoRental.ToString());
        Assert.Equal("no-driver", NoRentalVariant.NoDriver.ToString());
        Assert.Equal("mixed:0.25", NoRentalVariant.Mixed(0.25m).ToString());
    }
}
