namespace Fines.Application.Ports;

/// <summary>
/// Transaction of one handler (TECH_LEAD.md §5: the transaction belongs to the handler). Everything
/// done through the repositories and <see cref="IEventPublisher"/> in a handler is committed atomically.
/// </summary>
public interface IUnitOfWork
{
    Task CommitAsync(CancellationToken ct);
}
