using ModelChecker.Core;

namespace ModelChecker.Core.Tests;

/// <summary>
/// Made-up buildings with planted level errors. Each case gives the element's bottom and top (mm).
/// </summary>
public class LevelCheckTests
{
    /// <summary>Simple building: L1 = 0, L2 = 4.2 m, L3 = 8.4 m, plus "T.O. Parapet" at 9.5 m (not a storey).</summary>
    private static readonly IReadOnlyList<LevelInfo> Simple = new[]
    {
        new LevelInfo("L1", 0),
        new LevelInfo("L2", 4200),
        new LevelInfo("L3", 8400),
        new LevelInfo("T.O. Parapet", 9500, IsStorey: false),
    };

    /// <summary>
    /// Like Snowdon Towers: a mezzanine M1 0.76 m under L2 and a "Hardscape" level 0.38 m above L3,
    /// both ticked as building storeys.
    /// </summary>
    private static readonly IReadOnlyList<LevelInfo> Tricky = new[]
    {
        new LevelInfo("L1", 0),
        new LevelInfo("M1", 3440),
        new LevelInfo("L2", 4200),
        new LevelInfo("L3", 8400),
        new LevelInfo("Hardscape", 8780),
    };

    private static readonly Rule Rule = new("walls-right-level", "Walls are on the right level", "Walls",
        RuleType.Level, "", null, "mm", Tolerance: 300, MinStoreyHeight: 1500);

    private static (Status Status, string Message) Check(string? level, double? bottom, double? top, IReadOnlyList<LevelInfo>? levels = null) =>
        LevelCheck.Evaluate(Rule,
            new ElementFacts(1, "Walls", "Wall", level, new Dictionary<string, object?>(), bottom, top),
            levels ?? Simple);

    // ---------- pass ----------

    [Theory]
    [InlineData("L1", 0, 4200)]         // a normal storey-high wall
    [InlineData("L2", 4200, 8400)]
    [InlineData("L2", 3440, 8400)]      // dropped 0.76 m through the floor structure (the Snowdon party wall)
    [InlineData("L2", 4000, 6300)]      // 200 mm below its level: within the tolerance
    [InlineData("L1", 0, 8400)]         // a two-storey wall assigned to its bottom storey
    [InlineData("L1", 3950, 4200)]      // a bulkhead high up in its storey
    [InlineData("L1", -1500, 3000)]     // a basement wall below the lowest level
    [InlineData("T.O. Parapet", 9500, 10500)] // on a reference level
    [InlineData("T.O. Parapet", 8800, 9500)]  // reference level belongs to L3, wall is in L3
    public void Elements_in_their_storey_pass(string level, double bottom, double top) =>
        Assert.Equal(Status.Pass, Check(level, bottom, top).Status);

    [Fact]
    public void Close_levels_are_merged_so_tricky_models_pass()
    {
        Assert.Equal(Status.Pass, Check("L2", 3440, 8400, Tricky).Status);   // dropped wall, M1 merged with L2
        Assert.Equal(Status.Pass, Check("L3", 8780, 10880, Tricky).Status);  // roof door on the hardscape, sill 380
        Assert.Equal(Status.Pass, Check("M1", 3440, 6000, Tricky).Status);
    }

    [Fact]
    public void A_real_mezzanine_stays_its_own_storey()
    {
        var levels = new[] { new LevelInfo("L1", 0), new LevelInfo("M1", 2700), new LevelInfo("L2", 4200) };
        Assert.Equal(Status.Pass, Check("M1", 2700, 4200, levels).Status);
        Assert.Equal(Status.Fail, Check("L1", 2800, 4100, levels).Status); // entirely on the mezzanine
    }

    // ---------- hanging from its own level ----------

    [Fact]
    public void A_soffit_hanging_from_its_level_passes()
    {
        var (status, message) = Check("L2", 3650, 4200); // 0.55 m beam wrap under L2
        Assert.Equal(Status.Pass, status);
        Assert.Contains("Hangs", message);
    }

    [Fact]
    public void A_full_storey_wall_hanging_from_the_level_above_still_fails()
    {
        var (status, message) = Check("L2", 0, 4200); // a whole L1 wall assigned to L2
        Assert.Equal(Status.Fail, status);
        Assert.Contains("it starts on L1", message);
    }

    [Fact]
    public void A_soffit_under_a_level_merged_into_a_storey_is_compared_with_the_storey_below()
    {
        // In Tricky, L2 is merged into "M1 / L2"; the storey below L2 is L1 (4.2 m), not the 0.76 m sliver.
        var (status, message) = Check("L2", 2200, 4200, Tricky);
        Assert.Equal(Status.Pass, status);
        Assert.Contains("Hangs 2 m down from L2", message);
    }

