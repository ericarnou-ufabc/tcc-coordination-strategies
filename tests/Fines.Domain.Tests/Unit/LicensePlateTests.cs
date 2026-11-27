namespace Fines.Domain.Tests.Unit;

public sealed class LicensePlateTests
{
    [Theory]
    [InlineData("ABC1234", "ABC1234")] // old Brazilian format
    [InlineData("ABC1D23", "ABC1D23")] // Mercosul format
    [InlineData("abc1d23", "ABC1D23")] // uppercased
    [InlineData("  ABC-1234 ", "ABC1234")] // trimmed, hyphen removed
    [InlineData("AB C 1D23", "ABC1D23")] // inner spaces removed
    [InlineData("\tABC1234\r\n", "ABC1234")] // leading/trailing whitespace trimmed
    public void TryParse_accepts_valid_plate_and_normalizes_it(string raw, string expected)
    {
        var parsed = LicensePlate.TryParse(raw, out var plate);

        Assert.True(parsed);
        Assert.Equal(expected, plate.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("AB1234")] // too short
    [InlineData("ABCD1234")] // too long
    [InlineData("AB12345")] // digit in letter position
    [InlineData("ABCD234")] // letter in first digit position
    [InlineData("ABC1DD3")] // letter in tail digit position
    [InlineData("ABC1D2X")] // letter in last position
    [InlineData("ABC_1234")] // underscore is not removed
    [InlineData("ÁBC1234")] // non-ASCII letter
    public void TryParse_rejects_invalid_plate(string? raw)
    {
        var parsed = LicensePlate.TryParse(raw, out var plate);

        Assert.False(parsed);
        Assert.Equal(default, plate);
    }

    [Fact]
    public void Parse_returns_normalized_plate()
    {
        Assert.Equal("ABC1D23", LicensePlate.Parse("abc-1d23").Value);
    }

    [Fact]
    public void Parse_throws_FormatException_for_invalid_plate()
    {
        Assert.Throws<FormatException>(() => LicensePlate.Parse("invalid"));
    }

    [Fact]
    public void Plates_with_same_normalized_value_are_equal()
    {
        Assert.Equal(LicensePlate.Parse("abc-1234"), LicensePlate.Parse("ABC1234"));
        Assert.NotEqual(LicensePlate.Parse("ABC1234"), LicensePlate.Parse("ABC1D23"));
    }

    [Fact]
    public void ToString_returns_normalized_value()
    {
        Assert.Equal("ABC1D23", LicensePlate.Parse("abc 1d23").ToString());
    }
}
