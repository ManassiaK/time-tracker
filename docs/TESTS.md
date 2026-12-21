# Tests (`source/tests`)

For Claude. Read this before writing or changing a test. How to run them is in `CLAUDE.md` (Build and test).

- **Keep the whole run fast** (about 13 s, more on a busy PC; the user asked, after it had grown to 71 s). The runner prints each program's
  time: when one grows by seconds, shorten it before committing. What made it slow, so don't bring it back: running the
  window tests again at every size (the pictures already draw every page at 90% and 200%), opening the same dialog in
  several tests (every open costs 50-250 ms: put a page's checks in its one place in `TestPages`), `GetPixel` in a loop
  (`Pixels(bmp)` reads it all at once), and fixed `Sleep`s (wait for the condition in short steps, or start the slow thing
  first and look at it at the end, as `TestSetup` does). Running more of it side by side doesn't help: Windows lets one
  program at a time touch windows, so other open programs (a busy browser) slow it down too.
- Harness: `Check`, `Eq`, `Near`, `Throws` (for `UserException`), `NoThrow`. Write a `TestX()` and add `Run(TestX);` to `Main`: a `Test*` method that never runs fails the suite.
- `Tests*.cs`: core, also runs on Mono. `Tests.cs` (harness, `Main`), `TestsTracker`, `TestsStore` (files, backups, samples), `TestsLoad` (the loader against the plain loops it replaced), `TestsTitlesOnDisk` (old titles left in their files: every reader and writer against a store that holds everything), `TestsFeatures`, `TestsGame`. Temp dirs (`NewDir()`, deleted at the end of the run), fake times and samples, "today" injected into `Service`.
- `UiTests*.cs` (`UiTestsWindow.cs`: `TestMainWindow` and `TestPages`, both on a `SampleWindow`): show forms at (-30000, -30000), location set **before** `Show()` (and `test.bat` runs them through `tests\run.cs` on a desktop that is never shown, as `tools.bat` does its window tools: a shown window takes the focus, from a game too, and a menu is pulled back onto the screen; run `build\uitests.exe` by hand only through `build\run.exe`), and
  call `StopPolling(form)`: the window's own 2-second refresh would otherwise land in the middle of a check now and then (`SampleWindow` does it). Assert content with `HasColour(bmp, ...)`.
  `TestScale` checks the controls and the main window's layout (`CheckWindowLayout`) at 90% and 200%. `TestPages` opens every
  dialog once: `OpenPage(form, dlg)` / `ClosePage`, or `CheckPage` for one opened from a menu, carry the checks every page
  must pass, and a row of `DialogCatalog` that no check opened is opened at the end. `test.bat` runs `uitests.exe pages` (that
  test) and `uitests.exe rest` (all the others) side by side; without an argument it runs everything. Tests only read
  state: never write to the registry or start the hooks.
- `TestDocs` checks the README copy, the badge counts in the README and `docs/GAME.md`, and that every `src` file is named in a file map
  (`CLAUDE.md` or any `docs/*.md`).
- Stress: `tests\stress\stress.bat [volume [years] | conc | edges | long | all]`. All-time `RefreshAll` stays under ~20 ms on
  3 years of data (~40 ms at 10; the past part of the summary is cached); slow work (backups) goes on a worker thread, never the UI thread.
  `volume` times the load (10 years: ~0.4 s and 107 MB) and what each kind of file costs; the limits on the load and the
  game's full replay grow with the years, so `volume 10` passes when nothing is wrong. It also times the first window as
  the app starts (the game counted on its worker: ~0.25 s at 10 years, ~0.8 s when it waits for the game).
- Never run the setup for real here (`TimeTrackerSetup.exe`, `--setup`, `--uninstall`): it writes the registry and asks the
  user's running app to quit. Exercise `Installer` with a `SetupPaths` in temp folders and `Real = false`, as `TestSetup` does.
- Not covered: real clicks and hover, MessageBoxes, the tray, `Program.Main`, live resize. Ask the user to try these by hand.
  For `Program.Main`, start `dist\TimeTracker.exe --data <a copy of tests\samples>`, check it responds and `tracker.log` is clean, then close it.
- **The screen matters.** On a narrow screen (a remote or phone session, under ~1300 px wide) dialogs at 200% are capped to
  the screen: the pictures differ, and a few window checks fail ("list keeps its place" at 200%, "the track is shown"). Check
  `[System.Windows.Forms.Screen]::AllScreens` before blaming a change, and never `look accept` on such a screen.
