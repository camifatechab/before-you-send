namespace ModelChecker.Core;

public enum Status
{
    Pass,

    /// <summary>Not clearly wrong, but worth a look (shown as "to review").</summary>
    Warning,

    Fail,

    /// <summary>The element does not carry the information the rule needs.</summary>
    CannotCheck,
}

public sealed record CheckResult(
    string RuleId,
    string RuleTitle,
    long ElementId,
    string Category,
    string ElementName,
    string? Level,
    Status Status,
    string Message);

public sealed record RuleSummary(Rule Rule, int Pass, int Warning, int Fail, int CannotCheck)
{
    public int Total => Pass + Warning + Fail + CannotCheck;
}

/// <summary>Runs every rule on every element of the rule's category.</summary>
public static class Checker
{
    public static IReadOnlyList<CheckResult> Run(
        RuleSet rules,
        IEnumerable<ElementFacts> elements,
        IReadOnlyList<LevelInfo>? levels = null)
    {
        var all = elements.ToList();
        var levelList = levels ?? Array.Empty<LevelInfo>();
        var results = new List<CheckResult>();
        foreach (var rule in rules.Rules)
        {
            foreach (var e in all.Where(e => string.Equals(e.Category, rule.Category, StringComparison.OrdinalIgnoreCase)))
            {
                if (rule.Type == RuleType.Level && e.IsPartOfLargerElement)
                    continue;

                var (status, message) = rule.Type == RuleType.Level
                    ? LevelCheck.Evaluate(rule, e, levelList)
                    : Evaluate(rule, e);
                results.Add(new CheckResult(rule.Id, rule.DisplayTitle, e.Id, e.Category, e.Name, e.Level, status, message));
            }
        }
        return results;
    }

    public static IReadOnlyList<RuleSummary> Summarise(RuleSet rules, IEnumerable<CheckResult> results)
    {
        var list = results.ToList();
        return rules.Rules.Select(r =>
        {
            var mine = list.Where(x => x.RuleId == r.Id).ToList();
            return new RuleSummary(r,
                mine.Count(x => x.Status == Status.Pass),
                mine.Count(x => x.Status == Status.Warning),
                mine.Count(x => x.Status == Status.Fail),
                mine.Count(x => x.Status == Status.CannotCheck));
        }).ToList();
    }

    public static (Status, string) Evaluate(Rule rule, ElementFacts e)
    {
        if (!e.Values.TryGetValue(rule.Property, out var value))
            return (Status.CannotCheck, Texts.NoSuchProperty(rule.Property));

        return rule.Type switch
        {
            RuleType.Required => IsEmpty(value)
                ? (Status.Fail, Texts.PropertyEmpty(rule.Property))
                : (Status.Pass, Texts.PropertyValue(rule.Property, Show(value))),
            RuleType.Minimum => CheckMinimum(rule, value),
            _ => (Status.CannotCheck, Texts.UnknownRuleType),
        };
    }

    private static (Status, string) CheckMinimum(Rule rule, object? value)
    {
        if (value is not double number || double.IsNaN(number))
            return (Status.CannotCheck, Texts.NoNumber(rule.Property));

        // Rounded to 0.1 mm, so a door stored as 899.99999 mm (a units round-trip) still counts as 900.
        var rounded = Math.Round(number, 1);
        var min = rule.Min!.Value;
        return rounded >= min
            ? (Status.Pass, Texts.AtLeastMinimum(rounded, rule.Unit, min))
            : (Status.Fail, Texts.BelowMinimum(rounded, rule.Unit, min));
    }

    private static bool IsEmpty(object? value) =>
        value is null || (value is string s && string.IsNullOrWhiteSpace(s));

    private static string Show(object? value) => value switch
    {
        double d => Texts.Number(d),
        null => Texts.EmptyValue,
        _ => value.ToString() ?? "",
    };
}
