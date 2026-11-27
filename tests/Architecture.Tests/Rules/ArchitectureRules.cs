using System.Text.RegularExpressions;
using Architecture.Tests.Support;

namespace Architecture.Tests.Rules;

/// <summary>
/// Pure rule implementations for QA.md section 4.3 (A-01..A-05). Each method returns the violations found under a
/// repository root; an empty sequence means the rule holds. A missing target is itself a violation, so that an
/// empty or renamed tree can never pass silently.
/// </summary>
public static class ArchitectureRules
{
    private const RegexOptions Opt = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    // ---------- A-01: Fines.Domain is isolated ----------

    /// <summary>Analyzer packages are build-time only and do not create a runtime dependency.</summary>
    private static bool IsAnalyzerPackage(string package) =>
        package.EndsWith(".Analyzers", StringComparison.OrdinalIgnoreCase)
        || package.EndsWith(".CodeAnalysis.NetAnalyzers", StringComparison.OrdinalIgnoreCase)
        || package.Equals("SonarAnalyzer.CSharp", StringComparison.OrdinalIgnoreCase)
        || package.Equals("Roslynator.Analyzers", StringComparison.OrdinalIgnoreCase);

    private static readonly Regex DomainForbiddenNamespaces = new(
        @"\b(Microsoft\.EntityFrameworkCore|Npgsql|Amazon\.|AWSSDK|Microsoft\.AspNetCore|Microsoft\.Extensions|"
        + @"System\.Net\.Http|System\.Data|Dapper|FluentValidation|BuildingBlocks|Fines\.(Application|Infrastructure|Api))",
        Opt);

    public static IEnumerable<Violation> A01_DomainProjectGraph(RepoLayout layout)
    {
        if (!File.Exists(layout.DomainProject))
        {
            yield return Missing(layout, layout.DomainProject);
            yield break;
        }

        var domain = ProjectFile.Load(layout.DomainProject, layout.Root);
        var file = layout.Relative(domain.Path);

        if (!domain.Sdk.Equals("Microsoft.NET.Sdk", StringComparison.OrdinalIgnoreCase))
        {
            yield return new Violation(file, 1, "Domain must use the plain Microsoft.NET.Sdk", $"Sdk=\"{domain.Sdk}\"");
        }

        foreach (var reference in domain.ProjectReferences)
        {
            yield return new Violation(file, 1, "Domain must not reference any project", layout.Relative(reference));
        }

        foreach (var package in domain.PackageReferences.Where(p => !IsAnalyzerPackage(p)))
        {
            yield return new Violation(file, 1, "Domain must not reference packages (analyzers only)", package);
        }

        foreach (var framework in domain.FrameworkReferences)
        {
            yield return new Violation(file, 1, "Domain must not reference shared frameworks", framework);
        }
    }

    public static IEnumerable<Violation> A01_DomainSources(RepoLayout layout)
    {
        var dir = Path.GetDirectoryName(layout.DomainProject)!;
        var files = SourceFiles.Enumerate(dir, ".cs").ToList();
        if (files.Count == 0)
        {
            return [Missing(layout, Path.Combine(dir, "*.cs"))];
        }

        return files.SelectMany(f => SourceFiles.Find(layout, f, DomainForbiddenNamespaces,
            "Domain code must not use infrastructure or outer-layer namespaces"));
    }

    // ---------- A-02: Fines.Application has no EF Core / AWS SDK ----------

    private static readonly string[] ApplicationAllowedProjects = ["Fines.Domain", "BuildingBlocks"];

    private static readonly Regex InfrastructurePackage = new(
        @"^(Microsoft\.EntityFrameworkCore.*|Npgsql.*|AWSSDK\..*|Amazon\..*|Dapper.*|Microsoft\.AspNetCore\..*|LocalStack\..*)$",
        Opt | RegexOptions.IgnoreCase);

    private static readonly Regex ApplicationForbiddenCode = new(
        @"\b(Microsoft\.EntityFrameworkCore|Npgsql|Amazon\.|DbContext\b|DbSet<|new\s+HttpClient\b|HttpClient\b|"
        + @"Microsoft\.AspNetCore|Fines\.(Infrastructure|Api))",
        Opt);

