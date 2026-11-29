using Fines.Application.Ports;
using Fines.Domain;
using Microsoft.EntityFrameworkCore;

namespace Fines.Infrastructure.Persistence;

/// <summary>Reference data <c>infraction_type</c>, read without tracking and without caching.</summary>
public sealed class InfractionTypeRepository(FinesDbContext db) : IInfractionTypeRepository
{
    public async Task<InfractionType?> FindAsync(string code, CancellationToken ct)
    {
        var row = await db.InfractionTypes.AsNoTracking().SingleOrDefaultAsync(t => t.Code == code, ct);
        return row is null ? null : InfractionType.Create(row.Code, row.Description, Enum.Parse<Severity>(row.Severity), row.Multiplier);
    }
}
