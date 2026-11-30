using ModelChecker.Core;

namespace ModelChecker.Core.Tests;

/// <summary>
/// The summary at the top of the panel and the calm headline. The main case has the counts of a real
/// student model: levels all fine, but 17 narrow doors and 268 walls without a fire rating.
/// </summary>
public class OverviewTests
{
    private static readonly RuleSet Shipped = RuleSet.LoadFile(Path.Combine(AppContext.BaseDirectory, "rules.json"));

    /// <summary>Results in rules.json order, as Checker.Run makes them: <paramref name="count"/> elements from <paramref name="firstId"/>.</summary>
    private static IEnumerable<CheckResult> Some(string ruleId, Status status, int count, long firstId) =>
        Enumerable.Range(0, count).Select(i =>
            new CheckResult(ruleId, ruleId, firstId + i, "", "Element " + (firstId + i), "Level 1", status, "msg"));

    /// <summary>266 walls OK and 2 not checked for level, 59 doors OK, 268 walls with an empty fire rating, 40 rooms OK, 17 of 59 doors too narrow.</summary>
    private static List<CheckResult> RealCase() =>
        Some("walls-right-level", Status.Pass, 266, 1)
            .Concat(Some("walls-right-level", Status.CannotCheck, 2, 267))
            .Concat(Some("doors-right-level", Status.Pass, 59, 1001))
            .Concat(Some("wall-fire-rating", Status.Fail, 268, 1))
            .Concat(Some("room-name", Status.Pass, 40, 2001))
            .Concat(Some("room-number", Status.Pass, 40, 2001))
            .Concat(Some("door-min-width", Status.Fail, 17, 1001))
            .Concat(Some("door-min-width", Status.Pass, 42, 1018))
            .ToList();

    private static string[] LinesOf(IEnumerable<CheckResult> results, RuleSet? rules = null) =>
        Overview.Lines(Checker.Summarise(rules ?? Shipped, results)).Select(l => l.ToString()).ToArray();

    private static Headline HeadlineOf(IReadOnlyList<CheckResult> results, RuleSet? rules = null) =>
        Overview.Headline(Checker.Summarise(rules ?? Shipped, results), results);

    [Fact]
    public void Real_case_in_English_reads_no_element_on_the_wrong_level_and_names_the_two_other_rules()
    {
        using var _ = Texts.Use(Language.English);
        var results = RealCase();

        Assert.Equal(new[]
        {
            "✓ Walls are on the right level — 266 OK · 2 not checked",
            "✓ Doors are on the right level — 59 OK",
            "! Walls have a fire rating — 268 empty",
            "✓ Rooms have a name — 40 OK",
            "✓ Rooms have a number — 40 OK",
            "✗ Doors are at least 900 mm wide — 17 below the minimum · 42 OK",
        }, LinesOf(results));
        Assert.Equal(new Headline("No element is on the wrong level. 2 other rules need attention.", false), HeadlineOf(results));
    }

    [Fact]
    public void Real_case_in_Spanish()
    {
        using var _ = Texts.Use(Language.Spanish);
        var results = RealCase();

        Assert.Equal(new[]
        {
            "✓ Los muros están en el nivel correcto — 266 sin problemas · 2 sin verificar",
            "✓ Las puertas están en el nivel correcto — 59 sin problemas",
            "! Los muros tienen resistencia al fuego indicada — 268 sin valor",
            "✓ Las habitaciones tienen nombre — 40 sin problemas",
            "✓ Las habitaciones tienen número — 40 sin problemas",
            "✗ Las puertas miden al menos 900 mm de ancho — 17 por debajo del mínimo · 42 sin problemas",
        }, LinesOf(results));
        Assert.Equal(new Headline("Ningún elemento está en el nivel incorrecto. Otras 2 reglas requieren atención.", false), HeadlineOf(results));
    }

    [Fact]
    public void Real_case_list_follows_rules_json_order_not_the_alphabet()
    {
        var all = new HashSet<Status>(Enum.GetValues<Status>());
        var rows = ResultList.Rows(RealCase(), all);
        // Both rules fail; the fire rating comes before the door width in rules.json.
        Assert.Equal("wall-fire-rating", rows[0].RuleId);
        Assert.Equal("door-min-width", rows[268].RuleId);
        Assert.Equal(Status.CannotCheck, rows[285].Status);
    }