    /// <summary>
    /// Application may reference only Domain and BuildingBlocks, and no project in its closure may bring EF Core,
    /// Npgsql or the AWS SDK (a transitive reference is as harmful as a direct one).
    /// </summary>
    public static IEnumerable<Violation> A02_ApplicationProjectGraph(RepoLayout layout)
    {
        if (!File.Exists(layout.ApplicationProject))
        {
            yield return Missing(layout, layout.ApplicationProject);
            yield break;
        }

        var closure = ProjectFile.LoadClosure(layout.ApplicationProject, layout.Root);
        var application = closure[0];

        foreach (var reference in application.ProjectReferences)
        {
            var name = Path.GetFileNameWithoutExtension(reference);
            if (!ApplicationAllowedProjects.Contains(name, StringComparer.Ordinal))
            {
                yield return new Violation(layout.Relative(application.Path), 1,
                    "Application may reference only Fines.Domain and BuildingBlocks", name);
            }
        }

        foreach (var project in closure)
        {
            foreach (var package in project.PackageReferences.Where(p => InfrastructurePackage.IsMatch(p)))
            {
                yield return new Violation(layout.Relative(project.Path), 1,
                    project == application
                        ? "Application must not reference infrastructure packages"
                        : "Project in Application's dependency closure brings an infrastructure package",
                    package);
            }

            foreach (var framework in project.FrameworkReferences)
            {
                yield return new Violation(layout.Relative(project.Path), 1,
                    "Application closure must not reference shared frameworks (e.g. ASP.NET Core)", framework);
            }
        }
    }

    public static IEnumerable<Violation> A02_ApplicationSources(RepoLayout layout)
    {
        var dir = Path.GetDirectoryName(layout.ApplicationProject)!;
        var files = SourceFiles.Enumerate(dir, ".cs").ToList();
        if (files.Count == 0)
        {
            return [Missing(layout, Path.Combine(dir, "*.cs"))];
        }

        return files.SelectMany(f => SourceFiles.Find(layout, f, ApplicationForbiddenCode,
            "Application code must not use EF Core, AWS SDK, concrete HttpClient or outer layers"));
    }

    // ---------- A-03: STRATEGY only in the composition root ----------

    /// <summary>
    /// Text of a string literal (quotes and prefixes included) that names the strategy setting or a strategy value:
    /// "STRATEGY", "Pipeline:Strategy", "E2".
    /// </summary>
    private static readonly Regex StrategyLiteral = new(
        @"\bstrategy\b|^[@$]*""E[123]""$",
        Opt | RegexOptions.IgnoreCase);

    /// <summary>Member access on a strategy enum, e.g. <c>CoordinationStrategy.E2</c>.</summary>
    private static readonly Regex StrategyEnumMember = new(@"\b\w*Strategy\s*\.\s*E[123]\b", Opt);

    public static IEnumerable<Violation> A03_StrategyOutsideComposition(RepoLayout layout)
    {
        var program = Path.Combine(layout.ApiDirectory, "Program.cs");
        if (!File.Exists(program))
        {
            return [Missing(layout, program)];
        }

        const string message =
            "STRATEGY may only be read or branched on in Fines.Api/Program.cs or Fines.Api/Composition/**";

        return SourceFiles.Enumerate(layout.Src, ".cs")
            .Where(f => !layout.IsCompositionRoot(f))
            .SelectMany(f => SourceFiles.FindInStringLiterals(layout, f, StrategyLiteral, message)
                .Concat(SourceFiles.Find(layout, f, StrategyEnumMember, message)));
    }

    // ---------- A-04: nothing LocalStack-specific in application code ----------

    private static readonly Regex LocalStackSpecific = new(
        @"localstack|\b4566\b|\bBasicAWSCredentials\b|\bAnonymousAWSCredentials\b|"
        + @"\bServiceURL\s*=\s*""|\bForcePathStyle\b",
        Opt | RegexOptions.IgnoreCase);

