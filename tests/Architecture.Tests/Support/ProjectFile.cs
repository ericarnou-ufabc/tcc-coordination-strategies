using System.Xml.Linq;

namespace Architecture.Tests.Support;

/// <summary>Minimal MSBuild project reader: SDK, ProjectReference, PackageReference, FrameworkReference.</summary>
/// <remarks>
/// Also applies the PackageReference items of every Directory.Build.props/.targets between the project and the
/// repository root, because those are injected into every project (including Fines.Domain).
/// </remarks>
public sealed class ProjectFile
{
    private ProjectFile(string path, string sdk, IReadOnlyList<string> projectReferences,
        IReadOnlyList<string> packageReferences, IReadOnlyList<string> frameworkReferences)
    {
        Path = path;
        Sdk = sdk;
        ProjectReferences = projectReferences;
        PackageReferences = packageReferences;
        FrameworkReferences = frameworkReferences;
    }

    public string Path { get; }

    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

    public string Sdk { get; }

    /// <summary>Absolute, normalized paths of referenced projects.</summary>
    public IReadOnlyList<string> ProjectReferences { get; }

    public IReadOnlyList<string> PackageReferences { get; }

    public IReadOnlyList<string> FrameworkReferences { get; }

    public static ProjectFile Load(string path, string repoRoot)
    {
        var doc = XDocument.Load(path);
        var dir = System.IO.Path.GetDirectoryName(path)!;

        var projectRefs = Items(doc, "ProjectReference")
            .Select(r => System.IO.Path.GetFullPath(System.IO.Path.Combine(dir, r.Replace('\\', System.IO.Path.DirectorySeparatorChar))))
            .ToList();

        var packages = Items(doc, "PackageReference").ToList();
        packages.AddRange(InheritedPackages(dir, repoRoot));

        var frameworks = Items(doc, "FrameworkReference").ToList();
        var sdk = (string?)doc.Root?.Attribute("Sdk") ?? string.Empty;

        return new ProjectFile(System.IO.Path.GetFullPath(path), sdk, projectRefs, packages.Distinct().ToList(), frameworks);
    }

    /// <summary>The project itself plus every project reachable through ProjectReference.</summary>
    public static IReadOnlyList<ProjectFile> LoadClosure(string path, string repoRoot)
    {
        var result = new List<ProjectFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(System.IO.Path.GetFullPath(path));

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (!seen.Add(current) || !File.Exists(current))
            {
                continue;
            }

            var project = Load(current, repoRoot);
            result.Add(project);
            foreach (var reference in project.ProjectReferences)
            {
                pending.Push(reference);
            }
        }

        return result;
    }

    private static IEnumerable<string> Items(XDocument doc, string itemName) =>
        doc.Descendants()
            .Where(e => e.Name.LocalName == itemName)
            .Select(e => (string?)e.Attribute("Include") ?? (string?)e.Attribute("Update") ?? string.Empty)
            .Where(v => v.Length > 0);

    private static IEnumerable<string> InheritedPackages(string projectDir, string repoRoot)
    {
        var root = System.IO.Path.GetFullPath(repoRoot);
        var dir = new DirectoryInfo(projectDir);
        while (dir is not null && dir.FullName.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            foreach (var name in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" })
            {
                var file = System.IO.Path.Combine(dir.FullName, name);
                if (File.Exists(file))
                {
                    // Only Include= adds a package (PackageVersion and Update= only set versions).
                    // GlobalPackageReference in Directory.Packages.props is injected into every project.
                    foreach (var p in XDocument.Load(file).Descendants()
                                 .Where(e => e.Name.LocalName is "PackageReference" or "GlobalPackageReference")
                                 .Select(e => (string?)e.Attribute("Include"))
                                 .OfType<string>())
                    {
                        yield return p;
                    }
                }
            }

            dir = dir.Parent;
        }
    }
}
