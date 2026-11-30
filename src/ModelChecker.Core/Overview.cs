namespace ModelChecker.Core;

/// <summary>The sign in front of a rule's summary line.</summary>
public enum SummaryIcon
{
    /// <summary>✓ Nothing failed and nothing is to review.</summary>
    Ok,

    /// <summary>✗ A level or minimum rule has fails: something is built wrong.</summary>
    Problem,

    /// <summary>! A required rule has fails (information is missing), or a rule has only items to review.</summary>
    Attention,

    /// <summary>– Nothing was confirmed: no elements of this kind, or none could be checked.</summary>
    Neutral,
}

/// <summary>One rule's line in the summary at the top of the panel.</summary>
/// <param name="Text">"Walls are on the right level — 266 OK · 2 not checked" (without the sign).</param>
public sealed record SummaryLine(string RuleId, SummaryIcon Icon, string Text)
{
    public string Symbol => Icon switch
    {
        SummaryIcon.Ok => "✓",
        SummaryIcon.Problem => "✗",
        SummaryIcon.Attention => "!",
        _ => "–",
    };

    /// <summary>The sign and the text, for plain-text places such as the fallback dialog.</summary>
    public override string ToString() => Symbol + " " + Text;
}

/// <summary>The one-line verdict at the top. <see cref="IsAlarm"/> makes it red.</summary>
public sealed record Headline(string Text, bool IsAlarm);

/// <summary>
/// The short overview of a check: one line per rule (in rules.json order) and a calm headline that
/// leads with the core question, whether walls and doors are on the right level. Statuses, counts and
/// the report do not change; this only words them. No Revit here, so it is tested.
/// </summary>
public static class Overview
{
    /// <summary>One line per rule, in the order of <paramref name="summary"/> (rules.json order).</summary>
    public static IReadOnlyList<SummaryLine> Lines(IEnumerable<RuleSummary> summary) => summary.Select(Line).ToList();

    public static SummaryLine Line(RuleSummary s)
    {
        var type = s.Rule.Type;
        var parts = new List<string>();
        if (s.Fail > 0) parts.Add(Texts.SummaryCount(type, Status.Fail, s.Fail));
        if (s.Warning > 0) parts.Add(Texts.SummaryCount(type, Status.Warning, s.Warning));
        if (s.Pass > 0) parts.Add(Texts.SummaryCount(type, Status.Pass, s.Pass));
        if (s.CannotCheck > 0) parts.Add(Texts.SummaryCount(type, Status.CannotCheck, s.CannotCheck));

        var text = parts.Count == 0
            ? Texts.SummaryNoElements(s.Rule.DisplayTitle)
            : Texts.SummaryLine(s.Rule.DisplayTitle, string.Join(" · ", parts));
        return new SummaryLine(s.Rule.Id, Icon(s), text);
    }

    public static SummaryIcon Icon(RuleSummary s)
    {
        if (s.Fail > 0)
            return s.Rule.Type == RuleType.Required ? SummaryIcon.Attention : SummaryIcon.Problem;
        if (s.Warning > 0)
            return SummaryIcon.Attention;
        return s.Pass > 0 ? SummaryIcon.Ok : SummaryIcon.Neutral;
    }

    /// <summary>
    /// The verdict. When level rules found elements, it leads with them ("No element is on the wrong
    /// level.", "3 elements are on the wrong level." or, when none could be checked, "Levels could not
    /// be checked; see the list.") and adds how many other rules need attention; it is red
    /// only when something is on the wrong level. Without level rules it counts failing elements as
    /// before, red when anything failed.
    /// </summary>
    public static Headline Headline(IReadOnlyList<RuleSummary> summary, IEnumerable<CheckResult> results, bool anyUnsupported = false)
    {
        var list = results.ToList();
        if (summary.Sum(s => s.Total) == 0)
            return new Headline(anyUnsupported ? Texts.NothingCheckedUnsupported : Texts.NothingChecked, false);

        var anyLevelElements = summary.Any(s => s.Rule.Type == RuleType.Level && s.Total > 0);
        // A level rule counts only when it checked something: "not checked" alone confirms nothing.
        var levelRules = summary.Where(s => s.Rule.Type == RuleType.Level && s.Total - s.CannotCheck > 0)
            .Select(s => s.Rule.Id).ToHashSet(StringComparer.Ordinal);
        if (!anyLevelElements)
            return HeadlineWithoutLevels(list);

        int Elements(Status status) => list.Where(r => levelRules.Contains(r.RuleId) && r.Status == status)
            .Select(r => r.ElementId).Distinct().Count();

        var others = Texts.OtherRules(summary.Count(s => s.Rule.Type != RuleType.Level && (s.Fail > 0 || s.Warning > 0)));
        if (levelRules.Count == 0)
            return new Headline(Texts.LevelsNotChecked + " " + others, false);
        var wrong = Elements(Status.Fail);
        if (wrong > 0)
            return new Headline(Texts.OnWrongLevel(wrong) + " " + others, true);
        var toReview = Elements(Status.Warning);
        return new Headline((toReview > 0 ? Texts.LevelsToReview(toReview) : Texts.LevelsOk) + " " + others, false);
    }

    /// <summary>The headline when no level rule checked anything. "No problems found" only when everything passed.</summary>
    private static Headline HeadlineWithoutLevels(IReadOnlyList<CheckResult> results)
    {
        int Elements(Status status) => results.Where(r => r.Status == status).Select(r => r.ElementId).Distinct().Count();
        var failing = Elements(Status.Fail);
        if (failing > 0)
            return new Headline(Texts.Failing(failing), true);
        var toReview = Elements(Status.Warning);
        var unread = Elements(Status.CannotCheck);
        return new Headline(toReview > 0 || unread > 0 ? Texts.NoFails(toReview, unread) : Texts.NoProblems, false);
    }
}
