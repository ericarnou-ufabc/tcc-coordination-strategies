namespace Architecture.Tests.Support;

/// <summary>Well-known paths of the repository (TECH_LEAD.md section 8, SENIOR_DEVELOPER.md section 3).</summary>
public sealed class RepoLayout
{
    /// <summary>Environment variable that overrides repository root discovery (used by CI and local runs).</summary>
    public const string RootOverrideVariable = "ARCH_TESTS_REPO_ROOT";

    public RepoLayout(string root)
    {
        Root = Path.GetFullPath(root);
    }

    public string Root { get; }

    public string Src => Path.Combine(Root, "src");

    public string FineService => Path.Combine(Src, "FineService");

    public string DomainProject => Path.Combine(FineService, "Fines.Domain", "Fines.Domain.csproj");

    public string ApplicationProject => Path.Combine(FineService, "Fines.Application", "Fines.Application.csproj");

    public string ApiDirectory => Path.Combine(FineService, "Fines.Api");

    /// <summary>
    /// Files allowed to read or branch on STRATEGY (A-03). Agreed with Tech Lead and Senior Dev on 2026-11-26.
    /// </summary>
    public bool IsCompositionRoot(string file)
    {
        var relative = Relative(file);
        return relative.Equals("src/FineService/Fines.Api/Program.cs", StringComparison.OrdinalIgnoreCase)
            || relative.StartsWith("src/FineService/Fines.Api/Composition/", StringComparison.OrdinalIgnoreCase);
    }

    public string Relative(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    /// <summary>Discovers the repository root: override variable, else the nearest ancestor containing .git.</summary>
    public static RepoLayout Discover()
    {
        var overridden = Environment.GetEnvironmentVariable(RootOverrideVariable);
        if (!string.IsNullOrWhiteSpace(overridden))
        {
            return new RepoLayout(overridden);
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, ".git")) || File.Exists(Path.Combine(dir.FullName, ".git")))
            {
                return new RepoLayout(dir.FullName);
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException(
            $"Repository root not found from '{AppContext.BaseDirectory}'. Set {RootOverrideVariable}.");
    }
}
