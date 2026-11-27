namespace Datagen;

/// <summary>Generator parameters; defaults from docs/tasks/M2.md. Every value is written to the manifest.</summary>
public sealed record GeneratorOptions(ulong Seed, int Fines)
{
    public static readonly DateTimeOffset DefaultBaseDate = new(2026, 1, 5, 0, 0, 0, TimeSpan.FromHours(-3));

    public int Vehicles { get; init; } = 10_000;

    public int Drivers { get; init; } = 40_000;

    public int Rentals { get; init; } = 200_000;

    public int InfractionTypes { get; init; } = 50;

    /// <summary>All generated instants are offsets from this instant (never the wall clock).</summary>
    public DateTimeOffset BaseDate { get; init; } = DefaultBaseDate;

    public FineComposition Composition { get; init; } = FineComposition.Default;

    public NoRentalVariant Variant { get; init; } = NoRentalVariant.NoRental;

    /// <summary>Escalated to the author (ADR 0012 item 1); used only to place notifiedAt/deliveredAt.</summary>
    public int NominationPeriodDays { get; init; } = 30;

    /// <summary>Escalated to the author (ADR 0012 item 1); used only to place notifiedAt/deliveredAt.</summary>
    public int NearDeadlineDays { get; init; } = 5;
}
