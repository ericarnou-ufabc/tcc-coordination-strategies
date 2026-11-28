using Fines.Domain;

namespace Datagen;

/// <summary>
/// Builds the reference data and the fines in memory, deterministically from
/// <see cref="GeneratorOptions"/> (docs/tasks/M2.md). Each output file has its own PRNG stream.
/// Every instant is <see cref="GeneratorOptions.BaseDate"/> plus whole seconds.
/// </summary>
public static class DataSetGenerator
{
    /// <summary>Minimum duplicate distance in file positions (ADR 0012 item 2; T-01).</summary>
    public const int DuplicateGap = 1000;

    private const long Hour = 3600;
    private const long Day = 24 * Hour;

    private static readonly TimeSpan Margin = TimeSpan.FromHours(1);

    private static readonly string[] Authorities = ["DETRSP", "DERSP", "PRF", "CETSP", "DETRRJ", "DNIT", "BHTRANS", "DETRMG"];
    private static readonly string[] Streets = ["Av Paulista", "Rua Augusta", "Av Brasil", "Rod Anhanguera", "Av Atlantica", "Rua da Consolacao", "Av Reboucas", "Marginal Tiete"];
    private static readonly string[] FirstNames = ["Ana", "Bruno", "Carla", "Diego", "Elisa", "Felipe", "Gabriela", "Hugo", "Isabela", "Joao", "Karina", "Lucas", "Mariana", "Nicolas", "Olivia", "Pedro", "Rafaela", "Samuel", "Tatiana", "Vitor"];
    private static readonly string[] LastNames = ["Almeida", "Barbosa", "Cardoso", "Dias", "Esteves", "Ferreira", "Gomes", "Hora", "Lima", "Moura", "Nunes", "Oliveira", "Pereira", "Queiroz", "Ribeiro", "Santos", "Teixeira", "Vieira"];
    private static readonly int[] VerySeriousMultipliers = [1, 1, 1, 2, 3, 5, 10, 20];

    /// <exception cref="ArgumentException">Inconsistent parameters (see <see cref="Validate"/>).</exception>
    public static GeneratedData Generate(GeneratorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var counts = Validate(options);

        var vehicles = GenerateVehicles(options);
        var drivers = GenerateDrivers(options);
        var timeline = GenerateRentals(options, vehicles, drivers, counts[FineClass.NoDriver]);
        var types = GenerateInfractionTypes(options);
        var fines = new FineBuilder(options, vehicles, timeline, types).Build(counts);

        return new GeneratedData(vehicles, drivers, timeline.Rentals, types, fines, counts);
    }

    private static IReadOnlyDictionary<FineClass, int> Validate(GeneratorOptions options)
    {
        if (options.Fines < 1 || options.Vehicles < 1 || options.Drivers < 1 || options.Rentals < 1 || options.InfractionTypes < 1)
        {
            throw new ArgumentException("Fines, vehicles, drivers, rentals and infraction types must be at least 1.");
        }

        if (options.InfractionTypes > 50_000)
        {
            throw new ArgumentException("At most 50 000 infraction types fit the NNNN-N code space with room to draw.");
        }

        if (options.NearDeadlineDays < 1 || options.NominationPeriodDays <= options.NearDeadlineDays)
        {
            throw new ArgumentException("Require 1 <= near-deadline days < nomination period days (1 h margins on both boundaries).");
        }

        var counts = options.Composition.Allocate(options.Fines, options.Variant);

        if (counts[FineClass.Duplicate] > 0 && counts[FineClass.Duplicate] > options.Fines - DuplicateGap)
        {
            throw new ArgumentException(
                $"{counts[FineClass.Duplicate]} duplicates cannot all be placed {DuplicateGap} positions after an original in {options.Fines} fines.");
        }

        var completePath = counts[FineClass.WithinDeadline] + counts[FineClass.NearDeadline] + counts[FineClass.Expired];
        if (counts[FineClass.NoDriver] > options.Rentals || (completePath > 0 && counts[FineClass.NoDriver] >= options.Rentals))
        {
            throw new ArgumentException(
                $"{counts[FineClass.NoDriver]} no-driver fines need as many dedicated rentals, plus at least one rental with a driver.");
        }

        return counts;
    }

