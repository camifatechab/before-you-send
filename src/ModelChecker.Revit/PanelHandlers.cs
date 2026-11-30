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
            TaskDialog.Show(Title, Texts.CheckFirst);
            return null;
        }
        if (uidoc.Document.Title != latest.ModelTitle)
        {
            TaskDialog.Show(Title, Texts.OtherModel(latest.ModelTitle, uidoc.Document.Title));
            return null;
        }
        return uidoc;
    }
}

/// <summary>
/// Click a row: the element is painted magenta in the active view and the view zooms to it with some of
/// its surroundings. Where the view cannot take the magenta, or the element is not drawn in it, the
/// element is selected instead, as before. The panel's line under the filters says which it was.
/// </summary>
public sealed class ZoomHandler : IExternalEventHandler
{
    public long ElementId { get; set; }

    public void Execute(UIApplication app)
    {
        try
        {
            var uidoc = PanelGuard.MatchingDocument(app);
            if (uidoc == null)
            {
                ResultsPanel.HideShowing();
                return;
            }

            var doc = uidoc.Document;
            var id = new ElementId(ElementId);
            var element = doc.GetElement(id);
            if (element == null)
            {
                Highlight.Drop(uidoc);
                ResultsPanel.ShowNote(Texts.ElementGone, highlighted: false);
                return;
            }

            var ids = new List<ElementId> { id };
            var view = uidoc.ActiveView;
            if (!Highlight.IsVisibleIn(doc, view, id))
            {
                // Rooms in a 3D view, an element on another level's plan: Revit finds a view for it.
                Highlight.Drop(uidoc);
                uidoc.Selection.SetElementIds(ids);
                uidoc.ShowElements(ids);
                ResultsPanel.ShowNote(Texts.NotVisibleOnlySelected, highlighted: false);
                return;
            }

            string note;
            // Revit draws a room only through its Interior Fill and Reference subcategories, which are off
            // by default, so magenta would not show; selecting draws its boundary and cross instead.
            var isRoom = element is Autodesk.Revit.DB.Architecture.Room;
            var highlighted = !isRoom
                              && (Highlight.IsShowing(doc, view, id) // the same row again: only zoom
                                  || (Highlight.CanPaint(doc, view) && Highlight.Paint(doc, view, id)));
            if (highlighted)
            {
                // Revit's selection colour would hide the magenta.
                uidoc.Selection.SetElementIds(new List<ElementId>());
                note = Texts.ShownInMagenta;
            }
            else
            {
                Highlight.Drop(uidoc);
                uidoc.Selection.SetElementIds(ids);
                note = isRoom ? Texts.RoomOnlySelected : Texts.NoHighlightOnlySelected;
            }

            if (!Highlight.ZoomAround(uidoc, view, element))
                uidoc.ShowElements(ids);
            uidoc.RefreshActiveView();
            ResultsPanel.ShowNote(note, highlighted);
        }
        catch (Exception ex)
        {
            ResultsPanel.ShowNote(Texts.CannotZoom(ex.Message), highlighted: false);
        }
    }

    public string GetName() => Texts.ZoomActionName;
}

/// <summary>The two links of the panel's "Showing" line: Select to edit, and Stop showing.</summary>
public sealed class ShowHandler : IExternalEventHandler
{
    public long ElementId { get; set; }

    /// <summary>True = select the element for editing; false = stop showing it.</summary>
    public bool Select { get; set; }

    public void Execute(UIApplication app)
    {
        try
        {
            if (!Select)
            {
                Highlight.Drop(app.ActiveUIDocument);
                return;
            }

            var uidoc = PanelGuard.MatchingDocument(app);
            if (uidoc == null)
                return;
            var id = new ElementId(ElementId);
            Highlight.Drop(uidoc); // never magenta and selected at once
            if (uidoc.Document.GetElement(id) == null)
            {
                ResultsPanel.ShowNote(Texts.ElementGone, highlighted: false);
                return;
            }
            uidoc.Selection.SetElementIds(new List<ElementId> { id });
            ResultsPanel.ShowNote(Texts.SelectedToEdit, highlighted: false);
        }
        catch (Exception ex)
        {
            ResultsPanel.ShowNote(Texts.CannotZoom(ex.Message), highlighted: false);
        }
    }

    public string GetName() => Texts.ShowActionName;
}

