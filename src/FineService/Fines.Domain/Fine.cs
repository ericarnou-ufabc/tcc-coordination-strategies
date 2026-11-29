using CaptureResult = Fines.Domain.CaptureOutcome;
using ClassificationResult = Fines.Domain.ClassificationOutcome;
using DeadlineResult = Fines.Domain.DeadlineCheckOutcome;
using DriverResult = Fines.Domain.DriverIdentificationOutcome;
using Routing = Fines.Domain.RoutingDecision;
using VehicleResult = Fines.Domain.VehicleIdentificationOutcome;

namespace Fines.Domain;

/// <summary>
/// Traffic fine going through the six-step pipeline. The entity decides every business outcome
/// (ADR 0010, R4–R8) and enforces step order (R11); handlers only load, call and persist.
/// </summary>
/// <remarks>
/// Each step method throws <see cref="InvalidOperationException"/> when called out of order or on an
/// already decided step. Business outcomes are returned as enums, never as exceptions.
/// (The aliases above avoid the clash between the nullable outcome properties and the enum names.)
/// </remarks>
public sealed class Fine
{
    private Fine(
        Guid id,
        InfractionNotice notice,
        LicensePlate plate,
        string infractionCode,
        DateTimeOffset occurredAt,
        string location,
        DateTimeOffset notifiedAt,
        DateTimeOffset deliveredAt)
    {
        Id = id;
        Notice = notice;
        Plate = plate;
        InfractionCode = infractionCode;
        OccurredAt = occurredAt;
        Location = location;
        NotifiedAt = notifiedAt;
        DeliveredAt = deliveredAt;
    }

    public Guid Id { get; }

    public InfractionNotice Notice { get; }

    public LicensePlate Plate { get; }

    public string InfractionCode { get; }

    public DateTimeOffset OccurredAt { get; }

    public string Location { get; }

    /// <summary>Instant of the notice of infraction; starts the nomination deadline (R6).</summary>
    public DateTimeOffset NotifiedAt { get; }

    /// <summary>Instant the notice was delivered to the company; reference instant of Step 5 (R6).</summary>
    public DateTimeOffset DeliveredAt { get; }

    public Guid? VehicleId { get; private set; }

    public Guid? RentalId { get; private set; }

    public Guid? DriverId { get; private set; }

    public Severity? Severity { get; private set; }

    public int? Points { get; private set; }

    public decimal? Amount { get; private set; }

    public CaptureResult? CaptureOutcome { get; private set; }

    public VehicleResult? VehicleIdentificationOutcome { get; private set; }

    public DriverResult? DriverIdentificationOutcome { get; private set; }

    public ClassificationResult? ClassificationOutcome { get; private set; }

    public DeadlineResult? DeadlineCheckOutcome { get; private set; }

    public Routing? RoutingDecision { get; private set; }

    /// <exception cref="ArgumentException">An argument is missing or the instants are out of order (R1).</exception>
    public static Fine Receive(
        Guid id,
        InfractionNotice notice,
        LicensePlate plate,
        string infractionCode,
        DateTimeOffset occurredAt,
        string location,
        DateTimeOffset notifiedAt,
        DateTimeOffset deliveredAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Fine id must not be empty.", nameof(id));
        }

        ArgumentNullException.ThrowIfNull(notice);

