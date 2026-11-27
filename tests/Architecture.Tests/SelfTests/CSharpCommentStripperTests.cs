using Architecture.Tests.Support;

namespace Architecture.Tests.SelfTests;

public sealed class CSharpCommentStripperTests
{
    private static readonly string[] ExpectedAdjacentLiterals = ["\"a\"", "\"b\""];

    [Theory]
    [InlineData("var a = 1; // DateTime.UtcNow", "DateTime.UtcNow")]
    [InlineData("/* DateTime.UtcNow */ var a = 1;", "DateTime.UtcNow")]
    [InlineData("/// <summary>never use now()</summary>\nclass C {}", "now()")]
    public void Comments_are_removed(string source, string removed) =>
        Assert.DoesNotContain(removed, CSharpCommentStripper.Strip(source), StringComparison.Ordinal);

    [Theory]
    [InlineData("""var url = "http://host/x"; var t = DateTime.UtcNow;""", "DateTime.UtcNow")]
    [InlineData("""var sql = "SELECT now()";""", "now()")]
    [InlineData("""var s = $"{DateTime.UtcNow:O}";""", "DateTime.UtcNow")]
    [InlineData("var s = @\"C:\\a\"\"b\"; var t = DateTime.Now;", "DateTime.Now")]
    [InlineData("var c = '\"'; var t = DateTime.Now;", "DateTime.Now")]
    [InlineData("var sql = \"\"\"\n  INSERT ... now() // not a comment\n  \"\"\"; ", "now() // not a comment")]
    public void Literals_and_code_after_them_are_kept(string source, string kept) =>
        Assert.Contains(kept, CSharpCommentStripper.Strip(source), StringComparison.Ordinal);

    [Fact]
    public void Line_numbers_are_preserved_across_block_comments()
    {
        var stripped = CSharpCommentStripper.Strip("/* a\nb\nc */\nx");
        Assert.Equal(3, stripped.Count(ch => ch == '\n'));
    }

    [Fact]
    public void Literal_spans_do_not_merge_adjacent_literals()
    {
        var spans = new List<(int Start, int End)>();
        var text = CSharpCommentStripper.Strip("""var x = "a" + strategy + "b";""", spans);
        Assert.Equal(ExpectedAdjacentLiterals, spans.Select(s => text[s.Start..s.End]));
    }
}
