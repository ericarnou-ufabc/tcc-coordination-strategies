using System.Globalization;

namespace Fines.Domain.Tests.Acceptance;

/// <summary>
/// F-09 (QA.md 4.1): severity, points and amount for every infraction category (ADR 0010 R5).
/// The oracle is independent of the code under test: values are copied from the R5 table and every
/// base × multiplier product was computed by hand, so a wrong entry in SeverityPolicy cannot also fix the expectation.
/// </summary>
public sealed class F09ClassificationAcceptanceTests
{
    [Theory]
    // severity, multiplier, expected points, expected amount (BRL)
    [InlineData(Severity.Light, 1, 3, "88.38")]
    [InlineData(Severity.Light, 2, 3, "176.76")]
    [InlineData(Severity.Light, 3, 3, "265.14")]
    [InlineData(Severity.Light, 5, 3, "441.90")]
    [InlineData(Severity.Light, 10, 3, "883.80")]
    [InlineData(Severity.Light, 20, 3, "1767.60")]
    [InlineData(Severity.Medium, 1, 4, "130.16")]
    [InlineData(Severity.Medium, 2, 4, "260.32")]
    [InlineData(Severity.Medium, 3, 4, "390.48")]
    [InlineData(Severity.Medium, 5, 4, "650.80")]
    [InlineData(Severity.Medium, 10, 4, "1301.60")]
    [InlineData(Severity.Medium, 20, 4, "2603.20")]
    [InlineData(Severity.Serious, 1, 5, "195.23")]
    [InlineData(Severity.Serious, 2, 5, "390.46")]
    [InlineData(Severity.Serious, 3, 5, "585.69")]
    [InlineData(Severity.Serious, 5, 5, "976.15")]
    [InlineData(Severity.Serious, 10, 5, "1952.30")]
    [InlineData(Severity.Serious, 20, 5, "3904.60")]
    [InlineData(Severity.VerySerious, 1, 7, "293.47")]
    [InlineData(Severity.VerySerious, 2, 7, "586.94")]
    [InlineData(Severity.VerySerious, 3, 7, "880.41")]
    [InlineData(Severity.VerySerious, 5, 7, "1467.35")]
    [InlineData(Severity.VerySerious, 10, 7, "2934.70")]
    [InlineData(Severity.VerySerious, 20, 7, "5869.40")]
    public void F09_points_and_amount_match_the_R5_table(Severity severity, int multiplier, int points, string amount)
    {
        var type = InfractionType.Create("7455-0", "Any infraction", severity, multiplier);
        var expectedAmount = decimal.Parse(amount, CultureInfo.InvariantCulture);

        Assert.Equal(severity, type.Severity);
        Assert.Equal(points, type.Points);
        Assert.Equal(expectedAmount, type.Amount);
        Assert.Equal(2, type.Amount.Scale); // exact to the cent; stored as numeric(10,2)
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(-1)]
    [InlineData(100)]
    public void F09_multiplier_outside_the_CTB_set_is_rejected(int multiplier) =>
        Assert.ThrowsAny<ArgumentException>(() => InfractionType.Create("7455-0", "Any", Severity.Medium, multiplier));

    [Fact]
    public void F09_undefined_severity_is_rejected() =>
        Assert.ThrowsAny<ArgumentException>(() => InfractionType.Create("7455-0", "Any", (Severity)99, 1));

    [Theory]
    [InlineData("7455")]
    [InlineData("74550")]
    [InlineData("7455-00")]
    [InlineData("A455-0")]
    [InlineData(" 7455-0")] // reference data is not trimmed
    [InlineData("")]
    public void F09_infraction_code_outside_NNNN_N_is_rejected(string code) =>
        Assert.ThrowsAny<ArgumentException>(() => InfractionType.Create(code, "Any", Severity.Medium, 1));

    /// <summary>Regression for QA-004: a '$' anchor matches before a trailing newline; the pattern must end in \z.</summary>
    [Fact]
    public void F09_infraction_code_with_trailing_newline_is_rejected() =>
        Assert.ThrowsAny<ArgumentException>(() => InfractionType.Create("7455-0\n", "Any", Severity.Medium, 1));
}
