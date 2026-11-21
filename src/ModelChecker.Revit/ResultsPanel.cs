using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Autodesk.Revit.UI;
using ModelChecker.Core;
using Color = System.Windows.Media.Color;
using Grid = System.Windows.Controls.Grid;

namespace ModelChecker.Revit;

/// <summary>
/// The dockable "Before You Send" panel: headline, status filters, one row per result (worst first),
/// click a row to zoom to the element, and buttons to check again, colour the view, clear colours and
/// open the CSV report.
///
/// The panel lives outside Revit's command context, so every action that touches Revit is passed to
/// Revit through an ExternalEvent (Revit runs it when it is safe to do so).
/// </summary>
public static class ResultsPanel
{
    public static readonly DockablePaneId PaneId = new(new Guid("b2f1c0de-7a3e-4c55-9d2a-5e1f3b7c9a41"));

    private static ResultsPage? page;
    private static ExternalEvent? zoomEvent, colourEvent, recheckEvent;
    private static readonly ZoomHandler zoom = new();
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
            var dialog = new TaskDialog("Results")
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

    public static void RequestColours(bool apply)
    {
        colour.Apply = apply;
        colourEvent?.Raise();
    }

    public static void RequestRecheck() => recheckEvent?.Raise();

    private sealed class Provider(ResultsPage content) : IDockablePaneProvider
    {
        public void SetupDockablePane(DockablePaneProviderData data)
        {
            data.FrameworkElement = content;
            data.InitialState = new DockablePaneState { DockPosition = DockPosition.Right };
        }
    }
}

/// <summary>One row of the results list.</summary>
public sealed class ResultRow
{
    public required long Id { get; init; }
    public required string Status { get; init; }
    public required Brush StatusBrush { get; init; }
    public required string Rule { get; init; }
    public required string Element { get; init; }
    public required string Level { get; init; }
    public required string Message { get; init; }
}

