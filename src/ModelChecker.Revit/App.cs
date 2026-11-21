using System.Reflection;
using Autodesk.Revit.UI;

namespace ModelChecker.Revit;

/// <summary>Runs when Revit starts: adds the "Before You Send" tab with its Check and Test buttons.</summary>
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

        // Kept in its own panel so it is not mistaken for part of the normal check.
        var testPanel = application.CreateRibbonPanel(TabName, "Test");
        testPanel.AddItem(new PushButtonData(
            "BuildTestModel",
            "Build test\nmodel",
            Assembly.GetExecutingAssembly().Location,
            typeof(BuildTestModelCommand).FullName)
        {
            ToolTip = "In a new, empty project: builds a small model with three planted mistakes, to try Check model on.",
        });

        // The results panel must be registered while Revit starts, before any project opens.
        ResultsPanel.Register(application);

        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
}
