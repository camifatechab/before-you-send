using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace ModelChecker.Revit;

/// <summary>
/// The "Check model" button: runs the check, selects the failing elements and shows the results panel.
/// If the panel cannot be shown, the same results appear in a summary window instead.
/// </summary>
[Transaction(TransactionMode.ReadOnly)]
public class CheckModelCommand : IExternalCommand
{
    public const string StoppedTitle = "Check stopped";

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            var app = commandData.Application;
            var outcome = CheckRunner.Run(app);
            if (outcome.Error != null)
            {
                TaskDialog.Show(StoppedTitle, outcome.Error);
                return Result.Cancelled;
            }

            ResultsPanel.Show(app, outcome);
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            // Never show Revit's raw error window: say what happened in plain words. The check only reads the model.
            TaskDialog.Show(StoppedTitle, "Something went wrong while checking, so the check stopped. Your model was not changed.\n\n" + ex.Message);
            return Result.Failed;
        }
    }
}
