using System.Globalization;

namespace Datagen;

/// <summary>
/// How the "no rental" share is realized (docs/tasks/M2.md): <c>no-rental</c> (default),
/// <c>no-driver</c>, or <c>mixed:&lt;p&gt;</c> with share <c>p</c> of no-driver.
/// </summary>
public sealed record NoRentalVariant
{
    private NoRentalVariant(decimal noDriverShare) => NoDriverShare = noDriverShare;

    public static NoRentalVariant NoRental { get; } = new(0m);

    public static NoRentalVariant NoDriver { get; } = new(1m);

    /// <summary>Share of the "no rental" fines realized as no-driver.</summary>
    public decimal NoDriverShare { get; }

    public static NoRentalVariant Mixed(decimal noDriverShare) =>
        noDriverShare is < 0m or > 1m
            ? throw new ArgumentOutOfRangeException(nameof(noDriverShare), "Share must be within [0, 1].")
            : new NoRentalVariant(noDriverShare);

    /// <exception cref="FormatException">Not one of the three accepted forms.</exception>
    public static NoRentalVariant Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text == "no-rental")
        {
            return NoRental;
        }

        if (text == "no-driver")
        {
            return NoDriver;
        }

        const string prefix = "mixed:";
        if (text.StartsWith(prefix, StringComparison.Ordinal)
            && decimal.TryParse(text[prefix.Length..], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var share)
            && share is >= 0m and <= 1m)
        {
            return new NoRentalVariant(share);
        }

        throw new FormatException($"'{text}' is not 'no-rental', 'no-driver' or 'mixed:<p>' with 0 <= p <= 1.");
    }

    public override string ToString() => NoDriverShare switch
    {
        0m when ReferenceEquals(this, NoRental) => "no-rental",
        1m when ReferenceEquals(this, NoDriver) => "no-driver",
        _ => "mixed:" + NoDriverShare.ToString(CultureInfo.InvariantCulture),
    };
}
