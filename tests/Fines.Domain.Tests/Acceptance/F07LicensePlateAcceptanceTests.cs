namespace Fines.Domain.Tests.Acceptance;

/// <summary>
/// F-07 (QA.md 4.1), license-plate part: ADR 0010 R3. Normalize by trim (all whitespace at the ends), uppercase,
/// removal of '-' and ' '; then the 7-char old (ABC1234) or Mercosul (ABC1D23) format.
/// Payload-level rules of F-07 (required fields, instant ordering) belong to FineIntakeValidator (M1-QA-04).
/// </summary>
public sealed class F07LicensePlateAcceptanceTests
{
    [Theory]
    [InlineData("ABC1234", "ABC1234")] // old format
    [InlineData("ABC1D23", "ABC1D23")] // Mercosul
    [InlineData("abc1d23", "ABC1D23")] // uppercase
    [InlineData("ABC-1234", "ABC1234")] // hyphen removed
    [InlineData(" ABC 1D23 ", "ABC1D23")] // spaces removed
    [InlineData("\tABC1234\r\n", "ABC1234")] // ADR 0010 clarification: Trim covers tab, CR, LF
    [InlineData("ABC1A00", "ABC1A00")] // Mercosul letter in 5th position, zeros elsewhere
    [InlineData("ZZZ9Z99", "ZZZ9Z99")] // upper bounds of each class
    public void F07_valid_plate_is_accepted_in_normalized_form(string raw, string expected)
    {
        Assert.True(LicensePlate.TryParse(raw, out var plate));
        Assert.Equal(expected, plate.Value);
        Assert.Equal(expected, LicensePlate.Parse(raw).Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("AB1234")] // 6 chars
    [InlineData("ABCD1234")] // 8 chars
    [InlineData("ABC12345")] // 8 chars, digits
    [InlineData("1BC1234")] // must start with 3 letters
    [InlineData("ABCD234")] // 4th position must be a digit
    [InlineData("ABC1DD3")] // 6th position must be a digit
    [InlineData("ABC1D2D")] // 7th position must be a digit
    [InlineData("ABÇ1234")] // non-ASCII letter
    [InlineData("ıBC1234")] // dotless i: uppercasing must not fold it into 'I' (InvariantGlobalization)
    [InlineData("ſBC1234")] // long s: must not fold into 'S'
    [InlineData("0131BC1234")] // dotless i: uppercasing must not fold it into 'I' (InvariantGlobalization)
    [InlineData("017FBC1234")] // long s: must not fold into 'S'
    [InlineData("ABC_1234")] // only '-' and ' ' are removed
    [InlineData("ABC.1234")]
    [InlineData("ABC\t1234")] // inner tab is not trimmed
    [InlineData("ABC\n1234")] // inner newline is not trimmed
    public void F07_malformed_plate_is_rejected(string raw)
    {
        Assert.False(LicensePlate.TryParse(raw, out var plate));
        Assert.Equal(default, plate);
        Assert.Throws<FormatException>(() => LicensePlate.Parse(raw));
    }

    [Fact]
    public void F07_null_plate_is_rejected()
    {
        Assert.False(LicensePlate.TryParse(null, out var plate));
        Assert.Equal(default, plate);
    }

    [Fact]
    public void F07_plates_that_normalize_to_the_same_value_are_equal()
    {
        // Equality on the normalized form is what makes Step 2 lookups identical for any spelling (R3).
        Assert.Equal(LicensePlate.Parse("ABC1234"), LicensePlate.Parse(" abc-1234\n"));
        Assert.NotEqual(LicensePlate.Parse("ABC1234"), LicensePlate.Parse("ABC1D34"));
    }
}
