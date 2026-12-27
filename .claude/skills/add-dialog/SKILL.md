---
name: add-dialog
description: Add a new window to TimeTracker (an Insights or Tools item, or a dialog opened from another one) - the DialogCatalog row, the dialog class (ListDialog for a simple list), core text and tests, the README line and the new pictures. Use when a feature needs its own window or menu item.
---

# Add a dialog

A dialog is one row in `DialogCatalog` (`src\DialogCatalog.cs`). From that row come the rail's menu item, `Open(id)`,
the UI test that builds and paints it, and the `dlg-<id>` picture. Nothing else lists dialogs.

1. **Core first.** The numbers and any sentence worth checking go in `Service` (the feature's `Core*.cs`), not in the
   dialog: `BreakInfo.Facts()` is the example. Core tests are cheap and run on Mono too. Test it in `tests\Tests*.cs`
   and add `Run(TestX);` to `Main` in `tests\Tests.cs`.
2. **The class**, in the `Dialogs*.cs` file for its topic (Insights lists: `DialogsInsights.cs` or `DialogsBreaks.cs`;
   tools: `DialogsTools.cs`):
   - **A note, a list and maybe Today / 7 days / 30 days / All time**: subclass `ListDialog` (in `Dialogs.cs`).
     `ScreensDialog` is the example, about 30 lines: pass the title, the note, `periods`, the columns, their widths
     the empty text and its icon (a name from `Icons.cs`) to `base(...)`; override `Fill(Period p)`, ending in `SetRows(rows, keys)`; finish the
     constructor with `Pick(0); Place(w, h);`. `p.Start(today)` and `p.End(today)` give the days (`Period` is in core).
   - **Anything else**: subclass `DialogBase`. Use `Grid(cols)`, `DialogUi.Note`, `Ui3.Head`, `SimpleList` (set
     `EmptyText`), `Segmented`, `RangePicker` (the period pill with `Start`/`End`), `ThemedCheckList`, then `DialogUi.Buttons(...)` with Close, and `Place(w, h)` last.
   - Add public read-only accessors for what the UI test checks: `Data`, `List`, `EmptyText`.
   - Follow the UI rules in `docs/UI.md`: `Theme.Px` for pixels and `Theme` fonts and colours. At 200% on a
     narrow portrait screen there's room for about 600 px of width: stack the lists instead of putting them side by side.
3. **The row** in `DialogCatalog.All`, in menu order:
   `D("myid", "Insights", "My thing", f => new MyDialog(f)),`
   - Menu `"Insights"`, `"Tools"`, or `null` (opened from another dialog, like `rewards`).
   - `&&` shows `&`, and `…` means it asks something first.
   - Wrap it in `Sep(...)` for a line above it, or `NoShot(...)` when `tools\shots.cs` draws it its own way.
   - An action that isn't a window is a row with `Run = f => f.Method()` and no `Make` (like `progress`).
   - An Insights page that belongs with others goes in their group: `In("where", "My thing", D(...))` (the pill
     label, a single `&` for &). The group's one menu item and the switch on each of its pages follow; a new group is
     a row in `DialogCatalog.Groups`. Keep a group to four pages or fewer (the switch must fit at 200%).
4. **The UI test**: `TestPages` in `tests\UiTestsWindow.cs` already opens and closes it. Add checks on its content beside the
   breaks / other screens block (`using (var d = new MyDialog(form)) { OpenPage(form, d); ... ClosePage(form, d); }`): then
   it is opened there, and only there. The data comes from `SampleWindow`.
5. **README**: a line under MORE FEATURES (`Insights > My thing   ...`). Then copy `README.txt` over `source\README.txt`.
6. **Pictures**: `.\test.bat` reports the new `dlg-myid` (and the changed `menu-insights`) as differing. Look at them
   (the `screenshots` skill: light and dark at 90%). Only once they're right, run `.\tools\tools.bat look accept`.
7. If it's a new `src` file, add it to the file list in `docs/UI.md` (`TestDocs` fails otherwise). Commit.
