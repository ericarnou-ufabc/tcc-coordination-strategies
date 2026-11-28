using Datagen;
using Equivalence.Tests.Comparison;

namespace Equivalence.Tests.Harness;

public sealed class ExpectedPathsTests
{
    /// <summary>
    /// The v0 load (fixed seed, default composition) and the paths it must produce. 1 000 fines cannot be generated:
    /// ADR 0012 item 2 places every duplicate ≥ 1 000 lines after its original, so 2 000 is proposed (pending TL).
    /// </summary>
    [Fact]
    public void V0_load_has_the_expected_paths()
    {
        var dir = Path.Combine(Path.GetTempPath(), "equivalence-paths-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Generator.Generate(new GeneratorOptions(V0Load.Seed, V0Load.Fines), dir);

            var paths = ExpectedPaths.From(dir);

            Assert.Equal(new PathCounts(Complete: 1_800, Duplicate: 40, NotInFleet: 60, NoRental: 100, NoDriver: 0), paths);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
