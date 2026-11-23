using System.Globalization;

namespace ModelChecker.Core;

/// <summary>One storey of the building: from its own level up to the next storey's level.</summary>
/// <param name="Name">The storey's level name; merged levels are listed with it, e.g. "L3 / Green Roof Hardscape".</param>
/// <param name="Bottom">Height (mm) where the storey starts. The lowest storey reaches down without limit.</param>
/// <param name="Top">Height (mm) where the next storey starts; infinity for the top storey.</param>
/// <param name="Start">Height (mm) of the storey's own level (also for the lowest storey).</param>
public sealed record Storey(string Name, double Bottom, double Top, IReadOnlyList<string> LevelNames, double Start);

/// <summary>
/// The right-level check: does an element really belong to the storey of the level it is assigned to?
///
/// 1. Storeys are built from the levels marked "Building Story". A level closer than the minimum
///    storey height (default 1.5 m) to the storey below is merged into it, so surface or reference
///    levels (hardscape, top of slab) do not count as separate floors.
/// 2. The element's "home" storey is the lowest storey that holds at least 1 m of it, or at least
///    half of its height.
/// 3. Pass: home storey = assigned storey. Check (warning): the element reaches more than the
///    tolerance into its assigned storey but mostly sits elsewhere. Fail: it does not reach into its
///    assigned storey, or only by a few millimetres.
/// An element whose base is within the tolerance of its own level always passes.
/// An element that hangs from its own level (top at the level, like a soffit or bulkhead) passes when
/// it is shorter than 3/4 of the storey below; a taller one is judged like any other element.
/// Levels named in the rule's "ignoreLevels" (for example parapets) are never treated as storeys.
/// </summary>
public static class LevelCheck
{
    public const double DefaultMinStoreyHeight = 1500;

    private const double HomeMinimum = 1000;
    private const double HangingShare = 0.75;
    private const double Epsilon = 0.5;

    public static (Status, string) Evaluate(Rule rule, ElementFacts e, IReadOnlyList<LevelInfo> levels)
    {
        if (levels.Count == 0)
            return (Status.CannotCheck, "The model has no levels.");
        levels = ApplyIgnore(levels, rule.IgnoreLevels);
        if (levels.All(l => l.IsIgnored))
            return (Status.CannotCheck,
                "Every level of the model matches \"ignoreLevels\" in rules.json, so there are no storeys to compare with.");
        if (string.IsNullOrWhiteSpace(e.Level))
            return (Status.CannotCheck, "This element is not assigned to a level.");
        if (e.BaseElevation is not double bottom || e.TopElevation is not double top
            || double.IsNaN(bottom) || double.IsNaN(top) || top < bottom)
            return (Status.CannotCheck, "The position of this element could not be read.");

        var assigned = levels.FirstOrDefault(l => l.Name == e.Level);
        if (assigned == null)
            return (Status.CannotCheck, $"The level \"{e.Level}\" was not found in the model.");

        // Standing on (or just below) its own level is always right, whatever kind of level it is.
        var fromAssigned = bottom - assigned.Elevation;
        if (Math.Abs(fromAssigned) <= rule.Tolerance + Epsilon)
            return (Status.Pass, $"On {assigned.Name} as assigned.");

        var storeys = BuildStoreys(levels, rule.MinStoreyHeight);
        // A reference level just below its floor (e.g. a slab level 150 mm down) still belongs to that floor.
        var assignedStorey = StoreyContaining(storeys, assigned.Elevation + rule.Tolerance);
        var home = HomeStorey(storeys, bottom, top);

        if (home == assignedStorey)
            return (Status.Pass, $"On {assignedStorey.Name} as assigned.");

        var height = top - bottom;

        // Hanging from its own level (top at the level, body below it), like a soffit or beam wrap.
        var topFromAssigned = top - assigned.Elevation;
        if (Math.Abs(topFromAssigned) <= rule.Tolerance + Epsilon && fromAssigned < 0)
        {
            var below = StoreyContaining(storeys, assigned.Elevation - 1);
            var belowHeight = Math.Min(below.Top, assigned.Elevation) - below.Start;
            // A level merged into a storey (e.g. L2 in "M1 / L2"): the real storey below is the one under the group.
            var index = storeys.IndexOf(below);
            if (below.Start < assigned.Elevation - Epsilon && below.LevelNames.Contains(assigned.Name) && index > 0)
            {
                below = storeys[index - 1];
                belowHeight = assigned.Elevation - below.Start;
            }
            if (belowHeight <= Epsilon || height < HangingShare * belowHeight)
                return (Status.Pass, $"Hangs {Metres(height)} down from {assigned.Name}, like a soffit or bulkhead.");
            // Taller than a soffit: judged like any other element below.
        }

        var inAssigned = Overlap(assignedStorey, bottom, top);
        var where = $"base {Metres(fromAssigned)} {(fromAssigned >= 0 ? "above" : "below")} {assigned.Name}";

        // Only a real overlap makes it worth a look: a top a few mm past the level (attached to the slab
        // above, rounding) does not put a wall on that storey.
        if (height > Epsilon && inAssigned > Math.Max(rule.Tolerance, Epsilon))
            return (Status.Warning,
                $"Assigned to {assigned.Name}, but it starts on {home.Name} " +
                $"(only {Metres(inAssigned)} of its {Metres(height)} is on {assignedStorey.Name}; {where}).");

        var onAssigned = inAssigned > Epsilon
            ? $"only {Metres(inAssigned)} of it is on {assignedStorey.Name}"
            : $"no part of it is on {assignedStorey.Name}";
        return (Status.Fail,
            $"Assigned to {assigned.Name}, but {onAssigned}: it starts on {home.Name} ({where}).");
    }

