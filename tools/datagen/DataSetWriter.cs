using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Datagen;

/// <summary>
/// Serializes <see cref="GeneratedData"/> to the output files, byte for byte reproducibly: UTF-8
/// without BOM, LF line endings, invariant culture, fixed column and field order, instants as
/// <c>yyyy-MM-ddTHH:mm:sszzz</c> in the base-date offset.
/// </summary>
public static class DataSetWriter
{
    public const string Vehicles = "vehicles.csv";
    public const string Drivers = "drivers.csv";
    public const string Rentals = "rentals.csv";
    public const string InfractionTypes = "infraction_types.csv";
    public const string Fines = "fines.jsonl";

    private const string InstantFormat = "yyyy-MM-dd'T'HH:mm:sszzz";
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static IReadOnlyDictionary<string, byte[]> Serialize(GeneratedData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [Vehicles] = Csv("id,plate", data.Vehicles.Select(v => new[] { Id(v.Id), v.Plate })),
            [Drivers] = Csv("id,name", data.Drivers.Select(d => new[] { Id(d.Id), d.Name })),
            [Rentals] = Csv(
                "id,vehicle_id,driver_id,start_at,end_at",
                data.Rentals.Select(r => new[] { Id(r.Id), Id(r.VehicleId), Id(r.DriverId), Instant(r.StartAt), r.EndAt is { } end ? Instant(end) : string.Empty })),
            [InfractionTypes] = Csv(
                "code,description,severity,multiplier",
                data.InfractionTypes.Select(t => new[] { t.Code, t.Description, t.Severity.ToString(), t.Multiplier.ToString(CultureInfo.InvariantCulture) })),
            [Fines] = Jsonl(data.Fines),
        };
    }

    public static string Instant(DateTimeOffset instant) => instant.ToString(InstantFormat, CultureInfo.InvariantCulture);

    private static string Id(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    private static byte[] Csv(string header, IEnumerable<string[]> rows)
    {
        var text = new StringBuilder(header).Append('\n');
        foreach (var row in rows)
        {
            foreach (var value in row)
            {
                if (value.AsSpan().IndexOfAny(",\"\r\n") >= 0)
                {
                    throw new InvalidOperationException($"CSV value '{value}' contains a separator, quote or line break.");
                }
            }

            text.AppendJoin(',', row).Append('\n');
        }

        return Utf8NoBom.GetBytes(text.ToString());
    }

    private static byte[] Jsonl(IEnumerable<GeneratedFine> fines)
    {
        using var buffer = new MemoryStream();
        foreach (var fine in fines)
        {
            using (var json = new Utf8JsonWriter(buffer))
            {
                // R1 field names and order (ADR 0010).
                json.WriteStartObject();
                json.WriteString("noticeNumber", fine.NoticeNumber);
                json.WriteString("issuingAuthority", fine.IssuingAuthority);
                json.WriteString("licensePlate", fine.LicensePlate);
                json.WriteString("infractionCode", fine.InfractionCode);
                json.WriteString("occurredAt", Instant(fine.OccurredAt));
                json.WriteString("location", fine.Location);
                json.WriteString("notifiedAt", Instant(fine.NotifiedAt));
                json.WriteString("deliveredAt", Instant(fine.DeliveredAt));
                json.WriteEndObject();
            }

            buffer.WriteByte((byte)'\n');
        }

        return buffer.ToArray();
    }
}
