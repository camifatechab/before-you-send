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
/// <param name="TitleEs">The title in Spanish ("titleEs" in rules.json), shown when Revit runs in Spanish.</param>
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
    IReadOnlyList<string>? IgnoreLevels = null,
    string? TitleEs = null)
{
    /// <summary>The title in the add-in's language (falls back to <see cref="Title"/>).</summary>
    public string DisplayTitle => Texts.RuleTitle(this);
}

/// <summary>Thrown when rules.json cannot be used. The message is written for the user.</summary>
public sealed class RulesException(string message) : Exception(message);

/// <summary>The list of rules, read from rules.json.</summary>
public sealed class RuleSet
{
    /// <summary>Used when a level rule gives no tolerance: floors and walls often start a little below their level.</summary>
    public const double DefaultLevelTolerance = 300;

    /// <summary>
    /// Fields every rule may have. "titleEs" is the title in Spanish (optional); "note" is free text
    /// for the person editing the file.
    /// </summary>
    private static readonly string[] CommonFields = { "id", "title", "titleEs", "category", "type", "note" };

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
            throw new RulesException(Texts.RulesFileNotFound(path));
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new RulesException(Texts.RulesFileLocked(ex.Message));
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
            throw new RulesException(Texts.NotJson(ex.LineNumber is long n ? n + 1 : null));
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("rules", out var list)
                || list.ValueKind != JsonValueKind.Array)
                throw new RulesException(Texts.NoRulesList);

            var rules = new List<Rule>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var index = 0;
            foreach (var item in list.EnumerateArray())
            {
                index++;
                var rule = ReadRule(item, index);
                if (!ids.Add(rule.Id))
                    throw new RulesException(Texts.IdUsedTwice(index, rule.Id));
                rules.Add(rule);
            }

            if (rules.Count == 0)
                throw new RulesException(Texts.NoRules);
            return new RuleSet(rules);
        }
    }

    private static Rule ReadRule(JsonElement item, int index)
    {
        if (item.ValueKind != JsonValueKind.Object)
            throw new RulesException(Texts.RuleNotObject(index));

        // A wrongly capitalised field (e.g. "ignorelevels") would otherwise be skipped without a word.
        var known = CommonFields.Concat(TypeFields.Values.SelectMany(f => f)).Distinct().ToList();
        foreach (var field in item.EnumerateObject().Select(p => p.Name))
        {
            var match = known.FirstOrDefault(k => string.Equals(k, field, StringComparison.OrdinalIgnoreCase));
            if (match != null && match != field)
                throw new RulesException(Texts.WrongCase(index, field, match));
        }

        string Text(string name)
        {
            if (!item.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(v.GetString()))
                throw new RulesException(Texts.NeedsText(index, name));
            return v.GetString()!.Trim();
        }

        var id = Text("id");
        var title = Text("title");
        var category = Text("category");
        var typeText = Text("type");

        string? titleEs = null;
        if (item.TryGetProperty("titleEs", out var es))
        {
            if (es.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(es.GetString()))
                throw new RulesException(Texts.TitleEsNotText(id));
            titleEs = es.GetString()!.Trim();
        }

        var type = typeText.ToLowerInvariant() switch
        {
            "required" => RuleType.Required,
            "minimum" => RuleType.Minimum,
            "level" => RuleType.Level,
            _ => throw new RulesException(Texts.UnknownType(id, typeText)),
        };

        // A misspelled field (e.g. "tolerence") would silently fall back to the default value.
        var allowed = CommonFields.Concat(TypeFields[type]).ToList();
        foreach (var field in item.EnumerateObject().Select(p => p.Name))
        {
            if (!allowed.Contains(field))
                throw new RulesException(Texts.UnknownField(id, field, typeText.ToLowerInvariant(), string.Join(", ", allowed)));
        }

        if (type == RuleType.Level)
        {
            var tolerance = DefaultLevelTolerance;
            if (item.TryGetProperty("tolerance", out var t))
            {
                if (t.ValueKind != JsonValueKind.Number || t.GetDouble() < 0)
                    throw new RulesException(Texts.NotMillimetres(id, "tolerance"));
                tolerance = t.GetDouble();
            }

            var minStorey = LevelCheck.DefaultMinStoreyHeight;
            if (item.TryGetProperty("minStoreyHeight", out var h))
            {
                if (h.ValueKind != JsonValueKind.Number || h.GetDouble() < 0)
                    throw new RulesException(Texts.NotMillimetres(id, "minStoreyHeight"));
                minStorey = h.GetDouble();
            }
            var ignore = new List<string>();
            if (item.TryGetProperty("ignoreLevels", out var ig))
            {
                if (ig.ValueKind != JsonValueKind.Array
                    || ig.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(x.GetString())))
                    throw new RulesException(Texts.NotWordList(id));
                ignore.AddRange(ig.EnumerateArray().Select(x => x.GetString()!.Trim()));
            }
            return new Rule(id, title, category, type, "", null, "mm", tolerance, minStorey, ignore, titleEs);
        }

        var property = Text("property");
        double? min = null;
        string? unit = null;
        if (type == RuleType.Minimum)
        {
            if (!item.TryGetProperty("min", out var m) || m.ValueKind != JsonValueKind.Number)
                throw new RulesException(Texts.NeedsMin(id));
            min = m.GetDouble();

            unit = item.TryGetProperty("unit", out var u) && u.ValueKind == JsonValueKind.String
                ? u.GetString()
                : "mm";
            if (!string.Equals(unit, "mm", StringComparison.OrdinalIgnoreCase))
                throw new RulesException(Texts.OnlyMillimetres(id));
        }

        return new Rule(id, title, category, type, property, min, unit, TitleEs: titleEs);
    }
}