    [Fact]
    public void With_tolerance_0_float_noise_still_counts_as_on_the_level()
    {
        var exact = Rule with { Tolerance = 0 };
        var soffit = new ElementFacts(1, "Walls", "W", "L2", new Dictionary<string, object?>(), 3650, 4199.999999999);
        Assert.Equal(Status.Pass, LevelCheck.Evaluate(exact, soffit, Simple).Item1);

        var flat = new ElementFacts(2, "Floors", "F", "L2", new Dictionary<string, object?>(), 4199.999999999, 4199.999999999);
        Assert.Equal(Status.Pass, LevelCheck.Evaluate(exact, flat, Simple).Item1);
    }

    [Fact]
    public void Hanging_only_counts_when_the_top_is_at_its_own_level()
    {
        Assert.Equal(Status.Fail, Check("L3", 3650, 4200).Status); // top at L2, but assigned to L3
    }

    [Fact]
    public void An_element_on_a_slab_level_just_below_its_floor_passes()
    {
        var levels = new[] { new LevelInfo("L1", 0), new LevelInfo("L2 slab", 4050, IsStorey: false), new LevelInfo("L2", 4200) };
        Assert.Equal(Status.Pass, Check("L2 slab", 4550, 7000, levels).Status); // raised 0.5 m above the slab level, still in L2
    }

    // ---------- ignored levels ----------

    [Fact]
    public void Ignored_levels_are_not_floors()
    {
        var levels = new[]
        {
            new LevelInfo("L5", 13868), new LevelInfo("Block 43 - Parapet", 15596),
            new LevelInfo("R1", 16053), new LevelInfo("R2", 17932),
        };
        var ignoring = Rule with { IgnoreLevels = new[] { "parapet" } };
        var bulkhead = new ElementFacts(1, "Walls", "W", "L5", new Dictionary<string, object?>(), 16002, 16307);

        // Without the setting the parapet level starts a false storey and the bulkhead looks misplaced.
        Assert.NotEqual(Status.Pass, LevelCheck.Evaluate(Rule, bulkhead, levels).Item1);
        Assert.Equal(new[] { "L5", "R1", "R2" }, LevelCheck.BuildStoreys(LevelCheck.ApplyIgnore(levels, ignoring.IgnoreLevels)).Select(s => s.Name));

        var wallOnR1 = new ElementFacts(2, "Walls", "W", "R1", new Dictionary<string, object?>(), 16053, 17900);
        Assert.Equal(Status.Pass, LevelCheck.Evaluate(ignoring, wallOnR1, levels).Item1);
    }

    [Fact]
    public void Ignored_levels_stay_ignored_when_no_level_is_marked_as_a_storey()
    {
        var levels = new[]
        {
            new LevelInfo("L5", 13868, false), new LevelInfo("Block 43 - Parapet", 15596, false),
            new LevelInfo("R1", 16053, false), new LevelInfo("R2", 17932, false),
        };
        var ignoring = Rule with { IgnoreLevels = new[] { "parapet" } };
        Assert.Equal(new[] { "L5", "R1", "R2" }, LevelCheck.BuildStoreys(LevelCheck.ApplyIgnore(levels, ignoring.IgnoreLevels)).Select(s => s.Name));

        // A wall in the top of L5, standing on the parapet level: only a storey if the parapet counted.
        var wall = new ElementFacts(1, "Walls", "W", "L5", new Dictionary<string, object?>(), 15600, 16000);
        Assert.Equal(Status.Fail, LevelCheck.Evaluate(Rule, wall, levels).Item1);
        Assert.Equal(Status.Pass, LevelCheck.Evaluate(ignoring, wall, levels).Item1);
    }

    [Fact]
    public void When_every_level_is_ignored_the_rule_cannot_check()
    {
        var ignoringAll = Rule with { IgnoreLevels = new[] { "L" } };
        var (status, message) = LevelCheck.Evaluate(ignoringAll,
            new ElementFacts(1, "Walls", "W", "L1", new Dictionary<string, object?>(), 0, 4200), Simple.Take(3).ToList());
        Assert.Equal(Status.CannotCheck, status);
        Assert.Contains("ignoreLevels", message);
    }

    [Fact]
    public void Ignore_levels_must_be_a_list_of_words()
    {
        var rules = RuleSet.Load("""{ "rules": [ { "id": "a", "title": "A", "category": "Walls", "type": "level", "ignoreLevels": ["Parapet", "T.O."] } ] }""");
        Assert.Equal(new[] { "Parapet", "T.O." }, rules.Rules[0].IgnoreLevels);
        Assert.Throws<RulesException>(() => RuleSet.Load(
            """{ "rules": [ { "id": "a", "title": "A", "category": "Walls", "type": "level", "ignoreLevels": "Parapet" } ] }"""));
    }

    // ---------- check (warning) ----------

    [Fact]
    public void Two_storey_wall_assigned_to_its_upper_storey_is_a_warning()
    {
        var (status, message) = Check("L2", 0, 8400);
        Assert.Equal(Status.Warning, status);
        Assert.Contains("starts on L1", message);
    }

    [Fact]
    public void Wall_mostly_below_its_level_is_a_warning()
    {
        Assert.Equal(Status.Warning, Check("L2", 2000, 5000).Status); // 2.2 m below L2, only 0.8 m on L2
    }

