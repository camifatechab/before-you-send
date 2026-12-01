using System.Globalization;

namespace ModelChecker.Core;

/// <summary>The languages the add-in speaks.</summary>
public enum Language
{
    English,
    Spanish,
}

/// <summary>
/// Every text the user sees, in English and Spanish. The plugin sets <see cref="Language"/> once when
/// Revit starts (Spanish when Revit runs in Spanish); the default is English.
///
/// Each message is one whole template per language with numbered placeholders, so word order and
/// agreement stay right in both languages. Where a number changes the words (1 room / 2 rooms), each
/// form is written out in full. Numbers in messages use the language's decimal mark (2.44 m / 2,44 m).
/// </summary>
public static class Texts
{
    public static Language Language { get; set; } = Language.English;

    public static bool IsSpanish => Language == Language.Spanish;

    private static readonly NumberFormatInfo SpanishNumbers = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = ".",
        NegativeSign = "-",
    };

    /// <summary>The number format of messages: a decimal point in English, a decimal comma in Spanish.</summary>
    public static IFormatProvider Numbers => IsSpanish ? SpanishNumbers : CultureInfo.InvariantCulture;

    /// <summary>Switches the language until the returned object is disposed (used by tests).</summary>
    public static IDisposable Use(Language language)
    {
        var before = Language;
        Language = language;
        return new Restore(() => Language = before);
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    private static string T(string en, string es) => IsSpanish ? es : en;

    private static string F(string en, string es, params object?[] args) => string.Format(Numbers, T(en, es), args);

    /// <summary>Picks the singular or plural template by <paramref name="n"/> and fills {0} with it.</summary>
    private static string P(int n, string enOne, string enMany, string esOne, string esMany, params object?[] more) =>
        F(n == 1 ? enOne : enMany, n == 1 ? esOne : esMany, new object?[] { n }.Concat(more).ToArray());

    /// <summary>A number in messages: up to one decimal, the language's decimal mark.</summary>
    public static string Number(double value) => value.ToString("0.#", Numbers);

    /// <summary>A length for a message: metres, or millimetres below 0.1 m so it never reads "0 m".</summary>
    public static string Length(double mm) =>
        Math.Abs(mm) < 100
            ? Math.Abs(mm).ToString("0", Numbers) + " mm"
            : (Math.Abs(mm) / 1000).ToString("0.##", Numbers) + " m";

    // ---- Rules, categories and properties -------------------------------------------------------

    /// <summary>The rule's title in the current language ("titleEs" in rules.json, or "title").</summary>
    public static string RuleTitle(Rule rule) =>
        IsSpanish && !string.IsNullOrWhiteSpace(rule.TitleEs) ? rule.TitleEs! : rule.Title;

    /// <summary>
    /// How a category key of rules.json is shown. The keys stay in English in rules.json (they are
    /// identifiers); only the display changes. Unknown keys are shown as written.
    /// </summary>
    public static string Category(string key) => !IsSpanish ? key : key.ToLowerInvariant() switch
    {
        "walls" => "Muros",
        "doors" => "Puertas",
        "windows" => "Ventanas",
        "rooms" => "Habitaciones",
        "floors" => "Suelos",
        _ => key,
    };

    /// <summary>How a property of rules.json is named in messages. Other names are shown as written.</summary>
    public static string Property(string key) => !IsSpanish ? key : key.ToLowerInvariant() switch
    {
        "fire rating" => "Resistencia al fuego",
        "width" => "Anchura",
        "name" => "Nombre",
        "number" => "Número",
        _ => key,
    };

    // ---- Status words -----------------------------------------------------------------------------

    /// <summary>The status word in the results list and the CSV report.</summary>
    public static string StatusWord(Status s) => s switch
    {
        Core.Status.Pass => T("pass", "correcto"),
        Core.Status.Warning => T("to review", "por revisar"),
        Core.Status.Fail => T("fail", "falla"),
        _ => T("cannot check", "no verificable"),
    };

    /// <summary>A status filter in the panel, with its count: "Fail (26)".</summary>
    public static string Filter(Status s, int count) => s switch
    {
        Core.Status.Pass => F("Pass ({0})", "Correcto ({0})", count),
        Core.Status.Warning => F("To review ({0})", "Por revisar ({0})", count),
        Core.Status.Fail => F("Fail ({0})", "Falla ({0})", count),
        _ => F("Cannot check ({0})", "No verificable ({0})", count),
    };

    /// <summary>One count in a rule's counts: "26 fail", "26 fallas".</summary>
    public static string Count(Status s, int n) => s switch
    {
        Core.Status.Pass => P(n, "{0} pass", "{0} pass", "{0} correcto", "{0} correctos"),
        Core.Status.Warning => P(n, "{0} to review", "{0} to review", "{0} por revisar", "{0} por revisar"),
        Core.Status.Fail => P(n, "{0} fail", "{0} fail", "{0} falla", "{0} fallas"),
        _ => P(n, "{0} cannot check", "{0} cannot check", "{0} no verificable", "{0} no verificables"),
    };

    public static string AllPass => T("all pass", "todo correcto");
    public static string NothingToCheck => T("nothing to check", "nada que revisar");
    public static string NoElementsOfThisKind => T("no elements of this kind in the model", "no hay elementos de este tipo en el modelo");

    /// <summary>A rule in the rule list: "Walls are on the right level (26 fail · 31 to review)".</summary>
    public static string RuleLabel(string title, string counts) => F("{0} ({1})", "{0} ({1})", title, counts);

    // ---- Data checks (Checker) ------------------------------------------------------------------

    public static string NoSuchProperty(string property) =>
        F("This element has no \"{0}\" property.", "Este elemento no tiene el parámetro \"{0}\".", Property(property));

    public static string PropertyEmpty(string property) =>
        F("\"{0}\" is empty.", "El parámetro \"{0}\" está vacío.", Property(property));

    public static string PropertyValue(string property, string value) =>
        F("\"{0}\" = {1}", "\"{0}\" = {1}", Property(property), value);

    public static string EmptyValue => T("(empty)", "(vacío)");

    public static string NoNumber(string property) =>
        F("\"{0}\" has no number.", "El parámetro \"{0}\" no tiene un valor numérico.", Property(property));

    public static string UnknownRuleType => T("Unknown rule type.", "Tipo de regla desconocido.");

    public static string AtLeastMinimum(double value, string? unit, double min) =>
        F("{0} {1} (minimum {2})", "{0} {1} (mínimo {2})", Number(value), unit, Number(min));

    public static string BelowMinimum(double value, string? unit, double min) =>
        F("{0} {1}, below the minimum of {2}", "{0} {1}, por debajo del mínimo de {2}", Number(value), unit, Number(min));

    // ---- Level check (LevelCheck) ---------------------------------------------------------------

    public static string NoLevels => T("The model has no levels.", "El modelo no tiene niveles.");

    public static string AllLevelsIgnored => T(
        "Every level of the model matches \"ignoreLevels\" in rules.json, so there are no storeys to compare with.",
        "Todos los niveles del modelo coinciden con \"ignoreLevels\" en rules.json, así que no hay plantas con las que comparar.");

    public static string NotOnALevel => T("This element is not assigned to a level.", "Este elemento no está asignado a un nivel.");

    public static string NoPosition => T("The position of this element could not be read.", "No se pudo leer la posición de este elemento.");

    public static string LevelNotFound(string level) =>
        F("The level \"{0}\" was not found in the model.", "No se encontró el nivel \"{0}\" en el modelo.", level);

    public static string OnAssigned(string level) => F("On {0} as assigned.", "Está en su nivel asignado, {0}.", level);

    public static string Hangs(double heightMm, string level) =>
        F("Hangs {0} down from {1}, like a soffit or bulkhead.", "Cuelga {0} por debajo de {1}, como una cenefa o un descolgado de cielorraso.",
            Length(heightMm), level);

    /// <summary>
    /// To review: the element reaches into its assigned storey but mostly sits on another one.
    /// {0} assigned level, {1} home storey, {2} length on the assigned storey, {3} height,
    /// {4} assigned storey, {5} distance of the base from the assigned level.
    /// </summary>
    public static string MostlyElsewhere(string assigned, string home, double inAssignedMm, double heightMm, string assignedStorey,
        double fromAssignedMm)
    {
        var args = new object?[] { assigned, home, Length(inAssignedMm), Length(heightMm), assignedStorey, Length(fromAssignedMm) };
        return fromAssignedMm >= 0
            ? F("Assigned to {0}, but it starts on {1} (only {2} of its {3} is on {4}; base {5} above {0}).",
                "Elemento asignado a {0}, pero empieza en {1} (en {4} solo hay {2} de sus {3} de altura; base a {5} por encima de {0}).", args)
            : F("Assigned to {0}, but it starts on {1} (only {2} of its {3} is on {4}; base {5} below {0}).",
                "Elemento asignado a {0}, pero empieza en {1} (en {4} solo hay {2} de sus {3} de altura; base a {5} por debajo de {0}).", args);
    }

    /// <summary>
    /// Fail: the element does not reach into its assigned storey, or only by a few millimetres.
    /// <paramref name="inAssignedMm"/> null = no part of it is on the assigned storey.
    /// </summary>
    public static string WrongStorey(string assigned, string home, double? inAssignedMm, string assignedStorey, double fromAssignedMm)
    {
        var args = new object?[] { assigned, home, inAssignedMm is double d ? Length(d) : "", assignedStorey, Length(fromAssignedMm) };
        var above = fromAssignedMm >= 0;
        if (inAssignedMm == null)
            return above
                ? F("Assigned to {0}, but no part of it is on {3}: it starts on {1} (base {4} above {0}).",
                    "Elemento asignado a {0}, pero ninguna parte está en {3}: empieza en {1} (base a {4} por encima de {0}).", args)
                : F("Assigned to {0}, but no part of it is on {3}: it starts on {1} (base {4} below {0}).",
                    "Elemento asignado a {0}, pero ninguna parte está en {3}: empieza en {1} (base a {4} por debajo de {0}).", args);
        return above
            ? F("Assigned to {0}, but only {2} of it is on {3}: it starts on {1} (base {4} above {0}).",
                "Elemento asignado a {0}, pero en {3} solo hay {2} del elemento: empieza en {1} (base a {4} por encima de {0}).", args)
            : F("Assigned to {0}, but only {2} of it is on {3}: it starts on {1} (base {4} below {0}).",
                "Elemento asignado a {0}, pero en {3} solo hay {2} del elemento: empieza en {1} (base a {4} por debajo de {0}).", args);
    }

    // ---- rules.json problems (RuleSet) ----------------------------------------------------------

    public static string RulesFileNotFound(string path) =>
        F("The rules file was not found: {0}", "No se encontró el archivo de reglas: {0}", path);

    public static string RulesFileLocked(string detail) =>
        F("The rules file could not be opened (is it open in another program?): {0}",
            "No se pudo abrir el archivo de reglas (¿está abierto en otro programa?): {0}", detail);

    public static string NotJson(long? line) => line is long n
        ? F("rules.json is not valid JSON near line {0}. Check for a missing comma, quote or bracket.",
            "rules.json no es un JSON válido cerca de la línea {0}. Revise si falta una coma, unas comillas o un corchete.", n)
        : T("rules.json is not valid JSON. Check for a missing comma, quote or bracket.",
            "rules.json no es un JSON válido. Revise si falta una coma, unas comillas o un corchete.");

    public static string NoRulesList => T("rules.json must contain a \"rules\" list.", "rules.json debe contener una lista \"rules\".");

    public static string NoRules => T("rules.json has no rules.", "rules.json no tiene reglas.");

    public static string IdUsedTwice(int index, string id) =>
        F("Rule {0}: the id \"{1}\" is used twice.", "Regla {0}: el id \"{1}\" se usa dos veces.", index, id);

    public static string RuleNotObject(int index) => F("Rule {0} is not an object.", "La regla {0} no es un objeto.", index);

    public static string WrongCase(int index, string field, string match) =>
        F("Rule {0}: unknown field \"{1}\". Did you mean \"{2}\"? Field names are case-sensitive.",
            "Regla {0}: campo desconocido \"{1}\". ¿Quiso decir \"{2}\"? Los nombres de campo distinguen entre mayúsculas y minúsculas.",
            index, field, match);

    public static string NeedsText(int index, string field) =>
        F("Rule {0} needs a \"{1}\" text value.", "La regla {0} necesita un texto en \"{1}\".", index, field);

    public static string UnknownType(string id, string type) =>
        F("Rule \"{0}\": unknown type \"{1}\". Use \"required\", \"minimum\" or \"level\".",
            "Regla \"{0}\": tipo desconocido \"{1}\". Use \"required\", \"minimum\" o \"level\".", id, type);

    public static string UnknownField(string id, string field, string type, string allowed) =>
        F("Rule \"{0}\": unknown field \"{1}\". A {2} rule can only have: {3}.",
            "Regla \"{0}\": campo desconocido \"{1}\". Una regla de tipo {2} solo puede tener: {3}.", id, field, type, allowed);

    public static string NotMillimetres(string id, string field) =>
        F("Rule \"{0}\": \"{1}\" must be a number of millimetres, 0 or more.",
            "Regla \"{0}\": \"{1}\" debe ser un número de milímetros, 0 o más.", id, field);

    public static string NotWordList(string id) =>
        F("Rule \"{0}\": \"ignoreLevels\" must be a list of words, e.g. [\"Parapet\"].",
            "Regla \"{0}\": \"ignoreLevels\" debe ser una lista de palabras, por ejemplo [\"Pretil\"].", id);

    public static string NeedsMin(string id) =>
        F("Rule \"{0}\": a minimum rule needs a \"min\" number.",
            "Regla \"{0}\": una regla de tipo minimum necesita un número en \"min\".", id);

    public static string OnlyMillimetres(string id) =>
        F("Rule \"{0}\": only \"mm\" is supported as a unit for now.",
            "Regla \"{0}\": por ahora solo se admite \"mm\" como unidad.", id);

    public static string TitleEsNotText(string id) =>
        F("Rule \"{0}\": \"titleEs\" must be a text value, or be left out.",
            "Regla \"{0}\": \"titleEs\" debe ser un texto o quitarse.", id);

    // ---- CSV report -------------------------------------------------------------------------------

    public static string[] ResultsHeaders => IsSpanish
        ? new[] { "Regla", "Estado", "Mensaje", "Id del elemento", "Categoría", "Nombre", "Nivel asignado",
            "Altura del nivel asignado (mm)", "Base (mm)", "Parte superior (mm)", "Base menos nivel (mm)" }
        : new[] { "Rule", "Status", "Message", "Element id", "Category", "Name", "Assigned level",
            "Assigned level height (mm)", "Bottom (mm)", "Top (mm)", "Bottom minus level (mm)" };

    public static string[] LevelsHeaders => IsSpanish
        ? new[] { "Nivel", "Altura (mm)", "Planta de edificio", "Ignorado por la regla", "Contado como planta" }
        : new[] { "Level", "Height (mm)", "Building story", "Ignored by rule", "Counted as storey" };

    public static string Yes => T("yes", "sí");
    public static string No => T("no", "no");

    public static string ResultsFileSuffix => T("results", "resultados");
    public static string LevelsFileSuffix => T("levels", "niveles");

    // ---- One check (CheckRunner) ----------------------------------------------------------------

    public static string NoProject => T("Open a Revit project first, then click Check model again.",
        "Primero abra un proyecto de Revit y luego haga clic de nuevo en Revisar modelo.");

    public static string FamilyFile => T("This is a family file. Open a project model to check it.",
        "Este es un archivo de familia. Abra un modelo de proyecto para revisarlo.");

    public static string RulesUnreadable(string problem, string path) =>
        F("The rules could not be read.\n\n{0}\n\nFile: {1}\n\nFix the file, then click Check model again.",
            "No se pudieron leer las reglas.\n\n{0}\n\nArchivo: {1}\n\nCorrija el archivo y luego haga clic de nuevo en Revisar modelo.",
            problem, path);

    public static string CheckStoppedTitle => T("Check stopped", "Revisión detenida");

    public static string CheckCrashed(string detail) =>
        F("Something went wrong while checking, so the check stopped. Your model was not changed.\n\n{0}",
            "Algo salió mal durante la revisión, así que se detuvo. Su modelo no se modificó.\n\n{0}", detail);

    public static string NothingCheckedUnsupported => T("Nothing was checked.", "No se revisó nada.");

    public static string NothingChecked => T("Nothing was checked: the model has no elements that the rules apply to.",
        "No se revisó nada: el modelo no tiene elementos a los que se apliquen las reglas.");

    public static string Failing(int n) => P(n,
        "{0} element failed at least one rule.", "{0} elements failed at least one rule.",
        "{0} elemento tiene al menos una falla.", "{0} elementos tienen al menos una falla.");

    /// <summary>The headline when nothing failed but some elements are to review or could not be checked.</summary>
    public static string NoFails(int toReview, int unread)
    {
        if (unread == 0)
            return P(toReview,
                "No fails, but {0} element to review.", "No fails, but {0} elements to review.",
                "Sin fallas, pero hay {0} elemento por revisar.", "Sin fallas, pero hay {0} elementos por revisar.");
        if (toReview == 0)
            return P(unread,
                "No fails, but {0} element could not be checked.", "No fails, but {0} elements could not be checked.",
                "Sin fallas, pero {0} elemento no se pudo verificar.", "Sin fallas, pero {0} elementos no se pudieron verificar.");
        var args = new object?[] { toReview, unread };
        return (toReview == 1, unread == 1) switch
        {
            (true, true) => F("No fails, but {0} element to review and {1} that could not be checked.",
                "Sin fallas, pero hay {0} elemento por revisar y {1} que no se pudo verificar.", args),
            (true, false) => F("No fails, but {0} element to review and {1} that could not be checked.",
                "Sin fallas, pero hay {0} elemento por revisar y {1} que no se pudieron verificar.", args),
            (false, true) => F("No fails, but {0} elements to review and {1} that could not be checked.",
                "Sin fallas, pero hay {0} elementos por revisar y {1} que no se pudo verificar.", args),
            _ => F("No fails, but {0} elements to review and {1} that could not be checked.",
                "Sin fallas, pero hay {0} elementos por revisar y {1} que no se pudieron verificar.", args),
        };
    }

    public static string NoProblems => T("No problems found.", "No se encontraron problemas.");

    // ---- Overview: the calm headline and the per-rule summary (Overview) ---------------------------

    public static string LevelsOk => T("No element is on the wrong level.", "Ningún elemento está en el nivel incorrecto.");

    /// <summary>The level headline when level rules found elements but could check none of them.</summary>
    public static string LevelsNotChecked => T("Levels could not be checked; see the list.", "No se pudieron revisar los niveles; vea la lista.");

    public static string OnWrongLevel(int n) => P(n,
        "{0} element is on the wrong level.", "{0} elements are on the wrong level.",
        "{0} elemento está en el nivel incorrecto.", "{0} elementos están en el nivel incorrecto.");

    /// <summary>The level headline when no element is on the wrong level but some are to review.</summary>
    public static string LevelsToReview(int n) => P(n,
        "No element is on the wrong level; {0} to review.", "No element is on the wrong level; {0} to review.",
        "Ningún elemento está en el nivel incorrecto; hay {0} por revisar.", "Ningún elemento está en el nivel incorrecto; hay {0} por revisar.");

    /// <summary>After the level headline: how many of the other rules have fails or items to review.</summary>
    public static string OtherRules(int n) => n == 0
        ? T("No other rule needs attention.", "Ninguna otra regla requiere atención.")
        : P(n, "{0} other rule needs attention.", "{0} other rules need attention.",
            "Otra regla requiere atención.", "Otras {0} reglas requieren atención.");

    /// <summary>One count in a rule's summary line, worded for the kind of rule: "17 below the minimum".</summary>
    public static string SummaryCount(RuleType type, Status s, int n) => s switch
    {
        Core.Status.Pass => F("{0} OK", "{0} sin problemas", n),
        Core.Status.Warning => F("{0} to review", "{0} por revisar", n),
        Core.Status.CannotCheck => F("{0} not checked", "{0} sin verificar", n),
        _ => type switch
        {
            RuleType.Level => F("{0} on the wrong level", "{0} en el nivel incorrecto", n),
            // A required rule only fails when the property is there but empty; a missing property is "not checked".
            RuleType.Required => F("{0} empty", "{0} sin valor", n),
            _ => F("{0} below the minimum", "{0} por debajo del mínimo", n),
        },
    };

    /// <summary>A rule's summary line: "Walls are on the right level — 266 OK · 2 not checked".</summary>
    public static string SummaryLine(string title, string counts) => F("{0} — {1}", "{0} — {1}", title, counts);

    public static string SummaryNoElements(string title) =>
        F("{0} — no elements of this kind", "{0} — no hay elementos de este tipo", title);

    /// <summary>Rules whose category this plugin cannot read. Both lists are rules.json keys, shown as written.</summary>
    public static string UnsupportedCategories(int count, string categories, string supported) => P(count,
        "Not checked, category not supported: {1}. Use {2} (these English names work in any Revit language).",
        "Not checked, categories not supported: {1}. Use {2} (these English names work in any Revit language).",
        "Sin revisar, categoría no admitida: {1}. En rules.json use {2} (estos nombres en inglés funcionan con Revit en cualquier idioma).",
        "Sin revisar, categorías no admitidas: {1}. En rules.json use {2} (estos nombres en inglés funcionan con Revit en cualquier idioma).",
        categories, supported);

    public static string RoomsNotPlaced(int n) => P(n,
        "Left out: {0} room not placed in any plan (only in schedules).",
        "Left out: {0} rooms not placed in any plan (only in schedules).",
        "Se excluyó {0} habitación no colocada en ninguna vista de planta (solo en tablas de planificación).",
        "Se excluyeron {0} habitaciones no colocadas en ninguna vista de planta (solo en tablas de planificación).");

    public static string RoomsNotEnclosed(int n) => P(n,
        "Left out: {0} room not enclosed (no area).",
        "Left out: {0} rooms not enclosed (no area).",
        "Se excluyó {0} habitación no cerrada (sin área).",
        "Se excluyeron {0} habitaciones no cerradas (sin área).");

    /// <summary>The example under a rule in the fallback summary.</summary>
    public static string Example(string element, long id, string message) =>
        F("e.g. {0} (id {1}): {2}", "p. ej., {0} (id {1}): {2}", element, id, message);

    public static string ReportSaved(string path) => F("Report saved: {0}", "Informe guardado: {0}", path);

    public static string ReportNotSaved(string detail) =>
        F("The CSV report could not be saved: {0}", "No se pudo guardar el informe CSV: {0}", detail);

    // ---- Ribbon (App) -----------------------------------------------------------------------------

    public static string CheckPanel => T("Review", "Revisión");
    public static string CheckButton => T("Check\nmodel", "Revisar\nmodelo");

    public static string CheckButtonTip => T(
        "Checks the open model before you send it, and selects the elements that need fixing.",
        "Revisa el modelo abierto antes de enviarlo y selecciona los elementos que hay que corregir.");

    /// <summary>Under the Check panel's drop-down arrow, so it is not mistaken for part of the normal check.</summary>
    public static string TestButton => T("Build test model (demo)", "Crear modelo de prueba (demo)");

    public static string TestButtonTip => T(
        "In a new, empty project: builds a small model with three planted mistakes, to try Check model on.",
        "En un proyecto nuevo y vacío: crea un modelo pequeño con tres errores intencionales, para probar Revisar modelo.");

    // ---- Results panel (ResultsPanel) -------------------------------------------------------------

    public static string FirstHeadline => T("Open a project and click Check model.", "Abra un proyecto y haga clic en Revisar modelo.");

    public static string Checked(string model, DateTime at) =>
        F("{0} · checked {1:HH:mm:ss}", "{0} · revisado {1:HH:mm:ss}", model, at);

    public static string SummaryLineTip => T("Show this rule in the list below", "Mostrar esta regla en la lista de abajo");

    /// <summary>The panel's first button before any check; it reads Check again afterwards.</summary>
    public static string CheckModelFirst => T("Check model", "Revisar modelo");
    public static string CheckModelFirstTip => T("Check the open model", "Revisa el modelo abierto");

    /// <summary>The headline while a check runs, so the button never looks dead.</summary>
    public static string Checking => T("Checking…", "Revisando…");

    public static string CheckAgain => T("Check again", "Revisar de nuevo");
    public static string CheckAgainTip => T("Run the check again after fixing", "Vuelve a ejecutar la revisión después de corregir");
    public static string ColourInView => T("Colour in view", "Colorear en la vista");

    public static string ColourInViewTip => T(
        "Fail = red, to review = yellow, in the active view. Only the chosen rule is coloured.",
        "Falla = rojo, por revisar = amarillo, en la vista activa. Solo se colorea la regla elegida.");

    public static string ClearColours => T("Clear colours", "Quitar colores");

    public static string ClearColoursTip => T(
        "Put back the colours the elements had before, in every view that was coloured",
        "Devuelve a los elementos los colores que tenían antes, en todas las vistas que se colorearon");

    public static string OpenReport => T("Open report", "Abrir informe");
    public static string OpenReportTip => T("Open the full report of this check in Excel", "Abre en Excel el informe completo de esta revisión");
    public static string RuleLabelCaption => T("Rule", "Regla");
    public static string AllRules => T("All rules", "Todas las reglas");

    public static string RowHint => T("Click a row to show the element in the view.",
        "Haga clic en una fila para mostrar el elemento en la vista.");

    /// <summary>
    /// The line above the list that says which element the view shows: "Showing: RC 10cm · B1F · Fail: …".
    /// The level part is left out when the element has no level.
    /// </summary>
    public static string Showing(string element, string? level, string status, string problem) =>
        string.IsNullOrWhiteSpace(level)
            ? F("Showing: {0} · {1}: {2}", "Mostrando: {0} · {1}: {2}", element, status, problem)
            : F("Showing: {0} · {1} · {2}: {3}", "Mostrando: {0} · {1} · {2}: {3}", element, level, status, problem);

    /// <summary>Added to the line for a pass row, so a correct element is not mistaken for a problem.</summary>
    public static string NothingToFix => T("Nothing to fix here.", "No hay nada que corregir.");

    public static string ShownInMagenta => T("Shown in magenta in the view. Stop showing before you save.",
        "Se muestra en magenta en la vista. Pulse Dejar de mostrar antes de guardar.");

    public static string NotVisibleOnlySelected => T("Not drawn in this view, so it is only selected (Revit may open another view).",
        "No aparece en esta vista: solo queda seleccionado (Revit puede abrir otra vista).");

    public static string NoHighlightOnlySelected => T("This view cannot show magenta, so the element is selected (blue outline) instead.",
        "Esta vista no admite el magenta: el elemento queda seleccionado (contorno azul).");

    /// <summary>Rooms are drawn only through subcategories that are off by default, so they are selected instead.</summary>
    public static string RoomOnlySelected => T("Rooms cannot show magenta, so the room is selected (blue outline) instead.",
        "Las habitaciones no admiten el magenta: la habitación queda seleccionada (contorno azul).");

    /// <summary>The Showing line after a new check: the old status may no longer be true.</summary>
    public static string StillShownFromBefore => T("Still shown in magenta from your last click. Click a row to update it, or Stop showing.",
        "Sigue en magenta desde su último clic. Haga clic en una fila para actualizarlo, o en Dejar de mostrar.");

    public static string SelectedToEdit => T("Selected: change it in the Properties palette.",
        "Seleccionado: cámbielo en la paleta Propiedades.");

    public static string SelectToEdit => T("Select to edit", "Seleccionar para editar");
    public static string StopShowing => T("Stop showing", "Dejar de mostrar");

    public static string NothingCheckedInModel => T("Nothing was checked in this model.", "No se revisó nada en este modelo.");

    public static string NothingToShow => T("Nothing to show. Tick more boxes above, or choose another rule.",
        "No hay nada que mostrar. Marque más casillas arriba o elija otra regla.");

    public static string ResultsTitle => T("Results", "Resultados");
    public static string ReportTitle => T("Report", "Informe");

    public static string ReportNotOpened(string detail, string path) =>
        F("The report could not be opened: {0}\n\n{1}", "No se pudo abrir el informe: {0}\n\n{1}", detail, path);

    // ---- Panel actions (PanelHandlers) ------------------------------------------------------------

    public static string CheckFirst => T("Open a project and click Check model first.",
        "Primero abra un proyecto y haga clic en Revisar modelo.");

    public static string OtherModel(string resultsModel, string openModel) =>
        F("These results belong to \"{0}\". Click Check again to check \"{1}\".",
            "Estos resultados son de \"{0}\". Haga clic en Revisar de nuevo para revisar \"{1}\".", resultsModel, openModel);

    public static string ElementGone => T("This element no longer exists. Click Check again to refresh the list.",
        "Este elemento ya no existe. Haga clic en Revisar de nuevo para actualizar la lista.");

    public static string CannotZoom(string detail) =>
        F("Revit could not select or zoom to this element. Open a plan, section or 3D view where it is visible.\n\n{0}",
            "Revit no pudo seleccionar este elemento ni hacer zoom en él. Abra una vista de planta, de sección o 3D en la que se vea.\n\n{0}",
            detail);

    public static string ColoursNotChanged => T(
        "The colours could not be changed (this view may be owned by another user). Nothing was changed.",
        "No se pudieron cambiar los colores (puede que esta vista pertenezca a otro usuario). No se modificó nada.");

    public static string OpenProjectFirst => T("Open a project first.", "Primero abra un proyecto.");

    public static string ColoursFailed(string detail) =>
        F("The colours could not be changed.\n\n{0}", "No se pudieron cambiar los colores.\n\n{0}", detail);

    public static string ViewCannotShowColours => T(
        "This view cannot show colours. Open a plan, section or 3D view and try again.",
        "Esta vista no puede mostrar colores. Abra una vista de planta, de sección o 3D e inténtelo de nuevo.");

    public static string NotColoured(int n) => P(n,
        "{0} element could not be coloured.", "{0} elements could not be coloured.",
        "No se pudo colorear {0} elemento.", "No se pudieron colorear {0} elementos.");

    public static string NoColoursToClear => T("No colours to clear.", "No hay colores que quitar.");

    /// <summary>Views Clear colours had to leave as they are (owned by another user, or Revit refused the change).</summary>
    public static string ViewsNotCleared(int n) => P(n,
        "{0} view could not be cleared (it may be owned by another user). Its colours were left as they are.",
        "{0} views could not be cleared (they may be owned by another user). Their colours were left as they are.",
        "No se pudieron quitar los colores de {0} vista (puede que pertenezca a otro usuario). Sus colores quedaron como estaban.",
        "No se pudieron quitar los colores de {0} vistas (puede que pertenezcan a otro usuario). Sus colores quedaron como estaban.");

    public static string ColoursCleared(int elements, int views)
    {
        var args = new object?[] { elements, views };
        return (elements == 1, views == 1) switch
        {
            (true, true) => F("Colours cleared from {0} element in {1} view.", "Se quitaron los colores de {0} elemento en {1} vista.", args),
            (true, false) => F("Colours cleared from {0} element in {1} views.", "Se quitaron los colores de {0} elemento en {1} vistas.", args),
            (false, true) => F("Colours cleared from {0} elements in {1} view.", "Se quitaron los colores de {0} elementos en {1} vista.", args),
            _ => F("Colours cleared from {0} elements in {1} views.", "Se quitaron los colores de {0} elementos en {1} vistas.", args),
        };
    }

    /// <summary>Names shown in Revit's Undo list.</summary>
    public static string UndoColour => T("Before You Send: colour results", "Before You Send: colorear resultados");
    public static string UndoRecolour => T("Before You Send: update colours", "Before You Send: actualizar colores");
    public static string UndoClear => T("Before You Send: clear colours", "Before You Send: quitar colores");
    public static string UndoShowElement => T("Before You Send: show element", "Before You Send: mostrar elemento");
    public static string UndoStopShowing => T("Before You Send: stop showing element", "Before You Send: dejar de mostrar elemento");
    public static string UndoBuildTestModel => T("Build Before You Send test model", "Crear modelo de prueba de Before You Send");

    /// <summary>Names of the panel's actions, as Revit may list them.</summary>
    public static string ZoomActionName => T("Before You Send: zoom to element", "Before You Send: hacer zoom en el elemento");
    public static string RecheckActionName => T("Before You Send: check again", "Before You Send: revisar de nuevo");
    public static string ShowActionName => T("Before You Send: select or stop showing", "Before You Send: seleccionar o dejar de mostrar");
    public static string ColourActionName => T("Before You Send: colour results", "Before You Send: colorear resultados");

    // ---- Test model (BuildTestModelCommand) -------------------------------------------------------

    public static string TestModelTitle => T("Build test model", "Crear modelo de prueba");

    public static string TestModelFailed(string detail) =>
        F("The test model could not be built, so nothing was added.\n\n{0}",
            "No se pudo crear el modelo de prueba, así que no se agregó nada.\n\n{0}", detail);

    public static string TestModelNeedsProject => T(
        "Create a new, empty project first (File → New → Project), then click Build test model.",
        "Primero cree un proyecto nuevo y vacío (Archivo → Nuevo → Proyecto) y luego haga clic en Crear modelo de prueba.");

    public static string TestModelHasWalls => T(
        "This project already has walls. The test model is only built in a new, empty project, so nothing of yours is changed.",
        "Este proyecto ya tiene muros. El modelo de prueba solo se crea en un proyecto nuevo y vacío, para no modificar nada de su trabajo.");

    public static string TestModelBadTemplate => T(
        "This template has no basic wall type or no ordinary door family. Use the DefaultMetric template (Templates → English).",
        "Esta plantilla no tiene un tipo de muro básico o una familia de puerta común. Use la plantilla DefaultMetric (Plantillas → English).");

    public static string TestModelBuilt(string ground, string upper) =>
        F("Test model built: 5 walls, 2 doors and 1 room on {0}.\n\n" +
          "Three planted mistakes:\n" +
          "  1. The west wall has no fire rating.\n" +
          "  2. One door is 762 mm wide (minimum 900).\n" +
          "  3. One wall is assigned to {0} but stands on {1}.\n\n" +
          "Now click Check model: it should find exactly these three.",
          "Modelo de prueba creado: 5 muros, 2 puertas y 1 habitación en {0}.\n\n" +
          "Tres errores intencionales:\n" +
          "  1. El muro oeste no tiene Resistencia al fuego.\n" +
          "  2. Una puerta mide 762 mm de ancho (mínimo 900).\n" +
          "  3. Un muro está asignado a {0}, pero está sobre {1}.\n\n" +
          "Ahora haga clic en Revisar modelo: debería encontrar exactamente estos tres.",
          ground, upper);

    public static string TestModelNote => T("Note:", "Nota:");

    public static string NoFireRatingAccepted => T(
        "The rated wall type did not accept a fire rating, so all walls will fail that rule.",
        "El tipo de muro con resistencia al fuego no aceptó un valor de Resistencia al fuego, así que ningún muro cumplirá esa regla.");

    public static string NoWidthAccepted => T(
        "This door family did not accept new widths, so the door-width result may differ.",
        "Esta familia de puertas no aceptó anchos nuevos, así que el resultado del ancho de puerta puede ser distinto.");

    /// <summary>Names of what the test model adds to the project.</summary>
    public static string TestWallRated => T("BYS wall 200 - rated", "BYS muro 200 - con RF");
    public static string TestWallUnrated => T("BYS wall 200 - no rating", "BYS muro 200 - sin RF");
    public static string TestDoorWide => T("BYS door 915 x 2100", "BYS puerta 915 x 2100");
    public static string TestDoorNarrow => T("BYS door 762 x 2100", "BYS puerta 762 x 2100");
    public static string TestRoomName => T("Studio", "Estudio");
    public static string TestUpperLevel => T("BYS Level 2", "BYS Nivel 2");
}