        if (plate.Value is null)
        {
            throw new ArgumentException("License plate must be parsed, not default.", nameof(plate));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(infractionCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(location);

        if (notifiedAt < occurredAt)
        {
            throw new ArgumentException("notifiedAt must not be earlier than occurredAt.", nameof(notifiedAt));
        }

        if (deliveredAt < notifiedAt)
        {
            throw new ArgumentException("deliveredAt must not be earlier than notifiedAt.", nameof(deliveredAt));
        }

        return new Fine(id, notice, plate, infractionCode, occurredAt, location, notifiedAt, deliveredAt);
    }

    /// <summary>Persistence only: the complete state, see <see cref="FineSnapshot"/>.</summary>
    public FineSnapshot ToSnapshot() => new(
        Id, Notice, Plate, InfractionCode, OccurredAt, Location, NotifiedAt, DeliveredAt,
        VehicleId, RentalId, DriverId, Severity, Points, Amount,
        CaptureOutcome, VehicleIdentificationOutcome, DriverIdentificationOutcome, ClassificationOutcome, DeadlineCheckOutcome, RoutingDecision);

    /// <summary>
    /// Persistence only: rebuilds a fine saved with <see cref="ToSnapshot"/>, keeping every recorded
    /// outcome. The step-order invariants (R11) apply to the restored fine as to the original.
    /// </summary>
    public static Fine Restore(FineSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new Fine(
            snapshot.Id, snapshot.Notice, snapshot.Plate, snapshot.InfractionCode, snapshot.OccurredAt,
            snapshot.Location, snapshot.NotifiedAt, snapshot.DeliveredAt)
        {
            VehicleId = snapshot.VehicleId,
            RentalId = snapshot.RentalId,
            DriverId = snapshot.DriverId,
            Severity = snapshot.Severity,
            Points = snapshot.Points,
            Amount = snapshot.Amount,
            CaptureOutcome = snapshot.CaptureOutcome,
            VehicleIdentificationOutcome = snapshot.VehicleIdentificationOutcome,
            DriverIdentificationOutcome = snapshot.DriverIdentificationOutcome,
            ClassificationOutcome = snapshot.ClassificationOutcome,
            DeadlineCheckOutcome = snapshot.DeadlineCheckOutcome,
            RoutingDecision = snapshot.RoutingDecision,
        };
    }

    /// <summary>Step 1 (R4): duplicate iff an earlier fine (by received_at, id) has the same notice.</summary>
    public CaptureResult Capture(bool earlierFineWithSameNoticeExists)
    {
        EnsureUndecided(CaptureOutcome, nameof(Capture));

        CaptureOutcome = earlierFineWithSameNoticeExists ? CaptureResult.Duplicate : CaptureResult.Registered;
        return CaptureOutcome.Value;
    }

    /// <summary>Step 2: <paramref name="vehicleId"/> is the fleet vehicle with this plate, or null.</summary>
    public VehicleResult IdentifyVehicle(Guid? vehicleId)
    {
        EnsureUndecided(VehicleIdentificationOutcome, nameof(IdentifyVehicle));
        EnsurePrevious(CaptureOutcome == CaptureResult.Registered, nameof(IdentifyVehicle));
        EnsureNotEmpty(vehicleId, nameof(vehicleId));

        VehicleId = vehicleId;
        VehicleIdentificationOutcome = vehicleId is null ? VehicleResult.NotInFleet : VehicleResult.Identified;
        return VehicleIdentificationOutcome.Value;
    }

    /// <summary>
    /// Step 3 (R7): <paramref name="rentalId"/> is the rental active at <see cref="OccurredAt"/>, or null;
    /// <paramref name="driverId"/> is the driver of that rental, or null when User Service has none
    /// (data inconsistency, routed to manual review). Both are required for <c>Identified</c>.
    /// </summary>
    /// <exception cref="ArgumentException">A driver without a rental, or an empty id.</exception>
    public DriverResult IdentifyDriver(Guid? rentalId, Guid? driverId)
    {
        EnsureUndecided(DriverIdentificationOutcome, nameof(IdentifyDriver));
        EnsurePrevious(VehicleIdentificationOutcome == VehicleResult.Identified, nameof(IdentifyDriver));
        EnsureNotEmpty(rentalId, nameof(rentalId));
        EnsureNotEmpty(driverId, nameof(driverId));

        if (rentalId is null && driverId is not null)
        {
            throw new ArgumentException("A driver cannot be identified without a rental.", nameof(driverId));
        }

        RentalId = rentalId;
        DriverId = driverId;
        DriverIdentificationOutcome = driverId is null ? DriverResult.NoActiveRental : DriverResult.Identified;
        return DriverIdentificationOutcome.Value;
    }

    /// <summary>Step 4 (R5): records severity, points and amount of the fine's infraction type.</summary>
    /// <exception cref="ArgumentException"><paramref name="type"/> is not this fine's infraction code.</exception>
    public ClassificationResult Classify(InfractionType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        EnsureUndecided(ClassificationOutcome, nameof(Classify));
        EnsurePrevious(DriverIdentificationOutcome == DriverResult.Identified, nameof(Classify));

        if (!string.Equals(type.Code, InfractionCode, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"Infraction type '{type.Code}' does not match the fine's code '{InfractionCode}'.", nameof(type));
        }

        Severity = type.Severity;
        Points = type.Points;
        Amount = type.Amount;
        ClassificationOutcome = ClassificationResult.Classified;
        return ClassificationOutcome.Value;
    }

    /// <summary>Step 5 (R6): deadline evaluated at <see cref="DeliveredAt"/>, not at the current time.</summary>
    public DeadlineResult CheckDeadline()
    {
        EnsureUndecided(DeadlineCheckOutcome, nameof(CheckDeadline));
        EnsurePrevious(ClassificationOutcome == ClassificationResult.Classified, nameof(CheckDeadline));

        DeadlineCheckOutcome = DeadlinePolicy.Evaluate(NotifiedAt, DeliveredAt);
        return DeadlineCheckOutcome.Value;
    }

    /// <summary>Step 6 (R8): decided from the fine's own recorded outcomes only.</summary>
    public Routing Route()
    {
        EnsureUndecided(RoutingDecision, nameof(Route));

        RoutingDecision = DecideRouting()
            ?? throw new InvalidOperationException(
                $"{nameof(Route)} requires an early outcome or a completed deadline check (fine {Id}).");
        return RoutingDecision.Value;
    }

    private Routing? DecideRouting()
    {
        if (CaptureOutcome == CaptureResult.Duplicate
            || VehicleIdentificationOutcome == VehicleResult.NotInFleet
            || DriverIdentificationOutcome == DriverResult.NoActiveRental)
        {
            return Routing.ManualReview;
        }

        return DeadlineCheckOutcome switch
        {
            DeadlineResult.WithinDeadline or DeadlineResult.NearDeadline => Routing.DriverNomination,
            DeadlineResult.Expired => Routing.Billing,
            _ => null,
        };
    }

    private void EnsureUndecided<TOutcome>(TOutcome? outcome, string step)
        where TOutcome : struct, Enum
    {
        if (outcome is not null || (RoutingDecision is not null && step != nameof(Route)))
        {
            throw new InvalidOperationException($"{step} was already decided or the fine is already routed (fine {Id}).");
        }
    }

    private void EnsurePrevious(bool previousStepSucceeded, string step)
    {
        if (!previousStepSucceeded)
        {
            throw new InvalidOperationException($"{step} called out of order (fine {Id}).");
        }
    }

    private static void EnsureNotEmpty(Guid? id, string parameterName)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id must not be empty; use null for 'none'.", parameterName);
        }
    }
}
