using System.Globalization;

namespace ModelChecker.Core;

/// <summary>
/// The right-level check: does an element physically sit on the storey of the level it is assigned to?
///
/// 1. Work out which storey the element's bottom (base) is on: the highest storey level at or below
///    the base, allowing the rule's tolerance (elements often start a little below their level).
/// 2. Work out which storey the assigned level belongs to (a reference level such as "Top of slab"
///    belongs to the storey below it).
/// 3. Same storey = pass, different storey = fail, missing information = cannot check.
/// </summary>
public static class LevelCheck
{
    public static (Status, string) Evaluate(Rule rule, ElementFacts e, IReadOnlyList<LevelInfo> levels)
    {
        if (levels.Count == 0)
            return (Status.CannotCheck, "The model has no levels.");
        if (string.IsNullOrWhiteSpace(e.Level))
            return (Status.CannotCheck, "This element is not assigned to a level.");
        if (e.BaseElevation is not double baseZ || double.IsNaN(baseZ))
            return (Status.CannotCheck, "The position of this element could not be read.");

        var assigned = levels.FirstOrDefault(l => l.Name == e.Level);
        if (assigned == null)
            return (Status.CannotCheck, $"The level \"{e.Level}\" was not found in the model.");

        // Sitting on (or just below) its own level is always right, whatever kind of level it is.
        var fromAssigned = baseZ - assigned.Elevation;
        if (fromAssigned <= 0.5 && fromAssigned >= -rule.Tolerance)
            return (Status.Pass, $"On {assigned.Name} as assigned.");

        var storeys = levels.Where(l => l.IsStorey).OrderBy(l => l.Elevation).ToList();
        if (storeys.Count == 0)
            storeys = levels.OrderBy(l => l.Elevation).ToList();

        var assignedStorey = StoreyAt(storeys, assigned.Elevation, 0.5);
        var actualStorey = StoreyAt(storeys, baseZ, rule.Tolerance);

        if (actualStorey.Name == assignedStorey.Name)
            return (Status.Pass, $"On {Describe(assignedStorey, assigned)} as assigned.");

        var offset = baseZ - assigned.Elevation;
        return (Status.Fail,
            $"Assigned to {assigned.Name}, but its base is {Metres(offset)} {(offset >= 0 ? "above" : "below")} it, on {actualStorey.Name}.");
    }

    /// <summary>The highest storey at or below a height (plus tolerance); the lowest storey if it is below them all.</summary>
    private static LevelInfo StoreyAt(List<LevelInfo> storeys, double z, double tolerance) =>
        storeys.LastOrDefault(s => s.Elevation <= z + tolerance) ?? storeys[0];

    private static string Describe(LevelInfo storey, LevelInfo assigned) =>
        storey.Name == assigned.Name ? storey.Name : $"{storey.Name} (via {assigned.Name})";

    private static string Metres(double mm) =>
        (Math.Abs(mm) / 1000).ToString("0.##", CultureInfo.InvariantCulture) + " m";
}
