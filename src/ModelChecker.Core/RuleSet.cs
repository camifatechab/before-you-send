using System.Text.Json;

namespace ModelChecker.Core;

public enum RuleType
{
    /// <summary>The property must exist and must not be empty.</summary>
    Required,

    /// <summary>The property must be a number at least as large as <see cref="Rule.Min"/>.</summary>
    Minimum,
}

public sealed record Rule(
    string Id,
    string Title,
    string Category,
    RuleType Type,
    string Property,
    double? Min,
    string? Unit);

/// <summary>Thrown when rules.json cannot be used. The message is written for the user.</summary>
public sealed class RulesException(string message) : Exception(message);

/// <summary>The list of rules, read from rules.json.</summary>
public sealed class RuleSet
{
    public IReadOnlyList<Rule> Rules { get; }

    private RuleSet(IReadOnlyList<Rule> rules) => Rules = rules;

    public static RuleSet LoadFile(string path)
    {
        if (!File.Exists(path))
            throw new RulesException($"The rules file was not found: {path}");
        return Load(File.ReadAllText(path));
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
        var property = Text("property");
        var typeText = Text("type");

        var type = typeText.ToLowerInvariant() switch
        {
            "required" => RuleType.Required,
            "minimum" => RuleType.Minimum,
            _ => throw new RulesException(
                $"Rule \"{id}\": unknown type \"{typeText}\". Use \"required\" or \"minimum\"."),
        };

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
