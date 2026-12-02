using System.Text.Json;
using System.Text.Json.Serialization;
using BuildingBlocks.Serialization;
using Fines.Application.Pipeline;

namespace Fines.Application.Messaging;

/// <summary>
/// The single message envelope of E2 and E3 (SENIOR_DEVELOPER.md §4.8, EQ3), serialized with
/// <see cref="JsonDefaults.Options"/>. <see cref="MessageId"/> is the outbox row id, assigned by the producer
/// and propagated end to end (V0.md contract 3; Inbox key). <see cref="OccurredAt"/> is the outbox
/// <c>created_at</c> (<c>clock_timestamp()</c>), never the process clock.
/// </summary>
public sealed record MessageEnvelope(
    Guid MessageId,
    Guid FineId,
    string Type,
    int? Step,
    string? Outcome,
    DateTimeOffset OccurredAt,
    JsonElement? Payload)
{
    /// <summary>The step result carried by responses and step events; null for commands and <c>Event.FineReceived</c>.</summary>
    [JsonIgnore]
    public StepResult? Result =>
        Step is { } step && Outcome is { } outcome ? new StepResult((PipelineStep)step, outcome) : null;

    /// <summary>Reads the envelope from the <c>detail</c> of the EventBridge event that a rule delivered to SQS.</summary>
    /// <exception cref="JsonException">The body is not an EventBridge event with a complete envelope.</exception>
    public static MessageEnvelope FromEventBridgeSqsBody(string body)
    {
        using var document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("detail", out var detail) || detail.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("SQS body is not an EventBridge event with a detail object.");
        }

        // detail is a JSON object here, so Deserialize returns an instance (never null).
        var envelope = detail.Deserialize<MessageEnvelope>(JsonDefaults.Options)!;
        if (envelope.MessageId == Guid.Empty || envelope.FineId == Guid.Empty || string.IsNullOrEmpty(envelope.Type))
        {
            throw new JsonException("Envelope without messageId, fineId or type.");
        }

        return envelope;
    }
}
