using System.Globalization;

namespace Fines.Domain.Tests.Unit;

public sealed class InfractionTypeTests
{
    private static readonly int[] AllowedMultipliers = [1, 2, 3, 5, 10, 20];

    public static TheoryData<Severity, int> EverySeverityTimesEveryMultiplier()
    {
        var data = new TheoryData<Severity, int>();
        foreach (var severity in Enum.GetValues<Severity>())
        {
            foreach (var multiplier in AllowedMultipliers)
            {
                data.Add(severity, multiplier);
            }
        }

        return data;
    }

    [Fact]
    public void Create_keeps_the_given_attributes()
    {
        var type = InfractionType.Create("7455-0", "Speeding up to 20%", Severity.Medium, 1);

        Assert.Equal("7455-0", type.Code);
        Assert.Equal("Speeding up to 20%", type.Description);
        Assert.Equal(Severity.Medium, type.Severity);
        Assert.Equal(1, type.Multiplier);
    }

    [Theory]
    [MemberData(nameof(EverySeverityTimesEveryMultiplier))]
    public void Points_come_from_severity_and_amount_is_base_times_multiplier(Severity severity, int multiplier)
    {
        var type = InfractionType.Create("5010-0", "Any infraction", severity, multiplier);

        Assert.Equal(SeverityPolicy.PointsFor(severity), type.Points);
        Assert.Equal(SeverityPolicy.BaseAmountFor(severity) * multiplier, type.Amount);
    }

    [Theory]
    [InlineData(Severity.Light, 1, "88.38")]
    [InlineData(Severity.Serious, 3, "585.69")]
    [InlineData(Severity.VerySerious, 10, "2934.70")]
    [InlineData(Severity.VerySerious, 20, "5869.40")]
    public void Amount_is_exact_to_the_cent(Severity severity, int multiplier, string expected)
    {
        var type = InfractionType.Create("5010-0", "Any infraction", severity, multiplier);

        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), type.Amount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(21)]
    public void Create_rejects_multiplier_outside_allowed_set(int multiplier)
    {
        Assert.Throws<ArgumentException>(() => InfractionType.Create("7455-0", "Speeding", Severity.Medium, multiplier));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("7455")]
    [InlineData("745-50")]
    [InlineData("7455-00")]
    [InlineData("A455-0")]
    [InlineData(" 7455-0")]
    [InlineData("7455-0\n")] // '$' would match before a trailing newline; the anchor must be '\z'
    public void Create_rejects_code_not_in_NNNN_N_format(string? code)
    {
        Assert.ThrowsAny<ArgumentException>(() => InfractionType.Create(code!, "Speeding", Severity.Medium, 1));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_rejects_blank_description(string? description)
    {
        Assert.ThrowsAny<ArgumentException>(() => InfractionType.Create("7455-0", description!, Severity.Medium, 1));
    }

    [Fact]
    public void Create_rejects_undefined_severity()
    {
        Assert.ThrowsAny<ArgumentException>(() => InfractionType.Create("7455-0", "Speeding", (Severity)99, 1));
    }
}

public sealed class InfractionTypeCodeFormatTests
{
    [Theory]
    [InlineData("7455-0", true)]
    [InlineData("0000-9", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("7455", false)]
    [InlineData("7455-00", false)]
    [InlineData("7455-0\n", false)]
    [InlineData(" 7455-0", false)]
    public void IsValidCode_matches_NNNN_N(string? code, bool expected)
    {
        Assert.Equal(expected, InfractionType.IsValidCode(code));
    }
}