    private static List<VehicleRow> GenerateVehicles(GeneratorOptions options)
    {
        var random = DeterministicRandom.ForStream(options.Seed, "vehicles");
        var plates = new HashSet<string>(StringComparer.Ordinal);
        var vehicles = new List<VehicleRow>(options.Vehicles);
        while (vehicles.Count < options.Vehicles)
        {
            var plate = RandomPlate(random);
            if (plates.Add(plate))
            {
                vehicles.Add(new VehicleRow(random.NextGuid(), plate));
            }
        }

        return vehicles;
    }

    private static List<DriverRow> GenerateDrivers(GeneratorOptions options)
    {
        var random = DeterministicRandom.ForStream(options.Seed, "drivers");
        var drivers = new List<DriverRow>(options.Drivers);
        for (var i = 0; i < options.Drivers; i++)
        {
            var name = $"{Pick(random, FirstNames)} {Pick(random, LastNames)} {Pick(random, LastNames)}";
            drivers.Add(new DriverRow(random.NextGuid(), name));
        }

        return drivers;
    }

    private static Timeline GenerateRentals(GeneratorOptions options, List<VehicleRow> vehicles, List<DriverRow> drivers, int orphanCount)
    {
        var random = DeterministicRandom.ForStream(options.Seed, "rentals");
        var rentals = new List<RentalRow>(options.Rentals);
        var gaps = new List<(DateTimeOffset Start, DateTimeOffset End)>[vehicles.Count];

        var perVehicle = options.Rentals / vehicles.Count;
        var extra = options.Rentals % vehicles.Count;
        for (var v = 0; v < vehicles.Count; v++)
        {
            var vehicleGaps = gaps[v] = [];
            var count = perVehicle + (v < extra ? 1 : 0);
            var gapStart = options.BaseDate;
            var cursor = options.BaseDate.AddSeconds(random.NextInt64(2 * Hour, (72 * Hour) + 1));
            for (var j = 0; j < count; j++)
            {
                vehicleGaps.Add((gapStart, cursor));
                var start = cursor;
                var isLast = j == count - 1;
                DateTimeOffset? end = isLast && random.NextDouble() < 0.10
                    ? null
                    : start.AddSeconds(random.NextInt64(6 * Hour, (10 * Day) + 1));
                rentals.Add(new RentalRow(random.NextGuid(), vehicles[v].Id, Pick(random, drivers).Id, start, end));

                if (end is null)
                {
                    break;
                }

                gapStart = end.Value;
                cursor = end.Value.AddSeconds(random.NextInt64(2 * Hour, (5 * Day) + 1));
            }

            // After the last closed rental (or for a vehicle without rentals) the vehicle stays free for 30 days.
            if (count == 0 || rentals[^1].EndAt is not null)
            {
                vehicleGaps.Add((gapStart, gapStart.AddDays(30)));
            }
        }

        // No-driver rentals: distinct rentals re-assigned to drivers that do not exist in drivers.csv.
        var orphanRandom = DeterministicRandom.ForStream(options.Seed, "orphan-drivers");
        var indices = Enumerable.Range(0, rentals.Count).ToList();
        orphanRandom.Shuffle(indices);
        var knownDrivers = drivers.Select(d => d.Id).ToHashSet();
        var orphans = new List<RentalRow>(orphanCount);
        foreach (var index in indices.Take(orphanCount))
        {
            Guid orphanDriver;
            do
            {
                orphanDriver = orphanRandom.NextGuid();
            }
            while (knownDrivers.Contains(orphanDriver));

            rentals[index] = rentals[index] with { DriverId = orphanDriver };
            orphans.Add(rentals[index]);
        }

        var orphanIds = orphans.Select(r => r.Id).ToHashSet();
        var withDriver = rentals.Where(r => !orphanIds.Contains(r.Id)).ToList();
        return new Timeline(rentals, withDriver, orphans, gaps);
    }