    // ---------- fail ----------

    [Theory]
    [InlineData("L2", 0, 4204)]    // a full L1 wall whose top pokes 4 mm into L2
    [InlineData("L1", 4199, 8400)] // a full L2 wall that pokes 1 mm down into L1
    [InlineData("L2", 0, 4450)]    // 250 mm into L2: still within the 300 mm tolerance
    public void A_few_millimetres_into_the_assigned_storey_still_fails(string level, double bottom, double top)
    {
        var (status, message) = Check(level, bottom, top);
        Assert.Equal(Status.Fail, status);
        Assert.Contains($"of it is on {level}", message);
        Assert.DoesNotContain(" 0 m", message);
    }

    [Fact]
    public void Small_lengths_are_shown_in_millimetres()
    {
        var (_, message) = Check("L2", 0, 4204);
        Assert.Contains("only 4 mm of it is on L2", message);
    }

    [Fact]
    public void Wall_assigned_to_L1_but_standing_on_L2_fails()
    {
        var (status, message) = Check("L1", 4200, 8400);
        Assert.Equal(Status.Fail, status);
        Assert.Contains("no part of it is on L1: it starts on L2", message);
        Assert.Contains("4.2 m above L1", message);
    }

    [Fact]
    public void Wall_assigned_to_L3_but_standing_on_L2_fails()
    {
        var (status, message) = Check("L3", 4200, 8400);
        Assert.Equal(Status.Fail, status);
        Assert.Contains("below L3", message);
    }

    [Fact]
    public void A_flat_element_on_the_wrong_storey_fails()
    {
        Assert.Equal(Status.Fail, Check("L1", 4500, 4500).Status);
    }

    // ---------- cannot check ----------

    [Fact]
    public void Missing_information_cannot_be_checked()
    {
        Assert.Equal(Status.CannotCheck, Check(null, 0, 3000).Status);
        Assert.Equal(Status.CannotCheck, Check("L1", null, 3000).Status);
        Assert.Equal(Status.CannotCheck, Check("L1", 0, null).Status);
        Assert.Equal(Status.CannotCheck, Check("L1", 3000, 1000).Status);  // top below bottom
        Assert.Equal(Status.CannotCheck, Check("Roof", 0, 3000).Status);   // unknown level
        Assert.Equal(Status.CannotCheck, Check("L1", 0, 3000, Array.Empty<LevelInfo>()).Status);
    }

    // ---------- storeys ----------

    [Fact]
    public void Storeys_merge_levels_closer_than_the_minimum_height()
    {
        var storeys = LevelCheck.BuildStoreys(Tricky, 1500);
        Assert.Equal(new[] { "L1", "M1 / L2", "L3 / Hardscape" }, storeys.Select(s => s.Name));
    }

    [Fact]
    public void A_model_without_storey_flags_uses_all_levels()
    {
        var levels = new[] { new LevelInfo("A", 0, false), new LevelInfo("B", 3000, false) };
        Assert.Equal(2, LevelCheck.BuildStoreys(levels).Count);
        Assert.Equal(Status.Fail, Check("A", 3000, 6000, levels).Status);
    }

    // ---------- through the checker ----------

    [Fact]
    public void Level_rules_run_through_the_checker_and_skip_parts_of_stacked_walls()
    {
        var rules = RuleSet.Load("""
            { "rules": [ { "id": "lvl", "title": "Right level", "category": "Walls", "type": "level" } ] }
            """);
        var none = new Dictionary<string, object?>();
        var results = Checker.Run(rules, new[]
        {
            new ElementFacts(1, "Walls", "W1", "L1", none, 0, 4200),
            new ElementFacts(2, "Walls", "W2", "L1", none, 4200, 8400),
            new ElementFacts(3, "Walls", "Stacked part", "L1", none, 4200, 8400, IsPartOfLargerElement: true),
        }, Simple);

        Assert.Equal(Status.Pass, results.Single(r => r.ElementId == 1).Status);
        Assert.Equal(Status.Fail, results.Single(r => r.ElementId == 2).Status);
        Assert.DoesNotContain(results, r => r.ElementId == 3);
    }

    [Fact]
    public void Level_rule_settings_default_and_validate()
    {
        var rules = RuleSet.Load("""{ "rules": [ { "id": "a", "title": "A", "category": "Walls", "type": "level" } ] }""");
        Assert.Equal(RuleSet.DefaultLevelTolerance, rules.Rules[0].Tolerance);
        Assert.Equal(LevelCheck.DefaultMinStoreyHeight, rules.Rules[0].MinStoreyHeight);

        Assert.Throws<RulesException>(() => RuleSet.Load(
            """{ "rules": [ { "id": "a", "title": "A", "category": "Walls", "type": "level", "tolerance": -5 } ] }"""));
        Assert.Throws<RulesException>(() => RuleSet.Load(
            """{ "rules": [ { "id": "a", "title": "A", "category": "Walls", "type": "level", "minStoreyHeight": "tall" } ] }"""));
    }
}
