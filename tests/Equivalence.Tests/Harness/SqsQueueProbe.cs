using Amazon.Runtime;
using Amazon.SQS;

namespace Equivalence.Tests.Harness;

/// <summary>
/// <see cref="IQueueProbe"/> over the stack's LocalStack: visible + in-flight messages of every work queue and DLQ
/// created by the messaging init script. Test code only (production clients use AWS_ENDPOINT_URL, A-04).
/// </summary>
public sealed class SqsQueueProbe(Uri localStack) : IQueueProbe, IDisposable
{
    public static readonly string[] WorkQueues =
    [
        "cmd-step-1", "cmd-step-2", "cmd-step-3", "cmd-step-4", "cmd-step-5", "cmd-step-6", "orchestrator-responses",
        "evt-step-1", "evt-step-2", "evt-step-3", "evt-step-4", "evt-step-5", "evt-step-6",
    ];

    private readonly AmazonSQSClient _sqs = new(
        new BasicAWSCredentials("test", "test"),
        new AmazonSQSConfig { ServiceURL = localStack.ToString(), AuthenticationRegion = "us-east-1" });

    public async Task<IReadOnlyDictionary<string, long>> MessagesPerQueueAsync(CancellationToken ct)
    {
        var depths = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var queue in WorkQueues.SelectMany(q => new[] { q, q + "-dlq" }))
        {
            var url = (await _sqs.GetQueueUrlAsync(queue, ct)).QueueUrl;
            var attributes = await _sqs.GetQueueAttributesAsync(url, ["ApproximateNumberOfMessages", "ApproximateNumberOfMessagesNotVisible"], ct);
            depths[queue] = attributes.ApproximateNumberOfMessages + attributes.ApproximateNumberOfMessagesNotVisible;
        }

        return depths;
    }

    public void Dispose() => _sqs.Dispose();
}