    /// <summary>Marks levels whose name contains one of the ignore words as ignored and "not a storey".</summary>
    public static IReadOnlyList<LevelInfo> ApplyIgnore(IReadOnlyList<LevelInfo> levels, IReadOnlyList<string>? ignore)
    {
        if (ignore == null || ignore.Count == 0)
            return levels;
        return levels
            .Select(l => ignore.Any(w => l.Name.Contains(w, StringComparison.OrdinalIgnoreCase))
                ? l with { IsStorey = false, IsIgnored = true }
                : l)
            .ToList();
    }

    /// <summary>
    /// Turns the levels into storeys, merging levels that are too close to the storey below.
    /// When no level is marked as a storey, all levels that are not ignored are used.
    /// </summary>
    public static List<Storey> BuildStoreys(IReadOnlyList<LevelInfo> levels, double minStoreyHeight = DefaultMinStoreyHeight)
    {
        var candidates = levels.Where(l => l.IsStorey).OrderBy(l => l.Elevation).ToList();
        if (candidates.Count == 0)
            candidates = levels.Where(l => !l.IsIgnored).OrderBy(l => l.Elevation).ToList();

        var groups = new List<List<LevelInfo>>();
        foreach (var level in candidates)
        {
            if (groups.Count > 0 && level.Elevation - groups[^1][0].Elevation < minStoreyHeight)
                groups[^1].Add(level);
            else
                groups.Add(new List<LevelInfo> { level });
        }

        var storeys = new List<Storey>();
        for (var i = 0; i < groups.Count; i++)
        {
            var names = groups[i].Select(l => l.Name).ToList();
            storeys.Add(new Storey(
                string.Join(" / ", names),
                i == 0 ? double.NegativeInfinity : groups[i][0].Elevation,
                i == groups.Count - 1 ? double.PositiveInfinity : groups[i + 1][0].Elevation,
                names,
                groups[i][0].Elevation));
        }
        return storeys;
    }

    /// <summary>The storey a height belongs to (a non-storey level belongs to the storey it is in).</summary>
    private static Storey StoreyContaining(List<Storey> storeys, double z) =>
        storeys.LastOrDefault(s => s.Bottom <= z + Epsilon) ?? storeys[0];

    private static Storey HomeStorey(List<Storey> storeys, double bottom, double top)
    {
        var height = top - bottom;
        if (height <= Epsilon)
            return StoreyContaining(storeys, bottom);

        return storeys.FirstOrDefault(s =>
            {
                var o = Overlap(s, bottom, top);
                return o >= HomeMinimum || o >= height / 2;
            })
            // Very tall elements spread thinly over many storeys: take the one holding most of it.
            ?? storeys.OrderByDescending(s => Overlap(s, bottom, top)).First();
    }

    private static double Overlap(Storey s, double bottom, double top) =>
        Math.Max(0, Math.Min(top, s.Top) - Math.Max(bottom, s.Bottom));

    /// <summary>A length for a message: metres, or millimetres below 0.1 m so it never reads "0 m".</summary>
    private static string Metres(double mm) =>
        Math.Abs(mm) < 100
            ? Math.Abs(mm).ToString("0", CultureInfo.InvariantCulture) + " mm"
            : (Math.Abs(mm) / 1000).ToString("0.##", CultureInfo.InvariantCulture) + " m";
}
