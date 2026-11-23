using System.Text.Json;

namespace ModelChecker.Core;

public enum RuleType
{
    /// <summary>The property must exist and must not be empty.</summary>
    Required,

    /// <summary>The property must be a number at least as large as <see cref="Rule.Min"/>.</summary>
    Minimum,

    /// <summary>The element must sit on the storey of the level it is assigned to.</summary>
    Level,
}

/// <param name="Property">The property a required/minimum rule reads. Empty for level rules.</param>
/// <param name="Tolerance">Level rules only: how far (mm) an element's base may be from its own level and still count as on it.</param>
/// <param name="MinStoreyHeight">Level rules only: levels closer than this (mm) to the storey below are merged into it.</param>
/// <param name="IgnoreLevels">
/// Level rules only: levels whose name contains any of these words (for example "Parapet") are not
/// treated as floors, even if Revit marks them as a building storey. The user decides, because level
/// names differ from project to project.
/// </param>
public sealed record Rule(
    string Id,
    string Title,
    string Category,
    RuleType Type,
    string Property,
    double? Min,
    string? Unit,
    double Tolerance = 0,
    double MinStoreyHeight = LevelCheck.DefaultMinStoreyHeight,
    IReadOnlyList<string>? IgnoreLevels = null);

/// <summary>Thrown when rules.json cannot be used. The message is written for the user.</summary>
public sealed class RulesException(string message) : Exception(message);

/// <summary>The list of rules, read from rules.json.</summary>
public sealed class RuleSet
{
    /// <summary>Used when a level rule gives no tolerance: floors and walls often start a little below their level.</summary>
    public const double DefaultLevelTolerance = 300;

    /// <summary>Fields every rule may have. "note" is free text for the person editing the file.</summary>
    private static readonly string[] CommonFields = { "id", "title", "category", "type", "note" };

    private static readonly Dictionary<RuleType, string[]> TypeFields = new()
    {
        [RuleType.Level] = new[] { "tolerance", "minStoreyHeight", "ignoreLevels" },
        [RuleType.Required] = new[] { "property" },
        [RuleType.Minimum] = new[] { "property", "min", "unit" },
    };

    public IReadOnlyList<Rule> Rules { get; }

    private RuleSet(IReadOnlyList<Rule> rules) => Rules = rules;

    public static RuleSet LoadFile(string path)
    {
        if (!File.Exists(path))
            throw new RulesException($"The rules file was not found: {path}");
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new RulesException($"The rules file could not be opened (is it open in another program?): {ex.Message}");
        }
        return Load(json);
    }

    /// <summary>Reads and checks the rules. Every problem becomes a clear RulesException.</summary>
    public static RuleSet Load(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });
        }
        catch (JsonException ex)
        {
            var line = ex.LineNumber is long n ? $" near line {n + 1}" : "";
            throw new RulesException($"rules.json is not valid JSON{line}. Check for a missing comma, quote or bracket.");
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("rules", out var list)
                || list.ValueKind != JsonValueKind.Array)
                throw new RulesException("rules.json must contain a \"rules\" list.");

            var rules = new List<Rule>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var index = 0;
            foreach (var item in list.EnumerateArray())
            {
                index++;
                var rule = ReadRule(item, index);
                if (!ids.Add(rule.Id))
                    throw new RulesException($"Rule {index}: the id \"{rule.Id}\" is used twice.");
                rules.Add(rule);
            }

            if (rules.Count == 0)
                throw new RulesException("rules.json has no rules.");
            return new RuleSet(rules);
        }
    }

    private static Rule ReadRule(JsonElement item, int index)
    {
        if (item.ValueKind != JsonValueKind.Object)
            throw new RulesException($"Rule {index} is not an object.");

        // A wrongly capitalised field (e.g. "ignorelevels") would otherwise be skipped without a word.
        var known = CommonFields.Concat(TypeFields.Values.SelectMany(f => f)).Distinct().ToList();
        foreach (var field in item.EnumerateObject().Select(p => p.Name))
        {
            var match = known.FirstOrDefault(k => string.Equals(k, field, StringComparison.OrdinalIgnoreCase));
            if (match != null && match != field)
                throw new RulesException($"Rule {index}: unknown field \"{field}\". Did you mean \"{match}\"? Field names are case-sensitive.");
        }

        string Text(string name)
        {
            if (!item.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(v.GetString()))
                throw new RulesException($"Rule {index} needs a \"{name}\" text value.");
            return v.GetString()!.Trim();
        }

        var id = Text("id");
        var title = Text("title");
        var category = Text("category");
        var typeText = Text("type");

        var type = typeText.ToLowerInvariant() switch
        {
            "required" => RuleType.Required,
            "minimum" => RuleType.Minimum,
            "level" => RuleType.Level,
            _ => throw new RulesException(
                $"Rule \"{id}\": unknown type \"{typeText}\". Use \"required\", \"minimum\" or \"level\"."),
        };

        // A misspelled field (e.g. "tolerence") would silently fall back to the default value.
        var allowed = CommonFields.Concat(TypeFields[type]).ToList();
        foreach (var field in item.EnumerateObject().Select(p => p.Name))
        {
            if (!allowed.Contains(field))
                throw new RulesException(
                    $"Rule \"{id}\": unknown field \"{field}\". A {typeText.ToLowerInvariant()} rule can only have: {string.Join(", ", allowed)}.");
        }

        if (type == RuleType.Level)
        {
            var tolerance = DefaultLevelTolerance;
            if (item.TryGetProperty("tolerance", out var t))
            {
                if (t.ValueKind != JsonValueKind.Number || t.GetDouble() < 0)
                    throw new RulesException($"Rule \"{id}\": \"tolerance\" must be a number of millimetres, 0 or more.");
                tolerance = t.GetDouble();
            }

            var minStorey = LevelCheck.DefaultMinStoreyHeight;
            if (item.TryGetProperty("minStoreyHeight", out var h))
            {
                if (h.ValueKind != JsonValueKind.Number || h.GetDouble() < 0)
                    throw new RulesException($"Rule \"{id}\": \"minStoreyHeight\" must be a number of millimetres, 0 or more.");
                minStorey = h.GetDouble();
            }
            var ignore = new List<string>();
            if (item.TryGetProperty("ignoreLevels", out var ig))
            {
                if (ig.ValueKind != JsonValueKind.Array
                    || ig.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(x.GetString())))
                    throw new RulesException($"Rule \"{id}\": \"ignoreLevels\" must be a list of words, e.g. [\"Parapet\"].");
                ignore.AddRange(ig.EnumerateArray().Select(x => x.GetString()!.Trim()));
            }
            return new Rule(id, title, category, type, "", null, "mm", tolerance, minStorey, ignore);
        }

        var property = Text("property");
        double? min = null;
        string? unit = null;
        if (type == RuleType.Minimum)
        {
            if (!item.TryGetProperty("min", out var m) || m.ValueKind != JsonValueKind.Number)
                throw new RulesException($"Rule \"{id}\": a minimum rule needs a \"min\" number.");
            min = m.GetDouble();

            unit = item.TryGetProperty("unit", out var u) && u.ValueKind == JsonValueKind.String
                ? u.GetString()
                : "mm";
            if (!string.Equals(unit, "mm", StringComparison.OrdinalIgnoreCase))
                throw new RulesException($"Rule \"{id}\": only \"mm\" is supported as a unit for now.");
        }

        return new Rule(id, title, category, type, property, min, unit);
    }
}
