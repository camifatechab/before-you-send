using System.Globalization;
using ModelChecker.Core;

// The language is one setting for the whole add-in, so tests that switch it must not run beside the others.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace ModelChecker.Core.Tests;

/// <summary>Key messages in Spanish: whole sentences, plural forms and a decimal comma.</summary>
public sealed class SpanishTests : IDisposable
{
    private static readonly RuleSet Shipped = RuleSet.LoadFile(Path.Combine(AppContext.BaseDirectory, "rules.json"));

    private static readonly IReadOnlyList<LevelInfo> Levels = new[]
    {
        new LevelInfo("L1", 0),
        new LevelInfo("L2", 4200),
        new LevelInfo("L3", 8400),
    };

    private static readonly Rule LevelRule =
        new("lvl", "Walls are on the right level", "Walls", RuleType.Level, "", null, "mm", 300,
            TitleEs: "Los muros están en el nivel correcto");

    private readonly IDisposable spanish = Texts.Use(Language.Spanish);

    public void Dispose() => spanish.Dispose();

    private static string LevelMessage(double bottom, double top, string level = "L1")
    {
        var e = new ElementFacts(1, "Walls", "Wall", level, new Dictionary<string, object?>(), bottom, top);
        return LevelCheck.Evaluate(LevelRule, e, Levels).Item2;
    }

    [Fact]
    public void Switching_the_language_is_undone_when_disposed()
    {
        using (Texts.Use(Language.English))
            Assert.Equal("fail", CsvReport.StatusText(Status.Fail));
        Assert.Equal(Language.Spanish, Texts.Language);
    }

    [Fact]
    public void Level_messages_are_whole_Spanish_sentences_with_a_decimal_comma()
    {
        Assert.Equal("Está en su nivel asignado, L1.", LevelMessage(0, 4200));
        Assert.Equal("Elemento asignado a L1, pero ninguna parte está en L1: empieza en L2 (base a 4,2 m por encima de L1).",
            LevelMessage(4200, 8400));
        Assert.Equal("Elemento asignado a L3, pero ninguna parte está en L3: empieza en L1 (base a 7,4 m por debajo de L3).",
            LevelMessage(1000, 4200, "L3"));
        Assert.Equal("Elemento asignado a L1, pero empieza en L2 (en L1 solo hay 0,7 m de sus 4,2 m de altura; base a 3,5 m por encima de L1).",
            LevelMessage(3500, 7700));
        Assert.Equal("Cuelga 2 m por debajo de L2, como una cenefa o un descolgado de cielorraso.", LevelMessage(2200, 4200, "L2"));
    }

    [Fact]
    public void Level_problems_without_a_position_are_explained_in_Spanish()
    {
        var e = new ElementFacts(1, "Walls", "Wall", null, new Dictionary<string, object?>(), 0, 100);
        Assert.Equal("Este elemento no está asignado a un nivel.", LevelCheck.Evaluate(LevelRule, e, Levels).Item2);
        Assert.Equal("El modelo no tiene niveles.", LevelCheck.Evaluate(LevelRule, e, Array.Empty<LevelInfo>()).Item2);
    }

    [Fact]
    public void Data_messages_name_the_property_in_Spanish()
    {
        var fire = Shipped.Rules.Single(r => r.Id == "wall-fire-rating");
        var width = Shipped.Rules.Single(r => r.Id == "door-min-width");

        Assert.Equal("El parámetro \"Resistencia al fuego\" está vacío.",
            Checker.Evaluate(fire, Facts(("Fire Rating", ""))).Item2);
        Assert.Equal("Este elemento no tiene el parámetro \"Resistencia al fuego\".",
            Checker.Evaluate(fire, Facts()).Item2);
        Assert.Equal("762 mm, por debajo del mínimo de 900", Checker.Evaluate(width, Facts(("Width", 762.0))).Item2);
        Assert.Equal("899,5 mm, por debajo del mínimo de 900", Checker.Evaluate(width, Facts(("Width", 899.5))).Item2);
        Assert.Equal("915 mm (mínimo 900)", Checker.Evaluate(width, Facts(("Width", 915.0))).Item2);
        Assert.Equal("El parámetro \"Anchura\" no tiene un valor numérico.", Checker.Evaluate(width, Facts(("Width", "a"))).Item2);
    }