    [Fact]
    public void Elements_on_the_wrong_level_make_a_red_headline()
    {
        var results = Some("walls-right-level", Status.Fail, 2, 1)
            .Concat(Some("walls-right-level", Status.Pass, 10, 3))
            .Concat(Some("doors-right-level", Status.Fail, 1, 1001))
            .Concat(Some("wall-fire-rating", Status.Pass, 12, 1))
            .ToList();

        using (Texts.Use(Language.English))
        {
            Assert.Equal(new Headline("3 elements are on the wrong level. No other rule needs attention.", true), HeadlineOf(results));
            Assert.Equal("✗ Walls are on the right level — 2 on the wrong level · 10 OK", LinesOf(results)[0]);
            Assert.Equal("✗ Doors are on the right level — 1 on the wrong level", LinesOf(results)[1]);
            Assert.Equal("– Rooms have a name — no elements of this kind", LinesOf(results)[3]);
        }
        using (Texts.Use(Language.Spanish))
        {
            Assert.Equal(new Headline("3 elementos están en el nivel incorrecto. Ninguna otra regla requiere atención.", true), HeadlineOf(results));
            Assert.Equal("✗ Los muros están en el nivel correcto — 2 en el nivel incorrecto · 10 sin problemas", LinesOf(results)[0]);
        }
    }

    [Fact]
    public void One_element_on_the_wrong_level_and_one_other_rule_are_singular()
    {
        var results = Some("walls-right-level", Status.Fail, 1, 1)
            .Concat(Some("wall-fire-rating", Status.Fail, 1, 1))
            .ToList();

        using (Texts.Use(Language.English))
            Assert.Equal("1 element is on the wrong level. 1 other rule needs attention.", HeadlineOf(results).Text);
        using (Texts.Use(Language.Spanish))
            Assert.Equal("1 elemento está en el nivel incorrecto. Otra regla requiere atención.", HeadlineOf(results).Text);
    }

    [Fact]
    public void Level_rules_with_only_not_checked_results_do_not_say_the_levels_are_fine()
    {
        var results = Some("walls-right-level", Status.CannotCheck, 3, 1)
            .Concat(Some("doors-right-level", Status.CannotCheck, 2, 1001))
            .Concat(Some("wall-fire-rating", Status.Fail, 3, 1))
            .Concat(Some("door-min-width", Status.Fail, 1, 1001))
            .ToList();

        using (Texts.Use(Language.English))
        {
            Assert.Equal(new Headline("Levels could not be checked; see the list. 2 other rules need attention.", false), HeadlineOf(results));
            Assert.Equal("– Walls are on the right level — 3 not checked", LinesOf(results)[0]);
        }
        using (Texts.Use(Language.Spanish))
            Assert.Equal("No se pudieron revisar los niveles; vea la lista. Otras 2 reglas requieren atención.", HeadlineOf(results).Text);

        // Only level results, all not checked: still no all-clear.
        var levelsOnly = Some("walls-right-level", Status.CannotCheck, 2, 1).ToList();
        using (Texts.Use(Language.English))
            Assert.Equal(new Headline("Levels could not be checked; see the list. No other rule needs attention.", false), HeadlineOf(levelsOnly));
    }

    [Fact]
    public void Level_items_to_review_are_named_but_not_red()
    {
        var results = Some("walls-right-level", Status.Warning, 2, 1)
            .Concat(Some("walls-right-level", Status.Pass, 5, 3))
            .ToList();

        using (Texts.Use(Language.English))
        {
            Assert.Equal(new Headline("No element is on the wrong level; 2 to review. No other rule needs attention.", false), HeadlineOf(results));
            Assert.Equal("! Walls are on the right level — 2 to review · 5 OK", LinesOf(results)[0]);
        }
        using (Texts.Use(Language.Spanish))
            Assert.Equal("Ningún elemento está en el nivel incorrecto; hay 2 por revisar. Ninguna otra regla requiere atención.", HeadlineOf(results).Text);
    }

