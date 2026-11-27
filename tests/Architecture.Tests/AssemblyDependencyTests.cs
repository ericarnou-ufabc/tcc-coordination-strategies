using Fines.Application;
using Fines.Domain;
using NetArchTest.Rules;

namespace Architecture.Tests;

/// <summary>
/// A-01 and A-02 checked on the compiled IL (NetArchTest). Complements the source and project-graph scans in
/// <see cref="ArchitectureTests"/>: the scans catch what is written, these catch what is actually linked.
/// </summary>
public sealed class AssemblyDependencyTests
{
    private static readonly string[] InfrastructureNamespaces =
    [
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "Amazon",
        "Microsoft.AspNetCore",
        "System.Net.Http",
        "Dapper",
    ];

    [Fact]
    public void A01_domain_assembly_depends_on_no_solution_or_infrastructure_namespace()
    {
        string[] forbidden =
        [
            .. InfrastructureNamespaces,
            "Microsoft.Extensions",
            "FluentValidation",
            "BuildingBlocks",
            "Fines.Application",
            "Fines.Infrastructure",
            "Fines.Api",
        ];

        var result = Types.InAssembly(typeof(DomainAssemblyMarker).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(forbidden)
            .GetResult();

        Assert.True(result.IsSuccessful, Describe("A-01", result));
    }

    [Fact]
    public void A02_application_assembly_depends_on_no_ef_core_aws_sdk_or_outer_layer()
    {
        string[] forbidden = [.. InfrastructureNamespaces, "Fines.Infrastructure", "Fines.Api"];

        var result = Types.InAssembly(typeof(ApplicationAssemblyMarker).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(forbidden)
            .GetResult();

        Assert.True(result.IsSuccessful, Describe("A-02", result));
    }

    private static string Describe(string ruleId, NetArchTest.Rules.TestResult result) =>
        $"{ruleId}: offending types: {string.Join(", ", result.FailingTypeNames ?? [])}";
}
