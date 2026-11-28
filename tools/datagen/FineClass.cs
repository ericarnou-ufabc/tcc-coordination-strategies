namespace Datagen;

/// <summary>
/// Intended class of a generated fine. The order is the tie-break order of the largest-remainder
/// allocation and the order of the counts in the manifest.
/// </summary>
public enum FineClass
{
    /// <summary>Complete path, Step 5 = WithinDeadline.</summary>
    WithinDeadline,

    /// <summary>Complete path, Step 5 = NearDeadline.</summary>
    NearDeadline,

    /// <summary>Complete path, Step 5 = Expired.</summary>
    Expired,

    /// <summary>Step 3 = NoActiveRental: no rental active at occurredAt (2 HTTP calls).</summary>
    NoRental,

    /// <summary>Step 3 = NoActiveRental: active rental whose driver is missing from User Service (3 HTTP calls).</summary>
    NoDriver,

    /// <summary>Step 2 = NotInFleet: plate not in the fleet.</summary>
    NotInFleet,

    /// <summary>Step 1 = Duplicate: reuses the notice key of an earlier fine.</summary>
    Duplicate,
}
