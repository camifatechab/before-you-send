# Before You Send: how to install and test it

Before You Send is a small Revit add-in that checks a model before you send it to someone else.
Thank you for testing it.

The add-in follows Revit's language: when Revit runs in Spanish, the buttons, the panel, the messages
and the reports are in Spanish; in any other language, they are in English.

## What you need

- Windows with **Revit 2026** (any 2026 update). It does not work in Revit 2024, 2025 or 2027:
  please do not copy the files into another Revit folder.
- Nothing else. You do not need Visual Studio or .NET.

## Install

1. Close Revit.
2. Right-click `BeforeYouSend-Revit2026.zip` and choose **Extract All**. Open the extracted folder.
3. Double-click `install.cmd`. A black window shows what it did. Press any key to close it.
   - If Windows says "Windows protected your PC", click **More info**, then **Run anyway**.
     If it asks "Do you want to run this file?", click **Run**.
   - If a red error says that running scripts is disabled on this system, the PC is managed by your
     organisation: ask your IT team, or use a personal PC.
4. Start Revit 2026. Revit says the add-in is not signed and asks whether to load
   "Before You Send". Choose **Always Load** (the first button). Revit then stops asking.

You now have a **Before You Send** tab in the ribbon.

## Try it

1. Create a new, empty project: **File > New > Project**, with a metric template
   (for example DefaultMetric).
2. On the **Before You Send** tab, open the small arrow under the **Check** panel and click **Build test model (demo)**. It draws a small model with three planted
   mistakes. It only runs in an empty project, so it never changes your own work.
3. Click **Before You Send > Check > Check model**. The results panel should show three fails:
   a wall with no fire rating, a door narrower than 900 mm, and a wall on the wrong level.
4. Click a row to show the element in magenta and zoom to it. Try **Colour in view**, **Clear colours** and **Check again**.
   Before you save, click **Stop showing** or **Clear colours**: otherwise the magenta and the colours are saved in the file.
5. Then try it on one of your own projects (a copy, if you prefer).

## Where the reports go

Each check also saves two CSV files (results and levels) in **Documents\Before You Send**.
They open in Excel.

## Changing the rules

The limits are in `rules.json`, in
`%APPDATA%\Autodesk\Revit\Addins\2026\BeforeYouSend` (paste that into the File Explorer address bar).
If you change it and later install a new version, your `rules.json` is kept and the new default is
saved beside it as `rules.default.json`. If you did not change it, the new default replaces it.

Levels whose name contains one of the words in `ignoreLevels` (for example Parapet or Pretil) are not
counted as floors. The match ignores upper and lower case and also finds the word inside longer names,
so choose specific words.

## Uninstall

Close Revit, then double-click `uninstall.cmd` in the extracted folder. It removes the add-in.
Your CSV reports are not touched. If you changed `rules.json` and want to keep it, copy it somewhere
else first.

## Send feedback

Please send: your Revit version (**Help > About Autodesk Revit 2026**), your Windows language,
what you did, what you expected, and what happened. A screenshot helps. If Revit showed an error,
copy its text.

Send it to: the person who gave you the plugin
