using Fines.Domain;

namespace Datagen.Tests;

/// <summary>
/// Invariants of the generated data (docs/tasks/M2.md). The Fine Service domain rules
/// (<see cref="LicensePlate"/>, <see cref="InfractionNotice"/>, <see cref="DeadlinePolicy"/>) are used
/// as the oracle, so a generated fine falls in its intended class under the real rule.
/// </summary>
public sealed class DataSetGeneratorTests
{
    private static readonly TimeSpan Margin = TimeSpan.FromHours(1);

    // Small but complete: every class present, duplicates possible (fines - 1000 >= duplicates).
    private static readonly GeneratorOptions Small = new(Seed: 20261127, Fines: 3000)
    {
        Vehicles = 200,
        Drivers = 400,
        Rentals = 2000,
        InfractionTypes = 20,
        Composition = FineComposition.Default with { WithinDeadline = 0.80m, Expired = 0.05m },
        Variant = NoRentalVariant.Mixed(0.4m),
    };

    private static readonly GeneratedData Data = DataSetGenerator.Generate(Small);

    [Fact]
    public void Generates_the_requested_counts()
    {
        Assert.Equal(200, Data.Vehicles.Count);
        Assert.Equal(400, Data.Drivers.Count);
        Assert.Equal(2000, Data.Rentals.Count);
        Assert.Equal(20, Data.InfractionTypes.Count);
        Assert.Equal(3000, Data.Fines.Count);
    }

    [Fact]
    public void Class_counts_match_the_allocation()
    {
        var expected = Small.Composition.Allocate(Small.Fines, Small.Variant);

        foreach (var (fineClass, count) in expected)
        {
            Assert.Equal(count, Data.Fines.Count(fine => fine.Class == fineClass));
        }

        Assert.Equal(expected, Data.ClassCounts);
    }

    [Fact]
    public void Ids_are_unique_in_every_file()
    {
        Assert.Equal(Data.Vehicles.Count, Data.Vehicles.Select(v => v.Id).Distinct().Count());
        Assert.Equal(Data.Drivers.Count, Data.Drivers.Select(d => d.Id).Distinct().Count());
        Assert.Equal(Data.Rentals.Count, Data.Rentals.Select(r => r.Id).Distinct().Count());
        Assert.Equal(Data.InfractionTypes.Count, Data.InfractionTypes.Select(t => t.Code).Distinct().Count());
    }

    [Fact]
    public void Plates_are_valid_normalized_unique_and_use_both_formats()
    {
        foreach (var vehicle in Data.Vehicles)
        {
            Assert.True(LicensePlate.TryParse(vehicle.Plate, out var plate));
            Assert.Equal(plate.Value, vehicle.Plate);
        }

        Assert.Equal(Data.Vehicles.Count, Data.Vehicles.Select(v => v.Plate).Distinct().Count());
        Assert.Contains(Data.Vehicles, v => char.IsDigit(v.Plate[4]));   // old: ABC1234
        Assert.Contains(Data.Vehicles, v => char.IsLetter(v.Plate[4]));  // Mercosul: ABC1D23
    }

    [Fact]
    public void Infraction_types_are_valid_domain_types()
    {
        foreach (var type in Data.InfractionTypes)
        {
            var created = InfractionType.Create(type.Code, type.Description, type.Severity, type.Multiplier);
            Assert.Equal(type.Code, created.Code);
        }
    }

    [Fact]
    public void Rentals_reference_existing_vehicles_and_never_overlap_per_vehicle()
    {
        var vehicleIds = Data.Vehicles.Select(v => v.Id).ToHashSet();

        foreach (var group in Data.Rentals.GroupBy(r => r.VehicleId))
        {
            Assert.Contains(group.Key, vehicleIds);
            var ordered = group.OrderBy(r => r.StartAt).ToList();
            for (var i = 0; i < ordered.Count; i++)
            {
                var rental = ordered[i];
                Assert.True(rental.EndAt is null || rental.EndAt > rental.StartAt);
                if (i + 1 < ordered.Count)
                {
                    Assert.NotNull(rental.EndAt); // only the last rental of a vehicle may be open
                    Assert.True(ordered[i + 1].StartAt - rental.EndAt!.Value >= TimeSpan.FromHours(2));
                }
            }
        }
    }

