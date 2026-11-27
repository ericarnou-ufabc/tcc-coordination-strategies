namespace Fines.Domain;

// Business outcomes of the six steps (TECH_LEAD.md §3, ADR 0010). Member names are part of the
// message contract (StepResult.Outcome, EQ3): do not rename without a contract change.

/// <summary>Step 1 outcome.</summary>
public enum CaptureOutcome
{
    Registered,
    Duplicate,
}

/// <summary>Step 2 outcome.</summary>
public enum VehicleIdentificationOutcome
{
    Identified,
    NotInFleet,
}

/// <summary>Step 3 outcome.</summary>
public enum DriverIdentificationOutcome
{
    Identified,
    NoActiveRental,
}

/// <summary>Step 4 outcome.</summary>
public enum ClassificationOutcome
{
    Classified,
}

/// <summary>Step 5 outcome.</summary>
public enum DeadlineCheckOutcome
{
    WithinDeadline,
    NearDeadline,
    Expired,
}

/// <summary>Step 6 outcome: final routing of the fine.</summary>
public enum RoutingDecision
{
    DriverNomination,
    Billing,
    ManualReview,
}
