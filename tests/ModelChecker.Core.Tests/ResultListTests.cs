using ModelChecker.Core;

namespace ModelChecker.Core.Tests;

public class ResultListTests
{
    private static CheckResult R(long id, Status s, string rule = "Rule A", string name = "Wall") =>
        new("r", rule, id, "Walls", name, "L1", s, "msg");

    private static readonly CheckResult[] Mixed =
    {
        R(1, Status.Pass), R(2, Status.CannotCheck), R(3, Status.Fail, "Rule B"),
        R(4, Status.Warning), R(5, Status.Fail, "Rule A", "Zeta"), R(6, Status.Fail, "Rule A", "Alpha"),
    };

    [Fact]
    public void Rows_are_sorted_worst_first_then_by_rule_and_name()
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
}
