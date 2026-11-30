namespace ModelChecker.Core;

/// <summary>A point or direction in Revit's internal units (feet), kept free of the Revit API so it can be tested.</summary>
public readonly record struct Point3(double X, double Y, double Z)
{
    public static Point3 operator +(Point3 a, Point3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Point3 operator -(Point3 a, Point3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Point3 operator *(double k, Point3 a) => new(k * a.X, k * a.Y, k * a.Z);

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
}

/// <summary>
/// What the panel does when a result row is clicked, in the parts that need no Revit: the line that
/// says which element is shown, and the area to zoom to so the element is seen with its surroundings.
/// </summary>
public static class ElementFocus
{
    /// <summary>How much wider than the element itself the zoomed area is.</summary>
    public const double ContextFactor = 2.5;

    /// <summary>Half the side of the smallest zoomed area, in feet (about 4 m): a door never fills the screen.</summary>
    public const double MinimumHalfSize = 13.0;

    /// <summary>Half the side of the area to show around an element whose bounding box is min–max.</summary>
    public static double HalfSize(Point3 min, Point3 max) =>
        Math.Max((max - min).Length / 2 * ContextFactor, MinimumHalfSize);

    /// <summary>
    /// Two opposite corners of the area to zoom to, built from the view's own right and up directions
    /// around the element's centre. Using the bounding box corners directly would collapse to a line in
    /// a 3D view that looks along the box's diagonal.
    /// </summary>
    public static (Point3 Corner1, Point3 Corner2) ZoomRectangle(Point3 min, Point3 max, Point3 right, Point3 up)
    {
        var centre = 0.5 * (min + max);
        var half = HalfSize(min, max);
        var offset = half * right + half * up;
        return (centre - offset, centre + offset);
    }

    /// <summary>
    /// "Showing: RC 10cm · B1F · Fail: Top is 300 mm above L2." For a pass row the line adds that
    /// there is nothing to fix, so a correct element shown in the view is not mistaken for a problem.
    /// </summary>
    public static string InfoLine(string element, string? level, Status status, string message)
    {
        var problem = message.Trim();
        if (status == Status.Pass)
        {
            if (problem.Length > 0 && !".!?".Contains(problem[^1]))
                problem += ".";
            problem = (problem + " " + Texts.NothingToFix).Trim();
        }
        return Texts.Showing(element, level, Capitalised(Texts.StatusWord(status)), problem);
    }

    private static string Capitalised(string word) =>
        word.Length == 0 ? word : char.ToUpper(word[0], System.Globalization.CultureInfo.InvariantCulture) + word[1..];
}
