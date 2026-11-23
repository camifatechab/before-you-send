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

/// <summary>Check again from the panel. Views that still show the colours are updated to the new results.</summary>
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
            if (uidoc != null)
                ColourHandler.Recolour(uidoc, ResultsPanel.ChosenRule);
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
/// in every view of the project that was coloured. Red or yellow this plugin left behind without a
/// record (after Save As, reopening the file or Undo) is found in the views and removed as well.
/// </summary>
public sealed class ColourHandler : IExternalEventHandler
{
    private const int LineWeight = 6;
    private static readonly RevitColor FailColour = new(220, 38, 38);
    private static readonly RevitColor ReviewColour = new(234, 179, 8);

    private const string NotChanged = "The colours could not be changed (this view may be owned by another user). Nothing was changed.";

    /// <summary>Original overrides per project + view, then per element id.</summary>
    private static readonly Dictionary<string, Dictionary<long, OverrideGraphicSettings>> Saved = new();

    public bool Apply { get; set; }

    /// <summary>The rule to colour; null means all rules.</summary>
    public string? RuleId { get; set; }

    public void Execute(UIApplication app)
    {
        try
        {
            if (Apply)
            {
                var uidoc = PanelGuard.MatchingDocument(app);
                if (uidoc != null)
                    Colour(uidoc, apply: true, RuleId);
                return;
            }

            // Clearing does not use the results, so it works in any open project.
            if (app.ActiveUIDocument == null)
            {
                TaskDialog.Show(PanelGuard.Title, "Open a project first.");
                return;
            }
            Colour(app.ActiveUIDocument, apply: false, null);
        }
        catch (Exception ex)
        {
            TaskDialog.Show(PanelGuard.Title, "The colours could not be changed.\n\n" + ex.Message);
        }
    }

    public string GetName() => "Before You Send: colour results";

    /// <summary>
    /// Whether this plugin has coloured this view and the view still shows the colours on at least one
    /// element. A record whose colours are gone (removed with Undo) is forgotten.
    /// </summary>
    public static bool HasColours(Document doc, View view)
    {
        var key = Key(doc, view.Id);
        if (!Saved.TryGetValue(key, out var originals))
            return false;
        foreach (var elementId in originals.Keys)
        {
            try
            {
                if (IsOurColour(view.GetElementOverrides(new ElementId(elementId))))
                    return true;
            }
            catch (Exception) { /* element deleted since */ }
        }
        Saved.Remove(key);
        return false;
    }

    /// <summary>Colours the active view, or clears the colours from every coloured view of the project.</summary>
    public static void Colour(UIDocument uidoc, bool apply, string? ruleId)
    {
        var doc = uidoc.Document;
        if (!apply)
        {
            Clear(uidoc);
            return;
        }

        var view = doc.ActiveView;
        if (!view.AreGraphicsOverridesAllowed())
        {
            TaskDialog.Show(PanelGuard.Title, "This view cannot show colours. Open a plan, section or 3D view and try again.");
            return;
        }
        PaintViews(uidoc, new List<View> { view }, ruleId, "Before You Send: colour results");
    }

    /// <summary>After Check again: updates the colours in every view of this project that still shows them.</summary>
    public static void Recolour(UIDocument uidoc, string? ruleId)
    {
        var doc = uidoc.Document;
        var views = new List<View>();
        foreach (var key in KeysOf(doc))
        {
            if (doc.GetElement(new ElementId(ViewIdOf(doc, key))) is not View v)
                Saved.Remove(key); // view deleted since
            else if (HasColours(doc, v))
                views.Add(v);
        }
        if (views.Count > 0)
            PaintViews(uidoc, views, ruleId, "Before You Send: update colours");
    }

    /// <summary>Restores and repaints the given views in one transaction; the record changes only if it commits.</summary>
    private static void PaintViews(UIDocument uidoc, List<View> views, string? ruleId, string transactionName)
    {
        var doc = uidoc.Document;
        var painted = new Dictionary<string, Dictionary<long, OverrideGraphicSettings>>();
        var skipped = 0;
        using (var t = new Transaction(doc, transactionName))
        {
            t.Start();
            foreach (var view in views)
            {
                Restore(doc, view);
                var (originals, viewSkipped) = Paint(doc, view, ruleId);
                painted[Key(doc, view.Id)] = originals;
                skipped += viewSkipped;
            }
            if (t.Commit() != TransactionStatus.Committed)
            {
                TaskDialog.Show(PanelGuard.Title, NotChanged);
                return;
            }
        }
        foreach (var (key, originals) in painted)
            Saved[key] = originals;

        // Selected elements are drawn in Revit's selection colour, which hides the red and yellow.
        uidoc.Selection.SetElementIds(new List<ElementId>());
        uidoc.RefreshActiveView();
        if (skipped > 0)
            TaskDialog.Show(PanelGuard.Title, $"{skipped} element(s) could not be coloured.");
    }

