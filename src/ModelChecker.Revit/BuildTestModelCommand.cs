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
///   8 x 6 m room on Level 1, walls up to Level 2, one room "Studio" 101
///   Mistake 1: the west wall's type has no fire rating
///   Mistake 2: one door is 762 mm wide (the other is 915 mm)
///   Mistake 3: an extra wall is assigned to Level 1 but raised to stand on Level 2
/// </summary>
[Transaction(TransactionMode.Manual)]
public class BuildTestModelCommand : IExternalCommand
{
    private const string Title = "Build test model";
    private const double StoreyHeightMm = 4000;

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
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
        var baseDoor = new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol))
            .OfCategory(BuiltInCategory.OST_Doors).Cast<FamilySymbol>().FirstOrDefault();
        if (baseWallType == null || baseDoor == null)
        {
            TaskDialog.Show(Title, "This template has no basic wall type or no door family. Use the DefaultMetric template.");
            return Result.Cancelled;
        }

        using (var t = new Transaction(doc, "Build Before You Send test model"))
        {
            t.Start();

            var (level1, level2) = TwoLevels(doc);
            var rated = WallTypeNamed(doc, baseWallType, "BYS wall 200 - rated", "60 min");
            var unrated = WallTypeNamed(doc, baseWallType, "BYS wall 200 - no rating", "");
            var wideDoor = DoorNamed(doc, baseDoor, "BYS door 915 x 2100", 915);
            var narrowDoor = DoorNamed(doc, baseDoor, "BYS door 762 x 2100", 762);
            doc.Regenerate();

            var wallHeight = level2.ProjectElevation - level1.ProjectElevation;
            Wall Draw(double x1, double y1, double x2, double y2, WallType type) =>
                Wall.Create(doc, Line.CreateBound(Pt(x1, y1, level1), Pt(x2, y2, level1)), type.Id, level1.Id, wallHeight, 0, false, false);

            var south = Draw(0, 0, 8000, 0, rated);
            var east = Draw(8000, 0, 8000, 6000, rated);
            Draw(8000, 6000, 0, 6000, rated);
            Draw(0, 6000, 0, 0, unrated);                                   // mistake 1: no fire rating

            // Mistake 3: assigned to Level 1, but its base is raised to Level 2's height.
            Wall.Create(doc, Line.CreateBound(Pt(2000, 3000, level1), Pt(6000, 3000, level1)), rated.Id, level1.Id,
                Mm(3000), level2.ProjectElevation - level1.ProjectElevation, false, false);
            doc.Regenerate();

            doc.Create.NewFamilyInstance(Pt(2500, 0, level1), wideDoor, south, level1, StructuralType.NonStructural);
            doc.Create.NewFamilyInstance(Pt(8000, 3500, level1), narrowDoor, east, level1, StructuralType.NonStructural); // mistake 2
            doc.Regenerate();

            var room = doc.Create.NewRoom(level1, new UV(Mm(4000), Mm(1500)));
            room.Name = "Studio";
            room.Number = "101";

            t.Commit();
        }

        TaskDialog.Show(Title,
            "Test model built: 5 walls, 2 doors and 1 room on Level 1.\n\n" +
            "Three planted mistakes:\n" +
            "  1. The west wall has no fire rating.\n" +
            "  2. One door is 762 mm wide (minimum 900).\n" +
            "  3. One wall is assigned to Level 1 but stands on Level 2.\n\n" +
            "Now click Check model: it should find exactly these three.");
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

    /// <summary>The two lowest levels; creates Level 2 at 4 m if the project has only one level.</summary>
    private static (Level, Level) TwoLevels(Document doc)
    {
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
            .OrderBy(l => l.ProjectElevation).ToList();
        if (levels.Count >= 2)
            return (levels[0], levels[1]);

        var level2 = Level.Create(doc, levels[0].Elevation + Mm(StoreyHeightMm));
        level2.Name = "Level 2";
        return (levels[0], level2);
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
        var width = symbol.get_Parameter(BuiltInParameter.DOOR_WIDTH) ?? symbol.get_Parameter(BuiltInParameter.FAMILY_WIDTH_PARAM);
        if (width is { IsReadOnly: false })
            width.Set(Mm(widthMm));
        if (!symbol.IsActive)
            symbol.Activate();
        return symbol;
    }
}
