using ModelChecker.Core;

namespace ModelChecker.Core.Tests;

public class RuleSetTests
{
    [Fact]
    public void The_shipped_rules_file_loads()
    {
        var rules = RuleSet.LoadFile(Path.Combine(AppContext.BaseDirectory, "rules.json"));

        Assert.Equal(6, rules.Rules.Count);
        var door = Assert.Single(rules.Rules, r => r.Id == "door-min-width");
        Assert.Equal(RuleType.Minimum, door.Type);
        Assert.Equal(900, door.Min);
    }

    [Fact]
    public void Broken_json_gives_a_clear_message()
    {
        var ex = Assert.Throws<RulesException>(() => RuleSet.Load("{ \"rules\": [ { \"id\": \"a\" "));
        Assert.Contains("not valid JSON", ex.Message);
    }

    [Fact]
    public void Missing_rules_list_is_reported()
    {
        var ex = Assert.Throws<RulesException>(() => RuleSet.Load("{ \"version\": 1 }"));
        Assert.Contains("\"rules\" list", ex.Message);
    }

    [Fact]
    public void Empty_rules_list_is_reported()
    {
        var ex = Assert.Throws<RulesException>(() => RuleSet.Load("{ \"rules\": [] }"));
        Assert.Contains("no rules", ex.Message);
    }

    [Fact]
    public void A_rule_without_a_property_is_reported()
    {
        const string json = """
            { "rules": [ { "id": "x", "title": "X", "category": "Walls", "type": "required" } ] }
            """;
        var ex = Assert.Throws<RulesException>(() => RuleSet.Load(json));
        Assert.Contains("\"property\"", ex.Message);
    }

    [Fact]
    public void An_unknown_rule_type_is_reported()
    {
        const string json = """
            { "rules": [ { "id": "x", "title": "X", "category": "Walls", "type": "maximum", "property": "Height" } ] }
            """;
        var ex = Assert.Throws<RulesException>(() => RuleSet.Load(json));
        Assert.Contains("unknown type", ex.Message);
    }

    [Fact]
    public void A_minimum_rule_needs_a_number()
    {
        const string json = """
            { "rules": [ { "id": "x", "title": "X", "category": "Doors", "type": "minimum", "property": "Width", "min": "900" } ] }
            """;
        var ex = Assert.Throws<RulesException>(() => RuleSet.Load(json));
        Assert.Contains("\"min\" number", ex.Message);
    }

    [Fact]
    public void Units_other_than_millimetres_are_refused()
    {
        const string json = """
            { "rules": [ { "id": "x", "title": "X", "category": "Doors", "type": "minimum", "property": "Width", "min": 3, "unit": "ft" } ] }
            """;
        var ex = Assert.Throws<RulesException>(() => RuleSet.Load(json));
        Assert.Contains("mm", ex.Message);
    }

    [Theory]
    [InlineData("level", "\"tolerence\": 50", "\"tolerence\"")]
    [InlineData("level", "\"minStoryHeight\": 1500", "\"minStoryHeight\"")]
    [InlineData("required\", \"property\": \"Name", "\"min\": 5", "\"min\"")]
    public void Unknown_fields_are_reported_with_the_allowed_names(string type, string extra, string field)
    {
        var json = $$"""{ "rules": [ { "id": "x", "title": "X", "category": "Walls", "type": "{{type}}", {{extra}} } ] }""";
        var ex = Assert.Throws<RulesException>(() => RuleSet.Load(json));
        Assert.Contains($"unknown field {field}", ex.Message);
        Assert.Contains("can only have:", ex.Message);
    }

    [Fact]
    public void A_wrongly_capitalised_field_suggests_the_right_name()
    {
        const string json = """
            { "rules": [ { "id": "x", "title": "X", "category": "Walls", "type": "level", "ignorelevels": ["Parapet"] } ] }
            """;
        var ex = Assert.Throws<RulesException>(() => RuleSet.Load(json));
        Assert.Contains("Did you mean \"ignoreLevels\"?", ex.Message);
    }

    [Fact]
    public void A_note_is_allowed_on_any_rule()
    {
        const string json = """
            { "rules": [ { "id": "x", "title": "X", "category": "Walls", "type": "required", "property": "Name", "note": "for testing" } ] }
            """;
        Assert.Single(RuleSet.Load(json).Rules);
    }

    [Theory]
    [InlineData("\"type\": \"required\", \"property\": \"Name\"")]
    [InlineData("\"type\": \"level\"")]
    public void A_Spanish_title_is_allowed_on_any_rule(string type)
    {
        var json = $$"""{ "rules": [ { "id": "x", "title": "X", "titleEs": " Equis ", "category": "Walls", {{type}} } ] }""";
        var rule = RuleSet.Load(json).Rules.Single();
        Assert.Equal("Equis", rule.TitleEs);
        Assert.Equal("X", rule.DisplayTitle); // English unless the add-in runs in Spanish
    }

    [Fact]
    public void An_empty_Spanish_title_is_refused()
    {
        const string json = """
            { "rules": [ { "id": "x", "title": "X", "titleEs": "", "category": "Walls", "type": "required", "property": "Name" } ] }
            """;
        var ex = Assert.Throws<RulesException>(() => RuleSet.Load(json));
        Assert.Contains("\"titleEs\"", ex.Message);
    }

    [Fact]
    public void Duplicate_ids_are_reported()
    {
        const string json = """
            { "rules": [
              { "id": "a", "title": "A", "category": "Walls", "type": "required", "property": "Fire Rating" },
              { "id": "A", "title": "B", "category": "Rooms", "type": "required", "property": "Name" }
            ] }
            """;
        var ex = Assert.Throws<RulesException>(() => RuleSet.Load(json));
        Assert.Contains("used twice", ex.Message);
    }

    [Fact]
    public void A_missing_file_is_reported()
    {
        var ex = Assert.Throws<RulesException>(() => RuleSet.LoadFile(Path.Combine(AppContext.BaseDirectory, "nope.json")));
        Assert.Contains("not found", ex.Message);
    }
}
