using System.Text;
using Datagen.AcceptanceTests.Support;

namespace Datagen.AcceptanceTests;

/// <summary>
/// EQ8 (TECH_LEAD.md §7, M2.md): the same seed and parameters produce byte-identical data files; a different
/// seed changes every data file; the manifest hashes are the hashes of the files actually written.
/// </summary>
public sealed class DeterminismTests
{
    public static TheoryData<string> DataFiles() => [.. GeneratedDataset.DataFiles];

    [Theory]
    [MemberData(nameof(DataFiles))]
    public void EQ8_same_seed_and_parameters_give_identical_bytes(string file)
    {
        var (a, _) = GeneratedRuns.Get(GeneratedRuns.Default(), instance: "a");
        var (b, _) = GeneratedRuns.Get(GeneratedRuns.Default(), instance: "b");

        Assert.Equal(GeneratedDataset.Sha256Of(Path.Combine(a, file)), GeneratedDataset.Sha256Of(Path.Combine(b, file)));
    }

    [Theory]
    [MemberData(nameof(DataFiles))]
    public void EQ8_different_seed_changes_every_data_file(string file)
    {
        var (a, _) = GeneratedRuns.Get(GeneratedRuns.Default());
        var (c, _) = GeneratedRuns.Get(GeneratedRuns.Default(GeneratedRuns.Seed + 1));

        Assert.NotEqual(GeneratedDataset.Sha256Of(Path.Combine(a, file)), GeneratedDataset.Sha256Of(Path.Combine(c, file)));
    }

    [Theory]
    [MemberData(nameof(DataFiles))]
    public void EQ8_manifest_hash_is_the_hash_of_the_written_file(string file)
    {
        var (dir, manifest) = GeneratedRuns.Get(GeneratedRuns.Default());

        Assert.Equal(GeneratedDataset.Sha256Of(Path.Combine(dir, file)), manifest.Sha256[file]);
    }

    [Theory]
    [MemberData(nameof(DataFiles))]
    public void Files_are_utf8_without_bom_with_lf_line_endings(string file)
    {
        var (dir, _) = GeneratedRuns.Get(GeneratedRuns.Default());
        var bytes = File.ReadAllBytes(Path.Combine(dir, file));

        Assert.False(bytes is [0xEF, 0xBB, 0xBF, ..], "UTF-8 BOM found");
        Assert.DoesNotContain((byte)'\r', bytes);
        _ = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes); // throws on invalid UTF-8
    }
}
