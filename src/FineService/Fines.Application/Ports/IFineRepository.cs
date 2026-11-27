using Fines.Domain;

namespace Fines.Application.Ports;

/// <summary>Fines of <c>fine_service_db</c>. Changes are persisted by <see cref="IUnitOfWork.CommitAsync"/>.</summary>
public interface IFineRepository
{
    /// <summary>Loads the fine for update. A missing fine is a defect.</summary>
    /// <exception cref="InvalidOperationException">No fine with <paramref name="fineId"/>.</exception>
    Task<Fine> GetAsync(Guid fineId, CancellationToken ct);

    /// <summary>
    /// R4: true iff another fine with the same <paramref name="notice"/> has an earlier
    /// <c>(received_at, id)</c> than <paramref name="fineId"/>.
    /// </summary>
    Task<bool> ExistsEarlierWithSameNoticeAsync(Guid fineId, InfractionNotice notice, CancellationToken ct);

    /// <summary>
    /// Step 1: attaches the parsed <paramref name="fine"/> to the row already inserted by <c>/intake</c>
    /// (same id), so its columns are written by the next <see cref="IUnitOfWork.CommitAsync"/>.
    /// </summary>
    void Register(Fine fine);

    /// <summary>R9: sets <c>completed_at = clock_timestamp()</c> in the current transaction (Step 6 only).</summary>
    Task MarkCompletedAsync(Guid fineId, CancellationToken ct);
}
