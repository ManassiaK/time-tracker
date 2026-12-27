---
name: screenshots
description: Look at TimeTracker's UI after a change - render the main window, menus or dialogs in light and dark at 90% with the shots tool and check them. Use after any UI change, or when the user asks how something looks or wants visual options.
---

# Check the UI with screenshots

The UI rule: every UI change is checked in **light and dark, at 90%** (the user dropped the checks at 200%). Never write a scratch exe for this.

1. From `source\` in PowerShell, render only what changed (names match by prefix, about 10 s for everything):
   ```powershell
   .\tools\tools.bat shots light,dark 90 main,dlg-settings
   ```
   PNGs land in `source\tools\out\shots\<theme>-<scale>\<name>.png`. Fake data in a temp folder, never the real data.
   `test.bat` also compares all of these, at light-90 and dark-90, with the last accepted pictures (`tools\out\look`): when it reports changes, the
   diff PNGs in `tools\out\look\diff` show exactly what moved, often quicker than reading whole screenshots. Accept with
   `.\tools\tools.bat look accept` only once every change is intended.
2. **Names**: `main`, `main-hover` (the hover card on a bar), `hover` (every kind of hover card), `main-header`, `main-folded`, `main-hour`, `main-games`, `main-expanded`, `main-7days`, `main-alltime`, `main-early` (a day two hours old), `main-pastday`, `main-categories`, `dlg-trends-apps`,
   `menu-*`, `glance`, `progress`, `progress-badges` (scrolled), `card`, `grid-top`, `grid-secret`, `grid-bottom`, `confetti`, `confetti-news`, and `dlg-<id>` for every
   dialog row in `src\DialogCatalog.cs` (`dlg-games`, `dlg-breaks`, `dlg-screens`...), plus `dlg-app`, `dlg-settings` and
   `dlg-recap`; `empty-<id>` (pages without data), `msg-delete`, `msg-info`. Only when named: `motion`, everything that moves as pictures of 1/60 s in `motion\` (the ffmpeg line is at `Moves` in `shots.cs`).
3. **Read only the PNGs you need** (each costs tokens): the changed view, light and dark.
4. **Look for**: text cut off or ellipsized too early, overlaps, controls off the edge, wasted space,
   colours that vanish in dark (hard-coded `Color.Black`/`White` instead of `Theme.*`), icons or fonts not scaled
   (a pixel value without `Theme.Px`, a font without `Theme.Pt`).
5. A view the tool lacks: add it to `tools\shots.cs` (it's compiled by `test.bat`, so it keeps working). Scrolled panels
   draw unscrolled with `DrawToBitmap`: render the control itself instead.
6. To show the user options or a result, send the PNGs (SendUserFile), not ASCII drawings.
7. Pictures depend on the screen: on a narrow one (a remote session) dialogs are capped and everything differs.
   Check the screen size before reading diffs, and don't accept there.
8. The tests press the buttons and hover by code, but not the real tray icon or the live resize: ask the user to try those by hand.
