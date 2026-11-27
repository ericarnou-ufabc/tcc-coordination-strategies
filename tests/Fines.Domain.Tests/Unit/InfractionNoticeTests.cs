namespace Fines.Domain.Tests.Unit;

public sealed class InfractionNoticeTests
{
    [Fact]
    public void TryCreate_accepts_valid_authority_and_number()
    {
        var created = InfractionNotice.TryCreate("DETRSP", "A123456789", out var notice);

        Assert.True(created);
        Assert.NotNull(notice);
        Assert.Equal("DETRSP", notice.IssuingAuthority);
        Assert.Equal("A123456789", notice.NoticeNumber);
    }

    [Fact]
    public void TryCreate_trims_and_uppercases_both_fields()
    {
        InfractionNotice.TryCreate("  detrsp ", " a12b ", out var notice);

        Assert.NotNull(notice);
        Assert.Equal("DETRSP", notice.IssuingAuthority);
        Assert.Equal("A12B", notice.NoticeNumber);
    }

    [Theory]
    [InlineData("A")] // 1 char
    [InlineData("A123456789")] // 10 chars
    public void TryCreate_accepts_authority_length_within_1_to_10(string authority)
    {
        Assert.True(InfractionNotice.TryCreate(authority, "1", out _));
    }

    [Theory]
    [InlineData("1")] // 1 char
    [InlineData("A1234567890123456789")] // 20 chars
    public void TryCreate_accepts_number_length_within_1_to_20(string number)
    {
        Assert.True(InfractionNotice.TryCreate("DETRSP", number, out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("A1234567890")] // 11 chars
    [InlineData("DET-SP")] // symbol
    [InlineData("DET SP")] // inner space
    [InlineData("DETRÃO")] // non-ASCII letter
    public void TryCreate_rejects_invalid_authority(string? authority)
    {
        var created = InfractionNotice.TryCreate(authority, "A123", out var notice);

        Assert.False(created);
        Assert.Null(notice);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("A12345678901234567890")] // 21 chars
    [InlineData("A-123")] // symbol
    [InlineData("A 123")] // inner space
    public void TryCreate_rejects_invalid_number(string? number)
    {
        var created = InfractionNotice.TryCreate("DETRSP", number, out var notice);

        Assert.False(created);
        Assert.Null(notice);
    }

    [Fact]
    public void Notices_with_same_normalized_key_are_equal()
    {
        InfractionNotice.TryCreate("detrsp", "a1", out var lower);
        InfractionNotice.TryCreate("DETRSP", "A1", out var upper);
        InfractionNotice.TryCreate("DETRSP", "A2", out var other);

        Assert.Equal(upper, lower);
        Assert.NotEqual(upper, other);
    }
}

public sealed class InfractionNoticePartValidationTests
{
    [Theory]
    [InlineData("DETRSP", true)]
    [InlineData(" detrsp ", true)] // normalized like TryCreate
    [InlineData("A1234567890", false)]
    [InlineData("DET-SP", false)]
    [InlineData(null, false)]
    [InlineData(" ", false)]
    public void IsValidIssuingAuthority_follows_TryCreate(string? value, bool expected)
    {
        Assert.Equal(expected, InfractionNotice.IsValidIssuingAuthority(value));
        Assert.Equal(expected, InfractionNotice.TryCreate(value, "A1", out _));
    }

    [Theory]
    [InlineData("A123456", true)]
    [InlineData("a1234567890123456789", true)] // 20 chars
    [InlineData("A12345678901234567890", false)] // 21 chars
    [InlineData("A-1", false)]
    [InlineData(null, false)]
    [InlineData("", false)]
    public void IsValidNoticeNumber_follows_TryCreate(string? value, bool expected)
    {
        Assert.Equal(expected, InfractionNotice.IsValidNoticeNumber(value));
        Assert.Equal(expected, InfractionNotice.TryCreate("DETRSP", value, out _));
    }
}
