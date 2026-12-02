using Fines.Application.Messaging;
using Fines.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fines.Infrastructure.Messaging;

/// <summary>Inbox of E2/E3 (SENIOR_DEVELOPER.md §4.6), the same code for both strategies.</summary>
public static class Inbox
{
    /// <summary>
    /// Records the delivery in the caller's transaction. False = the message id was already accepted: a
    /// redelivery, to be acknowledged and discarded without effects.
    /// </summary>
    public static async Task<bool> TryAcceptAsync(FinesDbContext db, MessageEnvelope envelope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(envelope);
        var inserted = await db.Database.ExecuteSqlAsync(
            $"INSERT INTO inbox (message_id, fine_id, received_at) VALUES ({envelope.MessageId}, {envelope.FineId}, clock_timestamp()) ON CONFLICT (message_id) DO NOTHING",
            ct);
        return inserted == 1;
    }
}
