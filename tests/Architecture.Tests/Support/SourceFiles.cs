using System.Text.RegularExpressions;

namespace Architecture.Tests.Support;

/// <summary>A rule violation, formatted as <c>path:line: message | snippet</c> for CI output.</summary>
public sealed record Violation(string File, int Line, string Message, string Snippet)
{
    public override string ToString() => $"{File}:{Line}: {Message} | {Snippet.Trim()}";
}

public static class SourceFiles
{
    private static readonly string[] ExcludedDirectories = ["bin", "obj", ".vs", "node_modules", "TestResults"];

    /// <summary>Text files that count as application code/configuration (A-04 scope).</summary>
    public static readonly string[] TextExtensions =
    [
        ".cs", ".csproj", ".props", ".targets", ".json", ".xml", ".config", ".yml", ".yaml",
        ".sql", ".sh", ".ps1", ".http", ".env", ".cshtml", ".razor",
    ];

    public static IEnumerable<string> Enumerate(string directory, params string[] extensions)
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        return Directory
            .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(f => !IsExcluded(directory, f))
            .Where(f => extensions.Length == 0
                || extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)
                || Path.GetFileName(f).StartsWith("Dockerfile", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.Ordinal);
    }

    /// <summary>Reads a file; C# files have comments stripped (line numbers preserved).</summary>
    public static string ReadForScan(string file)
    {
        var text = File.ReadAllText(file);
        return file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? CSharpCommentStripper.Strip(text) : text;
    }

    /// <summary>Returns one violation per regex match, with 1-based line numbers.</summary>
    public static IEnumerable<Violation> Find(RepoLayout layout, string file, Regex pattern, string message)
    {
        var text = ReadForScan(file);
        foreach (Match m in pattern.Matches(text))
        {
            var line = 1 + text.AsSpan(0, m.Index).Count('\n');
            var lineStart = text.LastIndexOf('\n', Math.Max(0, m.Index - 1)) + 1;
            var lineEnd = text.IndexOf('\n', m.Index);
            var snippet = text[lineStart..(lineEnd < 0 ? text.Length : lineEnd)];
            yield return new Violation(layout.Relative(file), line, $"{message} ('{m.Value}')", snippet);
        }
    }

    /// <summary>
    /// Returns one violation per string literal whose text matches <paramref name="contentPattern"/>.
    /// Literal boundaries come from the lexer, never from a regex, so adjacent literals cannot be merged.
    /// </summary>
    public static IEnumerable<Violation> FindInStringLiterals(RepoLayout layout, string file, Regex contentPattern, string message)
    {
        var literals = new List<(int Start, int End)>();
        var text = CSharpCommentStripper.Strip(File.ReadAllText(file), literals);
        foreach (var (start, end) in literals)
        {
            var literal = text[start..end];
            if (contentPattern.IsMatch(literal))
            {
                var line = 1 + text.AsSpan(0, start).Count('\n');
                yield return new Violation(layout.Relative(file), line, message, literal);
            }
        }
    }

    private static bool IsExcluded(string root, string file)
    {
        var relative = Path.GetRelativePath(root, file);
        var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts[..^1].Any(p => ExcludedDirectories.Contains(p, StringComparer.OrdinalIgnoreCase));
    }
}
