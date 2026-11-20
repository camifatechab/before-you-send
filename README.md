# 1. Project Title: Before You Send

A Revit 2026 plugin that checks a model for missing or wrong information before it is shared.

The code projects keep their working name `ModelChecker`; users only see "Before You Send".

> Status: proof-of-concept in progress for the Technical Design Review (26 Nov 2026).
> Sections marked *(to do)* are filled in as the project develops.

## 2. Project Overview

Given an open Revit model and a rules file, the plugin checks every wall, door and room against the rules and produces a pass / fail / cannot-check result for each element, selects the failing elements in the model, and (planned) exports a CSV report.

## 3. Problem / Context

Shared BIM models often carry missing or wrong data that someone else finds later. In a survey of 22 architecture students and professionals, 18 had experienced this, and 17 checked models only by looking through them. A test on two public sample models found that none of 70 walls had a fire rating.

## 4. Target User

Architecture students and designers who share Revit models with tutors, teammates or consultants. 15 of 22 survey respondents use Revit.

## 5. Input

- The model open in Revit.
- `rules.json`: the rules and their limits, editable without changing code.

## 6. Processing / Core Function

1. Read and validate `rules.json`.
2. Collect the needed properties from the model (walls, doors, rooms).
3. Run each rule on each element of its category: **pass**, **fail**, or **cannot check** (the element does not carry the needed information).

Rules in the MVP:

| Rule | Type | Status |
|---|---|---|
| Walls have a fire rating | required | working |
| Rooms have a name | required | working |
| Rooms have a number | required | working |
| Doors are at least 900 mm wide | minimum | working |
| Every element is on the right floor | geometry | *(to do)* |

## 7. Output

- A summary per rule (pass / fail / cannot check).
- The failing elements selected in the model.
- *(to do)* A results panel: click a row to zoom to the element; failures coloured in the view; CSV export.

## 8. System Architecture

```
Revit (open model) ── walls, doors, rooms + their properties ──► RevitFacts (plugin)
rules.json ──────────── rules and limits ───────────────────────► RuleSet (Core)
RevitFacts ──────────── plain element facts ────────────────────► Checker (Core)
Checker ─────────────── pass / fail / cannot-check results ─────► CheckModelCommand
CheckModelCommand ───── ids of failing elements ────────────────► Revit selection
```

- `src/ModelChecker.Core`: the rules and the checking. Knows nothing about Revit, so it is tested on its own.
- `src/ModelChecker.Revit`: the plugin. Reads the model and shows the results.
- `tests/ModelChecker.Core.Tests`: automatic tests with planted errors.

## 9. Technology Stack

- C# on .NET 10 (the plugin) and .NET 8 (the checking library)
- Revit 2026 API (Autodesk)
- `System.Text.Json` for the rules file
- xUnit for tests

## 10. Installation / Setup Instructions

Requirements: Windows, Revit 2026, the .NET 10 SDK.

1. Close Revit.
2. In this folder, run `powershell -ExecutionPolicy Bypass -File scripts\install.ps1`.
3. Start Revit and choose **Always Load** when it asks about Before You Send.

Run the tests with `dotnet test tests\ModelChecker.Core.Tests`.

## 11. How to Use the Application

1. Open a Revit project (for example the Snowdon Towers sample that ships with Revit 2026).
2. Go to the **Before You Send** tab and click **Check model**.
3. Read the summary. The failing elements are selected in the model.

To change a limit, edit `rules.json` in the installed plugin folder and click **Check model** again.

### Sample data: the test model

**Before You Send → Test → Build test model** draws a small model in a new, empty project (DefaultMetric template). It has exactly three planted mistakes, so every check has a known right answer:

| Planted mistake | Expected result |
|---|---|
| West wall type has no fire rating | Walls have a fire rating: 1 fail |
| One door is 762 mm wide | Doors are at least 900 mm wide: 1 fail |
| One wall is assigned to Level 1 but stands on Level 2 | Walls are on the right level: 1 fail |

Everything else passes. The button refuses to run in a project that already has walls, so it never changes real work.

## 12. AI / Agent Development

*(to do)* Which AI tools were used, what was delegated, what stayed student-directed, and at least one significant AI error with how it was found, verified and corrected.

## 13. Known Limitations

- Only Revit 2026 is supported.
- Property names that are not built in are looked up by their visible name, which depends on the Revit language.
- *(to do)* more after testing on real models.

## 14. Future Development

*(to do)* Naming-convention rules, a rule editor, BCF issue export, IDS import, checking IFC files from any software, an AutoCAD version for layer standards.
