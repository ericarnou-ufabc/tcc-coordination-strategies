using Architecture.Tests.Support;

namespace Architecture.Tests.SelfTests;

/// <summary>A throwaway repository tree used to prove each rule detects violations (positive control).</summary>
public sealed class FakeRepo : IDisposable
{
    public const string CleanDomainCsproj = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""";

    public const string CleanApplicationCsproj = """
        <Project Sdk="Microsoft.NET.Sdk">
          <ItemGroup>
            <ProjectReference Include="..\Fines.Domain\Fines.Domain.csproj" />
            <PackageReference Include="FluentValidation" Version="12.0.0" />
          </ItemGroup>
        </Project>
        """;

    public FakeRepo()
    {
        Root = Path.Combine(Path.GetTempPath(), "arch-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Layout = new RepoLayout(Root);
    }

    public string Root { get; }

    public RepoLayout Layout { get; }

    /// <summary>Creates a minimal tree that satisfies every rule.</summary>
    public static FakeRepo Clean()
    {
        var repo = new FakeRepo();
        repo.Write("src/FineService/Fines.Domain/Fines.Domain.csproj", CleanDomainCsproj);
        repo.Write("src/FineService/Fines.Domain/Fine.cs", "namespace Fines.Domain; public sealed class Fine { }");
        repo.Write("src/FineService/Fines.Application/Fines.Application.csproj", CleanApplicationCsproj);
        repo.Write("src/FineService/Fines.Application/Port.cs", "namespace Fines.Application; public interface IVehicleClient { }");
        repo.Write("src/FineService/Fines.Api/Program.cs", """var strategy = builder.Configuration["STRATEGY"]; if (strategy == "E2") { }""");
        repo.Write("src/FineService/Fines.Api/Composition/StrategyModule.cs", """var s = CoordinationStrategy.E3; var k = "Pipeline:Strategy";""");
        return repo;
    }

    public FakeRepo Write(string relativePath, string content)
    {
        var path = Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return this;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // best effort cleanup of a temp directory
        }
    }
}
