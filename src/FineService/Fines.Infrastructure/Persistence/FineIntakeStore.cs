using System.Text.Json;
using Fines.Domain;

namespace Fines.Infrastructure.Persistence;

/// <summary>
/// <c>/intake</c> persistence (ADR 0015 §1–2): one insert with <c>received_at = clock_timestamp()</c>,
/// the raw payload and the duplicate key normalized by <see cref="InfractionNotice.TryCreate"/>, or NULL
/// when it does not normalize. No format validation here: that is Step 1's job.
/// </summary>
public sealed class FineIntakeStore(FinesDbContext db)
{
    /// <returns>The new fine id.</returns>
    public async Task<Guid> InsertAsync(JsonElement payload, CancellationToken ct)
    {
        var key = NormalizedKey(payload);
        var row = new FineRow
        {
            Id = Guid.NewGuid(),
            RawPayload = payload.GetRawText(),
            IssuingAuthority = key?.IssuingAuthority,
            NoticeNumber = key?.NoticeNumber,
        };
        db.Fines.Add(row);
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    /// <summary>The normalized (issuing authority, notice number), or null when either is absent, not a string, or invalid.</summary>
    public static InfractionNotice? NormalizedKey(JsonElement payload) =>
        payload.ValueKind == JsonValueKind.Object
        && InfractionNotice.TryCreate(StringProperty(payload, "issuingAuthority"), StringProperty(payload, "noticeNumber"), out var notice)
            ? notice
            : null;

    private static string? StringProperty(JsonElement payload, string name)
    {
        foreach (var property in payload.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
            }
        }

        return null;
    }
}
