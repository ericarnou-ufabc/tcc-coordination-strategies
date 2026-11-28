using System.Text.RegularExpressions;
using Architecture.Tests.Support;

namespace Architecture.Tests.Rules;

/// <summary>
/// D8 / M2-QA-01 (Supervisor note, 2026-11-27): no fake, stub, mock or in-memory implementation may reach the
/// composition of a production service, and no production project may depend on a test or mocking package.
/// Applies to every project under <c>src/**</c>, so the auxiliary services are covered as soon as they exist.
/// </summary>
/// <remarks>
/// Stricter than "not registered in DI": such types may not even be declared in production code, because a
/// declared fake is one registration away from the composition root and no production use is planned.
/// </remarks>
public static class NoFakesInProductionRules
{
    private const RegexOptions Opt = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    /// <summary>Type names or namespaces that mark a test double (M2.md: Fake*, Stub*, Mock*, InMemory*, *.Testing.*).</summary>
    private static readonly Regex TestDoubleDeclaration = new(
        @"\b(class|record|struct|interface)\s+(Fake|Stub|Mock|InMemory)(?:[A-Z]\w*)?\b|\bnamespace\s+[\w.]*\.Testing\b",
        Opt);

    /// <summary>Registration, configuration or construction of a test double, including EF Core's in-memory provider.</summary>
    private static readonly Regex TestDoubleUse = new(
        @"\b(Fake|Stub|Mock|InMemory)[A-Z]\w*|\bUseInMemoryDatabase\b|\.Testing\.",
        Opt);

    /// <summary>Test, mocking or in-memory packages that must never be in a production project's closure.</summary>
    private static readonly Regex TestPackage = new(
        @"^(xunit.*|Moq|NSubstitute.*|FakeItEasy.*|Microsoft\.NET\.Test\.Sdk|Microsoft\.Testing\..*|coverlet.*|"
        + @"Testcontainers.*|NetArchTest.*|AwesomeAssertions|FluentAssertions|Bogus|AutoFixture.*|WireMock.*|"
        + @"Microsoft\.EntityFrameworkCore\.InMemory|Microsoft\.AspNetCore\.Mvc\.Testing)$",
        Opt | RegexOptions.IgnoreCase);

    public static IEnumerable<Violation> D8_NoTestDoubleTypesInProductionCode(RepoLayout layout)
    {
        var files = SourceFiles.Enumerate(layout.Src, ".cs").ToList();
        if (files.Count == 0)
        {
            return [Missing(layout)];
        }

        return files.SelectMany(f => SourceFiles.Find(layout, f, TestDoubleDeclaration,
            "Test double declared in production code (D8)"));
    }

    public static IEnumerable<Violation> D8_NoTestDoubleInCompositionOrConfiguration(RepoLayout layout)
    {
        var files = SourceFiles.Enumerate(layout.Src, ".cs", ".json").ToList();
        if (files.Count == 0)
        {
            return [Missing(layout)];
        }

        return files.SelectMany(f => SourceFiles.Find(layout, f, TestDoubleUse,
            "Test double referenced in production composition or configuration (D8)"));
    }

    public static IEnumerable<Violation> D8_NoTestPackageInProductionProjects(RepoLayout layout)
    {
        var projects = SourceFiles.Enumerate(layout.Src, ".csproj").ToList();
        if (projects.Count == 0)
        {
            yield return Missing(layout);
            yield break;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var project in projects.SelectMany(p => ProjectFile.LoadClosure(p, layout.Root)))
        {
            if (!seen.Add(project.Path))
            {
                continue;
            }

            foreach (var package in project.PackageReferences.Where(p => TestPackage.IsMatch(p)))
            {
                yield return new Violation(layout.Relative(project.Path), 1,
                    "Production project (or its closure) references a test/mocking package (D8)", package);
            }
        }
    }

    private static Violation Missing(RepoLayout layout) =>
        new(layout.Relative(layout.Src), 0, "Expected target not found; the rule cannot be evaluated", "(missing)");
}
