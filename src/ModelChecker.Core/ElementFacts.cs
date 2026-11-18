namespace ModelChecker.Core;

/// <summary>
/// What the checker knows about one element, copied out of the host program (Revit).
/// </summary>
/// <param name="Id">The element's id in the model, used to select it again later.</param>
/// <param name="Category">For example "Walls", "Doors" or "Rooms".</param>
/// <param name="Name">A readable name, usually the type name.</param>
/// <param name="Level">The level (floor) the element belongs to, if any.</param>
/// <param name="Values">
/// Property values by name. A missing key means the element does not have that property at all.
/// A key with a null value means the property exists but is empty.
/// Values are a string or a double; lengths are always in millimetres.
/// </param>
public sealed record ElementFacts(
    long Id,
    string Category,
    string Name,
    string? Level,
    IReadOnlyDictionary<string, object?> Values);
