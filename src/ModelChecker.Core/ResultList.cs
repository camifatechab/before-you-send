namespace ModelChecker.Core;

/// <summary>
/// Prepares results for the results panel: keeps only the chosen statuses and sorts them worst first
/// (fail, to review, cannot check, pass), then by rule in rules.json order (the order the checker
/// produced them in, the same as the summary and the rule list), then by element name. No Revit here,
/// so it is tested.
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
    public static IReadOnlyList<CheckResult> Rows(IEnumerable<CheckResult> results, IReadOnlySet<Status> show, string? ruleId = null)
    {
        var all = results.ToList();
        // Checker.Run produces results rule by rule in rules.json order, so the first time a rule
        // appears gives its place.
        var ruleOrder = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var r in all)
            ruleOrder.TryAdd(r.RuleId, ruleOrder.Count);

        return ForRule(all, ruleId)
            .Where(r => show.Contains(r.Status))
            .OrderBy(r => Severity(r.Status))
            .ThenBy(r => ruleOrder[r.RuleId])
            .ThenBy(r => r.ElementName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.ElementId)
            .ToList();
    }

    /// <summary>Only the results of one rule; null means all rules.</summary>
    public static IEnumerable<CheckResult> ForRule(IEnumerable<CheckResult> results, string? ruleId) =>
        ruleId == null ? results : results.Where(r => r.RuleId == ruleId);

    /// <summary>
    /// The rule's name in the rule list, with what needs attention:
    /// "Walls are on the right level (26 fail · 31 to review)", or "(all pass)".
    /// </summary>
    public static string RuleLabel(RuleSummary s)
    {
        var parts = CountParts(s, includePass: false);
        var note = parts.Count > 0 ? string.Join(" · ", parts)
            : s.Pass > 0 ? Texts.AllPass
            : Texts.NothingToCheck;
        return Texts.RuleLabel(s.Rule.DisplayTitle, note);
    }

    /// <summary>A rule's counts, worst first, leaving out zeros: "2 fail", "1 to review", "67 pass".</summary>
    public static List<string> CountParts(RuleSummary s, bool includePass)
    {
        var parts = new List<string>();
        if (s.Fail > 0) parts.Add(Texts.Count(Status.Fail, s.Fail));
        if (s.Warning > 0) parts.Add(Texts.Count(Status.Warning, s.Warning));
        if (s.CannotCheck > 0) parts.Add(Texts.Count(Status.CannotCheck, s.CannotCheck));
        if (includePass && s.Pass > 0) parts.Add(Texts.Count(Status.Pass, s.Pass));
        return parts;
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