    [Fact]
    public void Only_no_driver_rentals_reference_missing_drivers()
    {
        var driverIds = Data.Drivers.Select(d => d.Id).ToHashSet();
        var orphanRentals = Data.Rentals.Where(r => !driverIds.Contains(r.DriverId)).ToList();

        Assert.Equal(Data.ClassCounts[FineClass.NoDriver], orphanRentals.Count);
    }

    [Fact]
    public void Instants_are_ordered_and_whole_seconds()
    {
        foreach (var fine in Data.Fines)
        {
            Assert.True(fine.OccurredAt <= fine.NotifiedAt);
            Assert.True(fine.NotifiedAt <= fine.DeliveredAt);
            Assert.Equal(0, fine.DeliveredAt.Ticks % TimeSpan.TicksPerSecond);
            Assert.Equal(Small.BaseDate.Offset, fine.OccurredAt.Offset);
            Assert.True(fine.OccurredAt >= Small.BaseDate);
        }
    }

    [Theory]
    [InlineData(FineClass.WithinDeadline, DeadlineCheckOutcome.WithinDeadline)]
    [InlineData(FineClass.NearDeadline, DeadlineCheckOutcome.NearDeadline)]
    [InlineData(FineClass.Expired, DeadlineCheckOutcome.Expired)]
    public void Deadline_classes_hold_under_the_domain_rule_with_one_hour_margin(FineClass fineClass, DeadlineCheckOutcome expected)
    {
        var fines = Data.Fines.Where(f => f.Class == fineClass).ToList();
        Assert.NotEmpty(fines);

        foreach (var fine in fines)
        {
            Assert.Equal(expected, DeadlinePolicy.Evaluate(fine.NotifiedAt, fine.DeliveredAt));
            AssertDeadlineMargin(fine, DeadlinePolicy.NominationPeriod, DeadlinePolicy.NearDeadlineThreshold);
        }
    }

    [Fact]
    public void Early_outcome_classes_also_keep_the_deadline_margin()
    {
        foreach (var fine in Data.Fines.Where(f => f.Class is FineClass.NoRental or FineClass.NoDriver or FineClass.NotInFleet))
        {
            AssertDeadlineMargin(fine, DeadlinePolicy.NominationPeriod, DeadlinePolicy.NearDeadlineThreshold);
        }
    }

    [Fact]
    public void Complete_path_fines_have_exactly_one_active_rental_with_an_existing_driver()
    {
        var driverIds = Data.Drivers.Select(d => d.Id).ToHashSet();

        foreach (var fine in Data.Fines.Where(f => f.Class is FineClass.WithinDeadline or FineClass.NearDeadline or FineClass.Expired))
        {
            var active = ActiveRentals(fine);
            var rental = Assert.Single(active);
            Assert.Contains(rental.DriverId, driverIds);
            AssertRentalMargin(fine, rental);
        }
    }

    [Fact]
    public void No_rental_fines_have_no_active_rental_within_the_margin()
    {
        var fines = Data.Fines.Where(f => f.Class == FineClass.NoRental).ToList();
        Assert.NotEmpty(fines);

        foreach (var fine in fines)
        {
            Assert.NotNull(VehicleOf(fine));
            Assert.Empty(ActiveRentals(fine, fine.OccurredAt - Margin));
            Assert.Empty(ActiveRentals(fine));
            Assert.Empty(ActiveRentals(fine, fine.OccurredAt + Margin));
        }
    }

    [Fact]
    public void No_driver_fines_have_one_active_rental_whose_driver_is_missing()
    {
        var driverIds = Data.Drivers.Select(d => d.Id).ToHashSet();
        var fines = Data.Fines.Where(f => f.Class == FineClass.NoDriver).ToList();
        Assert.NotEmpty(fines);

        foreach (var fine in fines)
        {
            var rental = Assert.Single(ActiveRentals(fine));
            Assert.DoesNotContain(rental.DriverId, driverIds);
            AssertRentalMargin(fine, rental);
        }
    }

