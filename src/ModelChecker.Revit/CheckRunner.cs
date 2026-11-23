using System.Reflection;
using System.Text;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ModelChecker.Core;

namespace ModelChecker.Revit;

/// <summary>Everything one check produced, for the results panel (or the fallback dialog).</summary>
public sealed class CheckOutcome
{
    /// <summary>Set when the check could not run (no project, family file, rules problem).</summary>
    public string? Error { get; init; }

    public string ModelTitle { get; init; } = "";
    public DateTime CheckedAt { get; init; } = DateTime.Now;
    public IReadOnlyList<CheckResult> Results { get; init; } = Array.Empty<CheckResult>();
    public IReadOnlyList<RuleSummary> Summary { get; init; } = Array.Empty<RuleSummary>();
    public string Headline { get; init; } = "";
    public string SummaryText { get; init; } = "";
    public string ReportNote { get; init; } = "";
    public string? ReportPath { get; init; }
    public int FailingCount { get; init; }
}

/// <summary>
/// Runs one check of the open model: reads rules.json, collects the elements, grades them, saves the CSV
/// report and selects the failing elements. Used by the Check model button and the panel's Check again.
/// Only reads the model; selecting elements changes the selection, not the model.
/// </summary>
public static class CheckRunner
{
    /// <param name="selectFailing">Select the failing elements in Revit (not when the view is coloured: the selection colour hides it).</param>
    public static CheckOutcome Run(UIApplication app, bool selectFailing = true)
    {
        var uidoc = app.ActiveUIDocument;
        if (uidoc == null)
            return new CheckOutcome { Error = "Open a Revit project first, then click Check model again." };

        var doc = uidoc.Document;
        if (doc.IsFamilyDocument)
            return new CheckOutcome { Error = "This is a family file. Open a project model to check it." };

        var rulesPath = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, "rules.json");
        RuleSet rules;
        try
        {
            rules = RuleSet.LoadFile(rulesPath);
        }
        catch (RulesException ex)
        {
            return new CheckOutcome
            {
                Error = "The rules could not be read.\n\n" + ex.Message + "\n\nFile: " + rulesPath +
                        "\n\nFix the file, then click Check model again.",
            };
        }

        var collected = RevitFacts.Collect(doc, rules);
        var facts = collected.Facts;
        var levels = RevitFacts.CollectLevels(doc);
        var results = Checker.Run(rules, facts, levels);
        var summary = Checker.Summarise(rules, results);
        var (reportNote, reportPath) = SaveReport(doc, rules, results, facts, levels);

        var failing = results.Where(r => r.Status == Status.Fail).Select(r => r.ElementId).Distinct()
            .Select(id => new ElementId(id)).ToList();
        if (selectFailing)
            uidoc.Selection.SetElementIds(failing);

        var toReview = results.Where(r => r.Status == Status.Warning).Select(r => r.ElementId).Distinct().Count();
        var unread = results.Where(r => r.Status == Status.CannotCheck).Select(r => r.ElementId).Distinct().Count();

        var unsupported = UnsupportedCategories(rules);
        var notes = Notes(unsupported, collected.RoomsNotPlaced, collected.RoomsNotEnclosed);
        var headline = Headline(summary.Sum(s => s.Total), failing.Count, toReview, unread, unsupported.Count > 0);

