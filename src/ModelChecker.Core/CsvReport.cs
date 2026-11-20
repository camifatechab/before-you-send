using System.Globalization;
using System.Text;

namespace ModelChecker.Core;

/// <summary>
/// Builds the CSV report: one row per element per rule, so it can be sorted and filtered in a spreadsheet.
/// A second CSV lists the levels and the storey each one was grouped into, so the level check can be verified.
/// </summary>
public static class CsvReport
{
    public static string Results(IEnumerable<CheckResult> results, IEnumerable<ElementFacts> facts, IReadOnlyList<LevelInfo> levels)
    {
        var byId = new Dictionary<long, ElementFacts>();
        foreach (var f in facts)
            byId.TryAdd(f.Id, f);
        var levelHeight = levels.GroupBy(l => l.Name).ToDictionary(g => g.Key, g => g.First().Elevation);

        var csv = new StringBuilder();
        Row(csv, "Rule", "Status", "Message", "Element id", "Category", "Name", "Assigned level",
            "Assigned level height (mm)", "Bottom (mm)", "Top (mm)", "Bottom minus level (mm)");

        foreach (var r in results)
        {
            byId.TryGetValue(r.ElementId, out var f);
            double? levelZ = r.Level != null && levelHeight.TryGetValue(r.Level, out var z) ? z : null;
            double? fromLevel = f?.BaseElevation is double b && levelZ is double lz ? b - lz : null;

            Row(csv, r.RuleTitle, StatusText(r.Status), r.Message, r.ElementId.ToString(CultureInfo.InvariantCulture),
                r.Category, r.ElementName, r.Level ?? "", Num(levelZ), Num(f?.BaseElevation), Num(f?.TopElevation), Num(fromLevel));
        }
        return csv.ToString();
    }

    public static string Levels(IReadOnlyList<LevelInfo> levels, double minStoreyHeight = LevelCheck.DefaultMinStoreyHeight,
        IReadOnlyList<string>? ignoreLevels = null)
    {
        var used = LevelCheck.ApplyIgnore(levels, ignoreLevels);
        var storeys = LevelCheck.BuildStoreys(used, minStoreyHeight);
        var csv = new StringBuilder();
        Row(csv, "Level", "Height (mm)", "Building story", "Ignored by rule", "Counted as storey");
        foreach (var original in levels.OrderBy(l => l.Elevation))
        {
            var l = used.First(u => u.Name == original.Name);
            var ignored = original.IsStorey && !l.IsStorey;
            var storey = storeys.FirstOrDefault(s => s.LevelNames.Contains(l.Name))
                ?? storeys.LastOrDefault(s => s.Bottom <= l.Elevation + 0.5) ?? storeys.FirstOrDefault();
            Row(csv, l.Name, Num(l.Elevation), original.IsStorey ? "yes" : "no", ignored ? "yes" : "", storey?.Name ?? "");
        }
        return csv.ToString();
    }

    public static string StatusText(Status s) => s switch
    {
        Status.Pass => "pass",
        Status.Warning => "to review",
        Status.Fail => "fail",
        _ => "cannot check",
    };

    private static string Num(double? v) => v is double d ? Math.Round(d, 1).ToString("0.#", CultureInfo.InvariantCulture) : "";

    private static void Row(StringBuilder csv, params string[] cells) =>
        csv.Append(string.Join(",", cells.Select(Escape))).Append("\r\n");

    /// <summary>Quotes a cell when it contains a comma, quote or line break (e.g. 36" x 84" door names).</summary>
    private static string Escape(string cell) =>
        cell.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0
            ? "\"" + cell.Replace("\"", "\"\"") + "\""
            : cell;
}
