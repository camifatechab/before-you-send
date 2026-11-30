using ModelChecker.Core;

namespace ModelChecker.Core.Tests;

public class ResultListTests
{
    /// <summary>Rule "z" comes first in these results (as in rules.json), although its title sorts last.</summary>
    private static CheckResult R(long id, Status s, string rule = "z", string name = "Wall") =>
        new(rule, "Title " + rule, id, "Walls", name, "L1", s, "msg");

    private static readonly CheckResult[] Mixed =
    {
        R(1, Status.Pass), R(2, Status.CannotCheck), R(3, Status.Fail, "a"),
        R(4, Status.Warning), R(5, Status.Fail, "z", "Zeta"), R(6, Status.Fail, "z", "Alpha"),
    };

    [Fact]
    public void Rows_are_sorted_worst_first_then_in_rules_json_order_then_by_name()
    {
        var all = new HashSet<Status>(Enum.GetValues<Status>());
        var ids = ResultList.Rows(Mixed, all).Select(r => r.ElementId).ToArray();
        Assert.Equal(new long[] { 6, 5, 3, 4, 2, 1 }, ids);
    }

    [Fact]
    public void Only_the_chosen_statuses_are_shown()
    {
        var rows = ResultList.Rows(Mixed, new HashSet<Status> { Status.Fail, Status.Warning });
        Assert.Equal(4, rows.Count);
        Assert.DoesNotContain(rows, r => r.Status is Status.Pass or Status.CannotCheck);
    }

    [Fact]
    public void Nothing_chosen_shows_nothing()
    {
        Assert.Empty(ResultList.Rows(Mixed, new HashSet<Status>()));
    }

    [Fact]
    public void Counts_include_every_status_even_zero()
    {
        var counts = ResultList.Counts(new[] { R(1, Status.Fail), R(2, Status.Fail) });
        Assert.Equal(2, counts[Status.Fail]);
        Assert.Equal(0, counts[Status.Warning]);
        Assert.Equal(0, counts[Status.Pass]);
        Assert.Equal(0, counts[Status.CannotCheck]);
    }

    private static CheckResult InRule(long id, string ruleId, Status s) =>
        new(ruleId, "Title " + ruleId, id, "Walls", "Wall", "L1", s, "msg");

    [Fact]
    public void One_rule_can_be_shown_on_its_own()
    {
        var results = new[] { InRule(1, "level", Status.Fail), InRule(2, "fire", Status.Fail), InRule(3, "level", Status.Warning) };
        var all = new HashSet<Status>(Enum.GetValues<Status>());
        Assert.Equal(new long[] { 1, 3 }, ResultList.Rows(results, all, "level").Select(r => r.ElementId).ToArray());
        Assert.Equal(3, ResultList.Rows(results, all, null).Count);
    }

    private static Rule LevelRule => new("level", "Walls are on the right level", "Walls", RuleType.Level, "", null, null);

    [Fact]
    public void Rule_label_names_what_needs_attention_worst_first()
    {
        Assert.Equal("Walls are on the right level (26 fail · 31 to review)",
            ResultList.RuleLabel(new RuleSummary(LevelRule, 1070, 31, 26, 0)));
    }

    [Fact]
    public void Rule_label_says_all_pass_or_nothing_to_check()
    {
        Assert.Equal("Walls are on the right level (all pass)", ResultList.RuleLabel(new RuleSummary(LevelRule, 5, 0, 0, 0)));
        Assert.Equal("Walls are on the right level (nothing to check)", ResultList.RuleLabel(new RuleSummary(LevelRule, 0, 0, 0, 0)));
    }
}