        return new CheckOutcome
        {
            ModelTitle = doc.Title,
            Results = results,
            Summary = summary,
            Headline = notes.Count == 0 ? headline : headline + "\n" + string.Join("\n", notes),
            SummaryText = SummaryText(summary, results, notes),
            ReportNote = reportNote,
            ReportPath = reportPath,
            FailingCount = failing.Count,
        };
    }

    /// <summary>Counts for one rule, worst first, leaving out zeros: "2 fail · 1 to review · 67 pass".</summary>
    public static string Counts(RuleSummary s)
    {
        var parts = new List<string>();
        if (s.Fail > 0) parts.Add($"{s.Fail} fail");
        if (s.Warning > 0) parts.Add($"{s.Warning} to review");
        if (s.CannotCheck > 0) parts.Add($"{s.CannotCheck} cannot check");
        if (s.Pass > 0) parts.Add($"{s.Pass} pass");
        return parts.Count == 0 ? "no elements of this kind in the model" : string.Join(" · ", parts);
    }

    /// <summary>The one-line verdict. "No problems found" is only said when everything was checked and passed.</summary>
    private static string Headline(int checkedCount, int failing, int toReview, int unread, bool anyUnsupported)
    {
        if (checkedCount == 0)
            return anyUnsupported
                ? "Nothing was checked."
                : "Nothing was checked: the model has no elements that the rules apply to.";
        if (failing > 0)
            return $"{failing} element{(failing == 1 ? "" : "s")} failed at least one rule.";
        if (toReview > 0 || unread > 0)
            return $"No fails, but {toReview} element{(toReview == 1 ? "" : "s")} to review and {unread} that could not be checked.";
        return "No problems found.";
    }

    /// <summary>Rule categories in rules.json that this plugin cannot read, as written there.</summary>
    private static List<string> UnsupportedCategories(RuleSet rules) =>
        rules.Rules.Select(r => r.Category)
            .Where(c => !RevitFacts.Categories.ContainsKey(c))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// What was left out of the check and why, shown under the headline: rules whose category is not
    /// supported, and rooms that could not be graded.
    /// </summary>
    private static List<string> Notes(IReadOnlyList<string> unsupported, int roomsNotPlaced, int roomsNotEnclosed)
    {
        var notes = new List<string>();
        if (unsupported.Count > 0)
            notes.Add("Not checked, category not supported: " + string.Join(", ", unsupported.Select(c => $"\"{c}\"")) +
                      ". Use " + string.Join(", ", RevitFacts.Categories.Keys) +
                      " (these English names work in any Revit language).");
        if (roomsNotPlaced > 0)
            notes.Add($"Left out: {roomsNotPlaced} room{(roomsNotPlaced == 1 ? "" : "s")} not placed in any plan (only in schedules).");
        if (roomsNotEnclosed > 0)
            notes.Add($"Left out: {roomsNotEnclosed} room{(roomsNotEnclosed == 1 ? "" : "s")} not enclosed (no area).");
        return notes;
    }

    /// <summary>Per-rule counts with one example each (used if the panel cannot be shown).</summary>
    private static string SummaryText(IReadOnlyList<RuleSummary> summary, IReadOnlyList<CheckResult> results,
        IReadOnlyList<string> notes)
    {
        var text = new StringBuilder();
        foreach (var s in summary)
        {
            text.AppendLine(s.Rule.Title);
            text.AppendLine("    " + Counts(s));
            var example = results.Where(r => r.RuleId == s.Rule.Id && r.Status != Status.Pass)
                .OrderBy(r => ResultList.Severity(r.Status)).FirstOrDefault();
            if (example != null)
                text.AppendLine($"    e.g. {example.ElementName} (id {example.ElementId}): {example.Message}");
        }

        if (notes.Count > 0)
        {
            text.AppendLine();
            foreach (var note in notes)
                text.AppendLine(note);
        }
        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// Saves the full results and the level list as CSV files in Documents\Before You Send.
    /// Returns a line saying where they are (or why they could not be saved) and the results file path.
    /// </summary>
    private static (string Note, string? Path) SaveReport(Document doc, RuleSet rules, IReadOnlyList<CheckResult> results,
        IReadOnlyList<ElementFacts> facts, IReadOnlyList<LevelInfo> levels)
    {
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Before You Send");
            Directory.CreateDirectory(folder);

            var model = string.Concat(doc.Title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var stamp = DateTime.Now.ToString("yyyy-MM-dd HHmmss");
            var resultsPath = Path.Combine(folder, $"{model} {stamp} results.csv");
            var levelsPath = Path.Combine(folder, $"{model} {stamp} levels.csv");

            var levelRule = rules.Rules.FirstOrDefault(r => r.Type == RuleType.Level);
            var minStorey = levelRule?.MinStoreyHeight ?? LevelCheck.DefaultMinStoreyHeight;
            var excelFriendly = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            File.WriteAllText(resultsPath, CsvReport.Results(results, facts, levels), excelFriendly);
            File.WriteAllText(levelsPath, CsvReport.Levels(levels, minStorey, levelRule?.IgnoreLevels), excelFriendly);

            return ($"Report saved: {resultsPath}", resultsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ("The CSV report could not be saved: " + ex.Message, null);
        }
    }
}
