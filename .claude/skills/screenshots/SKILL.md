---
name: screenshots
description: Look at TimeTracker's UI after a change - render the main window, menus or dialogs in light and dark at 90% and 200% with the shots tool and check them. Use after any UI change, or when the user asks how something looks or wants visual options.
---

# Check the UI with screenshots

The UI rule: every UI change is checked in **light and dark, at 90% and 200%**. Never write a scratch exe for this.

1. From `source\` in PowerShell, render only what changed (names match by prefix, about 10 s for everything):
   ```powershell
   .\tools\tools.bat shots light,dark 90,200 main,dlg-settings
   ```
   PNGs land in `source\tools\out\shots\<theme>-<scale>\<name>.png`. Fake data in a temp folder, never the real data.
   `test.bat` also compares all of these, at light-90 and dark-200, with the last accepted pictures (`tools\out\look`; all four
   combinations: `.\tools\tools.bat look all`): when it reports changes, the
   diff PNGs in `tools\out\look\diff` show exactly what moved, often quicker than reading whole screenshots. Accept with
   `.\tools\tools.bat look accept` only once every change is intended.
2. **Names**: `main`, `main-header`, `main-folded`, `main-hour`, `main-games`, `main-expanded`, `main-7days`, `main-alltime`, `main-categories`, `dlg-trends-apps`,
   `menu-*`, `glance`, `progress`, `progress-badges` (scrolled), `card`, `grid-top`, `grid-secret`, `grid-bottom`, `confetti`, `confetti-news`, and `dlg-<id>` for every
   dialog row in `src\DialogCatalog.cs` (`dlg-games`, `dlg-breaks`, `dlg-screens`...), plus `dlg-app`, `dlg-settings` and
   `dlg-recap`.
3. **Read only the PNGs you need** (each costs tokens): usually the changed view at dark-200 and light-90, then the other
   two if something is close to the edge.
4. **Look for**: text cut off or ellipsized too early, overlaps, controls off the edge at 200%, wasted space at 90%,
   colours that vanish in dark (hard-coded `Color.Black`/`White` instead of `Theme.*`), icons or fonts not scaled
   (a pixel value without `Theme.Px`, a font without `Theme.Pt`).
5. A view the tool lacks: add it to `tools\shots.cs` (it's compiled by `test.bat`, so it keeps working). Scrolled panels
   draw unscrolled with `DrawToBitmap`: render the control itself instead.
6. To show the user options or a result, send the PNGs (SendUserFile), not ASCII drawings.
7. Pictures depend on the screen: on a narrow one (a remote session) dialogs at 200% are capped and everything differs.
   Check the screen size before reading diffs, and don't accept there.
8. The tests don't cover real clicks, hover, the tray or the live resize: ask the user to try those by hand.
