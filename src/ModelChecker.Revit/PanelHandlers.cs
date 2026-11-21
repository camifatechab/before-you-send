using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ModelChecker.Core;
using RevitColor = Autodesk.Revit.DB.Color;

namespace ModelChecker.Revit;

/// <summary>Shared checks for the panel's actions.</summary>
internal static class PanelGuard
{
    public const string Title = "Before You Send";

    /// <summary>The open project, if it is the one the latest results belong to.</summary>
    public static UIDocument? MatchingDocument(UIApplication app)
    {
        var uidoc = app.ActiveUIDocument;
        var latest = ResultsPanel.Latest;
        if (uidoc == null || latest == null)
        {
            TaskDialog.Show(Title, "Open a project and click Check model first.");
            return null;
        }
        if (uidoc.Document.Title != latest.ModelTitle)
        {
            TaskDialog.Show(Title, $"These results belong to \"{latest.ModelTitle}\". Click Check again to check \"{uidoc.Document.Title}\".");
            return null;
        }
        return uidoc;
    }
}

/// <summary>Click a row: select the element and zoom to it.</summary>
public sealed class ZoomHandler : IExternalEventHandler
{
    public long ElementId { get; set; }

    public void Execute(UIApplication app)
    {
        try
        {
            var uidoc = PanelGuard.MatchingDocument(app);
            if (uidoc == null)
                return;

            var id = new ElementId(ElementId);
            if (uidoc.Document.GetElement(id) == null)
            {
                TaskDialog.Show(PanelGuard.Title, "This element no longer exists. Click Check again to refresh the list.");
                return;
            }

            var ids = new List<ElementId> { id };
            uidoc.Selection.SetElementIds(ids);
            uidoc.ShowElements(ids);
        }
        catch (Exception ex)
        {
            TaskDialog.Show(PanelGuard.Title,
                "Revit could not select or zoom to this element. Open a plan, section or 3D view where it is visible.\n\n" + ex.Message);
        }
    }

    public string GetName() => "Before You Send: zoom to element";
}

/// <summary>Check again from the panel. If the view was coloured, the colours are updated to the new results.</summary>
public sealed class RecheckHandler : IExternalEventHandler
{
    public void Execute(UIApplication app)
    {
        try
        {
            // Not selecting the fails here: the selection colour would hide the red and yellow.
            var outcome = CheckRunner.Run(app, selectFailing: false);
            if (outcome.Error != null)
            {
                TaskDialog.Show(CheckModelCommand.StoppedTitle, outcome.Error);
                return;
            }
            ResultsPanel.Update(outcome);

            var uidoc = app.ActiveUIDocument;
            if (uidoc != null && ColourHandler.HasColours(uidoc.Document, uidoc.Document.ActiveView))
                ColourHandler.Colour(uidoc, apply: true, ResultsPanel.ChosenRule);
        }
        catch (Exception ex)
        {
            TaskDialog.Show(CheckModelCommand.StoppedTitle, "Something went wrong while checking, so the check stopped. Your model was not changed.\n\n" + ex.Message);
        }
    }

    public string GetName() => "Before You Send: check again";
}

/// <summary>
/// Colours the results in the active view: fail = red, to review = yellow. Only the rule chosen in the
/// panel is coloured (or all rules). This changes only how the view displays the elements, never the
/// elements themselves. The look each element had before is remembered, and Clear colours puts it back
/// in every view of the project that was coloured.
/// </summary>
public sealed class ColourHandler : IExternalEventHandler
{
    private static readonly RevitColor FailColour = new(220, 38, 38);
    private static readonly RevitColor ReviewColour = new(234, 179, 8);

    /// <summary>Original overrides per project + view, then per element id.</summary>
    private static readonly Dictionary<string, Dictionary<long, OverrideGraphicSettings>> Saved = new();

    public bool Apply { get; set; }

    /// <summary>The rule to colour; null means all rules.</summary>
    public string? RuleId { get; set; }

    public void Execute(UIApplication app)
    {
        try
        {
            var uidoc = PanelGuard.MatchingDocument(app);
            if (uidoc != null)
                Colour(uidoc, Apply, RuleId);
        }
        catch (Exception ex)
        {
            TaskDialog.Show(PanelGuard.Title, "The colours could not be changed.\n\n" + ex.Message);
        }
    }

    public string GetName() => "Before You Send: colour results";

    /// <summary>Whether this plugin has coloured this view.</summary>
    public static bool HasColours(Document doc, View view) => Saved.ContainsKey(Key(doc, view.Id));

