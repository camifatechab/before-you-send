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
        var results = Checker.Run(rules, facts, RevitFacts.CollectLevels(doc));
        var summary = Checker.Summarise(rules, results);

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
                : $"    {s.Pass} pass · {s.Fail} fail · {s.CannotCheck} cannot check");

            // One example per rule, so the numbers can be checked against a real element.
            var example = results.FirstOrDefault(r => r.RuleId == s.Rule.Id && r.Status == Status.Fail)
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

        var dialog = new TaskDialog(Title)
        {
            MainInstruction = failing.Count == 0
                ? "No problems found."
                : $"{failing.Count} element{(failing.Count == 1 ? "" : "s")} failed at least one rule.",
            MainContent = text.ToString().TrimEnd(),
            FooterText = failing.Count == 0 ? "" : "The failing elements are now selected in the model.",
        };
        dialog.Show();

        return Result.Succeeded;
    }
}
