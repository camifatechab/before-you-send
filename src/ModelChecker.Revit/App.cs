using System.Reflection;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.UI;
using ModelChecker.Core;

namespace ModelChecker.Revit;

/// <summary>
/// Runs when Revit starts: adds the "Before You Send" tab with its one Check model button.
/// The add-in speaks Revit's language: Spanish when Revit runs in Spanish, English otherwise.
/// </summary>
public class App : IExternalApplication
{
    public const string TabName = "Before You Send";

    public Result OnStartup(UIControlledApplication application)
    {
        // Before any text is made: the ribbon, the panel and every message follow this.
        Texts.Language = application.ControlledApplication.Language == LanguageType.Spanish ? Language.Spanish : Language.English;

        application.CreateRibbonTab(TabName);
        var panel = application.CreateRibbonPanel(TabName, Texts.CheckPanel);

        var button = new PushButtonData(
            "CheckModel",
            Texts.CheckButton,
            Assembly.GetExecutingAssembly().Location,
            typeof(CheckModelCommand).FullName)
        {
            ToolTip = Texts.CheckButtonTip,
            LargeImage = Icon("check32.png"),
            Image = Icon("check16.png"),
        };
        // One button on the ribbon: it opens the panel and runs the check. Everything else is in the panel.
        // (The test model is saved in samples/; BuildTestModelCommand stays in the code for making it again.)
        panel.AddItem(button);

        // The results panel must be registered while Revit starts, before any project opens.
        ResultsPanel.Register(application);

        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;

    /// <summary>A button icon built into the DLL, so the install needs no extra files.</summary>
    private static System.Windows.Media.Imaging.BitmapImage? Icon(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream == null)
            return null;
        var image = new System.Windows.Media.Imaging.BitmapImage();
        image.BeginInit();
        image.StreamSource = stream;
        image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
