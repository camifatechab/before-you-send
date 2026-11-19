using System.Reflection;
using Autodesk.Revit.UI;

namespace ModelChecker.Revit;

/// <summary>Runs when Revit starts: adds the "Before You Send" tab and its button.</summary>
public class App : IExternalApplication
{
    public const string TabName = "Before You Send";

    public Result OnStartup(UIControlledApplication application)
    {
        application.CreateRibbonTab(TabName);
        var panel = application.CreateRibbonPanel(TabName, "Check");

        var button = new PushButtonData(
            "CheckModel",
            "Check\nmodel",
            Assembly.GetExecutingAssembly().Location,
            typeof(CheckModelCommand).FullName)
        {
            ToolTip = "Checks the open model before you send it, and selects the elements that need fixing.",
        };
        panel.AddItem(button);

        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
}
