using Architecture.Tests.Rules;
using Architecture.Tests.Support;

namespace Architecture.Tests;

/// <summary>QA.md section 4.3, run against the real repository (src/**).</summary>
public sealed class ArchitectureTests
{
    private static readonly RepoLayout Repo = RepoLayout.Discover();

    [Fact]
    public void A01_domain_project_references_no_project_and_no_package() =>
        RuleAssert.NoViolations("A-01", ArchitectureRules.A01_DomainProjectGraph(Repo));

    [Fact]
    public void A01_domain_sources_use_no_infrastructure_namespace() =>
        RuleAssert.NoViolations("A-01", ArchitectureRules.A01_DomainSources(Repo));

    [Fact]
    public void A02_application_closure_has_no_ef_core_npgsql_or_aws_sdk() =>
        RuleAssert.NoViolations("A-02", ArchitectureRules.A02_ApplicationProjectGraph(Repo));

    [Fact]
    public void A02_application_sources_use_no_ef_core_aws_sdk_or_concrete_http_client() =>
        RuleAssert.NoViolations("A-02", ArchitectureRules.A02_ApplicationSources(Repo));

    [Fact]
    public void A03_strategy_is_referenced_only_in_composition_root() =>
        RuleAssert.NoViolations("A-03", ArchitectureRules.A03_StrategyOutsideComposition(Repo));

    [Fact]
    public void A04_application_code_has_no_localstack_specifics() =>
        RuleAssert.NoViolations("A-04", ArchitectureRules.A04_NoLocalStackSpecifics(Repo));

    [Fact]
    public void A05_fine_service_does_not_read_process_clock() =>
        RuleAssert.NoViolations("A-05", ArchitectureRules.A05_NoProcessClock(Repo));

    [Fact]
    public void A05_fine_service_sql_uses_only_clock_timestamp() =>
        RuleAssert.NoViolations("A-05", ArchitectureRules.A05_NoTransactionClockInSql(Repo));

    [Fact]
    public void A05_column_default_sql_is_only_clock_timestamp() =>
        RuleAssert.NoViolations("A-05", ArchitectureRules.A05_DefaultValueSqlOnlyClockTimestamp(Repo));

    [Fact]
    public void D8_no_test_double_types_in_production_code() =>
        RuleAssert.NoViolations("D8", NoFakesInProductionRules.D8_NoTestDoubleTypesInProductionCode(Repo));

    [Fact]
    public void D8_no_test_double_in_composition_or_configuration() =>
        RuleAssert.NoViolations("D8", NoFakesInProductionRules.D8_NoTestDoubleInCompositionOrConfiguration(Repo));

    [Fact]
    public void D8_no_test_or_mocking_package_in_production_projects() =>
        RuleAssert.NoViolations("D8", NoFakesInProductionRules.D8_NoTestPackageInProductionProjects(Repo));
}
