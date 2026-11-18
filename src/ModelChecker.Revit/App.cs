using System.Reflection;
using Autodesk.Revit.UI;

namespace ModelChecker.Revit;

/// <summary>Runs when Revit starts: adds the "Model Checker" tab and its button.</summary>
public class App : IExternalApplication
{
    public const string TabName = "Model Checker";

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
            ToolTip = "Checks the open model against rules.json and selects the elements that fail.",
        };
        panel.AddItem(button);

        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
}
