namespace Fines.Infrastructure.Persistence;

/// <summary>
/// Row of <c>fine</c>. Inserted by <c>/intake</c> with <c>received_at</c>, the raw payload and the
/// normalized duplicate key (ADR 0015 §2); parsed columns are written by Step 1 and the outcomes by
/// each step; <c>completed_at</c> by the <c>StepExecutor</c> when it closes step 6 (ADR 0013 §1).
/// Every parsed column is nullable because the row exists before the payload is validated.
/// </summary>
public sealed class FineRow
{
    public Guid Id { get; set; }

    /// <summary><c>clock_timestamp()</c> at insert (column default).</summary>
    public DateTimeOffset ReceivedAt { get; set; }

    public string RawPayload { get; set; } = "";

    public string? IssuingAuthority { get; set; }

    public string? NoticeNumber { get; set; }

    public string? LicensePlate { get; set; }

    public string? InfractionCode { get; set; }

    public DateTimeOffset? OccurredAt { get; set; }

    public string? Location { get; set; }

    public DateTimeOffset? NotifiedAt { get; set; }

    public DateTimeOffset? DeliveredAt { get; set; }

    public Guid? VehicleId { get; set; }

    public Guid? RentalId { get; set; }

    public Guid? DriverId { get; set; }

    public string? Severity { get; set; }

    public int? Points { get; set; }

    public decimal? Amount { get; set; }

    public string? CaptureOutcome { get; set; }

    public string? VehicleIdentificationOutcome { get; set; }

    public string? DriverIdentificationOutcome { get; set; }

    public string? ClassificationOutcome { get; set; }

    public string? DeadlineCheckOutcome { get; set; }

    public string? RoutingDecision { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }
}

/// <summary>Row of <c>infraction_type</c> (reference data, loaded by <c>datagen load --target fine-reference</c>).</summary>
public sealed class InfractionTypeRow
{
    public string Code { get; set; } = "";

    public string Description { get; set; } = "";

    public string Severity { get; set; } = "";

    public int Multiplier { get; set; }
}

/// <summary>
/// Row of <c>processing_history</c>, written only by the <c>StepExecutor</c>. <c>step</c> = the
/// <c>PipelineStep</c> value (1..6), <c>outcome</c> = the enum member name (V0.md contracts; EQ3).
/// </summary>
public sealed class ProcessingHistoryRow
{
    public Guid FineId { get; set; }

    public int Step { get; set; }

    public string? Outcome { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }
}

/// <summary>Row of <c>orchestration_state</c>: last transition of an orchestrated fine (E1, and E2 in slice 3).</summary>
public sealed class OrchestrationStateRow
{
    public Guid FineId { get; set; }

    /// <summary>Last step run; null at the E2 start, before step 1.</summary>
    public int? LastStep { get; set; }

    public string? LastOutcome { get; set; }

    /// <summary>Next step, or null when the pipeline ended.</summary>
    public int? NextStep { get; set; }
}

/// <summary>
/// Row of <c>outbox</c> (E2/E3, identical in both): written in the same transaction as the effect that
/// produces it; <see cref="Id"/> is the message id end to end (V0.md contract 3). <c>published_at</c> is set by
/// the <c>OutboxPublisher</c> after <c>PutEvents</c>.
/// </summary>
public sealed class OutboxRow
{
    public Guid Id { get; set; }

    public Guid FineId { get; set; }

    public string DetailType { get; set; } = "";

    /// <summary>JSON <c>{ "step", "outcome" }</c> of the message (null for commands and <c>Event.FineReceived</c>).</summary>
    public string Payload { get; set; } = "{}";

    /// <summary><c>clock_timestamp()</c> at insert; becomes the envelope's <c>occurredAt</c>.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }
}

/// <summary>Row of <c>inbox</c> (E2/E3): one per delivered message id, inserted in the same transaction as the effect.</summary>
public sealed class InboxRow
{
    public Guid MessageId { get; set; }

    public Guid FineId { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }
}
