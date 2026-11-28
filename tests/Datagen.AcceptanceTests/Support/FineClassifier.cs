using Fines.Domain;

namespace Datagen.AcceptanceTests.Support;

/// <summary>Class of a generated fine as decided by the ADR rules, plus the evidence used.</summary>
public sealed record ClassifiedFine(int Index, FineClass Class, string? Problem);

/// <summary>
/// QA oracle: classifies each fine of <c>fines.jsonl</c> from the raw files only, in pipeline order
/// (R4 duplicate → Step 2 fleet → Step 3 rental/driver (R7) → Step 5 deadline (R6)), and reports every
/// violated generation guarantee (margins, duplicate gap, rental uniqueness) as a problem.
/// </summary>
public static class FineClassifier
{
    public static readonly TimeSpan BoundaryMargin = TimeSpan.FromHours(1);

    public const int MinimumDuplicateGap = 1_000;

    public static IReadOnlyList<ClassifiedFine> Classify(GeneratedDataset data, int nominationPeriodDays, int nearDeadlineDays)
    {
        var vehiclesByPlate = data.Vehicles.ToDictionary(v => LicensePlate.Parse(v.Plate).Value, v => v.Id);
        var rentalsByVehicle = data.Rentals.ToLookup(r => r.VehicleId);
        var driverIds = data.Drivers.Select(d => d.Id).ToHashSet();
        var firstIndexByNotice = new Dictionary<InfractionNotice, int>();
        var period = TimeSpan.FromDays(nominationPeriodDays);
        var near = TimeSpan.FromDays(nearDeadlineDays);

        var result = new List<ClassifiedFine>(data.Fines.Count);
        for (var i = 0; i < data.Fines.Count; i++)
        {
            var fine = data.Fines[i];
            if (!InfractionNotice.TryCreate(fine.IssuingAuthority, fine.NoticeNumber, out var notice))
            {
                result.Add(new(i, FineClass.WithinDeadline, "invalid notice"));
                continue;
            }

            // R4: duplicate iff an earlier fine (file order = arrival order) has the same normalized key.
            if (firstIndexByNotice.TryGetValue(notice, out var original))
            {
                var gap = i - original;
                result.Add(new(i, FineClass.Duplicate, gap < MinimumDuplicateGap ? $"duplicate gap {gap} < {MinimumDuplicateGap}" : null));
                continue;
            }

            firstIndexByNotice[notice] = i;

            if (!vehiclesByPlate.TryGetValue(LicensePlate.Parse(fine.LicensePlate!).Value, out var vehicleId))
            {
                result.Add(new(i, FineClass.NotInFleet, null));
                continue;
            }

            var occurredAt = fine.OccurredAt!.Value;
            var rentals = rentalsByVehicle[vehicleId].ToList();
            var active = rentals.Where(r => r.IsActiveAt(occurredAt)).ToList();
            if (active.Count > 1)
            {
                result.Add(new(i, FineClass.WithinDeadline, $"{active.Count} active rentals (ADR 0014 forbids overlap)"));
                continue;
            }

            if (active.Count == 0)
            {
                var tooClose = rentals.Any(r => Distance(occurredAt, r.StartAt) < BoundaryMargin
                    || (r.EndAt is { } end && Distance(occurredAt, end) < BoundaryMargin));
                result.Add(new(i, FineClass.NoRental, tooClose ? "occurredAt within 1 h of a rental boundary" : null));
                continue;
            }

            if (!driverIds.Contains(active[0].DriverId))
            {
                result.Add(new(i, FineClass.NoDriver, null));
                continue;
            }

            // R6 with the generator's parameters: remaining = notifiedAt + period - deliveredAt.
            var remaining = fine.NotifiedAt!.Value + period - fine.DeliveredAt!.Value;
            var cls = remaining <= TimeSpan.Zero ? FineClass.Expired
                : remaining <= near ? FineClass.NearDeadline
                : FineClass.WithinDeadline;
            var marginOk = Distance(remaining, TimeSpan.Zero) >= BoundaryMargin && Distance(remaining, near) >= BoundaryMargin;
            result.Add(new(i, cls, marginOk ? null : $"remaining {remaining} within 1 h of an R6 boundary"));
        }

        return result;
    }

    private static TimeSpan Distance(DateTimeOffset a, DateTimeOffset b) => (a - b).Duration();

    private static TimeSpan Distance(TimeSpan a, TimeSpan b) => (a - b).Duration();
}