    private static List<InfractionTypeRow> GenerateInfractionTypes(GeneratorOptions options)
    {
        var random = DeterministicRandom.ForStream(options.Seed, "infraction-types");
        var codes = new HashSet<string>(StringComparer.Ordinal);
        var types = new List<InfractionTypeRow>(options.InfractionTypes);
        var severities = Enum.GetValues<Severity>();
        while (types.Count < options.InfractionTypes)
        {
            var code = $"{random.NextInt32(0, 10_000):D4}-{random.NextInt32(0, 10)}";
            if (!codes.Add(code))
            {
                continue;
            }

            var severity = severities[random.NextInt32(0, severities.Length)];
            var multiplier = severity == Severity.VerySerious ? Pick(random, VerySeriousMultipliers) : 1;
            types.Add(new InfractionTypeRow(code, $"{severity} infraction {code}", severity, multiplier));
        }

        return types;
    }

    private static string RandomPlate(DeterministicRandom random)
    {
        Span<char> plate = stackalloc char[7];
        for (var i = 0; i < 3; i++)
        {
            plate[i] = (char)('A' + random.NextInt32(0, 26));
        }

        plate[3] = (char)('0' + random.NextInt32(0, 10));
        plate[4] = random.NextDouble() < 0.5
            ? (char)('A' + random.NextInt32(0, 26))  // Mercosul
            : (char)('0' + random.NextInt32(0, 10)); // old format
        plate[5] = (char)('0' + random.NextInt32(0, 10));
        plate[6] = (char)('0' + random.NextInt32(0, 10));
        return new string(plate);
    }

    private static T Pick<T>(DeterministicRandom random, IReadOnlyList<T> items) => items[random.NextInt32(0, items.Count)];

    private sealed record Timeline(
        List<RentalRow> Rentals,
        List<RentalRow> WithDriver,
        List<RentalRow> Orphans,
        List<(DateTimeOffset Start, DateTimeOffset End)>[] Gaps);