    private static readonly RuleSet NoLevelRules = RuleSet.Load("""
        { "rules": [
          { "id": "room-name", "title": "Rooms have a name", "titleEs": "Las habitaciones tienen nombre",
            "category": "Rooms", "type": "required", "property": "Name" },
          { "id": "door-min-width", "title": "Doors are at least 900 mm wide", "category": "Doors",
            "type": "minimum", "property": "Width", "min": 900 }
        ] }
        """);

    [Fact]
    public void Without_level_rules_the_headline_counts_failing_elements_as_before()
    {
        var failing = Some("room-name", Status.Fail, 2, 1).Concat(Some("door-min-width", Status.Pass, 3, 10)).ToList();
        var passing = Some("room-name", Status.Pass, 2, 1).ToList();
        var review = Some("room-name", Status.CannotCheck, 1, 1).ToList();

        using (Texts.Use(Language.English))
        {
            Assert.Equal(new Headline("2 elements failed at least one rule.", true), HeadlineOf(failing, NoLevelRules));
            Assert.Equal(new Headline("No problems found.", false), HeadlineOf(passing, NoLevelRules));
            Assert.Equal(new Headline("No fails, but 1 element could not be checked.", false), HeadlineOf(review, NoLevelRules));
            Assert.Equal(new[]
            {
                "! Rooms have a name — 2 empty",
                "✓ Doors are at least 900 mm wide — 3 OK",
            }, LinesOf(failing, NoLevelRules));
        }
        using (Texts.Use(Language.Spanish))
            Assert.Equal(new Headline("2 elementos tienen al menos una falla.", true), HeadlineOf(failing, NoLevelRules));
    }

    [Fact]
    public void Level_rules_with_no_walls_or_doors_fall_back_to_the_plain_headline()
    {
        using var _ = Texts.Use(Language.English);
        var results = Some("room-name", Status.Fail, 1, 2001).ToList();
        Assert.Equal(new Headline("1 element failed at least one rule.", true), HeadlineOf(results));
    }

    [Fact]
    public void A_rule_with_no_elements_says_so_with_a_neutral_sign()
    {
        var rooms = Checker.Summarise(Shipped, Array.Empty<CheckResult>()).Single(s => s.Rule.Id == "room-name");
        var line = Overview.Line(rooms);
        Assert.Equal(SummaryIcon.Neutral, line.Icon);
        using (Texts.Use(Language.English))
            Assert.Equal("Rooms have a name — no elements of this kind", Overview.Line(rooms).Text);
        using (Texts.Use(Language.Spanish))
            Assert.Equal("Las habitaciones tienen nombre — no hay elementos de este tipo", Overview.Line(rooms).Text);
    }

    [Fact]
    public void Nothing_checked_keeps_its_headline()
    {
        using var _ = Texts.Use(Language.English);
        var summary = Checker.Summarise(Shipped, Array.Empty<CheckResult>());
        Assert.Equal(new Headline(Texts.NothingChecked, false), Overview.Headline(summary, Array.Empty<CheckResult>()));
        Assert.Equal(new Headline(Texts.NothingCheckedUnsupported, false), Overview.Headline(summary, Array.Empty<CheckResult>(), anyUnsupported: true));
    }

    [Fact]
    public void Icons_follow_the_kind_of_rule()
    {
        Rule Of(string id) => Shipped.Rules.Single(r => r.Id == id);
        Assert.Equal(SummaryIcon.Problem, Overview.Icon(new RuleSummary(Of("walls-right-level"), 5, 0, 1, 0)));
        Assert.Equal(SummaryIcon.Problem, Overview.Icon(new RuleSummary(Of("door-min-width"), 5, 0, 1, 0)));
        Assert.Equal(SummaryIcon.Attention, Overview.Icon(new RuleSummary(Of("wall-fire-rating"), 5, 0, 1, 0)));
        Assert.Equal(SummaryIcon.Attention, Overview.Icon(new RuleSummary(Of("walls-right-level"), 5, 2, 0, 0)));
        Assert.Equal(SummaryIcon.Ok, Overview.Icon(new RuleSummary(Of("walls-right-level"), 5, 0, 0, 3)));
        Assert.Equal(SummaryIcon.Neutral, Overview.Icon(new RuleSummary(Of("walls-right-level"), 0, 0, 0, 3)));
    }
}
