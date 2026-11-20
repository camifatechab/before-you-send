using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;

namespace ModelChecker.Revit;

/// <summary>
/// The "Build test model" button: draws a small, known model in an empty project with exactly three
/// planted mistakes, so every check has a known right answer (for testing and the live demo).
///
///   8 x 6 m room on the ground level, walls up to the next storey, one room "Studio" 101
///   Mistake 1: the west wall's type has no fire rating
///   Mistake 2: one door is 762 mm wide (the other is 915 mm)
///   Mistake 3: an extra wall is assigned to the ground level but raised to stand on the next storey
///
/// After building, it reads the planted values back and says so if the template did not accept one,
/// instead of promising three mistakes that are not there.
/// </summary>
[Transaction(TransactionMode.Manual)]
public class BuildTestModelCommand : IExternalCommand
{
    private const string Title = "Build test model";

    /// <summary>The upper level must be at least this far (mm) above the ground level to count as the next storey.</summary>
    private const double MinStoreyMm = 2500;

    private const double NewStoreyMm = 4000;

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            return Build(commandData);
        }
        catch (Exception ex)
        {
            TaskDialog.Show(Title, "The test model could not be built, so nothing was added.\n\n" + ex.Message);
            return Result.Failed;
        }
    }

    private static Result Build(ExternalCommandData commandData)
    {
        var doc = commandData.Application.ActiveUIDocument?.Document;
        if (doc == null || doc.IsFamilyDocument)
        {
            TaskDialog.Show(Title, "Create a new, empty project first (File → New → Project), then click Build test model.");
            return Result.Cancelled;
        }
        if (new FilteredElementCollector(doc).OfClass(typeof(Wall)).Any())
        {
            TaskDialog.Show(Title, "This project already has walls. The test model is only built in a new, empty project, so nothing of yours is changed.");
            return Result.Cancelled;
        }

        var baseWallType = BaseWallType(doc);
        var baseDoor = BaseDoor(doc);
        if (baseWallType == null || baseDoor == null)
        {
            TaskDialog.Show(Title, "This template has no basic wall type or no ordinary door family. Use the DefaultMetric template (Templates → English).");
            return Result.Cancelled;
        }

        Level ground, upper;
        WallType rated, unrated;
        FamilySymbol wideDoor, narrowDoor;

        using (var t = new Transaction(doc, "Build Before You Send test model"))
        {
            t.Start();

            (ground, upper) = Storeys(doc);
            rated = WallTypeNamed(doc, baseWallType, "BYS wall 200 - rated", "60 min");
            unrated = WallTypeNamed(doc, baseWallType, "BYS wall 200 - no rating", "");
            wideDoor = DoorNamed(doc, baseDoor, "BYS door 915 x 2100", 915);
            narrowDoor = DoorNamed(doc, baseDoor, "BYS door 762 x 2100", 762);
            doc.Regenerate();

            var storeyHeight = upper.ProjectElevation - ground.ProjectElevation;
            Wall Draw(double x1, double y1, double x2, double y2, WallType type) =>
                Wall.Create(doc, Line.CreateBound(Pt(x1, y1, ground), Pt(x2, y2, ground)), type.Id, ground.Id, storeyHeight, 0, false, false);

            var south = Draw(0, 0, 8000, 0, rated);
            var east = Draw(8000, 0, 8000, 6000, rated);
            Draw(8000, 6000, 0, 6000, rated);
            Draw(0, 6000, 0, 0, unrated);                                   // mistake 1: no fire rating

            // Mistake 3: assigned to the ground level, but its base is raised to the next storey.
            Wall.Create(doc, Line.CreateBound(Pt(2000, 3000, ground), Pt(6000, 3000, ground)), rated.Id, ground.Id,
                Mm(3000), storeyHeight, false, false);
            doc.Regenerate();

            doc.Create.NewFamilyInstance(Pt(2500, 0, ground), wideDoor, south, ground, StructuralType.NonStructural);
            doc.Create.NewFamilyInstance(Pt(8000, 3500, ground), narrowDoor, east, ground, StructuralType.NonStructural); // mistake 2
            doc.Regenerate();

            var room = doc.Create.NewRoom(ground, new UV(Mm(4000), Mm(1500)));
            room.Name = "Studio";
            room.Number = "101";

            t.Commit();
        }

        // Read the planted values back, so the message only promises what is really in the model.
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(rated.get_Parameter(BuiltInParameter.FIRE_RATING)?.AsString()))
            problems.Add("the rated wall type did not accept a fire rating, so all walls will fail that rule");
        if (Math.Abs(WidthMm(wideDoor) - 915) > 1 || Math.Abs(WidthMm(narrowDoor) - 762) > 1)
            problems.Add("this door family did not accept new widths, so the door-width result may differ");

        var text =
            $"Test model built: 5 walls, 2 doors and 1 room on {ground.Name}.\n\n" +
            "Three planted mistakes:\n" +
            "  1. The west wall has no fire rating.\n" +
            "  2. One door is 762 mm wide (minimum 900).\n" +
            $"  3. One wall is assigned to {ground.Name} but stands on {upper.Name}.\n\n" +
            "Now click Check model: it should find exactly these three.";
        if (problems.Count > 0)
            text += "\n\nNote: " + string.Join("; ", problems) + ".";
        TaskDialog.Show(Title, text);
        return Result.Succeeded;
    }

    private static double Mm(double mm) => UnitUtils.ConvertToInternalUnits(mm, UnitTypeId.Millimeters);

    private static XYZ Pt(double xMm, double yMm, Level level) => new(Mm(xMm), Mm(yMm), level.ProjectElevation);

    /// <summary>The template's default basic wall type, or any basic wall type.</summary>
    private static WallType? BaseWallType(Document doc)
    {
        var types = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>()
            .Where(w => w.Kind == WallKind.Basic).ToList();
        var defaultId = doc.GetDefaultElementTypeId(ElementTypeGroup.WallType);
        return types.FirstOrDefault(w => w.Id == defaultId) ?? types.FirstOrDefault();
    }

    /// <summary>An ordinary door that is placed in a wall (not a curtain-wall panel door).</summary>
    private static FamilySymbol? BaseDoor(Document doc) =>
        new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).OfCategory(BuiltInCategory.OST_Doors)
            .Cast<FamilySymbol>()
            .FirstOrDefault(s => s.Family.FamilyPlacementType == FamilyPlacementType.OneLevelBasedHosted);

    /// <summary>
    /// The ground level (the building-storey level closest to height 0) and the next level at least
    /// 2.5 m above it. Levels such as "Site" or "Footing" close to the ground are skipped, so the
    /// planted level mistake is always on a real storey. Creates the upper level if there is none.
    /// </summary>
    private static (Level, Level) Storeys(Document doc)
    {
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
            .OrderBy(l => l.ProjectElevation).ToList();
        var storeys = levels.Where(l => l.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY)?.AsInteger() != 0).ToList();
        if (storeys.Count == 0)
            storeys = levels;

        var ground = storeys.OrderBy(l => Math.Abs(l.ProjectElevation)).First();
        var upper = levels.FirstOrDefault(l => l.ProjectElevation - ground.ProjectElevation >= Mm(MinStoreyMm));
        if (upper == null)
        {
            upper = Level.Create(doc, ground.Elevation + Mm(NewStoreyMm));
            upper.Name = "BYS Level 2";
        }
        return (ground, upper);
    }

    private static WallType WallTypeNamed(Document doc, WallType from, string name, string fireRating)
    {
        var type = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>()
            .FirstOrDefault(w => w.Name == name) ?? (WallType)from.Duplicate(name);
        var p = type.get_Parameter(BuiltInParameter.FIRE_RATING);
        if (p is { IsReadOnly: false })
            p.Set(fireRating);
        return type;
    }

    private static FamilySymbol DoorNamed(Document doc, FamilySymbol from, string name, double widthMm)
    {
        var symbol = new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).OfCategory(BuiltInCategory.OST_Doors)
            .Cast<FamilySymbol>().FirstOrDefault(s => s.Name == name) ?? (FamilySymbol)from.Duplicate(name);
        var width = WidthParameter(symbol);
        if (width is { IsReadOnly: false })
            width.Set(Mm(widthMm));
        if (!symbol.IsActive)
            symbol.Activate();
        return symbol;
    }

    private static Parameter? WidthParameter(FamilySymbol s) =>
        s.get_Parameter(BuiltInParameter.DOOR_WIDTH) ?? s.get_Parameter(BuiltInParameter.FAMILY_WIDTH_PARAM);

    private static double WidthMm(FamilySymbol s) =>
        WidthParameter(s) is { } p ? UnitUtils.ConvertFromInternalUnits(p.AsDouble(), UnitTypeId.Millimeters) : 0;
}
