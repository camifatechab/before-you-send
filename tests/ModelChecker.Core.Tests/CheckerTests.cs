using ModelChecker.Core;

namespace ModelChecker.Core.Tests;

/// <summary>
/// Small made-up elements with planted errors, so every rule has a known right answer.
/// </summary>
public class CheckerTests
{
    private static readonly RuleSet Rules = RuleSet.LoadFile(Path.Combine(AppContext.BaseDirectory, "rules.json"));

    private static ElementFacts Element(long id, string category, params (string Key, object? Value)[] values) =>
        new(id, category, $"{category} {id}", "Level 1", values.ToDictionary(v => v.Key, v => v.Value));

    private static Status StatusOf(IEnumerable<CheckResult> results, string ruleId, long elementId) =>
        results.Single(r => r.RuleId == ruleId && r.ElementId == elementId).Status;

    [Fact]
    public void Wall_with_a_fire_rating_passes_and_without_one_fails()
    {
        var results = Checker.Run(Rules, new[]
        {
            Element(1, "Walls", ("Fire Rating", "60 min")),
            Element(2, "Walls", ("Fire Rating", "")),
            Element(3, "Walls", ("Fire Rating", null)),
            Element(4, "Walls", ("Fire Rating", "   ")),
        });

        Assert.Equal(Status.Pass, StatusOf(results, "wall-fire-rating", 1));
        Assert.Equal(Status.Fail, StatusOf(results, "wall-fire-rating", 2));
        Assert.Equal(Status.Fail, StatusOf(results, "wall-fire-rating", 3));
        Assert.Equal(Status.Fail, StatusOf(results, "wall-fire-rating", 4));
    }

    [Fact]
    public void Element_without_the_property_cannot_be_checked()
    {
        var results = Checker.Run(Rules, new[] { Element(5, "Walls") });
        Assert.Equal(Status.CannotCheck, StatusOf(results, "wall-fire-rating", 5));
    }

    [Theory]
    [InlineData(1000.0, Status.Pass)]
    [InlineData(900.0, Status.Pass)]          // exactly the minimum is allowed
    [InlineData(899.99999, Status.Pass)]      // tiny rounding error from feet to mm
    [InlineData(899.9, Status.Fail)]
    [InlineData(800.0, Status.Fail)]
    public void Door_width_is_compared_with_the_minimum(double width, Status expected)
    {
        var results = Checker.Run(Rules, new[] { Element(10, "Doors", ("Width", width)) });
        Assert.Equal(expected, StatusOf(results, "door-min-width", 10));
    }

    [Fact]
    public void Door_width_that_is_text_cannot_be_checked()
    {
        var results = Checker.Run(Rules, new[] { Element(11, "Doors", ("Width", "wide")) });
        Assert.Equal(Status.CannotCheck, StatusOf(results, "door-min-width", 11));
    }

    [Fact]
    public void Rooms_need_both_a_name_and_a_number()
    {
        var results = Checker.Run(Rules, new[]
        {
            Element(20, "Rooms", ("Name", "Office"), ("Number", "101")),
            Element(21, "Rooms", ("Name", "Office"), ("Number", "")),
            Element(22, "Rooms", ("Name", null), ("Number", "103")),
        });

        Assert.Equal(Status.Pass, StatusOf(results, "room-name", 20));
        Assert.Equal(Status.Pass, StatusOf(results, "room-number", 20));
        Assert.Equal(Status.Fail, StatusOf(results, "room-number", 21));
        Assert.Equal(Status.Fail, StatusOf(results, "room-name", 22));
    }

    [Fact]
    public void Rules_only_apply_to_their_own_category()
    {
        var results = Checker.Run(Rules, new[] { Element(30, "walls", ("Width", 500.0)) });

        // "walls" in lower case still matches the Walls rule, but the door rule never sees a wall.
        Assert.Contains(results, r => r.RuleId == "wall-fire-rating" && r.ElementId == 30);
        Assert.DoesNotContain(results, r => r.RuleId == "door-min-width");
    }

    [Fact]
    public void Summary_counts_each_status_per_rule()
    {
        var results = Checker.Run(Rules, new[]
        {
            Element(1, "Walls", ("Fire Rating", "60 min")),
            Element(2, "Walls", ("Fire Rating", "")),
            Element(3, "Walls"),
        });

        var walls = Checker.Summarise(Rules, results).Single(s => s.Rule.Id == "wall-fire-rating");
        Assert.Equal((1, 1, 1, 3), (walls.Pass, walls.Fail, walls.CannotCheck, walls.Total));
    }
}
