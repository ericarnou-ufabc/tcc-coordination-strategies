using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Fines.Domain;

/// <summary>
/// Reference data of an infraction (ADR 0010, R5): severity and CTB multiplier. Points and
/// amount are derived from <see cref="SeverityPolicy"/>.
/// </summary>
public sealed partial class InfractionType
{
    private static readonly int[] AllowedMultipliers = [1, 2, 3, 5, 10, 20];

    private InfractionType(string code, string description, Severity severity, int multiplier)
    {
        Code = code;
        Description = description;
        Severity = severity;
        Multiplier = multiplier;
    }

    /// <summary>Infraction code, format <c>NNNN-N</c> (e.g. <c>7455-0</c>).</summary>
    public string Code { get; }

    public string Description { get; }

    public Severity Severity { get; }

    /// <summary>CTB multiplier, one of 1, 2, 3, 5, 10, 20.</summary>
    public int Multiplier { get; }

    public int Points => SeverityPolicy.PointsFor(Severity);

    /// <summary>Base amount of the severity times the multiplier, exact to the cent.</summary>
    public decimal Amount => SeverityPolicy.BaseAmountFor(Severity) * Multiplier;

    /// <exception cref="ArgumentException">Any argument violates R1/R5.</exception>
    public static InfractionType Create(string code, string description, Severity severity, int multiplier)
    {
        if (!IsValidCode(code))
        {
            throw new ArgumentException($"Infraction code '{code}' is not in the NNNN-N format.", nameof(code));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        if (!Enum.IsDefined(severity))
        {
            throw new ArgumentException($"Undefined severity '{severity}'.", nameof(severity));
        }

        if (!AllowedMultipliers.Contains(multiplier))
        {
            throw new ArgumentException($"Multiplier {multiplier} is not one of 1, 2, 3, 5, 10, 20.", nameof(multiplier));
        }

        return new InfractionType(code, description, severity, multiplier);
    }

    /// <summary>Whether <paramref name="code"/> has the <c>NNNN-N</c> format (R1); used by the intake validator.</summary>
    public static bool IsValidCode([NotNullWhen(true)] string? code) => code is not null && CodePattern().IsMatch(code);

    [GeneratedRegex(@"^[0-9]{4}-[0-9]\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
