using System.Windows.Input;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using Autodesk.Revit.UI;
using ModelChecker.Core;
using Color = System.Windows.Media.Color;
using ComboBox = System.Windows.Controls.ComboBox;
using Grid = System.Windows.Controls.Grid;

namespace ModelChecker.Revit;

/// <summary>
/// The dockable "Before You Send" panel: headline, one summary line per rule (click one to show that
/// rule), rule choice, status filters, a line saying which element the view shows, one entry per result
/// (worst first), click an entry to show the element in the view, and buttons to check (again), colour
/// the view, clear colours and open the report.
///
/// The panel lives outside Revit's command context, so every action that touches Revit is passed to
/// Revit through an ExternalEvent (Revit runs it when it is safe to do so).
/// </summary>
public static class ResultsPanel
{
    public static readonly DockablePaneId PaneId = new(new Guid("b2f1c0de-7a3e-4c55-9d2a-5e1f3b7c9a41"));

    private static ResultsPage? page;
    private static ExternalEvent? zoomEvent, colourEvent, recheckEvent, showEvent;
    private static readonly ZoomHandler zoom = new();
    private static readonly ShowHandler show = new();
    private static readonly ColourHandler colour = new();
    private static readonly RecheckHandler recheck = new();

    /// <summary>The latest successful check, used by zoom and colour.</summary>
    public static CheckOutcome? Latest { get; private set; }

    /// <summary>Called once when Revit starts.</summary>
    public static void Register(UIControlledApplication application)
    {
        page = new ResultsPage();
        application.RegisterDockablePane(PaneId, "Before You Send", new Provider(page));
        zoomEvent = ExternalEvent.Create(zoom);
        colourEvent = ExternalEvent.Create(colour);
        recheckEvent = ExternalEvent.Create(recheck);
        showEvent = ExternalEvent.Create(show);
    }

    /// <summary>Puts a new outcome in the panel and opens it; falls back to a summary window if it cannot.</summary>
    public static void Show(UIApplication app, CheckOutcome outcome)
    {
        Update(outcome);
        try
        {
            app.GetDockablePane(PaneId).Show();
        }
        catch (Exception)
        {
            var dialog = new TaskDialog(Texts.ResultsTitle)
            {
                MainInstruction = outcome.Headline,
                MainContent = outcome.SummaryText,
                FooterText = outcome.ReportNote,
            };
            dialog.Show();
        }
    }

    public static void Update(CheckOutcome outcome)
    {
        Latest = outcome;
        page?.Show(outcome);
    }

    public static void RequestZoom(long elementId)
    {
        zoom.ElementId = elementId;
        zoomEvent?.Raise();
    }

    /// <summary>The rule chosen in the panel; null means all rules.</summary>
    public static string? ChosenRule => page?.ChosenRule;

    public static void RequestColours(bool apply)
    {
        colour.Apply = apply;
        colour.RuleId = ChosenRule;
        colourEvent?.Raise();
    }

    /// <summary>Check model / Check again. False if Revit did not take the request.</summary>
    public static bool RequestRecheck() => recheckEvent?.Raise() == ExternalEventRequest.Accepted;

    /// <summary>The check stopped with a message: the headline goes back to what it said before.</summary>
    public static void CheckDidNotRun() => page?.RestoreHeadline();

    /// <summary>Select to edit: the shown element becomes a normal selection, for the Properties palette.</summary>
    public static void RequestSelect(long elementId)
    {
        show.ElementId = elementId;
        show.Select = true;
        showEvent?.Raise();
    }

    public static void RequestStopShowing()
    {
        show.Select = false;
        showEvent?.Raise();
    }

    /// <summary>What the view does with the clicked element (shown in magenta, only selected, …).</summary>
    public static void ShowNote(string note, bool highlighted) => page?.ShowNote(note, highlighted);

    public static void HideShowing() => page?.HideShowing();

    private sealed class Provider(ResultsPage content) : IDockablePaneProvider
    {
        public void SetupDockablePane(DockablePaneProviderData data)
        {
            data.FrameworkElement = content;
            data.InitialState = new DockablePaneState { DockPosition = DockPosition.Right };
        }
    }
}

