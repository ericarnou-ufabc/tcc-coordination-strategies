using Architecture.Tests.Rules;
using Architecture.Tests.Support;

namespace Architecture.Tests.SelfTests;

/// <summary>
/// Positive and negative controls: each rule passes on a clean tree, reports a missing target, and detects a
/// planted violation. Without these, a broken regex would make A-01..A-05 pass vacuously.
/// </summary>
public sealed class RuleSelfTests
{
    public static TheoryData<string> AllRules
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var key in Rules.Keys)
            {
                data.Add(key);
            }

            return data;
        }
    }

    private static readonly Dictionary<string, Func<RepoLayout, IEnumerable<Violation>>> Rules = new()
    {
        ["A01_DomainProjectGraph"] = ArchitectureRules.A01_DomainProjectGraph,
        ["A01_DomainSources"] = ArchitectureRules.A01_DomainSources,
        ["A02_ApplicationProjectGraph"] = ArchitectureRules.A02_ApplicationProjectGraph,
        ["A02_ApplicationSources"] = ArchitectureRules.A02_ApplicationSources,
        ["A03_StrategyOutsideComposition"] = ArchitectureRules.A03_StrategyOutsideComposition,
        ["A04_NoLocalStackSpecifics"] = ArchitectureRules.A04_NoLocalStackSpecifics,
        ["A05_NoProcessClock"] = ArchitectureRules.A05_NoProcessClock,
        ["A05_NoTransactionClockInSql"] = ArchitectureRules.A05_NoTransactionClockInSql,
        ["A05_DefaultValueSqlOnlyClockTimestamp"] = ArchitectureRules.A05_DefaultValueSqlOnlyClockTimestamp,
        ["D8_NoTestDoubleTypesInProductionCode"] = NoFakesInProductionRules.D8_NoTestDoubleTypesInProductionCode,
        ["D8_NoTestDoubleInCompositionOrConfiguration"] = NoFakesInProductionRules.D8_NoTestDoubleInCompositionOrConfiguration,
        ["D8_NoTestPackageInProductionProjects"] = NoFakesInProductionRules.D8_NoTestPackageInProductionProjects,
    };

    [Theory]
    [MemberData(nameof(AllRules))]
    public void Clean_tree_passes(string rule)
    {
        using var repo = FakeRepo.Clean();
        Assert.Empty(Rules[rule](repo.Layout));
    }

    [Theory]
    [MemberData(nameof(AllRules))]
    public void Empty_tree_fails_instead_of_passing_vacuously(string rule)
    {
        using var repo = new FakeRepo();
        Assert.NotEmpty(Rules[rule](repo.Layout));
    }

    [Theory]
    // A-01
    [InlineData("A01_DomainProjectGraph", "src/FineService/Fines.Domain/Fines.Domain.csproj",
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><ProjectReference Include="..\..\BuildingBlocks\BuildingBlocks.csproj" /></ItemGroup></Project>""")]
    [InlineData("A01_DomainProjectGraph", "src/FineService/Fines.Domain/Fines.Domain.csproj",
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Microsoft.EntityFrameworkCore" Version="10.0.0" /></ItemGroup></Project>""")]
    [InlineData("A01_DomainProjectGraph", "src/FineService/Fines.Domain/Fines.Domain.csproj",
        """<Project Sdk="Microsoft.NET.Sdk.Web"></Project>""")]
    [InlineData("A01_DomainProjectGraph", "src/Directory.Build.props",
        """<Project><ItemGroup><PackageReference Include="Serilog" Version="4.0.0" /></ItemGroup></Project>""")]
    [InlineData("A01_DomainProjectGraph", "Directory.Packages.props",
        """<Project><ItemGroup><GlobalPackageReference Include="Polly" Version="8.0.0" /></ItemGroup></Project>""")]
    [InlineData("A01_DomainSources", "src/FineService/Fines.Domain/Bad.cs", "using Microsoft.EntityFrameworkCore;")]
    [InlineData("A01_DomainSources", "src/FineService/Fines.Domain/Bad.cs", "using Amazon.SQS;")]
    [InlineData("A01_DomainSources", "src/FineService/Fines.Domain/Bad.cs", "using Fines.Application.Ports;")]
    [InlineData("A01_DomainSources", "src/FineService/Fines.Domain/Bad.cs", "class C { System.Net.Http.HttpClient c; }")]
    // A-02
    [InlineData("A02_ApplicationProjectGraph", "src/FineService/Fines.Application/Fines.Application.csproj",
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="AWSSDK.SQS" Version="4.0.0" /></ItemGroup></Project>""")]
    [InlineData("A02_ApplicationProjectGraph", "src/FineService/Fines.Application/Fines.Application.csproj",
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><ProjectReference Include="..\Fines.Infrastructure\Fines.Infrastructure.csproj" /></ItemGroup></Project>""")]
    [InlineData("A02_ApplicationProjectGraph", "src/FineService/Fines.Domain/Fines.Domain.csproj",
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Npgsql" Version="10.0.0" /></ItemGroup></Project>""")]
    [InlineData("A02_ApplicationSources", "src/FineService/Fines.Application/Bad.cs", "using Microsoft.EntityFrameworkCore;")]
    [InlineData("A02_ApplicationSources", "src/FineService/Fines.Application/Bad.cs", "class C { DbSet<Fine> Fines; }")]
    [InlineData("A02_ApplicationSources", "src/FineService/Fines.Application/Bad.cs", "var c = new HttpClient();")]
    // A-03
    [InlineData("A03_StrategyOutsideComposition", "src/FineService/Fines.Infrastructure/Bad.cs",
        """var s = Environment.GetEnvironmentVariable("STRATEGY");""")]
    [InlineData("A03_StrategyOutsideComposition", "src/FineService/Fines.Application/Bad.cs", """if (mode == "E2") { }""")]
    [InlineData("A03_StrategyOutsideComposition", "src/FineService/Fines.Infrastructure/Bad.cs",
        """var s = config["Pipeline:Strategy"];""")]
    [InlineData("A03_StrategyOutsideComposition", "src/FineService/Fines.Infrastructure/Bad.cs",
        "if (options.Mode == CoordinationStrategy.E1) { }")]
    [InlineData("A03_StrategyOutsideComposition", "src/FineService/Fines.Api/Endpoints/Intake.cs",
        """var s = config["STRATEGY"];""")]
    // A-04
    [InlineData("A04_NoLocalStackSpecifics", "src/FineService/Fines.Infrastructure/Bad.cs",
        """var url = "http://localhost.localstack.cloud:4566";""")]
    [InlineData("A04_NoLocalStackSpecifics", "src/FineService/Fines.Infrastructure/Bad.cs",
        """var cfg = new AmazonSQSConfig { ServiceURL = "http://sqs:9324" };""")]
    [InlineData("A04_NoLocalStackSpecifics", "src/FineService/Fines.Infrastructure/Bad.cs",
        """var creds = new BasicAWSCredentials("test", "test");""")]
    [InlineData("A04_NoLocalStackSpecifics", "src/FineService/Fines.Api/appsettings.json",
        """{ "Aws": { "Endpoint": "http://localhost:4566" } }""")]
    [InlineData("A04_NoLocalStackSpecifics", "src/VehicleService/Dockerfile", "ENV LOCALSTACK_HOST=localstack")]
    // A-05
    [InlineData("A05_NoProcessClock", "src/FineService/Fines.Infrastructure/Bad.cs", "fine.ReceivedAt = DateTime.UtcNow;")]
    [InlineData("A05_NoProcessClock", "src/FineService/Fines.Infrastructure/Bad.cs", "var t = DateTimeOffset.Now;")]
    [InlineData("A05_NoProcessClock", "src/FineService/Fines.Infrastructure/Bad.cs", "var t = TimeProvider.System.GetUtcNow();")]
    [InlineData("A05_NoProcessClock", "src/FineService/Fines.Infrastructure/Bad.cs", """var msg = $"at {DateTime.UtcNow}";""")]
    [InlineData("A05_NoTransactionClockInSql", "src/FineService/Fines.Infrastructure/Bad.cs",
        """b.Property(x => x.ReceivedAt).HasDefaultValueSql("now()");""")]
    [InlineData("A05_NoTransactionClockInSql", "src/FineService/Fines.Infrastructure/Bad.cs",
        """const string Sql = "UPDATE processing_history SET finished_at = CURRENT_TIMESTAMP";""")]
    [InlineData("A05_NoTransactionClockInSql", "src/FineService/Fines.Infrastructure/Bad.cs",
        "const string Sql = \"\"\"\n  INSERT INTO fine (received_at) VALUES (transaction_timestamp())\n  \"\"\";")]
    [InlineData("A05_NoTransactionClockInSql", "src/FineService/Fines.Infrastructure/Migrations/001.sql",
        "ALTER TABLE fine ALTER COLUMN received_at SET DEFAULT now();")]
    [InlineData("A05_DefaultValueSqlOnlyClockTimestamp", "src/FineService/Fines.Infrastructure/Bad.cs",
        """b.Property(x => x.ReceivedAt).HasDefaultValueSql("statement_timestamp()");""")]
    [InlineData("A05_DefaultValueSqlOnlyClockTimestamp", "src/FineService/Fines.Infrastructure/Bad.cs",
        """b.Property(x => x.ReceivedAt).HasDefaultValueSql(DefaultClock);""")]
    [InlineData("A05_DefaultValueSqlOnlyClockTimestamp", "src/FineService/Fines.Infrastructure/Migrations/0001_Init.cs",
        """table.Column<DateTimeOffset>(nullable: false, defaultValueSql: "now()")""")]
    // A-05 now covers src/** (M2-QA-01), e.g. an auxiliary service.
    [InlineData("A05_NoProcessClock", "src/RentalService/Rentals.Api/Bad.cs", "var t = DateTime.UtcNow;")]
    // D8 (no fakes in composition)
    [InlineData("D8_NoTestDoubleTypesInProductionCode", "src/RentalService/Rentals.Api/Bad.cs",
        "internal sealed class FakeRentalRepository { }")]
    [InlineData("D8_NoTestDoubleTypesInProductionCode", "src/VehicleService/Vehicles.Api/Bad.cs",
        "public sealed record InMemoryVehicleStore;")]
    [InlineData("D8_NoTestDoubleTypesInProductionCode", "src/UserService/Users.Api/Bad.cs",
        "namespace Users.Api.Testing.Doubles;")]
    [InlineData("D8_NoTestDoubleInCompositionOrConfiguration", "src/FineService/Fines.Api/Composition/Bad.cs",
        "services.AddSingleton<IVehicleClient, StubVehicleClient>();")]
    [InlineData("D8_NoTestDoubleInCompositionOrConfiguration", "src/RentalService/Rentals.Api/Program.cs",
        "builder.Services.AddDbContext<RentalDbContext>(o => o.UseInMemoryDatabase(\"rentals\"));")]
    [InlineData("D8_NoTestDoubleInCompositionOrConfiguration", "src/FineService/Fines.Api/appsettings.json",
        """{ "Clients": { "Vehicle": "MockVehicleClient" } }""")]
    [InlineData("D8_NoTestPackageInProductionProjects", "src/FineService/Fines.Application/Fines.Application.csproj",
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="NSubstitute" /></ItemGroup></Project>""")]
    [InlineData("D8_NoTestPackageInProductionProjects", "src/FineService/Fines.Domain/Fines.Domain.csproj",
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Microsoft.EntityFrameworkCore.InMemory" /></ItemGroup></Project>""")]
    public void Planted_violation_is_detected(string rule, string file, string content)
    {
        using var repo = FakeRepo.Clean();
        repo.Write(file, content);
        Assert.NotEmpty(Rules[rule](repo.Layout));
    }

    [Theory]
    [InlineData("A03_StrategyOutsideComposition", "src/FineService/Fines.Infrastructure/Ok.cs",
        """var x = "a" + strategy + "b";""")]
    [InlineData("A03_StrategyOutsideComposition", "src/FineService/Fines.Infrastructure/Ok.cs",
        "// STRATEGY is resolved in Program.cs\nclass C { }")]
    [InlineData("A05_NoProcessClock", "src/FineService/Fines.Infrastructure/Ok.cs",
        "/// Never use DateTime.UtcNow here; see TECH_LEAD rule 5.\nclass C { }")]
    [InlineData("A05_NoTransactionClockInSql", "src/FineService/Fines.Infrastructure/Ok.cs",
        """const string Sql = "INSERT INTO fine (received_at) VALUES (clock_timestamp())";""")]
    [InlineData("A05_DefaultValueSqlOnlyClockTimestamp", "src/FineService/Fines.Infrastructure/Ok.cs",
        """b.Property(x => x.ReceivedAt).HasDefaultValueSql("clock_timestamp()");""")]
    [InlineData("A05_DefaultValueSqlOnlyClockTimestamp", "src/FineService/Fines.Infrastructure/Migrations/0001_Init.cs",
        """table.Column<DateTimeOffset>(nullable: false, defaultValueSql: "clock_timestamp()")""")]
    [InlineData("A02_ApplicationSources", "src/FineService/Fines.Application/Ok.cs",
        "public interface IVehicleClient { } // implemented with IHttpClientFactory in Infrastructure")]
    [InlineData("A01_DomainProjectGraph", "src/FineService/Fines.Domain/Fines.Domain.csproj",
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="StyleCop.Analyzers" Version="1.1.118" PrivateAssets="all" /></ItemGroup></Project>""")]
    [InlineData("D8_NoTestDoubleInCompositionOrConfiguration", "src/FineService/Fines.Infrastructure/Ok.cs",
        "// Fakes live in tests/**: FakeVehicleClient is not part of production.\nclass C { }")]
    [InlineData("D8_NoTestDoubleTypesInProductionCode", "src/FineService/Fines.Infrastructure/Ok.cs",
        "public sealed class Stubborn { } public sealed class MemoryBudget { }")]
    public void Allowed_construct_is_not_flagged(string rule, string file, string content)
    {
        using var repo = FakeRepo.Clean();
        repo.Write(file, content);
        Assert.Empty(Rules[rule](repo.Layout));
    }

    [Fact]
    public void Build_output_directories_are_ignored()
    {
        using var repo = FakeRepo.Clean();
        repo.Write("src/FineService/Fines.Infrastructure/obj/Debug/Generated.cs", "var t = DateTime.UtcNow; // localstack");
        repo.Write("src/FineService/Fines.Infrastructure/bin/Debug/appsettings.json", """{ "x": "localstack" }""");
        Assert.Empty(ArchitectureRules.A05_NoProcessClock(repo.Layout));
        Assert.Empty(ArchitectureRules.A04_NoLocalStackSpecifics(repo.Layout));
    }
}
