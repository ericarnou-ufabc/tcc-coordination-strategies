using System.Text;

namespace Architecture.Tests.Support;

/// <summary>
/// Removes C# comments while keeping string/char literals intact and preserving line breaks,
/// so that rule violations still report the original line number.
/// </summary>
/// <remarks>
/// Literals are kept on purpose: SQL such as <c>now()</c> lives inside strings, and an interpolation
/// hole like <c>$"{DateTime.UtcNow}"</c> must still be detected. Comments are removed so that
/// documentation ("never use DateTime.UtcNow") does not produce false positives.
/// Handles: //, /* */, "regular", @"verbatim", $"interpolated", $@/@$, """raw""" (any quote count), 'c'.
/// </remarks>
public static class CSharpCommentStripper
{
    public static string Strip(string source) => Strip(source, literals: null);

    /// <summary>Strips comments and records the [start, end) span of every string literal in the output.</summary>
    public static string Strip(string source, List<(int Start, int End)>? literals)
    {
        var sb = new StringBuilder(source.Length);
        var i = 0;
        var n = source.Length;

        while (i < n)
        {
            var c = source[i];
            var next = i + 1 < n ? source[i + 1] : '\0';

            if (c == '/' && next == '/')
            {
                while (i < n && source[i] != '\n')
                {
                    i++;
                }

                continue;
            }

            if (c == '/' && next == '*')
            {
                i += 2;
                while (i < n && !(source[i] == '*' && i + 1 < n && source[i + 1] == '/'))
                {
                    if (source[i] == '\n')
                    {
                        sb.Append('\n');
                    }

                    i++;
                }

                i = Math.Min(n, i + 2);
                continue;
            }

            if (c == '\'')
            {
                i = CopyQuoted(source, i, sb, '\'', verbatim: false);
                continue;
            }

            if (c == '"' || ((c == '@' || c == '$') && StartsStringAfterPrefix(source, i)))
            {
                var start = sb.Length;
                i = CopyStringLiteral(source, i, sb);
                literals?.Add((start, sb.Length));
                continue;
            }

            sb.Append(c);
            i++;
        }

        return sb.ToString();
    }

    private static bool StartsStringAfterPrefix(string s, int i)
    {
        var j = i;
        while (j < s.Length && (s[j] == '@' || s[j] == '$'))
        {
            j++;
        }

        return j < s.Length && s[j] == '"' && j > i;
    }

    private static int CopyStringLiteral(string s, int i, StringBuilder sb)
    {
        var verbatim = false;
        while (s[i] == '@' || s[i] == '$')
        {
            verbatim |= s[i] == '@';
            sb.Append(s[i]);
            i++;
        }

        // Raw string literal: three or more quotes.
        var quotes = 0;
        while (i + quotes < s.Length && s[i + quotes] == '"')
        {
            quotes++;
        }

        if (quotes >= 3)
        {
            var delimiter = new string('"', quotes);
            sb.Append(delimiter);
            i += quotes;
            var end = s.IndexOf(delimiter, i, StringComparison.Ordinal);
            end = end < 0 ? s.Length : end + quotes;
            sb.Append(s, i, end - i);
            return end;
        }

        return CopyQuoted(s, i, sb, '"', verbatim);
    }

    private static int CopyQuoted(string s, int i, StringBuilder sb, char quote, bool verbatim)
    {
        sb.Append(s[i]); // opening quote
        i++;
        while (i < s.Length)
        {
            var c = s[i];
            sb.Append(c);
            i++;

            if (!verbatim && c == '\\' && i < s.Length)
            {
                sb.Append(s[i]);
                i++;
                continue;
            }

            if (c == quote)
            {
                if (verbatim && i < s.Length && s[i] == quote)
                {
                    sb.Append(s[i]);
                    i++;
                    continue;
                }

                break;
            }

            if (!verbatim && c == '\n')
            {
                break; // unterminated regular literal; stop at end of line
            }
        }

        return i;
    }
}
