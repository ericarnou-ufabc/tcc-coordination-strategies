namespace Fines.Domain.Tests.Acceptance;

/// <summary>
/// F-07 (QA.md 4.1), notice-identity part: ADR 0010 R1. After trim and uppercase, issuing authority is 1–10 and
/// notice number 1–20 chars of [A-Z0-9]. The pair is the duplicate key of R4, so normalization must make
/// differently-spelled copies of the same notice equal (F-04 depends on it).
/// </summary>
public sealed class F07InfractionNoticeAcceptanceTests
{
    private const string TenChars = "ABCDEFGHIJ";
    private const string TwentyChars = "A1B2C3D4E5F6G7H8I9J0";

    [Theory]
    [InlineData("DETRSP", "A123456789", "DETRSP", "A123456789")]
    [InlineData(" detrsp ", "\ta12b\r\n", "DETRSP", "A12B")]
    [InlineData("A", "1", "A", "1")] // minimum lengths
    [InlineData(TenChars, TwentyChars, TenChars, TwentyChars)] // maximum lengths
    public void F07_valid_notice_is_accepted_in_normalized_form(
        string authority, string number, string expectedAuthority, string expectedNumber)
    {
        Assert.True(InfractionNotice.TryCreate(authority, number, out var notice));
        Assert.Equal(expectedAuthority, notice.IssuingAuthority);
        Assert.Equal(expectedNumber, notice.NoticeNumber);
    }

    [Theory]
    [InlineData(null, "A1")]
    [InlineData("DETRSP", null)]
    [InlineData("", "A1")]
    [InlineData("DETRSP", "")]
    [InlineData("   ", "A1")]
    [InlineData("DETRSP", " \t ")]
    [InlineData(TenChars + "K", "A1")] // authority 11 chars
    [InlineData("DETRSP", TwentyChars + "K")] // number 21 chars
    [InlineData("DET-SP", "A1")] // hyphen is not removed here (unlike plates)
    [InlineData("DETRSP", "A 1")] // inner space
    [InlineData("DETRSP", "A1/2026")]
    [InlineData("DÉTRSP", "A1")] // non-ASCII letter
    [InlineData("DETRı", "A1")] // dotless i must not fold into 'I'
    [InlineData("DETR0131", "A1")] // dotless i must not fold into 'I'
    public void F07_malformed_notice_is_rejected(string? authority, string? number)
    {
        Assert.False(InfractionNotice.TryCreate(authority, number, out var notice));
        Assert.Null(notice);
    }

    [Fact]
    public void F04_key_differently_spelled_copies_of_a_notice_are_equal()
    {
        InfractionNotice.TryCreate("DETRSP", "A123", out var original);
        InfractionNotice.TryCreate(" detrsp", "a123\n", out var copy);
        InfractionNotice.TryCreate("DETRSP", "A124", out var other);
        InfractionNotice.TryCreate("DETRJ", "A123", out var otherAuthority);

        Assert.Equal(original, copy);
        Assert.NotEqual(original, other);
        Assert.NotEqual(original, otherAuthority);
    }
}
