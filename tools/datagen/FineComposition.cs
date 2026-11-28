namespace Datagen;

/// <summary>
/// Shares of each outcome class in <c>fines.jsonl</c> (SENIOR_DEVELOPER.md §7; docs/tasks/M2.md).
/// Decimal, so the CLI values are exact and the allocation is reproducible.
/// </summary>
public sealed record FineComposition(
    decimal WithinDeadline,
    decimal NearDeadline,
    decimal Expired,
    decimal NoRental,
    decimal NotInFleet,
    decimal Duplicate)
{
    public static FineComposition Default { get; } = new(0.85m, 0.05m, 0.00m, 0.05m, 0.03m, 0.02m);

    /// <exception cref="ArgumentException">A share is negative or the shares do not sum to 1.</exception>
    public void Validate()
    {
        decimal[] shares = [WithinDeadline, NearDeadline, Expired, NoRental, NotInFleet, Duplicate];
        if (shares.Any(share => share < 0m))
        {
            throw new ArgumentException("Shares must not be negative.");
        }

        if (shares.Sum() != 1m)
        {
            throw new ArgumentException($"Shares must sum to 1 (sum = {shares.Sum()}).");
        }
    }

    /// <summary>
    /// Exact counts by largest-remainder rounding (ties by <see cref="FineClass"/> order); the
    /// no-rental count is then split between <see cref="FineClass.NoRental"/> and
    /// <see cref="FineClass.NoDriver"/> by the same rule.
    /// </summary>
    public IReadOnlyDictionary<FineClass, int> Allocate(int total, NoRentalVariant variant)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(total);
        ArgumentNullException.ThrowIfNull(variant);
        Validate();

        var main = LargestRemainder(total, [WithinDeadline, NearDeadline, Expired, NoRental, NotInFleet, Duplicate]);
        var noRentalSplit = LargestRemainder(main[3], [1m - variant.NoDriverShare, variant.NoDriverShare]);

        return new Dictionary<FineClass, int>
        {
            [FineClass.WithinDeadline] = main[0],
            [FineClass.NearDeadline] = main[1],
            [FineClass.Expired] = main[2],
            [FineClass.NoRental] = noRentalSplit[0],
            [FineClass.NoDriver] = noRentalSplit[1],
            [FineClass.NotInFleet] = main[4],
            [FineClass.Duplicate] = main[5],
        };
    }

    private static int[] LargestRemainder(int total, decimal[] shares)
    {
        var quotas = shares.Select(share => total * share).ToArray();
        var counts = quotas.Select(quota => (int)decimal.Floor(quota)).ToArray();
        var leftover = total - counts.Sum();

        var order = Enumerable.Range(0, shares.Length)
            .OrderByDescending(i => quotas[i] - counts[i])
            .ThenBy(i => i)
            .Take(leftover);
        foreach (var i in order)
        {
            counts[i]++;
        }

        return counts;
    }
}
