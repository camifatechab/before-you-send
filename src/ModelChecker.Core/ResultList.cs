namespace ModelChecker.Core;

/// <summary>
/// Prepares results for the results panel: keeps only the chosen statuses and sorts them worst first
/// (fail, to review, cannot check, pass), then by rule and element name. No Revit here, so it is tested.
/// </summary>
public static class ResultList
{
    /// <summary>Lower number = shown first.</summary>
    public static int Severity(Status s) => s switch
    {
        Status.Fail => 0,
        Status.Warning => 1,
        Status.CannotCheck => 2,
        _ => 3,
    };

    /// <summary>The results to list. <paramref name="ruleId"/> null means all rules.</summary>
    public static IReadOnlyList<CheckResult> Rows(IEnumerable<CheckResult> results, IReadOnlySet<Status> show, string? ruleId = null) =>
        ForRule(results, ruleId)
            .Where(r => show.Contains(r.Status))
            .OrderBy(r => Severity(r.Status))
            .ThenBy(r => r.RuleTitle, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.ElementName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.ElementId)
            .ToList();

    /// <summary>Only the results of one rule; null means all rules.</summary>
    public static IEnumerable<CheckResult> ForRule(IEnumerable<CheckResult> results, string? ruleId) =>
        ruleId == null ? results : results.Where(r => r.RuleId == ruleId);

    /// <summary>
    /// The rule's name in the rule list, with what needs attention:
    /// "Walls are on the right level (26 fail · 31 to review)", or "(all pass)".
    /// </summary>
    public static string RuleLabel(RuleSummary s)
    {
        var parts = new List<string>();
        if (s.Fail > 0) parts.Add($"{s.Fail} fail");
        if (s.Warning > 0) parts.Add($"{s.Warning} to review");
        if (s.CannotCheck > 0) parts.Add($"{s.CannotCheck} cannot check");
        var note = parts.Count > 0 ? string.Join(" · ", parts)
            : s.Pass > 0 ? "all pass"
            : "nothing to check";
        return $"{s.Rule.Title} ({note})";
    }

    /// <summary>How many results have each status (for the filter labels, e.g. "Fail (26)").</summary>
    public static IReadOnlyDictionary<Status, int> Counts(IEnumerable<CheckResult> results)
    {
        var counts = Enum.GetValues<Status>().ToDictionary(s => s, _ => 0);
        foreach (var r in results)
            counts[r.Status]++;
        return counts;
    }
}