    [Fact]
    public void Rule_titles_use_titleEs_and_fall_back_to_title()
    {
        var results = Checker.Run(Shipped, new[] { new ElementFacts(1, "Rooms", "101 Estudio", "L1", new Dictionary<string, object?> { ["Name"] = "Estudio", ["Number"] = "101" }) });
        Assert.Contains(results, r => r.RuleTitle == "Las habitaciones tienen nombre");

        var noSpanish = new Rule("x", "Rooms have a name", "Rooms", RuleType.Required, "Name", null, null);
        Assert.Equal("Rooms have a name", noSpanish.DisplayTitle);
        using (Texts.Use(Language.English))
            Assert.Equal("Walls are on the right level", LevelRule.DisplayTitle);
    }

    [Fact]
    public void Headline_variants_have_singular_and_plural_forms()
    {
        Assert.Equal("1 elemento tiene al menos una falla.", Texts.Failing(1));
        Assert.Equal("26 elementos tienen al menos una falla.", Texts.Failing(26));
        Assert.Equal("Sin fallas, pero hay 1 elemento por revisar y 1 que no se pudo verificar.", Texts.NoFails(1, 1));
        Assert.Equal("Sin fallas, pero hay 2 elementos por revisar y 3 que no se pudieron verificar.", Texts.NoFails(2, 3));
        Assert.Equal("Sin fallas, pero hay 1 elemento por revisar.", Texts.NoFails(1, 0));
        Assert.Equal("Sin fallas, pero hay 3 elementos por revisar.", Texts.NoFails(3, 0));
        Assert.Equal("Sin fallas, pero 1 elemento no se pudo verificar.", Texts.NoFails(0, 1));
        Assert.Equal("Sin fallas, pero 2 elementos no se pudieron verificar.", Texts.NoFails(0, 2));
        Assert.Equal("No se encontraron problemas.", Texts.NoProblems);
        Assert.Equal("No se revisó nada.", Texts.NothingCheckedUnsupported);
        Assert.StartsWith("No se revisó nada: ", Texts.NothingChecked);
        Assert.Equal("Se excluyó 1 habitación no cerrada (sin área).", Texts.RoomsNotEnclosed(1));
        Assert.Equal("Se excluyeron 4 habitaciones no cerradas (sin área).", Texts.RoomsNotEnclosed(4));
    }

    [Fact]
    public void English_headlines_keep_their_plurals()
    {
        using (Texts.Use(Language.English))
        {
            Assert.Equal("1 element failed at least one rule.", Texts.Failing(1));
            Assert.Equal("2 elements failed at least one rule.", Texts.Failing(2));
            Assert.Equal("Left out: 1 room not placed in any plan (only in schedules).", Texts.RoomsNotPlaced(1));
            Assert.Equal("Colours cleared from 1 element in 2 views.", Texts.ColoursCleared(1, 2));
            Assert.Equal("No fails, but 3 elements to review.", Texts.NoFails(3, 0));
            Assert.Equal("No fails, but 1 element could not be checked.", Texts.NoFails(0, 1));
            Assert.Equal("No fails, but 1 element to review and 2 that could not be checked.", Texts.NoFails(1, 2));
        }
    }

    [Fact]
    public void Rule_label_counts_agree_in_number()
    {
        Assert.Equal("Los muros están en el nivel correcto (1 falla · 31 por revisar · 2 no verificables)",
            ResultList.RuleLabel(new RuleSummary(LevelRule, 0, 31, 1, 2)));
        Assert.Equal("Los muros están en el nivel correcto (todo correcto)", ResultList.RuleLabel(new RuleSummary(LevelRule, 5, 0, 0, 0)));
        Assert.Equal("Falla (26)", Texts.Filter(Status.Fail, 26));
    }

