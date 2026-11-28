using Datagen;
using Equivalence.Tests.Comparison;

namespace Equivalence.Tests.Harness;

public sealed class ExpectedPathsTests
{
    /// <summary>The v0 load (1 000 fines, fixed seed, default composition) and the paths it must produce.</summary>
    [Fact]
    public void V0_load_of_1000_fines_has_the_expected_paths()
    {
        var dir = Path.Combine(Path.GetTempPath(), "equivalence-paths-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Generator.Generate(new GeneratorOptions(20_261_127, 1_000), dir);

            var paths = ExpectedPaths.From(dir);

            Assert.Equal(new PathCounts(Complete: 900, Duplicate: 20, NotInFleet: 30, NoRental: 50, NoDriver: 0), paths);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
