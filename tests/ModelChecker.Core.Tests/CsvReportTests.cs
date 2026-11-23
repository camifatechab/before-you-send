using System.Globalization;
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

        var lines = CsvReport.Results(results, facts, levels, CultureInfo.InvariantCulture).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(2, lines.Length);
        Assert.StartsWith("Rule,Status,Message,Element id", lines[0]);
        Assert.Equal("Doors are on the right level,to review,a message,7,Doors,\"36\"\" x 84\"\", Roof\",L2,4200,4580,6713.6,380", lines[1]);
    }

    [Fact]
    public void Levels_list_shows_the_storey_each_level_was_grouped_into()
    {
        var levels = new[] { new LevelInfo("L1", 0), new LevelInfo("M1", 3440), new LevelInfo("L2", 4200), new LevelInfo("Ref", 5000, false) };
        var lines = CsvReport.Levels(levels, culture: CultureInfo.InvariantCulture).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("Level,Height (mm),Building story,Ignored by rule,Counted as storey", lines[0]);
        Assert.Equal("L2,4200,yes,,M1 / L2", lines[3]);
        Assert.Equal("Ref,5000,no,,M1 / L2", lines[4]);
    }

    [Fact]
    public void Levels_list_shows_which_levels_the_rule_ignored()
    {
        var levels = new[] { new LevelInfo("L5", 13868), new LevelInfo("Block 43 - Parapet", 15596), new LevelInfo("R1", 16053) };
        var lines = CsvReport.Levels(levels, 1500, new[] { "Parapet" }, CultureInfo.InvariantCulture).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Block 43 - Parapet,15596,yes,yes,L5", lines[2]);
    }

    /// <summary>Like Spanish Windows: ';' between cells and ',' as the decimal mark.</summary>
    private static CultureInfo Spanish()
    {
        var culture = (CultureInfo)CultureInfo.GetCultureInfo("es-ES").Clone();
        culture.TextInfo.ListSeparator = ";";
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        return culture;
    }

    private static string[] ResultLines(CultureInfo culture, string elementName, string level, double bottom, double top, string message = "a message")
    {
        var levels = new[] { new LevelInfo(level, 0), new LevelInfo("L2", 4200) };
        var facts = new[] { new ElementFacts(7, "Walls", elementName, level, new Dictionary<string, object?>(), bottom, top) };
        var results = new[] { new CheckResult("lvl", "Walls are on the right level", 7, "Walls", elementName, level, Status.Pass, message) };
        return CsvReport.Results(results, facts, levels, culture).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }

    [Fact]
    public void Spanish_windows_gets_semicolons_and_decimal_commas()
    {
        var lines = ResultLines(Spanish(), "Muro; básico", "L1", 6713.6, 8400);

        Assert.StartsWith("Rule;Status;Message;Element id", lines[0]);
        Assert.Equal("Walls are on the right level;pass;a message;7;Walls;\"Muro; básico\";L1;0;6713,6;8400;6713,6", lines[1]);
    }

    [Fact]
    public void Spanish_levels_list_uses_semicolons_and_decimal_commas()
    {
        var levels = new[] { new LevelInfo("Planta baja", 0), new LevelInfo("Planta 1", 3200.5) };
        var lines = CsvReport.Levels(levels, culture: Spanish()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Level;Height (mm);Building story;Ignored by rule;Counted as storey", lines[0]);
        Assert.Equal("Planta 1;3200,5;yes;;Planta 1", lines[2]);
    }

    [Fact]
    public void A_comma_is_not_quoted_when_the_separator_is_a_semicolon()
    {
        var lines = ResultLines(Spanish(), "36\" x 84\", Roof", "L1", 0, 4200);
        Assert.Contains(";\"36\"\" x 84\"\", Roof\";", lines[1]);
        Assert.Equal(11, lines[1].Split(';').Length);
    }

    [Theory]
    [InlineData("+0.00 Planta baja")]
    [InlineData("-1 Sótano")]
    [InlineData("=1+1")]
    [InlineData("@SUM(A1)")]
    public void Text_cells_that_look_like_formulas_stay_text(string name)
    {
        var line = ResultLines(CultureInfo.InvariantCulture, name, name, -300, 3000, message: name)[1];
        var quoted = "\"'" + name + "\"";
        Assert.Equal(3, line.Split(quoted).Length - 1); // message, element name and assigned level
        Assert.EndsWith(",0,-300,3000,-300", line);      // numbers keep their minus sign
    }

    [Fact]
    public void Level_names_that_look_like_formulas_stay_text_in_the_levels_list()
    {
        var levels = new[] { new LevelInfo("-1 Sótano", -3000), new LevelInfo("+0.00 Planta baja", 0) };
        var lines = CsvReport.Levels(levels, culture: CultureInfo.InvariantCulture).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("\"'-1 Sótano\",-3000,yes,,\"'-1 Sótano\"", lines[1]);
        Assert.Equal("\"'+0.00 Planta baja\",0,yes,,\"'+0.00 Planta baja\"", lines[2]);
    }

    [Fact]
    public void A_tiny_negative_number_is_written_as_0_not_minus_0()
    {
        var line = ResultLines(CultureInfo.InvariantCulture, "W", "L1", -0.04, 4200)[1];
        Assert.EndsWith(",0,0,4200,0", line);
        Assert.DoesNotContain("-0", line);
    }

    [Theory]
    [InlineData(Status.Pass, "pass")]
    [InlineData(Status.Warning, "to review")]
    [InlineData(Status.Fail, "fail")]
    [InlineData(Status.CannotCheck, "cannot check")]
    public void Status_words_are_plain(Status status, string text) => Assert.Equal(text, CsvReport.StatusText(status));
}