    /// <summary>
    /// Puts back the remembered looks, then removes any red or yellow of this plugin still left in the
    /// project's views (for example after Save As, reopening the file or Undo, when nothing is remembered).
    /// </summary>
    private static void Clear(UIDocument uidoc)
    {
        var doc = uidoc.Document;
        var keys = KeysOf(doc);
        var cleared = 0;
        var clearedViews = 0;
        using (var t = new Transaction(doc, "Before You Send: clear colours"))
        {
            t.Start();
            var restored = new Dictionary<long, int>();
            foreach (var key in keys)
            {
                if (doc.GetElement(new ElementId(ViewIdOf(doc, key))) is View v)
                    restored[v.Id.Value] = Restore(doc, v);
            }

            foreach (var view in new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>())
            {
                var count = ResetOurColours(doc, view) + restored.GetValueOrDefault(view.Id.Value);
                cleared += count;
                if (count > 0)
                    clearedViews++;
            }

            if (cleared == 0)
            {
                // Restore only put back looks that were already showing: nothing to change.
                t.RollBack();
                foreach (var key in keys)
                    Saved.Remove(key);
                TaskDialog.Show(PanelGuard.Title, "No colours to clear.");
                return;
            }
            if (t.Commit() != TransactionStatus.Committed)
            {
                TaskDialog.Show(PanelGuard.Title, NotChanged);
                return;
            }
        }
        foreach (var key in keys)
            Saved.Remove(key);
        uidoc.RefreshActiveView();
        TaskDialog.Show(PanelGuard.Title, $"Colours cleared from {cleared} element(s) in {clearedViews} view(s).");
    }

    /// <summary>Two open projects can have views with the same id, so the project is part of the key.</summary>
    private static string DocKey(Document doc) => $"{doc.PathName}|{doc.Title}|";

    private static string Key(Document doc, ElementId viewId) => DocKey(doc) + viewId.Value;

    private static List<string> KeysOf(Document doc)
    {
        var prefix = DocKey(doc);
        return Saved.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
    }

    private static long ViewIdOf(Document doc, string key) => long.Parse(key[DocKey(doc).Length..]);

    /// <summary>
    /// Puts back the overrides that elements had before this plugin coloured them, and returns how many
    /// of them were still showing the colours. The record is not changed here: the caller updates it
    /// once the transaction has committed.
    /// </summary>
    private static int Restore(Document doc, View view)
    {
        if (!Saved.TryGetValue(Key(doc, view.Id), out var originals))
            return 0;
        var coloured = 0;
        foreach (var (elementId, original) in originals)
        {
            try
            {
                var id = new ElementId(elementId);
                if (IsOurColour(view.GetElementOverrides(id)))
                    coloured++;
                view.SetElementOverrides(id, original);
            }
            catch (Exception) { /* element deleted since: nothing to restore */ }
        }
        return coloured;
    }

    /// <summary>Resets every element in the view that shows this plugin's red or yellow. Returns how many.</summary>
    private static int ResetOurColours(Document doc, View view)
    {
        var count = 0;
        try
        {
            if (view.IsTemplate || !view.AreGraphicsOverridesAllowed())
                return 0;
            foreach (var id in new FilteredElementCollector(doc, view.Id).WhereElementIsNotElementType().ToElementIds())
            {
                try
                {
                    if (!IsOurColour(view.GetElementOverrides(id)))
                        continue;
                    view.SetElementOverrides(id, new OverrideGraphicSettings());
                    count++;
                }
                catch (Exception) { /* element that cannot have overrides */ }
            }
        }
        catch (Exception) { /* view whose elements cannot be listed */ }
        return count;
    }

    private static (Dictionary<long, OverrideGraphicSettings> Originals, int Skipped) Paint(Document doc, View view, string? ruleId)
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

        return (originals, skipped);
    }

    /// <summary>Exactly the red or yellow this plugin sets: same line colour and line weight.</summary>
    private static bool IsOurColour(OverrideGraphicSettings ogs)
    {
        var c = ogs.ProjectionLineColor;
        return c.IsValid && (Same(c, FailColour) || Same(c, ReviewColour)) && ogs.ProjectionLineWeight == LineWeight;
    }

    private static bool Same(RevitColor a, RevitColor b) => a.Red == b.Red && a.Green == b.Green && a.Blue == b.Blue;

    private static OverrideGraphicSettings Overrides(RevitColor colour, FillPatternElement? solid)
    {
        var ogs = new OverrideGraphicSettings();
        ogs.SetProjectionLineColor(colour);
        ogs.SetCutLineColor(colour);
        ogs.SetProjectionLineWeight(LineWeight);
        ogs.SetCutLineWeight(LineWeight);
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
