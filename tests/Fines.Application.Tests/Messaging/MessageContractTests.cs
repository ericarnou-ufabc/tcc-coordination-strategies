using System.Text.Json;
using BuildingBlocks.Serialization;
using Fines.Application.Messaging;
using Fines.Application.Pipeline;

namespace Fines.Application.Tests.Messaging;

/// <summary>Message contract (SENIOR_DEVELOPER.md §4.8; V0.md contract 3), shared by E2 and E3 (EQ3).</summary>
public sealed class MessageContractTests
{
    private static readonly Guid MessageId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid FineId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly DateTimeOffset OccurredAt = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Detail_types_follow_the_specification()
    {
        Assert.Equal("fine-service", MessageTypes.Source);
        Assert.Equal("Command.Step3", MessageTypes.Command(PipelineStep.DriverIdentification));
        Assert.Equal("Response.Step3", MessageTypes.Response(PipelineStep.DriverIdentification));
        Assert.Equal("Event.Step3Completed", MessageTypes.StepCompleted(PipelineStep.DriverIdentification));
        Assert.Equal("Event.FineReceived", MessageTypes.FineReceived);
        Assert.Equal("Event.EarlyTermination", MessageTypes.EarlyTermination);
    }

    [Fact]
    public void Envelope_serializes_with_the_shared_options_in_fixed_field_order()
    {
        var envelope = new MessageEnvelope(MessageId, FineId, "Response.Step1", 1, "Registered", OccurredAt, null);

        var json = JsonSerializer.Serialize(envelope, JsonDefaults.Options);

        Assert.Equal(
            """{"messageId":"11111111-1111-4111-8111-111111111111","fineId":"22222222-2222-4222-8222-222222222222","type":"Response.Step1","step":1,"outcome":"Registered","occurredAt":"2026-12-01T10:00:00+00:00","payload":null}""",
            json);
    }

    [Fact]
    public void Envelope_is_read_from_the_detail_of_an_eventbridge_event_delivered_by_sqs()
    {
        var body =
            """
            {"version":"0","id":"x","detail-type":"Command.Step2","source":"fine-service","account":"000000000000",
             "time":"2026-12-01T10:00:00Z","region":"us-east-1","resources":[],
             "detail":{"messageId":"11111111-1111-4111-8111-111111111111","fineId":"22222222-2222-4222-8222-222222222222",
                       "type":"Command.Step2","step":2,"outcome":null,"occurredAt":"2026-12-01T10:00:00+00:00","payload":null}}
            """;

        var envelope = MessageEnvelope.FromEventBridgeSqsBody(body);

        Assert.Equal(new MessageEnvelope(MessageId, FineId, "Command.Step2", 2, null, OccurredAt, null), envelope);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"detail-type":"Command.Step2"}""")] // no detail
    [InlineData("""{"detail":"Command.Step2"}""")] // detail is not an object
    [InlineData("""{"detail":null}""")]
    [InlineData("""{"detail":{"fineId":"22222222-2222-4222-8222-222222222222","type":"Command.Step2"}}""")] // no messageId
    [InlineData("""{"detail":{"messageId":"11111111-1111-4111-8111-111111111111","type":"Command.Step2"}}""")] // no fineId
    [InlineData("""{"detail":{"messageId":"11111111-1111-4111-8111-111111111111","fineId":"22222222-2222-4222-8222-222222222222"}}""")] // no type
    [InlineData("""{"detail":{"messageId":"11111111-1111-4111-8111-111111111111","fineId":"22222222-2222-4222-8222-222222222222","type":""}}""")] // empty type
    public void Malformed_body_is_rejected(string body)
    {
        Assert.ThrowsAny<JsonException>(() => MessageEnvelope.FromEventBridgeSqsBody(body));
    }

    [Fact]
    public void Step_result_of_an_envelope_is_rebuilt_for_responses_and_events()
    {
        var envelope = new MessageEnvelope(MessageId, FineId, "Response.Step5", 5, "NearDeadline", OccurredAt, null);

        Assert.Equal(new StepResult(PipelineStep.DeadlineCheck, "NearDeadline"), envelope.Result);
        Assert.Null((envelope with { Step = null, Outcome = null }).Result);
        Assert.Null((envelope with { Outcome = null }).Result); // a command: step, no outcome
        Assert.Null((envelope with { Step = null }).Result);
    }
}
