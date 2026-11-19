using ModelChecker.Core;

namespace ModelChecker.Core.Tests;

/// <summary>
/// A made-up three-storey building with planted level errors.
/// L1 = 0, L2 = 4.2 m, L3 = 8.4 m, plus a reference level "T.O. Parapet" at 9.5 m that is not a storey.
/// </summary>
public class LevelCheckTests
{
    private static readonly IReadOnlyList<LevelInfo> Levels = new[]
    {
        new LevelInfo("L1", 0),
        new LevelInfo("L2", 4200),
        new LevelInfo("L3", 8400),
        new LevelInfo("T.O. Parapet", 9500, IsStorey: false),
    };

    private static readonly Rule Rule = new("walls-right-level", "Walls are on the right level", "Walls",
        RuleType.Level, "", null, "mm", Tolerance: 300);

    private static (Status Status, string Message) Check(string? level, double? baseZ, IReadOnlyList<LevelInfo>? levels = null) =>
        LevelCheck.Evaluate(Rule, new ElementFacts(1, "Walls", "Wall", level, new Dictionary<string, object?>(), baseZ), levels ?? Levels);

    [Theory]
    [InlineData("L1", 0)]          // exactly on its level
    [InlineData("L1", 1000)]       // a raised wall still inside the L1 storey
    [InlineData("L2", 4200)]
    [InlineData("L2", 4000)]       // 200 mm below L2: within the 300 mm tolerance
    [InlineData("L3", 8400)]
    [InlineData("L1", -1500)]      // below the lowest level (e.g. a basement wall) counts as L1
    public void Elements_on_their_storey_pass(string level, double baseZ) =>
        Assert.Equal(Status.Pass, Check(level, baseZ).Status);

    [Fact]
    public void Wall_assigned_to_L1_but_raised_onto_L2_fails()
    {
        var (status, message) = Check("L1", 4200);
        Assert.Equal(Status.Fail, status);
        Assert.Contains("Assigned to L1", message);
        Assert.Contains("4.2 m above", message);
        Assert.Contains("on L2", message);
    }

    [Fact]
    public void Wall_assigned_to_L3_but_dropped_to_L2_fails()
    {
        var (status, message) = Check("L3", 4200);
        Assert.Equal(Status.Fail, status);
        Assert.Contains("below", message);
        Assert.Contains("on L2", message);
    }

    [Fact]
    public void More_than_the_tolerance_below_a_level_counts_as_the_storey_under_it()
    {
        Assert.Equal(Status.Fail, Check("L2", 3800).Status); // 400 mm below L2
    }

    [Fact]
    public void A_reference_level_belongs_to_the_storey_below_it()
    {
        Assert.Equal(Status.Pass, Check("T.O. Parapet", 9500).Status); // on its own level
        Assert.Equal(Status.Pass, Check("T.O. Parapet", 8800).Status); // still within L3
        Assert.Equal(Status.Fail, Check("T.O. Parapet", 4300).Status); // down on L2
    }

    [Fact]
    public void Missing_information_cannot_be_checked()
    {
        Assert.Equal(Status.CannotCheck, Check(null, 0).Status);
        Assert.Equal(Status.CannotCheck, Check("L1", null).Status);
        Assert.Equal(Status.CannotCheck, Check("Roof", 0).Status);
        Assert.Equal(Status.CannotCheck, Check("L1", 0, Array.Empty<LevelInfo>()).Status);
    }

    [Fact]
    public void A_model_without_storey_flags_uses_all_levels()
    {
        var levels = new[] { new LevelInfo("A", 0, false), new LevelInfo("B", 3000, false) };
        Assert.Equal(Status.Fail, Check("A", 3000, levels).Status);
        Assert.Equal(Status.Pass, Check("B", 3000, levels).Status);
    }

    [Fact]
    public void Level_rules_run_through_the_checker()
    {
        var rules = RuleSet.Load("""
            { "rules": [ { "id": "lvl", "title": "Right level", "category": "Walls", "type": "level", "tolerance": 300 } ] }
            """);
        var results = Checker.Run(rules, new[]
        {
            new ElementFacts(1, "Walls", "W1", "L1", new Dictionary<string, object?>(), 0),
            new ElementFacts(2, "Walls", "W2", "L1", new Dictionary<string, object?>(), 4200),
        }, Levels);

        Assert.Equal(Status.Pass, results.Single(r => r.ElementId == 1).Status);
        Assert.Equal(Status.Fail, results.Single(r => r.ElementId == 2).Status);
    }

    [Fact]
    public void Level_rule_tolerance_defaults_and_validates()
    {
        var rules = RuleSet.Load("""{ "rules": [ { "id": "a", "title": "A", "category": "Walls", "type": "level" } ] }""");
        Assert.Equal(RuleSet.DefaultLevelTolerance, rules.Rules[0].Tolerance);

        var ex = Assert.Throws<RulesException>(() => RuleSet.Load(
            """{ "rules": [ { "id": "a", "title": "A", "category": "Walls", "type": "level", "tolerance": -5 } ] }"""));
        Assert.Contains("tolerance", ex.Message);
    }
}
