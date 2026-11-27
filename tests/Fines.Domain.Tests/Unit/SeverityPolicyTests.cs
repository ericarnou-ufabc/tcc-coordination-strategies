namespace Fines.Domain.Tests.Unit;

public sealed class SeverityPolicyTests
{
    [Theory]
    [InlineData(Severity.Light, 3)]
    [InlineData(Severity.Medium, 4)]
    [InlineData(Severity.Serious, 5)]
    [InlineData(Severity.VerySerious, 7)]
    public void PointsFor_follows_CTB_table(Severity severity, int expected)
    {
        Assert.Equal(expected, SeverityPolicy.PointsFor(severity));
    }

    [Theory]
    [InlineData(Severity.Light, "88.38")]
    [InlineData(Severity.Medium, "130.16")]
    [InlineData(Severity.Serious, "195.23")]
    [InlineData(Severity.VerySerious, "293.47")]
    public void BaseAmountFor_follows_CTB_table(Severity severity, string expected)
    {
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), SeverityPolicy.BaseAmountFor(severity));
    }

    [Fact]
    public void PointsFor_rejects_undefined_severity()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SeverityPolicy.PointsFor((Severity)99));
    }

    [Fact]
    public void BaseAmountFor_rejects_undefined_severity()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SeverityPolicy.BaseAmountFor((Severity)99));
    }
}
