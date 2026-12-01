# 1. Project Title: Before You Send

A Revit 2026 plugin that checks a model for missing or wrong information before it is shared.

The code projects keep their working name `ModelChecker`; users only see "Before You Send".

> Status: proof-of-concept for the Technical Design Review (3 Dec 2026).
> Sections marked *(to do)* are filled in as the project develops.

**Español:** el complemento sigue el idioma de Revit. Si Revit está en español, la cinta, el panel, los mensajes y los informes CSV aparecen en español; en cualquier otro idioma, en inglés. No hay un selector de idioma. Instrucciones de instalación en español: [docs/INSTALL-TESTERS.es.md](docs/INSTALL-TESTERS.es.md).

## 2. Project Overview

Given an open Revit model and a rules file, the plugin compares each wall, door and room with the rules, including whether it sits on the storey of its assigned level, and produces a pass / to review / fail / cannot-check result per element, a selection of the failing elements and a CSV report.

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
3. Run each rule on each element of its category: **pass**, **to review** (worth a look, not clearly wrong), **fail**, or **cannot check** (the element does not carry the needed information).

The right-level check groups levels into storeys (levels marked Building Story; levels closer than 1.5 m to the storey below are merged; levels named in `ignoreLevels`, e.g. parapets, are skipped). It then takes the lowest storey that holds at least 1 m of the element, or at least half of it (bottom to top of its 3D box), and compares it with the storey of its assigned level. Elements hanging from their own level, like soffits, pass.

| Rule | Type | Status |
|---|---|---|
| Walls are on the right level | level (geometric) | working |
| Doors are on the right level | level (geometric) | working |
| Walls have a fire rating | required | working |
| Rooms have a name | required | working |
| Rooms have a number | required | working |
| Doors are at least 900 mm wide | minimum | working |

The right-level check is the core of the project. The data checks (fire rating, room name and number, door width) are simple supporting rules set in `rules.json`. IDS (buildingSMART Information Delivery Specification) is not part of the MVP: after review with the course instructor, IDS describes how information is named for exchange, and it cannot express where elements are placed.

## 7. Output

- The **Before You Send panel** (docked in Revit): a headline that leads with the level check ("No element is on the wrong level." or "3 elements are on the wrong level.", red only then; "Levels could not be checked" when none could be), one summary line per rule in rules.json order (click one to show that rule), filters (fail, to review, cannot check, pass), and one row per result: worst first, then in rules.json order, then by element name. Clicking a row paints that element magenta in the active view (until the next click or **Stop showing**), zooms to it with some of its surroundings, and a line above the list says what is shown ("Showing: element · level · status: problem"); **Select to edit** selects it for the Properties palette. Rooms, and views that cannot take colour, are selected instead of painted. Each click is one Undo step, so click **Stop showing** or **Clear colours** before saving.
- **Rule** (panel list): show all rules, or one rule on its own with its counts.
- **Colour in view** (panel button): fail = red, to review = yellow in the active view, for the chosen rule only. This is a view setting, not a change to the elements; **Clear colours** puts back the colours the elements had before, in every view that was coloured. **Check again** updates the colours to the new results.
- The failing elements selected in the model.
- Two CSV files in `Documents\Before You Send`: every result (element, level, heights, message) and the level list with the storey each level was grouped into.

## 8. System Architecture

```
Revit (open model) ── walls, doors, rooms + their properties ──► RevitFacts (plugin)
rules.json ──────────── rules and limits ───────────────────────► RuleSet (Core)
RevitFacts ──────────── plain element facts ────────────────────► Checker (Core)
Checker ─────────────── pass / fail / cannot-check results ─────► CheckRunner (plugin)
CheckRunner ─────────── ids of failing elements ────────────────► Revit selection
CheckRunner ─────────── all results ────────────────────────────► CSV report + results panel
```

- `src/ModelChecker.Core`: the rules and the checking. Knows nothing about Revit, so it is tested on its own.
- `src/ModelChecker.Revit`: the plugin. Reads the model and shows the results.
- `tests/ModelChecker.Core.Tests`: automatic tests with planted errors.

## 9. Technology Stack

- C# on .NET 8 (the plugin and the checking library), built against the Revit 2026 API reference package
- Revit 2026 API (Autodesk)
- `System.Text.Json` for the rules file
- xUnit for tests

## 10. Installation / Setup Instructions

Requirements to build: Windows, Revit 2026, the .NET 8 SDK or newer. Testers who use the install zip need nothing else.

1. Close Revit.
2. In this folder, run `powershell -ExecutionPolicy Bypass -File scripts\install.ps1`.
3. Start Revit and choose **Always Load** when it asks about Before You Send.

Run the tests with `dotnet test tests\ModelChecker.Core.Tests`.

To make the zip for testers: `powershell -ExecutionPolicy Bypass -File scripts\package.ps1 -Contact "how testers reach you"` (optional `-OutDir <folder>`). The contact is written into the packaged guides only.

## 11. How to Use the Application

1. Open a Revit project (for example the Snowdon Towers sample that ships with Revit 2026).
2. Go to the **Before You Send** tab and click **Check model**.
3. The Before You Send panel opens. Click a row to show the element in magenta, click **Select to edit**, fix it in Revit, then click **Check again**.
4. Optional: **Colour in view** to see fails in red and elements to review in yellow; **Clear colours** when done.

To change a limit, edit `rules.json` in the installed plugin folder and click **Check model** again.

### Sample data: the test model

`samples/BYS test model.rvt` is a small model with exactly three planted mistakes, so every check has a known right answer. Open it and click **Check model**. (It was drawn by `BuildTestModelCommand`, which is kept in the code but no longer has a ribbon button.)

| Planted mistake | Expected result |
|---|---|
| West wall type has no fire rating | Walls have a fire rating: 1 fail |
| One door is 762 mm wide | Doors are at least 900 mm wide: 1 fail |
| One wall is assigned to Level 1 but stands on Level 2 | Walls are on the right level: 1 fail |

Everything else passes. The button refuses to run in a project that already has walls, so it never changes real work.

## 12. AI / Agent Development

*(to do)* Which AI tools were used, what was delegated, what stayed student-directed, and at least one significant AI error with how it was found, verified and corrected.

## 13. Known Limitations

- The right-level check is a rule of thumb with settings (1.5 m storey merge, 300 mm tolerance). Split-level buildings (several blocks with their own levels) and multi-storey walls give "to review" results that need a person's judgement. Tested so far on Autodesk's Snowdon Towers sample, the Golden Nugget sample and the planted test model.
- Data rules check that a value is present, not that it is correct, and apply to every element of a category (no filter yet, e.g. not every wall needs a fire rating).
- Checking native Revit parameters approximates, but is not the same as, what an exported IFC file will contain.
- Only Revit 2026; property names that are not built in depend on the Revit language.
- Walls, doors and rooms only; linked models are not checked; phases and design options are not filtered.

## 14. Future Development

- Data rules from an IDS file, and checking the exported IFC against it, mapping each failure back to its Revit element.
- Naming-convention rules, a rule editor in Revit, BCF issue export.
- Per-block storeys for split-level sites.
- An AutoCAD version for layer standards.