    /// <summary>Places each fine class in the file and builds its payload.</summary>
    private sealed class FineBuilder(
        GeneratorOptions options, List<VehicleRow> vehicles, Timeline timeline, List<InfractionTypeRow> types)
    {
        private readonly DeterministicRandom _random = DeterministicRandom.ForStream(options.Seed, "fines");
        private readonly HashSet<string> _fleetPlates = vehicles.Select(v => v.Plate).ToHashSet(StringComparer.Ordinal);
        private readonly Dictionary<Guid, string> _plateByVehicle = vehicles.ToDictionary(v => v.Id, v => v.Plate);
        private readonly HashSet<(string, string)> _keys = [];
        private int _nextOrphan;

        public List<GeneratedFine> Build(IReadOnlyDictionary<FineClass, int> counts)
        {
            var layout = Layout(counts);
            var fines = new List<GeneratedFine>(layout.Length);
            var originals = new List<int>(layout.Length);
            var duplicateIndex = 0;

            for (var line = 0; line < layout.Length; line++)
            {
                if (layout[line] == FineClass.Duplicate)
                {
                    fines.Add(Duplicate(line, fines, originals, duplicateIndex++));
                }
                else
                {
                    fines.Add(Original(line, layout[line]));
                    originals.Add(line);
                }
            }

            return fines;
        }

        /// <summary>Duplicates go to random positions ≥ <see cref="DuplicateGap"/>; other classes are shuffled into the rest.</summary>
        private FineClass[] Layout(IReadOnlyDictionary<FineClass, int> counts)
        {
            var layout = new FineClass?[options.Fines];
            var candidates = Enumerable.Range(Math.Min(DuplicateGap, options.Fines), Math.Max(0, options.Fines - DuplicateGap)).ToList();
            for (var i = 0; i < counts[FineClass.Duplicate]; i++)
            {
                var j = _random.NextInt32(i, candidates.Count);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
                layout[candidates[i]] = FineClass.Duplicate;
            }

            var others = Enum.GetValues<FineClass>()
                .Where(c => c != FineClass.Duplicate)
                .SelectMany(c => Enumerable.Repeat(c, counts[c]))
                .ToList();
            _random.Shuffle(others);

            var next = 0;
            return [.. layout.Select(slot => slot ?? others[next++])];
        }

        private GeneratedFine Original(int line, FineClass fineClass)
        {
            var (authority, number) = NewKey();
            var code = Pick(_random, types).Code;
            var location = $"{Pick(_random, Streets)}, {_random.NextInt32(1, 3001)}";

            var (plate, occurredAt) = fineClass switch
            {
                FineClass.WithinDeadline or FineClass.NearDeadline or FineClass.Expired => InRental(Pick(_random, timeline.WithDriver)),
                FineClass.NoDriver => InRental(timeline.Orphans[_nextOrphan++]),
                FineClass.NoRental => InGap(),
                FineClass.NotInFleet => (PlateOutsideFleet(), options.BaseDate.AddSeconds(_random.NextInt64(0, 150 * Day))),
                _ => throw new InvalidOperationException($"Unexpected class {fineClass}."),
            };

            var notifiedAt = occurredAt.AddSeconds(_random.NextInt64(Hour, (20 * Day) + 1));
            var remaining = Remaining(fineClass);
            var deliveredAt = notifiedAt.AddDays(options.NominationPeriodDays).AddSeconds(-remaining);

            return new GeneratedFine(line, fineClass, number, authority, plate, code, occurredAt, location, notifiedAt, deliveredAt, null);
        }

        /// <summary>Remaining time to the deadline at delivery, in seconds, ≥ 1 h from each boundary (0 and the near threshold).</summary>
        private long Remaining(FineClass fineClass)
        {
            var near = options.NearDeadlineDays * Day;
            var period = options.NominationPeriodDays * Day;
            return fineClass switch
            {
                FineClass.NearDeadline => _random.NextInt64(Hour, near - Hour + 1),
                FineClass.Expired => _random.NextInt64(-10 * Day, -Hour + 1),
                _ => _random.NextInt64(near + Hour, period + 1), // within deadline (also for early-outcome classes)
            };
        }

        private (string Plate, DateTimeOffset OccurredAt) InRental(RentalRow rental)
        {
            var plate = _plateByVehicle[rental.VehicleId];
            var length = (long)((rental.EndAt ?? rental.StartAt.AddDays(10)) - rental.StartAt).TotalSeconds;
            return (plate, rental.StartAt.AddSeconds(_random.NextInt64(Hour, length - Hour + 1)));
        }

        private (string Plate, DateTimeOffset OccurredAt) InGap()
        {
            var v = _random.NextInt32(0, vehicles.Count);
            var (start, end) = Pick(_random, timeline.Gaps[v]);
            var length = (long)(end - start).TotalSeconds;
            return (vehicles[v].Plate, start.AddSeconds(_random.NextInt64(Hour, length - Hour + 1)));
        }

        private string PlateOutsideFleet()
        {
            string plate;
            do
            {
                plate = RandomPlate(_random);
            }
            while (_fleetPlates.Contains(plate));

            return plate;
        }

        private (string Authority, string Number) NewKey()
        {
            while (true)
            {
                var authority = Pick(_random, Authorities);
                var number = $"{(char)('A' + _random.NextInt32(0, 26))}{(char)('A' + _random.NextInt32(0, 26))}{_random.NextInt64(0, 100_000_000):D8}";
                if (_keys.Add((authority, number)))
                {
                    return (authority, number);
                }
            }
        }

        /// <summary>
        /// Copy of an original at least <see cref="DuplicateGap"/> lines earlier; every second duplicate
        /// spells the key differently (alternating lowercase and surrounding whitespace).
        /// </summary>
        private GeneratedFine Duplicate(int line, List<GeneratedFine> fines, List<int> originals, int duplicateIndex)
        {
            var eligible = UpperBound(originals, line - DuplicateGap);
            var original = fines[originals[_random.NextInt32(0, eligible)]];

            var (authority, number) = (duplicateIndex % 4) switch
            {
                0 => (original.IssuingAuthority.ToLowerInvariant(), original.NoticeNumber.ToLowerInvariant()),
                2 => ($"  {original.IssuingAuthority} ", $" {original.NoticeNumber}  "),
                _ => (original.IssuingAuthority, original.NoticeNumber),
            };

            return original with
            {
                Line = line,
                Class = FineClass.Duplicate,
                IssuingAuthority = authority,
                NoticeNumber = number,
                OriginalLine = original.Line,
            };
        }

        /// <summary>Number of elements of the ascending list that are ≤ <paramref name="limit"/>.</summary>
        private static int UpperBound(List<int> ascending, int limit)
        {
            var index = ascending.BinarySearch(limit);
            return index >= 0 ? index + 1 : ~index;
        }
    }
}
