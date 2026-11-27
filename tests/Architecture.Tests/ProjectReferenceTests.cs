using System.Reflection;
using Fines.Domain;

namespace Architecture.Tests;

/// <summary>
/// M0 baseline for rule A-01 (QA.md 4.3). QA owns this project and extends it with A-01..A-05.
/// </summary>
public sealed class ProjectReferenceTests
{
    private static readonly string[] SolutionAssemblyPrefixes = ["BuildingBlocks", "Fines."];

    [Fact]
    public void Domain_does_not_reference_any_other_solution_assembly()
    {
        AssemblyName[] referenced = typeof(DomainAssemblyMarker).Assembly.GetReferencedAssemblies();

        string[] offending = referenced
            .Select(a => a.Name ?? string.Empty)
            .Where(n => SolutionAssemblyPrefixes.Any(p => n.StartsWith(p, StringComparison.Ordinal)))
            .ToArray();

        Assert.Empty(offending);
    }
}
