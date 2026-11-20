using System.Reflection;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ModelChecker.Core;

namespace ModelChecker.Revit;

/// <summary>
/// The "Check model" button: reads rules.json, checks the open model, shows a summary
/// and selects every element that fails a rule.
/// </summary>
[Transaction(TransactionMode.ReadOnly)]
public class CheckModelCommand : IExternalCommand
{
    private const string Title = "Results";

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            return Run(commandData);
        }
        catch (Exception ex)
        {
            // Never show Revit's raw error window: say what happened in plain words. The check only reads the model.
            TaskDialog.Show(Title, "Something went wrong while checking, so the check stopped. Your model was not changed.\n\n" + ex.Message);
            return Result.Failed;
        }
    }

    private static Result Run(ExternalCommandData commandData)
    {
        var uidoc = commandData.Application.ActiveUIDocument;
        if (uidoc == null)
        {
            TaskDialog.Show(Title, "Open a Revit project first, then click Check model again.");
            return Result.Cancelled;
        }

        var doc = uidoc.Document;
        if (doc.IsFamilyDocument)
        {
            TaskDialog.Show(Title, "This is a family file. Open a project model to check it.");
            return Result.Cancelled;
        }

        var rulesPath = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, "rules.json");
        RuleSet rules;
        try
        {
            rules = RuleSet.LoadFile(rulesPath);
        }
        catch (RulesException ex)
        {
            TaskDialog.Show(Title, "The rules could not be read.\n\n" + ex.Message + "\n\nFile: " + rulesPath);
            return Result.Cancelled;
        }

        var facts = RevitFacts.Collect(doc, rules);
        var levels = RevitFacts.CollectLevels(doc);
        var results = Checker.Run(rules, facts, levels);
        var summary = Checker.Summarise(rules, results);
        var reportNote = SaveReport(doc, rules, results, facts, levels);

        var failing = results
            .Where(r => r.Status == Status.Fail)
            .Select(r => r.ElementId)
            .Distinct()
            .Select(id => new ElementId(id))
            .ToList();
        uidoc.Selection.SetElementIds(failing);

        var text = new StringBuilder();
        foreach (var s in summary)
        {
            text.AppendLine(s.Rule.Title);
            text.AppendLine(s.Total == 0
                ? "    no elements of this kind in the model"
                : "    " + Counts(s));

            // One example per rule, so the numbers can be checked against a real element.
            var example = results.FirstOrDefault(r => r.RuleId == s.Rule.Id && r.Status == Status.Fail)
                ?? results.FirstOrDefault(r => r.RuleId == s.Rule.Id && r.Status == Status.Warning)
                ?? results.FirstOrDefault(r => r.RuleId == s.Rule.Id && r.Status == Status.CannotCheck);
            if (example != null)
                text.AppendLine($"    e.g. {example.ElementName} (id {example.ElementId}): {example.Message}");
        }

        var unsupported = rules.Rules
            .Select(r => r.Category)
            .Where(c => !RevitFacts.Categories.ContainsKey(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (unsupported.Count > 0)
            text.AppendLine().AppendLine("Not checked (category not supported yet): " + string.Join(", ", unsupported));

        var checkedCount = summary.Sum(s => s.Total);
        var toCheck = results.Where(r => r.Status == Status.Warning).Select(r => r.ElementId).Distinct().Count();
        var unread = results.Where(r => r.Status == Status.CannotCheck).Select(r => r.ElementId).Distinct().Count();

        var dialog = new TaskDialog(Title)
        {
            MainInstruction = Headline(checkedCount, failing.Count, toCheck, unread),
            MainContent = text.ToString().TrimEnd(),
            FooterText = (failing.Count == 0 ? "" : "The failing elements are now selected in the model.\n") + reportNote,
        };
        dialog.Show();

        return Result.Succeeded;
    }

    /// <summary>Counts for one rule, worst first, leaving out zeros: "2 fail · 1 to review · 67 pass".</summary>
    private static string Counts(RuleSummary s)
    {
        var parts = new List<string>();
        if (s.Fail > 0) parts.Add($"{s.Fail} fail");
        if (s.Warning > 0) parts.Add($"{s.Warning} to review");
        if (s.CannotCheck > 0) parts.Add($"{s.CannotCheck} cannot check");
        if (s.Pass > 0) parts.Add($"{s.Pass} pass");
        return string.Join(" · ", parts);
    }

    /// <summary>
    /// The one-line verdict. "No problems found" is only said when everything was checked and passed.
    /// </summary>
    private static string Headline(int checkedCount, int failing, int toCheck, int unread)
    {
        if (checkedCount == 0)
            return "Nothing was checked: the model has no walls, doors or rooms that the rules apply to.";
        if (failing > 0)
            return $"{failing} element{(failing == 1 ? "" : "s")} failed at least one rule.";
        if (toCheck > 0 || unread > 0)
            return $"No fails, but {toCheck} element{(toCheck == 1 ? "" : "s")} to review and {unread} that could not be checked.";
        return "No problems found.";
    }

    /// <summary>
    /// Saves the full results and the level list as CSV files in Documents\Before You Send.
    /// Returns a line for the dialog saying where they are (or why they could not be saved).
    /// </summary>
    private static string SaveReport(Document doc, RuleSet rules, IReadOnlyList<CheckResult> results,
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

            return $"Report saved: {resultsPath}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "The CSV report could not be saved: " + ex.Message;
        }
    }
}
