namespace ModelChecker.Core;

/// <summary>
/// What the checker knows about one element, copied out of the host program (Revit).
/// </summary>
/// <param name="Id">The element's id in the model, used to select it again later.</param>
/// <param name="Category">For example "Walls", "Doors" or "Rooms".</param>
/// <param name="Name">A readable name, usually the type name.</param>
/// <param name="Level">The level (floor) the element is assigned to, if any.</param>
/// <param name="Values">
/// Property values by name. A missing key means the element does not have that property at all.
/// A key with a null value means the property exists but is empty.
/// Values are a string or a double; lengths are always in millimetres.
/// </param>
/// <param name="BaseElevation">
/// Height (mm) of the element's bottom, measured the same way as <see cref="LevelInfo.Elevation"/>.
/// Null when the element has no position the checker can read.
/// </param>
/// <param name="TopElevation">Height (mm) of the element's top, on the same scale.</param>
/// <param name="IsPartOfLargerElement">
/// True for pieces of a composed element (for example one wall inside a stacked wall). The level check
/// skips them so the element is not counted twice.
/// </param>
public sealed record ElementFacts(
    long Id,
    string Category,
    string Name,
    string? Level,
    IReadOnlyDictionary<string, object?> Values,
    double? BaseElevation = null,
    double? TopElevation = null,
    bool IsPartOfLargerElement = false);

/// <summary>One level of the model.</summary>
/// <param name="Elevation">Height in millimetres.</param>
/// <param name="IsStorey">
/// True for real floors of the building. Reference levels (for example "Top of slab") are false:
/// they belong to the storey below them.
/// </param>
/// <param name="IsIgnored">
/// True when the level rule's "ignoreLevels" names this level. An ignored level is never used as a
/// storey, not even when the model has no levels marked as building storeys.
/// </param>
public sealed record LevelInfo(string Name, double Elevation, bool IsStorey = true, bool IsIgnored = false);
