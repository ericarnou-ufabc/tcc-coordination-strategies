namespace Fines.Domain;

/// <summary>
/// Points and base amount by severity, per CTB arts. 258 and 259 with the values of
/// Lei 13.281/2016 (ADR 0010, R5).
/// </summary>
public static class SeverityPolicy
{
    public static int PointsFor(Severity severity) => severity switch
    {
        Severity.Light => 3,
        Severity.Medium => 4,
        Severity.Serious => 5,
        Severity.VerySerious => 7,
        _ => throw new ArgumentOutOfRangeException(nameof(severity), severity, "Undefined severity."),
    };

    public static decimal BaseAmountFor(Severity severity) => severity switch
    {
        Severity.Light => 88.38m,
        Severity.Medium => 130.16m,
        Severity.Serious => 195.23m,
        Severity.VerySerious => 293.47m,
        _ => throw new ArgumentOutOfRangeException(nameof(severity), severity, "Undefined severity."),
    };
}
