using Datagen.AcceptanceTests.Support;
using Fines.Application.Steps.Capture;
using Fines.Domain;

namespace Datagen.AcceptanceTests;

/// <summary>
/// Integrity of the generated reference data: anything that would make the bulk load fail (unique indexes,
/// ADR 0014 exclusion constraint) or make a fine reference data that does not exist.
/// </summary>
public sealed class ReferenceDataTests
{
    private static GeneratedDataset Data => GeneratedDataset.Load(GeneratedRuns.Get(GeneratedRuns.Default()).Dir);

    [Fact]
    public void Counts_match_the_requested_sizes()
    {
        var data = Data;
        Assert.Equal(10_000, data.Vehicles.Count);
        Assert.Equal(40_000, data.Drivers.Count);
        Assert.Equal(200_000, data.Rentals.Count);
        Assert.Equal(50, data.InfractionTypes.Count);
        Assert.Equal(GeneratedRuns.Fines, data.Fines.Count);
    }

    [Fact]
    public void Ids_plates_and_codes_are_unique()
    {
        var data = Data;
        AssertUnique("vehicle.id", data.Vehicles.Select(v => v.Id));
        AssertUnique("vehicle.plate (normalized)", data.Vehicles.Select(v => LicensePlate.Parse(v.Plate).Value));
        AssertUnique("driver.id", data.Drivers.Select(d => d.Id));
        AssertUnique("rental.id", data.Rentals.Select(r => r.Id));
        AssertUnique("infraction_type.code", data.InfractionTypes.Select(t => t.Code));
    }

    [Fact]
    public void Reference_rows_are_valid_domain_values()
    {
        var data = Data;
        Assert.All(data.Vehicles, v => Assert.True(LicensePlate.TryParse(v.Plate, out var p) && p.Value == v.Plate,
            $"plate '{v.Plate}' must be stored normalized"));
        Assert.All(data.InfractionTypes, t =>
            InfractionType.Create(t.Code, t.Description, Enum.Parse<Severity>(t.Severity), t.Multiplier));
    }

    [Fact]
    public void Every_rental_references_an_existing_vehicle_and_with_the_default_variant_an_existing_driver()
    {
        var data = Data;
        var vehicles = data.Vehicles.Select(v => v.Id).ToHashSet();
        var drivers = data.Drivers.Select(d => d.Id).ToHashSet();

        Assert.All(data.Rentals, r => Assert.Contains(r.VehicleId, vehicles));
        Assert.All(data.Rentals, r => Assert.Contains(r.DriverId, drivers)); // variant no-rental: no orphan drivers
    }

    [Fact]
    public void ADR0014_no_two_rentals_of_a_vehicle_overlap_and_end_is_after_start()
    {
        foreach (var group in Data.Rentals.GroupBy(r => r.VehicleId))
        {
            var ordered = group.OrderBy(r => r.StartAt).ToList();
            for (var i = 0; i < ordered.Count; i++)
            {
                Assert.True(ordered[i].EndAt is null || ordered[i].EndAt > ordered[i].StartAt, $"rental {ordered[i].Id}: end <= start");
                if (i + 1 < ordered.Count)
                {
                    Assert.True(ordered[i].EndAt is { } end && end <= ordered[i + 1].StartAt,
                        $"vehicle {group.Key}: rentals {ordered[i].Id} and {ordered[i + 1].Id} overlap");
                }
            }
        }
    }

    [Fact]
    public void Every_fine_is_a_valid_intake_with_an_existing_infraction_code()
    {
        var data = Data;
        var validator = new FineIntakeValidator();
        var codes = data.InfractionTypes.Select(t => t.Code).ToHashSet(StringComparer.Ordinal);

        var invalid = data.Fines
            .Select((f, i) => (Line: i + 1, Result: validator.Validate(f), Code: f.InfractionCode))
            .Where(x => !x.Result.IsValid || !codes.Contains(x.Code!))
            .Take(10)
            .Select(x => $"line {x.Line}: {(x.Result.IsValid ? $"unknown code {x.Code}" : x.Result.ToString())}")
            .ToList();

        Assert.True(invalid.Count == 0, string.Join("\n", invalid));
    }

    private static void AssertUnique<T>(string what, IEnumerable<T> values)
    {
        var duplicates = values.GroupBy(v => v).Where(g => g.Count() > 1).Select(g => g.Key).Take(5).ToList();
        Assert.True(duplicates.Count == 0, $"{what} not unique: {string.Join(", ", duplicates)}");
    }
}
