using System.Reflection;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.UI;
using ModelChecker.Core;

namespace ModelChecker.Revit;

/// <summary>
/// Runs when Revit starts: adds the "Before You Send" tab with its Check model button
/// (and Build test model under the panel's drop-down arrow).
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
        };
        panel.AddItem(button);

        // One button on the ribbon: it opens the panel and runs the check. The demo model builder sits
        // under the panel's drop-down arrow, so it is not mistaken for part of the normal check.
        panel.AddSlideOut();
        panel.AddItem(new PushButtonData(
            "BuildTestModel",
            Texts.TestButton,
            Assembly.GetExecutingAssembly().Location,
            typeof(BuildTestModelCommand).FullName)
        {
            ToolTip = Texts.TestButtonTip,
        });

        // The results panel must be registered while Revit starts, before any project opens.
        ResultsPanel.Register(application);

        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
}