    /// <summary>Colours the active view, or clears the colours from every coloured view of the project.</summary>
    public static void Colour(UIDocument uidoc, bool apply, string? ruleId)
    {
        var doc = uidoc.Document;
        if (apply)
        {
            var view = doc.ActiveView;
            if (!view.AreGraphicsOverridesAllowed())
            {
                TaskDialog.Show(PanelGuard.Title, "This view cannot show colours. Open a plan, section or 3D view and try again.");
                return;
            }

            int skipped;
            using (var t = new Transaction(doc, "Before You Send: colour results"))
            {
                t.Start();
                Restore(doc, view);
                skipped = Paint(doc, view, ruleId);
                t.Commit();
            }

            // Selected elements are drawn in Revit's selection colour, which hides the red and yellow.
            uidoc.Selection.SetElementIds(new List<ElementId>());
            uidoc.RefreshActiveView();
            if (skipped > 0)
                TaskDialog.Show(PanelGuard.Title, $"{skipped} element(s) could not be coloured in this view.");
            return;
        }

        var prefix = DocKey(doc);
        var views = Saved.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        if (views.Count == 0)
        {
            TaskDialog.Show(PanelGuard.Title, "No colours to clear.");
            return;
        }
        using (var t = new Transaction(doc, "Before You Send: clear colours"))
        {
            t.Start();
            foreach (var key in views)
            {
                var viewId = long.Parse(key[prefix.Length..]);
                if (doc.GetElement(new ElementId(viewId)) is View v)
                    Restore(doc, v);
                else
                    Saved.Remove(key); // view deleted since
            }
            t.Commit();
        }
        uidoc.RefreshActiveView();
    }

    /// <summary>Two open projects can have views with the same id, so the project is part of the key.</summary>
    private static string DocKey(Document doc) => $"{doc.PathName}|{doc.Title}|";

    private static string Key(Document doc, ElementId viewId) => DocKey(doc) + viewId.Value;

    /// <summary>Puts back the overrides that elements had before this plugin coloured them.</summary>
    private static void Restore(Document doc, View view)
    {
        var key = Key(doc, view.Id);
        if (!Saved.TryGetValue(key, out var originals))
            return;
        foreach (var (elementId, original) in originals)
        {
            try { view.SetElementOverrides(new ElementId(elementId), original); }
            catch (Exception) { /* element deleted since: nothing to restore */ }
        }
        Saved.Remove(key);
    }

    private static int Paint(Document doc, View view, string? ruleId)
    {
        var worst = ResultList.ForRule(ResultsPanel.Latest!.Results, ruleId)
            .Where(r => r.Status is Status.Fail or Status.Warning)
            .GroupBy(r => r.ElementId)
            .ToDictionary(g => g.Key, g => g.Any(r => r.Status == Status.Fail) ? Status.Fail : Status.Warning);

        var solid = new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>()
            .FirstOrDefault(f => f.GetFillPattern().IsSolidFill);
        var originals = new Dictionary<long, OverrideGraphicSettings>();
        var skipped = 0;

        foreach (var (elementId, status) in worst)
        {
            var id = new ElementId(elementId);
            if (doc.GetElement(id) == null)
                continue;
            try
            {
                var current = view.GetElementOverrides(id);
                // Our own red or yellow (left by Undo, or saved in the model) is not a real original.
                originals[elementId] = IsOurColour(current) ? new OverrideGraphicSettings() : current;
                view.SetElementOverrides(id, Overrides(status == Status.Fail ? FailColour : ReviewColour, solid));
            }
            catch (Exception)
            {
                originals.Remove(elementId);
                skipped++;
            }
        }

        Saved[Key(doc, view.Id)] = originals;
        return skipped;
    }

    private static bool IsOurColour(OverrideGraphicSettings ogs)
    {
        var c = ogs.ProjectionLineColor;
        return c.IsValid && (Same(c, FailColour) || Same(c, ReviewColour));
    }

    private static bool Same(RevitColor a, RevitColor b) => a.Red == b.Red && a.Green == b.Green && a.Blue == b.Blue;

    private static OverrideGraphicSettings Overrides(RevitColor colour, FillPatternElement? solid)
    {
        var ogs = new OverrideGraphicSettings();
        ogs.SetProjectionLineColor(colour);
        ogs.SetCutLineColor(colour);
        ogs.SetProjectionLineWeight(6);
        ogs.SetCutLineWeight(6);
        if (solid != null)
        {
            ogs.SetSurfaceForegroundPatternId(solid.Id);
            ogs.SetSurfaceForegroundPatternColor(colour);
            ogs.SetCutForegroundPatternId(solid.Id);
            ogs.SetCutForegroundPatternColor(colour);
        }
        return ogs;
    }
}
