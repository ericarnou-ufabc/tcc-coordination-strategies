using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Fines.Domain;

/// <summary>
/// Brazilian license plate (ADR 0010, R3). Accepts the old format (<c>ABC1234</c>) and the
/// Mercosul format (<c>ABC1D23</c>) and stores the 7-character normalized form.
/// </summary>
public readonly partial record struct LicensePlate
{
    private LicensePlate(string value) => Value = value;

    /// <summary>Normalized plate: uppercase, without hyphens or spaces, 7 characters.</summary>
    public string Value { get; }

    /// <summary>Normalizes (trim, uppercase, remove <c>-</c> and spaces) and validates <paramref name="raw"/>.</summary>
    public static bool TryParse([NotNullWhen(true)] string? raw, out LicensePlate plate)
    {
        plate = default;
        if (raw is null)
        {
            return false;
        }

        var normalized = raw.Trim()
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .ToUpperInvariant();

        if (!PlatePattern().IsMatch(normalized))
        {
            return false;
        }

        plate = new LicensePlate(normalized);
        return true;
    }

    /// <exception cref="FormatException"><paramref name="raw"/> is not a valid plate.</exception>
    public static LicensePlate Parse(string raw) =>
        TryParse(raw, out var plate) ? plate : throw new FormatException($"'{raw}' is not a valid license plate.");

    public override string ToString() => Value;

    // Old format: 3 letters + 4 digits. Mercosul: 3 letters + digit + letter + 2 digits.
    [GeneratedRegex(@"^[A-Z]{3}[0-9][A-Z0-9][0-9]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlatePattern();
}
