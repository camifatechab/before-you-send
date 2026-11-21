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
                "The element is selected, but Revit could not zoom to it. Open a plan, section or 3D view where it is visible.\n\n" + ex.Message);
        }
    }

    public string GetName() => "Before You Send: zoom to element";
}

/// <summary>Check again from the panel.</summary>
public sealed class RecheckHandler : IExternalEventHandler
{
    public void Execute(UIApplication app)
    {
        try
        {
            var outcome = CheckRunner.Run(app);
            if (outcome.Error != null)
            {
                TaskDialog.Show(CheckModelCommand.StoppedTitle, outcome.Error);
                return;
            }
            ResultsPanel.Update(outcome);
        }
        catch (Exception ex)
        {
            TaskDialog.Show(CheckModelCommand.StoppedTitle, "Something went wrong while checking, so the check stopped. Your model was not changed.\n\n" + ex.Message);
        }
    }

    public string GetName() => "Before You Send: check again";
}

/// <summary>
/// Colours the results in the active view: fail = red, to review = yellow. This changes only how the
/// view displays the elements (an undoable view setting), never the elements themselves. The colours
/// each element had before are remembered, and Clear colours puts them back.
/// </summary>
public sealed class ColourHandler : IExternalEventHandler
{
    private static readonly RevitColor FailColour = new(220, 38, 38);
    private static readonly RevitColor ReviewColour = new(234, 179, 8);

    /// <summary>Original overrides per view id, then per element id.</summary>
    private static readonly Dictionary<long, Dictionary<long, OverrideGraphicSettings>> Saved = new();

    public bool Apply { get; set; }

    public void Execute(UIApplication app)
    {
        try
        {
            var uidoc = PanelGuard.MatchingDocument(app);
            if (uidoc == null)
                return;

            var doc = uidoc.Document;
            var view = doc.ActiveView;
            if (!view.AreGraphicsOverridesAllowed())
            {
                TaskDialog.Show(PanelGuard.Title, "This view cannot show colours. Open a plan, section or 3D view and try again.");
                return;
            }

            using var t = new Transaction(doc, Apply ? "Before You Send: colour results" : "Before You Send: clear colours");
            t.Start();
            Restore(view);
            var skipped = Apply ? Paint(doc, view) : 0;
            t.Commit();

            // Selected elements are drawn in Revit's selection colour, which hides the red and yellow.
            if (Apply)
                uidoc.Selection.SetElementIds(new List<ElementId>());
            uidoc.RefreshActiveView();

            if (skipped > 0)
                TaskDialog.Show(PanelGuard.Title, $"{skipped} element(s) could not be coloured in this view.");
        }
        catch (Exception ex)
        {
            TaskDialog.Show(PanelGuard.Title, "The colours could not be changed.\n\n" + ex.Message);
        }
    }

    public string GetName() => "Before You Send: colour results";

    /// <summary>Puts back the overrides that elements had before this plugin coloured them.</summary>
    private static void Restore(View view)
    {
        if (!Saved.TryGetValue(view.Id.Value, out var originals))
            return;
        foreach (var (elementId, original) in originals)
        {
            try { view.SetElementOverrides(new ElementId(elementId), original); }
            catch (Exception) { /* element deleted since: nothing to restore */ }
        }
        Saved.Remove(view.Id.Value);
    }

    private static int Paint(Document doc, View view)
    {
        var worst = ResultsPanel.Latest!.Results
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
                originals[elementId] = view.GetElementOverrides(id);
                view.SetElementOverrides(id, Overrides(status == Status.Fail ? FailColour : ReviewColour, solid));
            }
            catch (Exception)
            {
                originals.Remove(elementId);
                skipped++;
            }
        }

        Saved[view.Id.Value] = originals;
        return skipped;
    }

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
