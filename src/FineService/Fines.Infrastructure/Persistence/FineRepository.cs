using Fines.Application.Ports;
using Fines.Domain;
using Microsoft.EntityFrameworkCore;

namespace Fines.Infrastructure.Persistence;

/// <summary>
/// <see cref="IFineRepository"/> over <c>fine</c>. Fines are rebuilt with <see cref="Fine.Restore"/>
/// and written back from <see cref="Fine.ToSnapshot"/> by <see cref="FlushAsync"/>, called by the unit of
/// work. The duplicate key columns are written only by <c>/intake</c> and never here (ADR 0013 §2).
/// </summary>
public sealed class FineRepository(FinesDbContext db) : IFineRepository
{
    private readonly List<Fine> _tracked = [];

    public async Task<Fine> GetAsync(Guid fineId, CancellationToken ct)
    {
        var row = await db.Fines.SingleOrDefaultAsync(f => f.Id == fineId, ct)
            ?? throw new InvalidOperationException($"Fine {fineId} not found.");
        if (row.CaptureOutcome is null || row.IssuingAuthority is null || row.NoticeNumber is null)
        {
            throw new InvalidOperationException($"Fine {fineId} has not been captured (Step 1) yet.");
        }

        var fine = Fine.Restore(FineMapping.ToSnapshot(row));
        _tracked.Add(fine);
        return fine;
    }

    public async Task<bool> ExistsEarlierWithSameNoticeAsync(Guid fineId, InfractionNotice notice, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(notice);
        return await db.Database.SqlQuery<bool>(
            $"""
            SELECT EXISTS (
                SELECT 1
                FROM fine AS other
                JOIN fine AS me ON me.id = {fineId}
                WHERE other.issuing_authority = {notice.IssuingAuthority}
                  AND other.notice_number = {notice.NoticeNumber}
                  AND (other.received_at, other.id) < (me.received_at, me.id)) AS "Value"
            """).SingleAsync(ct);
    }

    public void Register(Fine fine)
    {
        ArgumentNullException.ThrowIfNull(fine);
        _tracked.Add(fine);
    }

    /// <summary>Copies the state of every loaded or registered fine to its row (before <c>SaveChanges</c>).</summary>
    internal async Task FlushAsync(CancellationToken ct)
    {
        foreach (var fine in _tracked)
        {
            var row = await db.Fines.FindAsync([fine.Id], ct)
                ?? throw new InvalidOperationException($"Fine {fine.Id} has no intake row.");
            FineMapping.Apply(fine.ToSnapshot(), row);
        }
    }
}