    [Fact]
    public void Not_in_fleet_fines_use_valid_plates_outside_the_fleet()
    {
        var fines = Data.Fines.Where(f => f.Class == FineClass.NotInFleet).ToList();
        Assert.NotEmpty(fines);

        foreach (var fine in fines)
        {
            Assert.True(LicensePlate.TryParse(fine.LicensePlate, out _));
            Assert.Null(VehicleOf(fine));
        }
    }

    [Fact]
    public void Every_fine_uses_an_existing_infraction_code_and_a_valid_notice()
    {
        var codes = Data.InfractionTypes.Select(t => t.Code).ToHashSet();

        foreach (var fine in Data.Fines)
        {
            Assert.Contains(fine.InfractionCode, codes);
            Assert.True(InfractionNotice.TryCreate(fine.IssuingAuthority, fine.NoticeNumber, out _));
            Assert.False(string.IsNullOrWhiteSpace(fine.Location));
        }
    }

    [Fact]
    public void Non_duplicate_notice_keys_are_unique_after_normalization()
    {
        var keys = Data.Fines.Where(f => f.Class != FineClass.Duplicate).Select(NormalizedKey).ToList();

        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    [Fact]
    public void Duplicates_come_at_least_1000_positions_after_a_non_duplicate_original_with_the_same_key()
    {
        var duplicates = Data.Fines.Where(f => f.Class == FineClass.Duplicate).ToList();
        Assert.NotEmpty(duplicates);

        foreach (var duplicate in duplicates)
        {
            var original = Data.Fines[duplicate.OriginalLine!.Value];
            Assert.NotEqual(FineClass.Duplicate, original.Class);
            Assert.True(duplicate.Line - original.Line >= 1000);
            Assert.Equal(NormalizedKey(original), NormalizedKey(duplicate));
            Assert.Equal(original.LicensePlate, duplicate.LicensePlate);
            Assert.Equal(original.OccurredAt, duplicate.OccurredAt);
            Assert.Equal(original.InfractionCode, duplicate.InfractionCode);
        }
    }

    [Fact]
    public void At_least_half_of_the_duplicates_are_spelled_differently()
    {
        var duplicates = Data.Fines.Where(f => f.Class == FineClass.Duplicate).ToList();
        var respelled = duplicates.Count(d =>
        {
            var original = Data.Fines[d.OriginalLine!.Value];
            return d.IssuingAuthority != original.IssuingAuthority || d.NoticeNumber != original.NoticeNumber;
        });

        Assert.True(respelled * 2 >= duplicates.Count);
    }

    [Fact]
    public void Generated_text_is_ascii_so_csv_and_json_bytes_do_not_depend_on_escaping()
    {
        IEnumerable<string> texts =
        [
            .. Data.Drivers.Select(d => d.Name),
            .. Data.InfractionTypes.Select(t => t.Description),
            .. Data.Fines.SelectMany(f => new[] { f.Location, f.NoticeNumber, f.IssuingAuthority, f.LicensePlate }),
        ];

        Assert.All(texts, text => Assert.True(text.All(char.IsAscii), text));
    }

    [Fact]
    public void Lines_are_numbered_in_file_order()
    {
        Assert.Equal(Enumerable.Range(0, Data.Fines.Count), Data.Fines.Select(f => f.Line));
        Assert.All(Data.Fines.Where(f => f.Class != FineClass.Duplicate), f => Assert.Null(f.OriginalLine));
    }

    [Fact]
    public void Too_many_duplicates_for_the_1000_position_gap_is_rejected()
    {
        var options = Small with { Fines = 1020, Composition = FineComposition.Default with { WithinDeadline = 0.83m, Duplicate = 0.04m } };

        Assert.Throws<ArgumentException>(() => DataSetGenerator.Generate(options));
    }

    [Fact]
    public void No_duplicates_needs_no_gap()
    {
        var options = Small with
        {
            Fines = 50,
            Composition = FineComposition.Default with { WithinDeadline = 0.87m, Duplicate = 0.00m },
        };

        Assert.Equal(50, DataSetGenerator.Generate(options).Fines.Count);
    }

    [Theory]
    [InlineData(30, 30)] // near threshold must be below the nomination period
    [InlineData(30, 0)]  // near threshold must leave room for the margin
    [InlineData(0, 0)]
    public void Invalid_deadline_parameters_are_rejected(int nominationDays, int nearDays)
    {
        var options = Small with { NominationPeriodDays = nominationDays, NearDeadlineDays = nearDays };

        Assert.Throws<ArgumentException>(() => DataSetGenerator.Generate(options));
    }

    [Fact]
    public void Deadline_parameters_drive_the_placement()
    {
        var options = Small with { NominationPeriodDays = 20, NearDeadlineDays = 3 };
        var data = DataSetGenerator.Generate(options);

        foreach (var fine in data.Fines.Where(f => f.Class != FineClass.Duplicate))
        {
            AssertDeadlineMargin(fine, TimeSpan.FromDays(20), TimeSpan.FromDays(3));
            var remaining = fine.NotifiedAt + TimeSpan.FromDays(20) - fine.DeliveredAt;
            switch (fine.Class)
            {
                case FineClass.NearDeadline:
                    Assert.InRange(remaining, TimeSpan.Zero, TimeSpan.FromDays(3));
                    break;
                case FineClass.Expired:
                    Assert.True(remaining < TimeSpan.Zero);
                    break;
                default:
                    Assert.True(remaining > TimeSpan.FromDays(3));
                    break;
            }
        }
    }

    [Fact]
    public void Not_enough_rentals_for_no_driver_fines_is_rejected()
    {
        var options = Small with { Rentals = 10, Variant = NoRentalVariant.NoDriver };

        Assert.Throws<ArgumentException>(() => DataSetGenerator.Generate(options));
    }

    [Fact]
    public void Same_options_give_identical_data()
    {
        var again = DataSetGenerator.Generate(Small);

        Assert.Equal(Data.Vehicles, again.Vehicles);
        Assert.Equal(Data.Drivers, again.Drivers);
        Assert.Equal(Data.Rentals, again.Rentals);
        Assert.Equal(Data.InfractionTypes, again.InfractionTypes);
        Assert.Equal(Data.Fines, again.Fines);
    }

    private static (string, string) NormalizedKey(GeneratedFine fine)
    {
        InfractionNotice.TryCreate(fine.IssuingAuthority, fine.NoticeNumber, out var notice);
        return (notice!.IssuingAuthority, notice.NoticeNumber);
    }

    private static VehicleRow? VehicleOf(GeneratedFine fine) =>
        Data.Vehicles.SingleOrDefault(v => v.Plate == fine.LicensePlate);

    private static List<RentalRow> ActiveRentals(GeneratedFine fine, DateTimeOffset? at = null)
    {
        var vehicle = VehicleOf(fine);
        var t = at ?? fine.OccurredAt;
        return vehicle is null
            ? []
            : [.. Data.Rentals.Where(r => r.VehicleId == vehicle.Id && r.StartAt <= t && (r.EndAt is null || t < r.EndAt))];
    }

    private static void AssertRentalMargin(GeneratedFine fine, RentalRow rental)
    {
        Assert.True(fine.OccurredAt - rental.StartAt >= Margin);
        Assert.True(rental.EndAt is null || rental.EndAt.Value - fine.OccurredAt >= Margin);
    }

    private static void AssertDeadlineMargin(GeneratedFine fine, TimeSpan nomination, TimeSpan near)
    {
        var remaining = fine.NotifiedAt + nomination - fine.DeliveredAt;
        Assert.True((remaining - TimeSpan.Zero).Duration() >= Margin, $"line {fine.Line}: {remaining} too close to 0");
        Assert.True((remaining - near).Duration() >= Margin, $"line {fine.Line}: {remaining} too close to {near}");
    }
}
