using System.Text.Json;
using Amazon.EventBridge;
using Amazon.EventBridge.Model;
using BuildingBlocks.Serialization;
using Fines.Application.Messaging;
using Fines.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fines.Infrastructure.Messaging;

/// <summary>
/// Publishes the outbox (SENIOR_DEVELOPER.md §4.6), identically for E2 and E3: every
/// <see cref="MessagingOptions.OutboxPollingInterval"/> it reads up to 10 unpublished rows
/// <c>FOR UPDATE SKIP LOCKED</c>, sends them in one <c>PutEvents</c> and sets <c>published_at</c> for the
/// accepted entries in the same transaction. A full batch is followed immediately by the next one.
/// </summary>
public sealed partial class OutboxPublisher(
    IServiceScopeFactory scopes, IAmazonEventBridge events, MessagingOptions options, ILogger<OutboxPublisher> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            int read;
            try
            {
                read = await PublishBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // The publisher must survive a failed round; rows stay unpublished and are retried.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogPublishFailed(exception);
                read = 0;
            }

            if (read < MessagingOptions.BatchSize)
            {
                try
                {
                    await Task.Delay(options.OutboxPollingInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    /// <returns>Number of rows read in this round.</returns>
    private async Task<int> PublishBatchAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FinesDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var rows = await db.Outbox
            .FromSql($"SELECT * FROM outbox WHERE published_at IS NULL ORDER BY created_at LIMIT {MessagingOptions.BatchSize} FOR UPDATE SKIP LOCKED")
            .AsNoTracking()
            .ToListAsync(ct);
        if (rows.Count == 0)
        {
            await transaction.CommitAsync(ct);
            return 0;
        }

        var response = await events.PutEventsAsync(new PutEventsRequest { Entries = [.. rows.Select(Entry)] }, ct);
        var published = rows
            .Where((_, i) => string.IsNullOrEmpty(response.Entries?[i].ErrorCode))
            .Select(row => row.Id)
            .ToArray();
        if (published.Length > 0)
        {
            await db.Database.ExecuteSqlAsync($"UPDATE outbox SET published_at = clock_timestamp() WHERE id = ANY({published})", ct);
        }

        await transaction.CommitAsync(ct);
        return rows.Count;
    }

    private PutEventsRequestEntry Entry(OutboxRow row)
    {
        var payload = JsonSerializer.Deserialize<OutboxPayload>(row.Payload, JsonDefaults.Options) ?? new OutboxPayload(null, null);
        var envelope = new MessageEnvelope(row.Id, row.FineId, row.DetailType, payload.Step, payload.Outcome, row.CreatedAt, null);
        return new PutEventsRequestEntry
        {
            EventBusName = options.EventBusName,
            Source = MessageTypes.Source,
            DetailType = row.DetailType,
            Detail = JsonSerializer.Serialize(envelope, JsonDefaults.Options),
        };
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox publishing round failed; rows stay unpublished and are retried")]
    private partial void LogPublishFailed(Exception exception);
}
