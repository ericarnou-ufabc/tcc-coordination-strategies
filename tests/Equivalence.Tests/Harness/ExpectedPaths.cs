using Datagen;
using Datagen.AcceptanceTests.Support;
using Equivalence.Tests.Comparison;

namespace Equivalence.Tests.Harness;

/// <summary>
/// Paths of ADR 0013 §3 for a generated load, decided by QA's independent classifier from the raw files
/// (never from what the system under test recorded, which would make the HTTP check circular).
/// </summary>
public static class ExpectedPaths
{
    public static PathCounts From(string datasetDirectory, int nominationPeriodDays = 30, int nearDeadlineDays = 5)
    {
        var classified = FineClassifier.Classify(GeneratedDataset.Load(datasetDirectory), nominationPeriodDays, nearDeadlineDays);
        int Count(params FineClass[] classes) => classified.Count(f => classes.Contains(f.Class));

        return new PathCounts(
            Complete: Count(FineClass.WithinDeadline, FineClass.NearDeadline, FineClass.Expired),
            Duplicate: Count(FineClass.Duplicate),
            NotInFleet: Count(FineClass.NotInFleet),
            NoRental: Count(FineClass.NoRental),
            NoDriver: Count(FineClass.NoDriver));
    }
}
