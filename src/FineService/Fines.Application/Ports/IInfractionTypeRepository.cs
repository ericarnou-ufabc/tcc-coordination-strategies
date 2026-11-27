using Fines.Domain;

namespace Fines.Application.Ports;

/// <summary>Reference data <c>infraction_type</c> (read-only).</summary>
public interface IInfractionTypeRepository
{
    /// <returns>The type with <paramref name="code"/>, or <c>null</c>.</returns>
    Task<InfractionType?> FindAsync(string code, CancellationToken ct);
}
