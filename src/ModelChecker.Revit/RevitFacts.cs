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

            var properties = group.Select(r => r.Property).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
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
                    values));
            }
        }

        return facts;
    }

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
