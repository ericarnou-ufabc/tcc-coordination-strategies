using Fines.Application.Ports;

namespace Fines.Infrastructure.Persistence;

/// <summary>
/// Saves the handler's changes. Inside a step, the <c>StepExecutor</c> owns the database transaction,
/// so these changes commit together with <c>processing_history</c> (SENIOR_DEVELOPER.md §4.3).
/// </summary>
public sealed class UnitOfWork(FinesDbContext db, FineRepository fines) : IUnitOfWork
{
    public async Task CommitAsync(CancellationToken ct)
    {
        await fines.FlushAsync(ct);
        await db.SaveChangesAsync(ct);
    }
}
