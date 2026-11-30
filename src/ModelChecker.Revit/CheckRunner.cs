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
    /// <summary>The verdict, with the notes on what was left out on the lines below it.</summary>
    public string Headline { get; init; } = "";

    /// <summary>Red headline: something is on the wrong level (or, without level rules, anything failed).</summary>
    public bool HeadlineIsAlarm { get; init; }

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
            return new CheckOutcome { Error = Texts.NoProject };

        var doc = uidoc.Document;
        if (doc.IsFamilyDocument)
            return new CheckOutcome { Error = Texts.FamilyFile };

        var rulesPath = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, "rules.json");
        RuleSet rules;
        try
        {
            rules = RuleSet.LoadFile(rulesPath);
        }
        catch (RulesException ex)
        {
            return new CheckOutcome { Error = Texts.RulesUnreadable(ex.Message, rulesPath) };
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

        var unsupported = UnsupportedCategories(rules);
        var notes = Notes(unsupported, collected.RoomsNotPlaced, collected.RoomsNotEnclosed);
        var headline = Overview.Headline(summary, results, unsupported.Count > 0);

        return new CheckOutcome
        {
            ModelTitle = doc.Title,
            Results = results,
            Summary = summary,
            Headline = notes.Count == 0 ? headline.Text : headline.Text + "\n" + string.Join("\n", notes),
            HeadlineIsAlarm = headline.IsAlarm,
            // The notes are already under the headline; the summary does not repeat them.
            SummaryText = SummaryText(summary, results),
            ReportNote = reportNote,
            ReportPath = reportPath,
            FailingCount = failing.Count,
        };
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
            notes.Add(Texts.UnsupportedCategories(unsupported.Count, string.Join(", ", unsupported.Select(c => $"\"{c}\"")),
                string.Join(", ", RevitFacts.Categories.Keys)));
        if (roomsNotPlaced > 0)
            notes.Add(Texts.RoomsNotPlaced(roomsNotPlaced));
        if (roomsNotEnclosed > 0)
            notes.Add(Texts.RoomsNotEnclosed(roomsNotEnclosed));
        return notes;
    }

    /// <summary>
    /// The panel's summary lines with one example each (used if the panel cannot be shown). The notes on
    /// what was left out are not part of it: the dialog shows them once, under the headline.
    /// </summary>
    private static string SummaryText(IReadOnlyList<RuleSummary> summary, IReadOnlyList<CheckResult> results)
    {
        var text = new StringBuilder();
        foreach (var line in Overview.Lines(summary))
        {
            text.AppendLine(line.ToString());
            var example = results.Where(r => r.RuleId == line.RuleId && r.Status != Status.Pass)
                .OrderBy(r => ResultList.Severity(r.Status)).FirstOrDefault();
            if (example != null)
                text.AppendLine("    " + Texts.Example(example.ElementName, example.ElementId, example.Message));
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
            var resultsPath = Path.Combine(folder, $"{model} {stamp} {Texts.ResultsFileSuffix}.csv");
            var levelsPath = Path.Combine(folder, $"{model} {stamp} {Texts.LevelsFileSuffix}.csv");

            var levelRule = rules.Rules.FirstOrDefault(r => r.Type == RuleType.Level);
            var minStorey = levelRule?.MinStoreyHeight ?? LevelCheck.DefaultMinStoreyHeight;
            var excelFriendly = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            File.WriteAllText(resultsPath, CsvReport.Results(results, facts, levels), excelFriendly);
            File.WriteAllText(levelsPath, CsvReport.Levels(levels, minStorey, levelRule?.IgnoreLevels), excelFriendly);

            return (Texts.ReportSaved(resultsPath), resultsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (Texts.ReportNotSaved(ex.Message), null);
        }
    }
}