    [Fact]
    public void Csv_headers_status_words_and_categories_are_in_Spanish_and_numbers_follow_the_computer()
    {
        var facts = new[] { new ElementFacts(7, "Walls", "Muro básico", "L1", new Dictionary<string, object?>(), 0, 6713.6) };
        var results = new[] { new CheckResult("lvl", "Los muros están en el nivel correcto", 7, "Walls", "Muro básico", "L1", Status.CannotCheck, "m") };

        var lines = CsvReport.Results(results, facts, Levels, CultureInfo.InvariantCulture).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Regla,Estado,Mensaje,Id del elemento,Categoría,Nombre,Nivel asignado,Altura del nivel asignado (mm),Base (mm),Parte superior (mm),Base menos nivel (mm)", lines[0]);
        Assert.Equal("Los muros están en el nivel correcto,no verificable,m,7,Muros,Muro básico,L1,0,0,6713.6,0", lines[1]);

        var levels = CsvReport.Levels(Levels, culture: CultureInfo.InvariantCulture).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Nivel,Altura (mm),Planta de edificio,Ignorado por la regla,Contado como planta", levels[0]);
        Assert.Equal("L1,0,sí,,L1", levels[1]);
    }

    [Fact]
    public void Broken_rules_json_is_explained_in_Spanish()
    {
        var ex = Assert.Throws<RulesException>(() => RuleSet.Load("{ \"rules\": [ "));
        Assert.StartsWith("rules.json no es un JSON válido", ex.Message);

        ex = Assert.Throws<RulesException>(() => RuleSet.Load("""{ "rules": [ { "id": "x", "title": "X", "category": "Walls", "type": "level", "tolerence": 5 } ] }"""));
        Assert.Contains("campo desconocido \"tolerence\"", ex.Message);
    }

    [Fact]
    public void Shipped_level_rules_ignore_Spanish_parapet_levels()
    {
        foreach (var rule in Shipped.Rules.Where(r => r.Type == RuleType.Level))
            Assert.Contains("Pretil", rule.IgnoreLevels!);
        var levels = LevelCheck.ApplyIgnore(new[] { new LevelInfo("Nivel 3 - Pretil", 9500) },
            Shipped.Rules.First(r => r.Type == RuleType.Level).IgnoreLevels);
        Assert.True(levels[0].IsIgnored);
    }

    [Fact]
    public void Every_shipped_rule_has_a_Spanish_title()
    {
        Assert.All(Shipped.Rules, r => Assert.False(string.IsNullOrWhiteSpace(r.TitleEs)));
    }

    [Fact]
    public void Views_not_cleared_read_well_in_both_languages()
    {
        using (Texts.Use(Language.English))
        {
            Assert.StartsWith("1 view could not be cleared", Texts.ViewsNotCleared(1));
            Assert.StartsWith("3 views could not be cleared", Texts.ViewsNotCleared(3));
        }
        using (Texts.Use(Language.Spanish))
        {
            Assert.StartsWith("No se pudieron quitar los colores de 1 vista ", Texts.ViewsNotCleared(1));
            Assert.StartsWith("No se pudieron quitar los colores de 3 vistas ", Texts.ViewsNotCleared(3));
        }
    }

    private static ElementFacts Facts(params (string Key, object? Value)[] values) =>
        new(1, "Doors", "Door", "L1", values.ToDictionary(v => v.Key, v => v.Value));
}

/// <summary>Outside the Spanish tests the add-in speaks English, its default.</summary>
public sealed class DefaultLanguageTests
{
    [Fact]
    public void The_default_language_is_English()
    {
        Assert.Equal(Language.English, Texts.Language);
        Assert.Equal("fail", CsvReport.StatusText(Status.Fail));
    }
}
