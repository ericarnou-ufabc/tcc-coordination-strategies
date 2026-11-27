using System.Text.Json;
using BuildingBlocks.Serialization;

namespace Fines.Application.Tests.BuildingBlocks;

public sealed class JsonDefaultsTests
{
    private enum Color
    {
        DarkRed,
    }

    private sealed record Sample(string FineId, Color Color, int? Missing);

    [Fact]
    public void Options_is_a_single_shared_instance()
    {
        Assert.Same(JsonDefaults.Options, JsonDefaults.Options);
    }

    [Fact]
    public void Options_is_read_only()
    {
        Assert.True(JsonDefaults.Options.IsReadOnly);
        Assert.Throws<InvalidOperationException>(() => JsonDefaults.Options.WriteIndented = true);
    }

    [Fact]
    public void Serializes_camel_case_without_indentation_and_enums_as_strings()
    {
        var json = JsonSerializer.Serialize(new Sample("f-1", Color.DarkRed, null), JsonDefaults.Options);

        Assert.Equal("""{"fineId":"f-1","color":"DarkRed","missing":null}""", json);
    }

    [Fact]
    public void Round_trips_enums_from_their_names()
    {
        var sample = JsonSerializer.Deserialize<Sample>("""{"fineId":"f-1","color":"DarkRed"}""", JsonDefaults.Options);

        Assert.Equal(new Sample("f-1", Color.DarkRed, null), sample);
    }

    [Fact]
    public void Rejects_enum_numbers()
    {
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<Sample>("""{"fineId":"f-1","color":0}""", JsonDefaults.Options));
    }
}
