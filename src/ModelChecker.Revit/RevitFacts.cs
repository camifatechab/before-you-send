using System.Globalization;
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

    /// <summary>What <see cref="Collect"/> read, plus the rooms it left out because they cannot be graded.</summary>
    /// <param name="RoomsNotPlaced">Rooms that exist only in schedules (removed from every plan).</param>
    /// <param name="RoomsNotEnclosed">Placed rooms with no area (not enclosed by walls, or redundant).</param>
    public sealed record Collected(List<ElementFacts> Facts, int RoomsNotPlaced, int RoomsNotEnclosed);

    public static Collected Collect(Document doc, RuleSet rules)
    {
        var facts = new List<ElementFacts>();
        int roomsNotPlaced = 0, roomsNotEnclosed = 0;

        foreach (var group in rules.Rules.GroupBy(r => r.Category, StringComparer.OrdinalIgnoreCase))
        {
            if (!Categories.TryGetValue(group.Key, out var bic))
                continue; // reported to the user by CheckRunner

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
                // A shared family nested in another one (for example the leaves of a double door) is part
                // of the host element: only the host is graded.
                if (element is FamilyInstance { SuperComponent: not null })
                    continue;

                // The walls inside a stacked wall are read through the stacked wall itself, so one wall the
                // user sees gives one result per rule.
                if (element is Wall { IsStackedWallMember: true })
                    continue;

                // A room that is not placed has no position, and one that is not enclosed has no area. Neither
                // can be graded or shown in a view, so they are counted and named in the headline instead.
                if (element is Autodesk.Revit.DB.Architecture.Room room)
                {
                    if (room.Location == null)
                    {
                        roomsNotPlaced++;
                        continue;
                    }
                    if (room.Area <= 0)
                    {
                        roomsNotEnclosed++;
                        continue;
                    }
                }

                var type = doc.GetElement(element.GetTypeId());
                var members = element is Wall { IsStackedWall: true } stacked
                    ? stacked.GetStackedWallMemberIds().Select(id => doc.GetElement(id)).OfType<Element>().ToList()
                    : new List<Element>();
                var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var name in properties)
                {
                    var parameter = Find(element, type, name);
                    if (members.Count > 0 && (parameter == null || !HasRealValue(parameter))
                        && MemberValue(doc, members, name, out var merged))
                        values[name] = merged;
                    else if (parameter != null)
                        values[name] = Read(parameter);
                }

                var (bottom, top) = needsPosition ? Extent(element) : (null, null);
                facts.Add(new ElementFacts(
                    element.Id.Value,
                    group.Key,
                    DisplayName(element, type),
                    LevelName(doc, element),
                    values,
                    bottom,
                    top));
            }
        }

        return new Collected(facts, roomsNotPlaced, roomsNotEnclosed);
    }

    /// <summary>
    /// The value of a property for a stacked wall whose own type does not carry it, read from the walls it
    /// is made of (their basic types hold, for example, the Fire Rating). Empty if any of those walls is
    /// empty; for numbers, the smallest. False when none of them has the property.
    /// </summary>
    private static bool MemberValue(Document doc, List<Element> members, string name, out object? value)
    {
        value = null;
        var read = new List<object?>();
        foreach (var member in members)
        {
            var parameter = Find(member, doc.GetElement(member.GetTypeId()), name);
            if (parameter != null)
                read.Add(Read(parameter));
        }
        if (read.Count == 0)
            return false;

        // One of the walls has no value: the stacked wall as a whole is not filled in.
        if (read.Count < members.Count || read.Any(v => v is null || (v is string s && string.IsNullOrWhiteSpace(s))))
            return true;
        value = read.All(v => v is double) ? read.Cast<double>().Min() : read[0];
        return true;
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
    /// The element's bottom and top in millimetres, from its 3D bounding box. The box follows the real
    /// geometry (walls attached to a roof, edited profiles), and its heights are measured from Revit's
    /// internal origin, the same as Level.ProjectElevation.
    /// </summary>
    private static (double? Bottom, double? Top) Extent(Element element)
    {
        var box = element.get_BoundingBox(null);
        return box == null ? (null, null) : (ToMm(box.Min.Z), ToMm(box.Max.Z));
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

    /// <summary>
    /// True when the parameter holds a usable value. A length of 0 or less is not a real size (curtain-wall
    /// doors and some families report Width = 0), so it counts as "no value".
    /// </summary>
    private static bool HasRealValue(Parameter p) =>
        p.HasValue && p.StorageType switch
        {
            StorageType.String => !string.IsNullOrWhiteSpace(p.AsString()),
            StorageType.Double => !IsLength(p) || p.AsDouble() > 0,
            _ => true,
        };

    private static bool IsLength(Parameter p) => p.Definition.GetDataType() == SpecTypeId.Length;

    /// <summary>
    /// Reads a parameter as text or a number. Lengths are converted from Revit's feet to millimetres, areas
    /// to square metres and volumes to cubic metres; any other number is returned as the text Revit shows.
    /// </summary>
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
                var spec = p.Definition.GetDataType();
                if (spec == SpecTypeId.Length)
                    // A zero or negative length is not a real size: report it as "no value" (cannot check), not as 0 mm.
                    return raw > 0 ? UnitUtils.ConvertFromInternalUnits(raw, UnitTypeId.Millimeters) : null;
                if (spec == SpecTypeId.Area)
                    return UnitUtils.ConvertFromInternalUnits(raw, UnitTypeId.SquareMeters);
                if (spec == SpecTypeId.Volume)
                    return UnitUtils.ConvertFromInternalUnits(raw, UnitTypeId.CubicMeters);
                // Any other number (angle, slope, plain number...) is kept as the text Revit shows: a "required"
                // rule still sees it as filled in, and a "minimum" rule says it cannot check it instead of
                // comparing Revit's internal units.
                return p.AsValueString() ?? raw.ToString(CultureInfo.InvariantCulture);
            case StorageType.Integer:
                // Whole numbers and Yes/No values have no unit that a minimum can be compared with.
                return p.AsValueString() ?? p.AsInteger().ToString(CultureInfo.InvariantCulture);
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
