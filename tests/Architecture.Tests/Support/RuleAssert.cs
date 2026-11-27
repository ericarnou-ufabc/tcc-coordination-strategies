namespace Architecture.Tests.Support;

public static class RuleAssert
{
    public static void NoViolations(string ruleId, IEnumerable<Violation> violations)
    {
        var list = violations.ToList();
        if (list.Count > 0)
        {
            Assert.Fail($"{ruleId}: {list.Count} violation(s)\n  " + string.Join("\n  ", list));
        }
    }
}