/// <summary>One entry of the results list.</summary>
public sealed class ResultRow
{
    public required long Id { get; init; }
    public required string Status { get; init; }
    public required Brush StatusBrush { get; init; }
    public required string Rule { get; init; }
    public required string Element { get; init; }
    public required string Level { get; init; }
    public required string Message { get; init; }
    public required ModelChecker.Core.Status Kind { get; init; }

    /// <summary>The rule line is shown only when the list mixes several rules.</summary>
    public required Visibility RuleVisibility { get; init; }
}

/// <summary>The panel's content, built in code so every part is visible in one file.</summary>
public sealed class ResultsPage : Page
{
    private static readonly Brush Red = new SolidColorBrush(Color.FromRgb(200, 30, 30));
    private static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(176, 120, 0));
    private static readonly Brush Grey = new SolidColorBrush(Color.FromRgb(110, 110, 110));
    private static readonly Brush Green = new SolidColorBrush(Color.FromRgb(30, 130, 60));
    private static readonly Brush DarkText = new SolidColorBrush(Color.FromRgb(34, 34, 34));

    /// <summary>
    /// Each result takes two lines: status, element and level on the first, the problem underneath
    /// (wrapped, so the narrow panel never needs scrolling sideways), and the rule in small grey text
    /// when all rules are listed together. STATUS_WIDTH is the status column, sized to the longest
    /// status word of the language (Spanish words are longer), and the lines below are indented by it.
    /// </summary>
    private const string RowTemplate = """
        <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
          <StackPanel Margin="0,4,0,4">
            <DockPanel>
              <TextBlock DockPanel.Dock="Left" Width="STATUS_WIDTH" Text="{Binding Status}" Foreground="{Binding StatusBrush}" FontWeight="SemiBold" TextTrimming="CharacterEllipsis" ToolTip="{Binding Status}"/>
              <TextBlock DockPanel.Dock="Right" Margin="8,0,0,0" MaxWidth="90" Text="{Binding Level}" Foreground="#666666" TextTrimming="CharacterEllipsis" ToolTip="{Binding Level}"/>
              <TextBlock Text="{Binding Element}" FontWeight="SemiBold" TextTrimming="CharacterEllipsis" ToolTip="{Binding Element}"/>
            </DockPanel>
            <TextBlock Margin="STATUS_WIDTH,1,0,0" Text="{Binding Message}" TextWrapping="Wrap"/>
            <TextBlock Margin="STATUS_WIDTH,1,0,0" Text="{Binding Rule}" Foreground="#777777" FontSize="11" TextWrapping="Wrap" Visibility="{Binding RuleVisibility}"/>
          </StackPanel>
        </DataTemplate>
        """;

    /// <summary>Rule names are long and the panel is narrow: cut with "…" and show the full name on hover.</summary>
    private const string RuleTemplate = """
        <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
          <TextBlock Text="{Binding Label}" TextTrimming="CharacterEllipsis" ToolTip="{Binding Label}"/>
        </DataTemplate>
        """;

    /// <summary>One choice in the rule list. Id null = all rules.</summary>
    public sealed record RuleChoice(string? Id, string Label);

    private readonly TextBlock title = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, Text = "Before You Send" };
    private readonly TextBlock headline = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Text = Texts.FirstHeadline };
    private readonly TextBlock meta = new() { Foreground = Grey, FontSize = 11, TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox ruleChoice = new() { Margin = new Thickness(0, 2, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
    /// <summary>One line per rule. Capped in height so the results list below always keeps room.</summary>
    private readonly StackPanel summaryLines = new();
    private readonly ScrollViewer summaryBox = new()
    {
        MaxHeight = 220,
        Margin = new Thickness(0, 6, 0, 0),
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Visibility = Visibility.Collapsed,
    };
    private readonly CheckBox showFail = new() { IsChecked = true, Margin = new Thickness(0, 0, 10, 0) };
    private readonly CheckBox showReview = new() { IsChecked = true, Margin = new Thickness(0, 0, 10, 0) };
    private readonly CheckBox showUnread = new() { IsChecked = false, Margin = new Thickness(0, 0, 10, 0) };
    private readonly CheckBox showPass = new() { IsChecked = false };
    private readonly ListBox list = new();
    private readonly TextBlock empty = new() { Foreground = Grey, Margin = new Thickness(4, 8, 4, 8), TextWrapping = TextWrapping.Wrap };
    private readonly Button openReport;
    private readonly Button checkButton;

    /// <summary>The "Showing: …" line between the filters and the list, with a magenta edge like the view.</summary>
    private static readonly Brush MagentaEdge = new SolidColorBrush(Color.FromRgb(200, 0, 200));
    private readonly Border showingBox = new()
    {
        BorderBrush = MagentaEdge,
        BorderThickness = new Thickness(3, 0, 0, 0),
        Background = new SolidColorBrush(Color.FromRgb(252, 242, 252)),
        Padding = new Thickness(6, 3, 4, 4),
        Margin = new Thickness(0, 2, 0, 6),
        Visibility = Visibility.Collapsed,
    };
    private readonly TextBlock showingText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock showingNote = new() { Foreground = Grey, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
    private readonly TextBlock selectLink = new() { FontSize = 11, Margin = new Thickness(0, 2, 12, 0) };
    private readonly TextBlock stopLink = new() { FontSize = 11, Margin = new Thickness(0, 2, 0, 0) };
    private long shownId;

    /// <summary>True while the shown element is magenta in the view (not only selected).</summary>
    private bool shownMagenta;
    private string? headlineBefore;
    private Brush? headlineBrushBefore;
    private CheckOutcome? outcome;
    private bool rebuildingRules;

    public ResultsPage()
    {
        Background = Brushes.White;
        Title = "Before You Send";

        var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        // Reads Check model before the first check and Check again after; it runs the check either way.
        checkButton = MakeButton(Texts.CheckModelFirst, Texts.CheckModelFirstTip, StartCheck);
        buttons.Children.Add(checkButton);
        // The handlers put the shown element's look back first, so the Showing line goes too.
        buttons.Children.Add(MakeButton(Texts.ColourInView, Texts.ColourInViewTip, () => { HideShowing(); ResultsPanel.RequestColours(true); }));
        buttons.Children.Add(MakeButton(Texts.ClearColours, Texts.ClearColoursTip, () => { HideShowing(); ResultsPanel.RequestColours(false); }));
        openReport = MakeButton(Texts.OpenReport, Texts.OpenReportTip, OpenReport);
        buttons.Children.Add(openReport);

        var ruleLabel = new TextBlock { Text = Texts.RuleLabelCaption, Foreground = Grey, FontSize = 11, Margin = new Thickness(0, 6, 0, 0) };
        ruleChoice.ItemTemplate = (DataTemplate)XamlReader.Parse(RuleTemplate);
        ruleChoice.SelectionChanged += (_, _) =>
        {
            if (!rebuildingRules)
                ShowRule();
        };

        var filters = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) };
        foreach (var box in new[] { showFail, showReview, showUnread, showPass })
        {
            box.Click += (_, _) => Refresh();
            filters.Children.Add(box);
        }

        var statusWidth = StatusColumnWidth().ToString(System.Globalization.CultureInfo.InvariantCulture);
        list.ItemTemplate = (DataTemplate)XamlReader.Parse(RowTemplate.Replace("STATUS_WIDTH", statusWidth));
        list.SelectionMode = SelectionMode.Single;
        list.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(list, true);
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        // Every click zooms, even on the row that is already selected (SelectionChanged would not fire then).
        list.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if ((e.OriginalSource as FrameworkElement)?.DataContext is ResultRow row)
                ShowRow(row);
        };
        // Enter only, not the arrow keys: each show is an Undo step and marks the model as changed.
        list.KeyUp += (_, e) =>
        {
            if (e.Key == Key.Enter && list.SelectedItem is ResultRow row)
                ShowRow(row);
        };

        selectLink.Inlines.Add(MakeLink(Texts.SelectToEdit, () => ResultsPanel.RequestSelect(shownId)));
        stopLink.Inlines.Add(MakeLink(Texts.StopShowing, () => { HideShowing(); ResultsPanel.RequestStopShowing(); }));
        var links = new WrapPanel();
        links.Children.Add(selectLink);
        links.Children.Add(stopLink);
        var showingLines = new StackPanel();
        showingLines.Children.Add(showingText);
        showingLines.Children.Add(showingNote);
        showingLines.Children.Add(links);
        showingBox.Child = showingLines;

        var hint = new TextBlock { Foreground = Grey, FontSize = 11, TextWrapping = TextWrapping.Wrap, Text = Texts.RowHint };

        summaryBox.Content = summaryLines;

        var top = new StackPanel { Margin = new Thickness(10, 10, 10, 0) };
        top.Children.Add(title);
        top.Children.Add(headline);
        top.Children.Add(summaryBox);
        top.Children.Add(meta);
        top.Children.Add(buttons);
        top.Children.Add(ruleLabel);
        top.Children.Add(ruleChoice);
        top.Children.Add(filters);
        top.Children.Add(showingBox);

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var middle = new Grid { Margin = new Thickness(10, 0, 10, 0) };
        middle.Children.Add(list);
        middle.Children.Add(empty);
        Grid.SetRow(top, 0);
        Grid.SetRow(middle, 1);
        hint.Margin = new Thickness(10, 6, 10, 10);
        Grid.SetRow(hint, 2);
        layout.Children.Add(top);
        layout.Children.Add(middle);
        layout.Children.Add(hint);
        Content = layout;

        RebuildRules();
        ShowRule();
    }

    public void Show(CheckOutcome result)
    {
        outcome = result;
        headlineBefore = null;
        headline.Text = result.Headline;
        headline.Foreground = result.HeadlineIsAlarm ? Red : Brushes.Black;
        checkButton.Content = Texts.CheckAgain;
        checkButton.ToolTip = Texts.CheckAgainTip;
        // After the ribbon's Check model (a read-only command that cannot change the view) the shown element
        // keeps its magenta, but its old status may be out of date: the line then only says it is still shown.
        if (showingBox.Visibility == Visibility.Visible)
            StillShownFromBefore();
        meta.Text = Texts.Checked(result.ModelTitle, result.CheckedAt) +
                    (result.ReportPath == null ? " · " + result.ReportNote : "");
        openReport.IsEnabled = result.ReportPath != null;
        ShowSummary(Overview.Lines(result.Summary));
        RebuildRules();
        ShowRule();
    }

    /// <summary>
    /// A row was clicked: the line says at once which element is meant and why; Revit then shows it and
    /// the note under the line says how (magenta, or only selected).
    /// </summary>
    internal void ShowRow(ResultRow row)
    {
        shownId = row.Id;
        var line = ElementFocus.InfoLine(row.Element, row.Level, row.Kind, row.Message);
        var pass = row.Kind == ModelChecker.Core.Status.Pass;
        showingText.Text = pass ? "✓ " + line : line;
        showingText.Foreground = pass ? Green : DarkText;
        showingNote.Text = "";
        showingNote.Visibility = Visibility.Collapsed;
        selectLink.Visibility = Visibility.Visible;
        stopLink.Visibility = Visibility.Collapsed;
        shownMagenta = false;
        showingBox.Visibility = Visibility.Visible;
        ResultsPanel.RequestZoom(row.Id);
    }

    /// <summary>A new check ran: no old status in the line, only that the magenta is still there.</summary>
    private void StillShownFromBefore()
    {
        if (!shownMagenta)
        {
            HideShowing(); // only selected: nothing is left in the view to explain
            return;
        }
        showingText.Text = Texts.StillShownFromBefore;
        showingText.Foreground = DarkText;
        showingNote.Text = "";
        showingNote.Visibility = Visibility.Collapsed;
        selectLink.Visibility = Visibility.Collapsed;
        stopLink.Visibility = Visibility.Visible;
    }

    /// <summary>What Revit did with the element; Stop showing only while it is magenta.</summary>
    internal void ShowNote(string note, bool highlighted)
    {
        if (showingBox.Visibility != Visibility.Visible)
            return;
        showingNote.Text = note;
        showingNote.Visibility = string.IsNullOrEmpty(note) ? Visibility.Collapsed : Visibility.Visible;
        stopLink.Visibility = highlighted ? Visibility.Visible : Visibility.Collapsed;
        shownMagenta = highlighted;
    }

    internal void HideShowing()
    {
        showingBox.Visibility = Visibility.Collapsed;
        showingText.Text = "";
        showingNote.Text = "";
        shownMagenta = false;
    }

    /// <summary>Check model / Check again: says "Checking…" at once, so the click never looks dead.</summary>
    private void StartCheck()
    {
        HideShowing();
        ShowChecking();
        if (!ResultsPanel.RequestRecheck())
            RestoreHeadline();
    }

    internal void ShowChecking()
    {
        if (headlineBefore == null)
        {
            headlineBefore = headline.Text;
            headlineBrushBefore = headline.Foreground;
        }
        headline.Text = Texts.Checking;
        headline.Foreground = Brushes.Black;
    }

    internal void RestoreHeadline()
    {
        if (headlineBefore == null)
            return;
        headline.Text = headlineBefore;
        headline.Foreground = headlineBrushBefore ?? Brushes.Black;
        headlineBefore = null;
    }

    /// <summary>
    /// The summary under the headline: a coloured sign (red ✗, amber !, green ✓, grey –) and the rule's
    /// counts in dark text, wrapped to the panel's width. Clicking a line chooses that rule below.
    /// </summary>
    private void ShowSummary(IReadOnlyList<SummaryLine> lines)
    {
        summaryLines.Children.Clear();
        foreach (var line in lines)
        {
            var sign = new TextBlock
            {
                Text = line.Symbol,
                Width = 16,
                FontWeight = FontWeights.Bold,
                Foreground = line.Icon switch
                {
                    SummaryIcon.Problem => Red,
                    SummaryIcon.Attention => Amber,
                    SummaryIcon.Ok => Green,
                    _ => Grey,
                },
            };
            var text = new TextBlock { Text = line.Text, TextWrapping = TextWrapping.Wrap, Foreground = DarkText };
            DockPanel.SetDock(sign, Dock.Left);

            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = Texts.SummaryLineTip };
            row.Children.Add(sign);
            row.Children.Add(text);
            var ruleId = line.RuleId;
            row.MouseLeftButtonUp += (_, _) => ChooseRule(ruleId);
            summaryLines.Children.Add(row);
        }
        summaryBox.Visibility = lines.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Chooses a rule in the rule list (which then updates the filters and the list).</summary>
    private void ChooseRule(string ruleId)
    {
        var choice = ruleChoice.Items.Cast<RuleChoice>().FirstOrDefault(c => c.Id == ruleId);
        if (choice != null)
            ruleChoice.SelectedItem = choice;
    }

    /// <summary>The chosen rule's id, or null for all rules.</summary>
    internal string? ChosenRule => (ruleChoice.SelectedItem as RuleChoice)?.Id;

    /// <summary>Fills the rule list from the latest check, keeping the rule that was chosen before.</summary>
    private void RebuildRules()
    {
        var keep = ChosenRule;
        rebuildingRules = true;
        ruleChoice.Items.Clear();

        var summary = outcome?.Summary ?? Array.Empty<RuleSummary>();
        var total = new RuleSummary(new Rule("", Texts.AllRules, "", RuleType.Required, "", null, null),
            summary.Sum(s => s.Pass), summary.Sum(s => s.Warning), summary.Sum(s => s.Fail), summary.Sum(s => s.CannotCheck));
        ruleChoice.Items.Add(new RuleChoice(null, outcome == null ? Texts.AllRules : ResultList.RuleLabel(total)));
        foreach (var s in summary)
            ruleChoice.Items.Add(new RuleChoice(s.Rule.Id, ResultList.RuleLabel(s)));

        ruleChoice.SelectedItem = ruleChoice.Items.Cast<RuleChoice>().FirstOrDefault(i => i.Id == keep)
                                  ?? ruleChoice.Items[0];
        rebuildingRules = false;
    }

    /// <summary>A different rule was chosen: the status counts and the list follow it.</summary>
    private void ShowRule()
    {
        var results = outcome == null ? Enumerable.Empty<CheckResult>() : ResultList.ForRule(outcome.Results, ChosenRule);
        UpdateFilterLabels(ResultList.Counts(results));
        Refresh();
    }

    private void UpdateFilterLabels(IReadOnlyDictionary<Status, int> counts)
    {
        int Count(Status s) => counts.TryGetValue(s, out var n) ? n : 0;
        showFail.Content = Texts.Filter(Status.Fail, Count(Status.Fail));
        showReview.Content = Texts.Filter(Status.Warning, Count(Status.Warning));
        showUnread.Content = Texts.Filter(Status.CannotCheck, Count(Status.CannotCheck));
        showPass.Content = Texts.Filter(Status.Pass, Count(Status.Pass));
    }

    private void Refresh()
    {
        // Built as one list and handed over once: adding 2,000+ rows one by one makes the panel stutter.
        var rows = new List<ResultRow>();
        var show = new HashSet<Status>();
        if (showFail.IsChecked == true) show.Add(Status.Fail);
        if (showReview.IsChecked == true) show.Add(Status.Warning);
        if (showUnread.IsChecked == true) show.Add(Status.CannotCheck);
        if (showPass.IsChecked == true) show.Add(Status.Pass);

        if (outcome != null)
        {
            var ruleLine = ChosenRule == null ? Visibility.Visible : Visibility.Collapsed;
            foreach (var r in ResultList.Rows(outcome.Results, show, ChosenRule))
            {
                rows.Add(new ResultRow
                {
                    Id = r.ElementId,
                    Status = CsvReport.StatusText(r.Status),
                    StatusBrush = r.Status switch { Status.Fail => Red, Status.Warning => Amber, Status.Pass => Green, _ => Grey },
                    Rule = r.RuleTitle,
                    Element = r.ElementName,
                    Level = r.Level ?? "",
                    Message = r.Message,
                    Kind = r.Status,
                    RuleVisibility = ruleLine,
                });
            }
        }

        list.ItemsSource = rows;

        empty.Text = outcome == null
            ? "" // the headline already says what to do
            : rows.Count == 0
                ? (outcome.Results.Count == 0 ? Texts.NothingCheckedInModel : Texts.NothingToShow)
                : "";
        empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        list.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Opens the report in Excel if it is installed. Otherwise shows the file in its folder, because
    /// .csv files may be set to open in a code editor on this computer.
    /// </summary>
    private void OpenReport()
    {
        if (outcome?.ReportPath is not { } path || !File.Exists(path))
            return;
        try
        {
            var excel = ExcelPath();
            if (excel != null)
                Process.Start(new ProcessStartInfo(excel) { ArgumentList = { path }, UseShellExecute = false });
            else
                Process.Start("explorer.exe", $"/select,\"{path}\"");
        }
        catch (Exception ex)
        {
            TaskDialog.Show(Texts.ReportTitle, Texts.ReportNotOpened(ex.Message, path));
        }
    }

    private static string? ExcelPath()
    {
        const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\excel.exe";
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
        {
            using var k = root.OpenSubKey(key);
            if (k?.GetValue(null) is string exe && File.Exists(exe.Trim('"')))
                return exe.Trim('"');
        }
        return null;
    }

    /// <summary>
    /// The status column's width: the longest status word of the language in the row's semibold font,
    /// plus a gap, and never narrower than the 84 px the English words were designed for.
    /// </summary>
    internal static double StatusColumnWidth()
    {
        var typeface = new Typeface(SystemFonts.MessageFontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var widest = Enum.GetValues<Status>()
            .Select(s => new FormattedText(Texts.StatusWord(s), System.Globalization.CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, typeface, SystemFonts.MessageFontSize, Brushes.Black, 1.0).WidthIncludingTrailingWhitespace)
            .Max();
        return Math.Max(84, Math.Ceiling(widest + 10));
    }

    private static Hyperlink MakeLink(string text, Action onClick)
    {
        var link = new Hyperlink(new Run(text)) { Foreground = new SolidColorBrush(Color.FromRgb(0, 90, 170)) };
        link.Click += (_, _) => onClick();
        return link;
    }

    private static Button MakeButton(string text, string tip, Action onClick)
    {
        var button = new Button { Content = text, ToolTip = tip, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 6) };
        button.Click += (_, _) => onClick();
        return button;
    }
}
