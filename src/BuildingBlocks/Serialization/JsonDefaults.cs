using System.Text.Json;
using System.Text.Json.Serialization;

namespace BuildingBlocks.Serialization;

/// <summary>
/// The single <see cref="JsonSerializerOptions"/> of the system (EQ3): message envelopes, outbox
/// payloads and HTTP bodies use this instance in E1, E2 and E3. Camel case, no indentation, enums as
/// strings (numbers rejected). Read-only, so no caller can change it at run time.
/// </summary>
public static class JsonDefaults
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = false,
        };
        options.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