/// <summary>Check again from the panel. Views that still show the colours are updated to the new results.</summary>
public sealed class RecheckHandler : IExternalEventHandler
{
    public void Execute(UIApplication app)
    {
        try
        {
            Highlight.Drop(app.ActiveUIDocument);
            // Not selecting the fails here: the selection colour would hide the red and yellow.
            var outcome = CheckRunner.Run(app, selectFailing: false);
            if (outcome.Error != null)
            {
                ResultsPanel.CheckDidNotRun();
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
            ResultsPanel.CheckDidNotRun();
            TaskDialog.Show(CheckModelCommand.StoppedTitle, Texts.CheckCrashed(ex.Message));
        }
    }

    public string GetName() => Texts.RecheckActionName;
}

/// <summary>
/// Colours the results in the active view: fail = red, to review = yellow. Only the rule chosen in the
/// panel is coloured (or all rules). This changes only how the view displays the elements, never the
/// elements themselves. The look each element had before is remembered, and Clear colours puts it back
/// in every view of the project that was coloured. Red or yellow this plugin left behind without a
/// record (after Save As, reopening the file or Undo) is found and removed as well.
/// </summary>
public sealed class ColourHandler : IExternalEventHandler
{
    private const int LineWeight = 6;
    private static readonly RevitColor FailColour = new(220, 38, 38);
    private static readonly RevitColor ReviewColour = new(234, 179, 8);

    private static string NotChanged => Texts.ColoursNotChanged;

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
                {
                    // First, or the magenta would be remembered as the element's original look.
                    Highlight.Drop(uidoc);
                    Colour(uidoc, apply: true, RuleId);
                }
                return;
            }

