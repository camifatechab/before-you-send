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

    public static IReadOnlyList<CheckResult> Rows(IEnumerable<CheckResult> results, IReadOnlySet<Status> show) =>
        results
            .Where(r => show.Contains(r.Status))
            .OrderBy(r => Severity(r.Status))
            .ThenBy(r => r.RuleTitle, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.ElementName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.ElementId)
            .ToList();

    /// <summary>How many results have each status (for the filter labels, e.g. "Fail (26)").</summary>
    public static IReadOnlyDictionary<Status, int> Counts(IEnumerable<CheckResult> results)
    {
        var counts = Enum.GetValues<Status>().ToDictionary(s => s, _ => 0);
        foreach (var r in results)
            counts[r.Status]++;
        return counts;
    }
}