    public static IEnumerable<Violation> A04_NoLocalStackSpecifics(RepoLayout layout)
    {
        var files = SourceFiles.Enumerate(layout.Src, SourceFiles.TextExtensions).ToList();
        if (!files.Any(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
        {
            return [Missing(layout, Path.Combine(layout.Src, "**", "*.cs"))];
        }

        return files.SelectMany(f => SourceFiles.Find(layout, f, LocalStackSpecific,
            "LocalStack-specific endpoint, header, port or credential in application code (TECH_LEAD rule 4)"));
    }

    // ---------- A-05: no application/transaction clock for measurement columns ----------

    /// <summary>
    /// Files allowed to read the process clock. Every entry needs a justification and an ADR reference;
    /// it must never cover code that writes received_at, completed_at, started_at or finished_at.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> A05Allowlist = new Dictionary<string, string>();

    private static readonly Regex ProcessClock = new(
        @"\bDateTime(Offset)?\s*\.\s*(Now|UtcNow|Today)\b|\bTimeProvider\s*\.\s*System\b|\bGet(Utc|Local)Now\s*\(",
        Opt);

    // clock_timestamp() is the only allowed SQL clock (TECH_LEAD rule 5); now()/transaction_timestamp() return the
    // transaction start, statement_timestamp() the statement start; CURRENT_TIMESTAMP/LOCALTIMESTAMP equal now().
    private static readonly Regex TransactionClock = new(
        @"\bnow\s*\(\s*\)|\bcurrent_timestamp\b|\blocaltimestamp\b|\bcurrent_time\b|\btransaction_timestamp\s*\(|\bstatement_timestamp\s*\(",
        Opt | RegexOptions.IgnoreCase);

    public static IEnumerable<Violation> A05_NoProcessClock(RepoLayout layout)
    {
        var files = SourceFiles.Enumerate(layout.FineService, ".cs").ToList();
        if (files.Count == 0)
        {
            return [Missing(layout, Path.Combine(layout.FineService, "**", "*.cs"))];
        }

        return files
            .Where(f => !A05Allowlist.ContainsKey(layout.Relative(f)))
            .SelectMany(f => SourceFiles.Find(layout, f, ProcessClock,
                "Process clock in Fine Service; measurement instants must come from clock_timestamp()"));
    }

    public static IEnumerable<Violation> A05_NoTransactionClockInSql(RepoLayout layout)
    {
        var files = SourceFiles.Enumerate(layout.FineService, ".cs", ".sql").ToList();
        if (files.Count == 0)
        {
            return [Missing(layout, Path.Combine(layout.FineService, "**", "*.cs"))];
        }

        return files.SelectMany(f => SourceFiles.Find(layout, f, TransactionClock,
            "SQL clock other than clock_timestamp() in Fine Service"));
    }

    /// <summary>
    /// EF Core column defaults: <c>HasDefaultValueSql(...)</c> (configuration) and <c>defaultValueSql: ...</c>
    /// (generated migrations). Captures the string-literal argument when there is one.
    /// </summary>
    private static readonly Regex DefaultValueSql = new(
        @"\b(?:HasDefaultValueSql\s*\(|defaultValueSql\s*:)\s*(?<literal>@?""(?:[^""\\\r\n]|\\.)*"")?",
        Opt);

    /// <summary>
    /// Column default SQL is allowed only as exactly <c>clock_timestamp()</c> (M1-QA-01). A non-literal argument
    /// cannot be verified statically and is rejected.
    /// </summary>
    public static IEnumerable<Violation> A05_DefaultValueSqlOnlyClockTimestamp(RepoLayout layout)
    {
        var files = SourceFiles.Enumerate(layout.FineService, ".cs").ToList();
        if (files.Count == 0)
        {
            yield return Missing(layout, Path.Combine(layout.FineService, "**", "*.cs"));
            yield break;
        }

        foreach (var file in files)
        {
            var text = SourceFiles.ReadForScan(file);
            foreach (Match m in DefaultValueSql.Matches(text))
            {
                var literal = m.Groups["literal"];
                var value = literal.Success ? literal.Value.TrimStart('@').Trim('"').Trim() : null;
                if (string.Equals(value, "clock_timestamp()", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var line = 1 + text.AsSpan(0, m.Index).Count('\n');
                yield return new Violation(layout.Relative(file), line,
                    "Column default SQL must be exactly clock_timestamp()", value ?? "(non-literal argument)");
            }
        }
    }

    private static Violation Missing(RepoLayout layout, string expected) =>
        new(layout.Relative(expected), 0, "Expected target not found; the rule cannot be evaluated", "(missing)");
}
