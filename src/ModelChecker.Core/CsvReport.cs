using System.Globalization;
using System.Text;

namespace ModelChecker.Core;

/// <summary>
/// Builds the CSV report: one row per element per rule, so it can be sorted and filtered in a spreadsheet.
/// A second CSV lists the levels and the storey each one was grouped into, so the level check can be verified.
/// The list separator and decimal mark follow the given culture (by default the computer's regional
/// settings), because Excel opens a CSV with those: ';' and ',' on Spanish Windows, ',' and '.' on English.
/// </summary>
public static class CsvReport
{
    public static string Results(IEnumerable<CheckResult> results, IEnumerable<ElementFacts> facts, IReadOnlyList<LevelInfo> levels,
        CultureInfo? culture = null)
    {
        var format = new Format(culture ?? CultureInfo.CurrentCulture);
        var byId = new Dictionary<long, ElementFacts>();
        foreach (var f in facts)
            byId.TryAdd(f.Id, f);
        var levelHeight = levels.GroupBy(l => l.Name).ToDictionary(g => g.Key, g => g.First().Elevation);

        var csv = new StringBuilder();
        format.Row(csv, "Rule", "Status", "Message", "Element id", "Category", "Name", "Assigned level",
            "Assigned level height (mm)", "Bottom (mm)", "Top (mm)", "Bottom minus level (mm)");

        foreach (var r in results)
        {
            byId.TryGetValue(r.ElementId, out var f);
            double? levelZ = r.Level != null && levelHeight.TryGetValue(r.Level, out var z) ? z : null;
            double? fromLevel = f?.BaseElevation is double b && levelZ is double lz ? b - lz : null;

            format.Row(csv, Text(r.RuleTitle), StatusText(r.Status), Text(r.Message), r.ElementId.ToString(CultureInfo.InvariantCulture),
                Text(r.Category), Text(r.ElementName), Text(r.Level ?? ""),
                format.Num(levelZ), format.Num(f?.BaseElevation), format.Num(f?.TopElevation), format.Num(fromLevel));
        }
        return csv.ToString();
    }

    public static string Levels(IReadOnlyList<LevelInfo> levels, double minStoreyHeight = LevelCheck.DefaultMinStoreyHeight,
        IReadOnlyList<string>? ignoreLevels = null, CultureInfo? culture = null)
    {
        var format = new Format(culture ?? CultureInfo.CurrentCulture);
        var used = LevelCheck.ApplyIgnore(levels, ignoreLevels);
        var storeys = LevelCheck.BuildStoreys(used, minStoreyHeight);
        var csv = new StringBuilder();
        format.Row(csv, "Level", "Height (mm)", "Building story", "Ignored by rule", "Counted as storey");
        foreach (var original in levels.OrderBy(l => l.Elevation))
        {
            var l = used.First(u => u.Name == original.Name);
            var storey = storeys.FirstOrDefault(s => s.LevelNames.Contains(l.Name))
                ?? storeys.LastOrDefault(s => s.Bottom <= l.Elevation + 0.5) ?? storeys.FirstOrDefault();
            format.Row(csv, Text(l.Name), format.Num(l.Elevation), original.IsStorey ? "yes" : "no", l.IsIgnored ? "yes" : "",
                Text(storey?.Name ?? ""));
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

    /// <summary>
    /// A text cell from the model (names, messages). Excel reads a cell starting with = + - @ as a formula,
    /// so level names like "+3.20 Planta 1" would break and "=..." could run; a leading apostrophe keeps it text.
    /// </summary>
    private static string Text(string cell) =>
        cell.Length > 0 && "=+-@\t\r".Contains(cell[0]) ? "'" + cell : cell;

    /// <summary>The separator and number format of one report.</summary>
    private sealed class Format
    {
        private readonly string separator;
        private readonly IFormatProvider numbers;

        public Format(CultureInfo culture)
        {
            separator = string.IsNullOrEmpty(culture.TextInfo.ListSeparator) ? "," : culture.TextInfo.ListSeparator;
            // Numbers use the culture's decimal mark, unless it is the separator itself.
            numbers = culture.NumberFormat.NumberDecimalSeparator == separator ? CultureInfo.InvariantCulture : culture;
        }

        /// <summary>Millimetres to 0.1 mm, without a thousands mark and never "-0".</summary>
        public string Num(double? v)
        {
            if (v is not double d)
                return "";
            var rounded = Math.Round(d, 1);
            if (rounded == 0)
                rounded = 0; // turns -0.0 into 0
            return rounded.ToString("0.#", numbers);
        }

        public void Row(StringBuilder csv, params string[] cells) =>
            csv.Append(string.Join(separator, cells.Select(Escape))).Append("\r\n");

        /// <summary>
        /// Quotes a cell when it contains the separator, a quote or a line break (e.g. 36" x 84" door names),
        /// or when it was marked as text with a leading apostrophe.
        /// </summary>
        private string Escape(string cell) =>
            cell.Contains(separator) || cell.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0 || cell.StartsWith('\'')
                ? "\"" + cell.Replace("\"", "\"\"") + "\""
                : cell;
    }
}
