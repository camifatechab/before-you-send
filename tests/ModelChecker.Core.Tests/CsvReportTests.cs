using ModelChecker.Core;

namespace ModelChecker.Core.Tests;

public class CsvReportTests
{
    [Fact]
    public void Results_have_a_header_and_one_row_per_result_with_quoted_names()
    {
        var levels = new[] { new LevelInfo("L1", 0), new LevelInfo("L2", 4200) };
        var facts = new[]
        {
            new ElementFacts(7, "Doors", "36\" x 84\", Roof", "L2", new Dictionary<string, object?>(), 4580, 6713.6),
        };
        var results = new[]
        {
            new CheckResult("lvl", "Doors are on the right level", 7, "Doors", "36\" x 84\", Roof", "L2", Status.Warning, "a message"),
        };

        var lines = CsvReport.Results(results, facts, levels).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(2, lines.Length);
        Assert.StartsWith("Rule,Status,Message,Element id", lines[0]);
        Assert.Equal("Doors are on the right level,to review,a message,7,Doors,\"36\"\" x 84\"\", Roof\",L2,4200,4580,6713.6,380", lines[1]);
    }

    [Fact]
    public void Levels_list_shows_the_storey_each_level_was_grouped_into()
    {
        var levels = new[] { new LevelInfo("L1", 0), new LevelInfo("M1", 3440), new LevelInfo("L2", 4200), new LevelInfo("Ref", 5000, false) };
        var lines = CsvReport.Levels(levels).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("Level,Height (mm),Building story,Ignored by rule,Counted as storey", lines[0]);
        Assert.Equal("L2,4200,yes,,M1 / L2", lines[3]);
        Assert.Equal("Ref,5000,no,,M1 / L2", lines[4]);
    }

    [Fact]
    public void Levels_list_shows_which_levels_the_rule_ignored()
    {
        var levels = new[] { new LevelInfo("L5", 13868), new LevelInfo("Block 43 - Parapet", 15596), new LevelInfo("R1", 16053) };
        var lines = CsvReport.Levels(levels, 1500, new[] { "Parapet" }).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Block 43 - Parapet,15596,yes,yes,L5", lines[2]);
    }

    [Theory]
    [InlineData(Status.Pass, "pass")]
    [InlineData(Status.Warning, "to review")]
    [InlineData(Status.Fail, "fail")]
    [InlineData(Status.CannotCheck, "cannot check")]
    public void Status_words_are_plain(Status status, string text) => Assert.Equal(text, CsvReport.StatusText(status));
}