            // Clearing does not use the results, so it works in any open project.
            if (app.ActiveUIDocument == null)
            {
                TaskDialog.Show(PanelGuard.Title, Texts.OpenProjectFirst);
                return;
            }
            Highlight.Drop(app.ActiveUIDocument);
            Colour(app.ActiveUIDocument, apply: false, null);
        }
        catch (Exception ex)
        {
            TaskDialog.Show(PanelGuard.Title, Texts.ColoursFailed(ex.Message));
        }
    }

    public string GetName() => Texts.ColourActionName;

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
            TaskDialog.Show(PanelGuard.Title, Texts.ViewCannotShowColours);
            return;
        }
        PaintViews(uidoc, new List<View> { view }, ruleId, Texts.UndoColour);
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
            PaintViews(uidoc, views, ruleId, Texts.UndoRecolour);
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
            TaskDialog.Show(PanelGuard.Title, Texts.NotColoured(skipped));
    }

    /// <summary>
    /// Puts back the remembered looks first (fast: only the elements on record). Only when that clears
    /// nothing (after Save As, reopening the file or Undo, when nothing is remembered) does it look for red
    /// or yellow of this plugin still left, and then only in the active view and the views with no record,
    /// and only among the rule categories. View templates are skipped, and so are views owned by another
    /// user in a workshared model. Each view is changed in its own transaction, so a view that cannot be
    /// changed does not stop the others; together they are still one step in Revit's Undo list.
    /// </summary>
    private static void Clear(UIDocument uidoc)
    {
        var doc = uidoc.Document;
        var plan = new List<ClearStep>();
        var recordedViews = new HashSet<long>();
        var notEditable = 0;

        // Fast path: the views on record.
        foreach (var key in KeysOf(doc))
        {
            if (doc.GetElement(new ElementId(ViewIdOf(doc, key))) is not View v)
            {
                Saved.Remove(key); // view deleted since
                continue;
            }
            recordedViews.Add(v.Id.Value);
            var coloured = ColouredOnRecord(v, Saved[key]);
            if (coloured == 0)
                Saved.Remove(key); // colours already gone (Undo): nothing to put back
            else if (!CanEdit(doc, v))
                notEditable++;
            else
                plan.Add(new ClearStep(v, key, coloured, new List<ElementId>()));
        }

        // Slow path, only when the records found nothing to clear.
        if (plan.Count == 0 && notEditable == 0)
        {
            var activeId = doc.ActiveView?.Id;
            var views = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                .Where(v => v.Id == activeId || !recordedViews.Contains(v.Id.Value));
            foreach (var view in views)
            {
                if (view.IsTemplate || !view.AreGraphicsOverridesAllowed())
                    continue;
                var leftover = FindOurColours(doc, view);
                if (leftover.Count == 0)
                    continue;
                if (!CanEdit(doc, view))
                    notEditable++; // owned by another user: left as it is, and said so
                else
                    plan.Add(new ClearStep(view, null, leftover.Count, leftover));
            }
        }

        if (plan.Count == 0)
        {
            TaskDialog.Show(PanelGuard.Title,
                notEditable > 0 ? Texts.ViewsNotCleared(notEditable) : Texts.NoColoursToClear);
            return;
        }

        var cleared = 0;
        var clearedViews = 0;
        var failed = 0;
        using (var group = new TransactionGroup(doc, Texts.UndoClear))
        {
            group.Start();
            foreach (var step in plan)
            {
                if (ClearView(doc, step))
                {
                    cleared += step.Count;
                    clearedViews++;
                    if (step.Key != null)
                        Saved.Remove(step.Key);
                }
                else
                {
                    failed++;
                }
            }
            if (clearedViews > 0)
                group.Assimilate();
            else
                group.RollBack();
        }

        uidoc.RefreshActiveView();
        var message = clearedViews > 0 ? Texts.ColoursCleared(cleared, clearedViews) : NotChanged;
        if (notEditable + failed > 0)
            message += "\n\n" + Texts.ViewsNotCleared(notEditable + failed);
        TaskDialog.Show(PanelGuard.Title, message);
    }

    /// <summary>One view to clear: its record key (if any), how many elements show the colours, and leftovers to reset.</summary>
    private sealed record ClearStep(View View, string? Key, int Count, List<ElementId> Leftover);

    /// <summary>Clears one view in its own transaction. False if Revit did not accept the change.</summary>
    private static bool ClearView(Document doc, ClearStep step)
    {
        using var t = new Transaction(doc, Texts.UndoClear);
        try
        {
            t.Start();
            if (step.Key != null)
                Restore(doc, step.View);
            foreach (var id in step.Leftover)
            {
                try { step.View.SetElementOverrides(id, new OverrideGraphicSettings()); }
                catch (Exception) { /* element that cannot have overrides */ }
            }
            return t.Commit() == TransactionStatus.Committed;
        }
        catch (Exception)
        {
            if (t.HasStarted() && !t.HasEnded())
                t.RollBack();
            return false;
        }
    }

    /// <summary>False for a view another user owns in a workshared model: changing it would fail.</summary>
    internal static bool CanEdit(Document doc, View view)
    {
        if (!doc.IsWorkshared)
            return true;
        try
        {
            return WorksharingUtils.GetCheckoutStatus(doc, view.Id) != CheckoutStatus.OwnedByOtherUser;
        }
        catch (Exception)
        {
            return true; // unknown: try, and let the transaction say no
        }
    }

    /// <summary>How many elements on record still show this plugin's colours in the view. Reads only.</summary>
    private static int ColouredOnRecord(View view, Dictionary<long, OverrideGraphicSettings> originals)
    {
        var coloured = 0;
        foreach (var elementId in originals.Keys)
        {
            try
            {
                if (IsOurColour(view.GetElementOverrides(new ElementId(elementId))))
                    coloured++;
            }
            catch (Exception) { /* element deleted since */ }
        }
        return coloured;
    }

    /// <summary>Two open projects can have views with the same id, so the project is part of the key.</summary>
    internal static string DocKey(Document doc) => $"{doc.PathName}|{doc.Title}|";

    private static string Key(Document doc, ElementId viewId) => DocKey(doc) + viewId.Value;

    private static List<string> KeysOf(Document doc)
    {
        var prefix = DocKey(doc);
        return Saved.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
    }

    private static long ViewIdOf(Document doc, string key) => long.Parse(key[DocKey(doc).Length..]);

    /// <summary>
    /// Puts back the overrides that elements had before this plugin coloured them. The record is not
    /// changed here: the caller updates it once the transaction has committed.
    /// </summary>
    private static void Restore(Document doc, View view)
    {
        if (!Saved.TryGetValue(Key(doc, view.Id), out var originals))
            return;
        foreach (var (elementId, original) in originals)
        {
            try
            {
                view.SetElementOverrides(new ElementId(elementId), original);
            }
            catch (Exception) { /* element deleted since: nothing to restore */ }
        }
    }

    /// <summary>
    /// The elements of the rule categories (walls, doors, windows, rooms, floors) that show this plugin's
    /// red, yellow or the magenta of a shown element in the view. Reads only.
    /// </summary>
    private static List<ElementId> FindOurColours(Document doc, View view)
    {
        var found = new List<ElementId>();
        try
        {
            var categories = new ElementMulticategoryFilter(RevitFacts.Categories.Values.ToList());
            foreach (var id in new FilteredElementCollector(doc, view.Id).WherePasses(categories)
                         .WhereElementIsNotElementType().ToElementIds())
            {
                try
                {
                    var look = view.GetElementOverrides(id);
                    if (IsOurColour(look) || Highlight.IsOurs(look))
                        found.Add(id);
                }
                catch (Exception) { /* element that cannot have overrides */ }
            }
        }
        catch (Exception) { /* view whose elements cannot be listed */ }
        return found;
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
                // Our own red, yellow or magenta (left by Undo, or saved in the model) is not a real original.
                originals[elementId] = IsOurColour(current) || Highlight.IsOurs(current) ? new OverrideGraphicSettings() : current;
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