/// <summary>The panel's content, built in code (no XAML) so every part is visible in one file.</summary>
public sealed class ResultsPage : Page
{
    private static readonly Brush Red = new SolidColorBrush(Color.FromRgb(200, 30, 30));
    private static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(176, 120, 0));
    private static readonly Brush Grey = new SolidColorBrush(Color.FromRgb(110, 110, 110));
    private static readonly Brush Green = new SolidColorBrush(Color.FromRgb(30, 130, 60));

    private readonly TextBlock title = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, Text = "Before You Send" };
    private readonly TextBlock headline = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Text = "Open a project and click Check model." };
    private readonly TextBlock meta = new() { Foreground = Grey, FontSize = 11, TextWrapping = TextWrapping.Wrap };
    private readonly CheckBox showFail = new() { IsChecked = true, Margin = new Thickness(0, 0, 10, 0) };
    private readonly CheckBox showReview = new() { IsChecked = true, Margin = new Thickness(0, 0, 10, 0) };
    private readonly CheckBox showUnread = new() { IsChecked = false, Margin = new Thickness(0, 0, 10, 0) };
    private readonly CheckBox showPass = new() { IsChecked = false };
    private readonly ListView list = new();
    private readonly TextBlock empty = new() { Foreground = Grey, Margin = new Thickness(4, 8, 4, 8), TextWrapping = TextWrapping.Wrap };
    private readonly Button openReport;
    private readonly ObservableCollection<ResultRow> rows = new();
    private CheckOutcome? outcome;

    public ResultsPage()
    {
        Background = Brushes.White;
        Title = "Before You Send";

        var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(MakeButton("Check again", "Run the check again after fixing", ResultsPanel.RequestRecheck));
        buttons.Children.Add(MakeButton("Colour in view", "Fail = red, to review = yellow, in the active view (Ctrl+Z undoes it)", () => ResultsPanel.RequestColours(true)));
        buttons.Children.Add(MakeButton("Clear colours", "Put back the colours the elements had before", () => ResultsPanel.RequestColours(false)));
        openReport = MakeButton("Open report", "Open the CSV report of this check", OpenReport);
        buttons.Children.Add(openReport);

        var filters = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) };
        foreach (var box in new[] { showFail, showReview, showUnread, showPass })
        {
            box.Click += (_, _) => Refresh();
            filters.Children.Add(box);
        }

        var grid = new GridView();
        grid.Columns.Add(new GridViewColumn { Header = "Status", Width = 78, CellTemplate = StatusTemplate() });
        grid.Columns.Add(new GridViewColumn { Header = "Element", Width = 150, DisplayMemberBinding = new Binding(nameof(ResultRow.Element)) });
        grid.Columns.Add(new GridViewColumn { Header = "Level", Width = 80, DisplayMemberBinding = new Binding(nameof(ResultRow.Level)) });
        grid.Columns.Add(new GridViewColumn { Header = "Problem", Width = 330, DisplayMemberBinding = new Binding(nameof(ResultRow.Message)) });
        grid.Columns.Add(new GridViewColumn { Header = "Rule", Width = 180, DisplayMemberBinding = new Binding(nameof(ResultRow.Rule)) });
        list.View = grid;
        list.ItemsSource = rows;
        list.SelectionMode = SelectionMode.Single;
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is ResultRow row)
                ResultsPanel.RequestZoom(row.Id);
        };

        var hint = new TextBlock { Foreground = Grey, FontSize = 11, Margin = new Thickness(0, 6, 0, 0), Text = "Click a row to select the element and zoom to it." };

        var top = new StackPanel { Margin = new Thickness(10, 10, 10, 0) };
        top.Children.Add(title);
        top.Children.Add(headline);
        top.Children.Add(meta);
        top.Children.Add(buttons);
        top.Children.Add(filters);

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

        UpdateFilterLabels(new Dictionary<Status, int>());
        Refresh();
    }

    public void Show(CheckOutcome result)
    {
        outcome = result;
        headline.Text = result.Headline;
        headline.Foreground = result.FailingCount > 0 ? Red : Brushes.Black;
        meta.Text = $"{result.ModelTitle} · checked {result.CheckedAt:HH:mm:ss}" +
                    (result.ReportPath == null ? " · " + result.ReportNote : "");
        openReport.IsEnabled = result.ReportPath != null;
        UpdateFilterLabels(ResultList.Counts(result.Results));
        Refresh();
    }

    private void UpdateFilterLabels(IReadOnlyDictionary<Status, int> counts)
    {
        int Count(Status s) => counts.TryGetValue(s, out var n) ? n : 0;
        showFail.Content = $"Fail ({Count(Status.Fail)})";
        showReview.Content = $"To review ({Count(Status.Warning)})";
        showUnread.Content = $"Cannot check ({Count(Status.CannotCheck)})";
        showPass.Content = $"Pass ({Count(Status.Pass)})";
    }

    private void Refresh()
    {
        rows.Clear();
        var show = new HashSet<Status>();
        if (showFail.IsChecked == true) show.Add(Status.Fail);
        if (showReview.IsChecked == true) show.Add(Status.Warning);
        if (showUnread.IsChecked == true) show.Add(Status.CannotCheck);
        if (showPass.IsChecked == true) show.Add(Status.Pass);

        if (outcome != null)
        {
            foreach (var r in ResultList.Rows(outcome.Results, show))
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
                });
            }
        }

        empty.Text = outcome == null
            ? "" // the headline already says what to do
            : rows.Count == 0
                ? (outcome.Results.Count == 0 ? "Nothing was checked in this model." : "Nothing to show with these filters. Tick Pass to see everything that passed.")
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
            TaskDialog.Show("Report", "The report could not be opened: " + ex.Message + "\n\n" + path);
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

    private static Button MakeButton(string text, string tip, Action onClick)
    {
        var button = new Button { Content = text, ToolTip = tip, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 6) };
        button.Click += (_, _) => onClick();
        return button;
    }

    private static DataTemplate StatusTemplate()
    {
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding(nameof(ResultRow.Status)));
        text.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(ResultRow.StatusBrush)));
        text.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        return new DataTemplate { VisualTree = text };
    }
}
