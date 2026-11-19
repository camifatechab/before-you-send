using Autodesk.Revit.DB;
using ModelChecker.Core;

namespace ModelChecker.Revit;

/// <summary>
/// Copies what the rules need out of the Revit model into plain <see cref="ElementFacts"/>.
/// This is the only place that reads Revit elements; the checking itself happens in ModelChecker.Core.
/// </summary>
public static class RevitFacts
{
    /// <summary>Rule categories this plugin can read, mapped to Revit's built-in categories.</summary>
    public static readonly IReadOnlyDictionary<string, BuiltInCategory> Categories =
        new Dictionary<string, BuiltInCategory>(StringComparer.OrdinalIgnoreCase)
        {
            ["Walls"] = BuiltInCategory.OST_Walls,
            ["Doors"] = BuiltInCategory.OST_Doors,
            ["Windows"] = BuiltInCategory.OST_Windows,
            ["Rooms"] = BuiltInCategory.OST_Rooms,
            ["Floors"] = BuiltInCategory.OST_Floors,
        };

    /// <summary>
    /// Property names from rules.json that map to fixed Revit parameters. Built-in parameters work
    /// in every Revit language; any other name is looked up by its visible name.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, BuiltInParameter[]> KnownParameters =
        new Dictionary<string, BuiltInParameter[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Fire Rating"] = new[] { BuiltInParameter.FIRE_RATING },
            ["Width"] = new[] { BuiltInParameter.DOOR_WIDTH, BuiltInParameter.FAMILY_WIDTH_PARAM },
            ["Name"] = new[] { BuiltInParameter.ROOM_NAME },
            ["Number"] = new[] { BuiltInParameter.ROOM_NUMBER },
        };

    public static List<ElementFacts> Collect(Document doc, RuleSet rules)
    {
        var facts = new List<ElementFacts>();

        foreach (var group in rules.Rules.GroupBy(r => r.Category, StringComparer.OrdinalIgnoreCase))
        {
            if (!Categories.TryGetValue(group.Key, out var bic))
                continue; // reported to the user by the command

            var properties = group
                .Where(r => r.Type != RuleType.Level)
                .Select(r => r.Property)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var needsPosition = group.Any(r => r.Type == RuleType.Level);
            var elements = new FilteredElementCollector(doc)
                .OfCategory(bic)
                .WhereElementIsNotElementType()
                .ToElements();

            foreach (var element in elements)
            {
                var type = doc.GetElement(element.GetTypeId());
                var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var name in properties)
                {
                    var parameter = Find(element, type, name);
                    if (parameter != null)
                        values[name] = Read(parameter);
                }

                facts.Add(new ElementFacts(
                    element.Id.Value,
                    group.Key,
                    DisplayName(element, type),
                    LevelName(doc, element),
                    values,
                    needsPosition ? BaseElevation(doc, element) : null));
            }
        }

        return facts;
    }

    /// <summary>All levels with their heights in millimetres, and whether each is a real storey.</summary>
    public static List<LevelInfo> CollectLevels(Document doc) =>
        new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .Select(l => new LevelInfo(
                l.Name,
                ToMm(l.ProjectElevation),
                l.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY)?.AsInteger() != 0))
            .ToList();

    /// <summary>
    /// Offsets that place an element above or below its level, in the order they are tried.
    /// Walls use their base offset; doors and windows their sill height; floors their height offset.
    /// </summary>
    private static readonly BuiltInParameter[] OffsetParameters =
    {
        BuiltInParameter.WALL_BASE_OFFSET,
        BuiltInParameter.INSTANCE_SILL_HEIGHT_PARAM,
        BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM,
        BuiltInParameter.INSTANCE_ELEVATION_PARAM,
        BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM,
    };

    /// <summary>
    /// Where the element's bottom is, in millimetres, on the same scale as the level heights.
    /// Preferred: assigned level height + the element's own offset (both from Revit's data, so they always
    /// agree). Fallback: the bottom of the element's 3D bounding box.
    /// </summary>
    private static double? BaseElevation(Document doc, Element element)
    {
        if (doc.GetElement(element.LevelId) is not Level level)
            return null;

        foreach (var bip in OffsetParameters)
        {
            var p = element.get_Parameter(bip);
            if (p is { HasValue: true, StorageType: StorageType.Double })
                return ToMm(level.ProjectElevation + p.AsDouble());
        }

        var box = element.get_BoundingBox(null);
        return box == null ? null : ToMm(box.Min.Z);
    }

    private static double ToMm(double feet) => UnitUtils.ConvertFromInternalUnits(feet, UnitTypeId.Millimeters);

    /// <summary>
    /// Finds the parameter that actually holds the value. A placed element can carry an empty copy of a
    /// parameter (for example a door's Width) while the real value lives on its type, so every place is
    /// tried in order and the first one with a value wins. If none has a value, the first one found is
    /// returned, so the rule reports "empty" (fail) rather than "not found" (cannot check).
    /// </summary>
    private static Parameter? Find(Element element, Element? type, string name)
    {
        var candidates = new List<Parameter?>();
        if (KnownParameters.TryGetValue(name, out var builtIns))
        {
            foreach (var bip in builtIns)
            {
                candidates.Add(element.get_Parameter(bip));
                candidates.Add(type?.get_Parameter(bip));
            }
        }
        candidates.Add(element.LookupParameter(name));
        candidates.Add(type?.LookupParameter(name));

        var found = candidates.Where(p => p != null).Select(p => p!).ToList();
        return found.FirstOrDefault(HasRealValue) ?? found.FirstOrDefault();
    }

    private static bool HasRealValue(Parameter p) =>
        p.HasValue && (p.StorageType != StorageType.String || !string.IsNullOrWhiteSpace(p.AsString()));

    /// <summary>Reads a parameter as text or a number. Lengths are converted from Revit's feet to millimetres.</summary>
    private static object? Read(Parameter p)
    {
        if (!p.HasValue)
            return null;

        switch (p.StorageType)
        {
            case StorageType.String:
                return p.AsString();
            case StorageType.Double:
                var raw = p.AsDouble();
                return p.Definition.GetDataType() == SpecTypeId.Length
                    ? UnitUtils.ConvertFromInternalUnits(raw, UnitTypeId.Millimeters)
                    : raw;
            case StorageType.Integer:
                return (double)p.AsInteger();
            case StorageType.ElementId:
                return p.AsValueString();
            default:
                return null;
        }
    }

    private static string DisplayName(Element element, Element? type)
    {
        if (element is Autodesk.Revit.DB.Architecture.Room room)
            return $"{room.Number} {room.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString()}".Trim();
        return type?.Name ?? element.Name;
    }

    private static string? LevelName(Document doc, Element element) =>
        element.LevelId != ElementId.InvalidElementId
            ? doc.GetElement(element.LevelId)?.Name
            : null;
}
