using System.Text.Json;
using BuildingBlocks.Serialization;
using Fines.Application.Ports;
using Fines.Application.Steps.Capture;
using Microsoft.EntityFrameworkCore;

namespace Fines.Infrastructure.Persistence;

/// <summary>Reads the raw intake payload for Step 1 with the shared <see cref="JsonDefaults.Options"/> (EQ3).</summary>
public sealed class FineIntakeReader(FinesDbContext db) : IFineIntakeReader
{
    /// <exception cref="JsonException">A field has the wrong JSON type (a defect of the payload, like a validation failure).</exception>
    public async Task<FineIntake> GetAsync(Guid fineId, CancellationToken ct)
    {
        var payload = await db.Fines.AsNoTracking().Where(f => f.Id == fineId).Select(f => f.RawPayload).SingleOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"Fine {fineId} not found.");
        return JsonSerializer.Deserialize<FineIntake>(payload, JsonDefaults.Options)
            ?? throw new JsonException($"Fine {fineId} has an empty payload.");
    }
}
