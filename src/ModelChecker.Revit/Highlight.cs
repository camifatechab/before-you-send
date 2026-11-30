using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ModelChecker.Core;
using RevitColor = Autodesk.Revit.DB.Color;

namespace ModelChecker.Revit;

/// <summary>
/// The element of the clicked row, painted magenta in the active view so it stands out from the identical
/// elements around it (and from the red and yellow of Colour in view). Only one element is painted at a
/// time: the next click, Stop showing, Check again, Colour in view and Clear colours put its previous
/// look back. The look is put back only if the element still shows the magenta; after Undo or a deleted
/// element the record is simply forgotten. Magenta saved in a file is removed by Clear colours.
/// </summary>
internal static class Highlight
{
    private const int LineWeight = 8;
    private static readonly RevitColor Magenta = new(200, 0, 200);

    private sealed record Shown(string DocKey, long ViewId, long ElementId, OverrideGraphicSettings Previous);

    private static Shown? current;

    /// <summary>Exactly the magenta this plugin sets: same line colour and line weight.</summary>
    public static bool IsOurs(OverrideGraphicSettings ogs)
    {
        var c = ogs.ProjectionLineColor;
        return c.IsValid && c.Red == Magenta.Red && c.Green == Magenta.Green && c.Blue == Magenta.Blue
               && ogs.ProjectionLineWeight == LineWeight;
    }

    /// <summary>True when this element is the one shown in this view and it still shows the magenta.</summary>
    public static bool IsShowing(Document doc, View view, ElementId id) =>
        current is { } s && s.DocKey == ColourHandler.DocKey(doc) && s.ViewId == view.Id.Value
        && s.ElementId == id.Value && StillMagenta(doc, s);

    /// <summary>Whether the view can take the magenta: overrides allowed, not a template, not owned by another user.</summary>
    public static bool CanPaint(Document doc, View view)
    {
        try
        {
            return !view.IsTemplate && view.AreGraphicsOverridesAllowed() && ColourHandler.CanEdit(doc, view);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Puts back the previous element's look and paints this one, in one transaction (one Undo step).
    /// False if Revit did not accept it; then nothing is recorded.
    /// </summary>
    public static bool Paint(Document doc, View view, ElementId id)
    {
        var before = current;
        using var t = new Transaction(doc, Texts.UndoShowElement);
        try
        {
            t.Start();
            RestoreInside(doc);
            var look = view.GetElementOverrides(id);
            // Magenta left from an earlier session or an Undo is not a real original.
            var previous = IsOurs(look) ? new OverrideGraphicSettings() : look;
            view.SetElementOverrides(id, Overrides(doc));
            if (t.Commit() != TransactionStatus.Committed)
            {
                current = before; // nothing changed: the earlier element still shows the magenta
                return false;
            }
            current = new Shown(ColourHandler.DocKey(doc), view.Id.Value, id.Value, previous);
            return true;
        }
        catch (Exception)
        {
            if (t.HasStarted() && !t.HasEnded())
                t.RollBack();
            current = before;
            return false;
        }
    }

    /// <summary>
    /// Stops showing the element: its previous look comes back (its own Undo step). Called before Check
    /// again, Colour in view and Clear colours, so they never record the magenta as an element's original.
    /// </summary>
    public static void Drop(UIDocument? uidoc)
    {
        if (current is not { } s)
            return;
        var doc = uidoc?.Document;
        if (doc == null || s.DocKey != ColourHandler.DocKey(doc) || !StillMagenta(doc, s)
            || doc.GetElement(new ElementId(s.ViewId)) is not View view || !ColourHandler.CanEdit(doc, view))
        {
            // Another project, or the magenta is already gone (Undo, element deleted): nothing to put back.
            current = null;
            return;
        }

        using (var t = new Transaction(doc, Texts.UndoStopShowing))
        {
            try
            {
                t.Start();
                RestoreInside(doc);
                t.Commit();
            }
            catch (Exception)
            {
                if (t.HasStarted() && !t.HasEnded())
                    t.RollBack();
            }
        }
        current = null;
        uidoc!.RefreshActiveView();
    }

    /// <summary>Inside a running transaction: the previous element gets its look back if it still shows the magenta.</summary>
    private static void RestoreInside(Document doc)
    {
        if (current is not { } s)
            return;
        current = null;
        if (s.DocKey != ColourHandler.DocKey(doc) || !StillMagenta(doc, s))
            return;
        try
        {
            if (doc.GetElement(new ElementId(s.ViewId)) is View view)
                view.SetElementOverrides(new ElementId(s.ElementId), s.Previous);
        }
        catch (Exception) { /* element or view that cannot be changed: left as it is */ }
    }

    private static bool StillMagenta(Document doc, Shown s)
    {
        try
        {
            return doc.GetElement(new ElementId(s.ViewId)) is View view
                   && doc.GetElement(new ElementId(s.ElementId)) != null
                   && IsOurs(view.GetElementOverrides(new ElementId(s.ElementId)));
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static OverrideGraphicSettings Overrides(Document doc)
    {
        var solid = new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>()
            .FirstOrDefault(f => f.GetFillPattern().IsSolidFill);
        var ogs = new OverrideGraphicSettings();
        ogs.SetProjectionLineColor(Magenta);
        ogs.SetCutLineColor(Magenta);
        ogs.SetProjectionLineWeight(LineWeight);
        ogs.SetCutLineWeight(LineWeight);
        if (solid != null)
        {
            ogs.SetSurfaceForegroundPatternId(solid.Id);
            ogs.SetSurfaceForegroundPatternColor(Magenta);
            ogs.SetCutForegroundPatternId(solid.Id);
            ogs.SetCutForegroundPatternColor(Magenta);
        }
        return ogs;
    }

    /// <summary>True if the element is drawn in this view (not hidden, not on another level's plan).</summary>
    public static bool IsVisibleIn(Document doc, View view, ElementId id)
    {
        try
        {
            return new FilteredElementCollector(doc, view.Id)
                .WherePasses(new ElementIdSetFilter(new List<ElementId> { id })).Any();
        }
        catch (Exception)
        {
            return false; // a view whose elements cannot be listed (schedule, sheet)
        }
    }

    /// <summary>
    /// Zooms so the element is seen with its surroundings, not filling the screen. Only the zoom and
    /// centre change, never the camera's direction. False when it cannot (perspective 3D, no box, no
    /// open view): the caller then uses Revit's own zoom.
    /// </summary>
    public static bool ZoomAround(UIDocument uidoc, View view, Element element)
    {
        try
        {
            if (view is View3D { IsPerspective: true })
                return false;
            var uiView = uidoc.GetOpenUIViews().FirstOrDefault(v => v.ViewId == view.Id);
            var box = element.get_BoundingBox(view) ?? element.get_BoundingBox(null);
            if (uiView == null || box == null)
                return false;
            var min = box.Transform.OfPoint(box.Min);
            var max = box.Transform.OfPoint(box.Max);
            var (a, b) = ElementFocus.ZoomRectangle(P(min), P(max), P(view.RightDirection), P(view.UpDirection));
            uiView.ZoomAndCenterRectangle(new XYZ(a.X, a.Y, a.Z), new XYZ(b.X, b.Y, b.Z));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static Point3 P(XYZ p) => new(p.X, p.Y, p.Z);
}
