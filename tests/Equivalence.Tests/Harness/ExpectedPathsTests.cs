using Datagen;
using Equivalence.Tests.Comparison;

namespace Equivalence.Tests.Harness;

public sealed class ExpectedPathsTests
{
    /// <summary>
    /// The v0 load and the paths it must produce: QA's classifier, the generator's manifest and the shares
    /// (2 000 × 0.85/0.05/0.05/0.03/0.02, NoActiveRental split 50/50 by mixed:0.5) must all agree.
    /// </summary>
    [Fact]
    public void V0_load_has_the_expected_paths_per_classifier_and_manifest()
    {
        var dir = Path.Combine(Path.GetTempPath(), "equivalence-paths-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var manifest = Generator.Generate(V0Load.Options(), dir);

            var paths = ExpectedPaths.From(dir);

            Assert.Equal(new PathCounts(Complete: 1_800, Duplicate: 40, NotInFleet: 60, NoRental: 50, NoDriver: 50), paths);
            Assert.Equal(manifest.Counts.GetValueOrDefault(FineClass.NoRental), paths.NoRental);
            Assert.Equal(manifest.Counts.GetValueOrDefault(FineClass.NoDriver), paths.NoDriver);
            Assert.Equal(
                manifest.Counts.GetValueOrDefault(FineClass.WithinDeadline) + manifest.Counts.GetValueOrDefault(FineClass.NearDeadline)
                    + manifest.Counts.GetValueOrDefault(FineClass.Expired),
                paths.Complete);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
