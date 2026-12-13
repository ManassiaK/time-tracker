# Tests (`source/tests`)

For Claude. Read this before writing or changing a test. How to run them is in `CLAUDE.md` (Build and test).

- Harness: `Check`, `Eq`, `Near`, `Throws` (for `UserException`), `NoThrow`. Write a `TestX()` and add `Run(TestX);` to `Main`: a `Test*` method that never runs fails the suite.
- `Tests*.cs`: core, also runs on Mono. `Tests.cs` (harness, `Main`), `TestsTracker`, `TestsStore` (files, backups, samples), `TestsLoad` (the loader against the plain loops it replaced), `TestsTitlesOnDisk` (old titles left in their files: every reader and writer against a store that holds everything), `TestsFeatures`, `TestsGame`. Temp dirs (`NewDir()`), fake times and samples, "today" injected into `Service`.
- `UiTests*.cs` (`UiTestsWindow.cs`: the main window and dialogs): show forms at (-30000, -30000), location set **before** `Show()`. Assert content with `HasColour(bmp, ...)`.
  `TestScale` reruns at 90% and 200%. A new dialog goes in the `makers` list in `TestMainFormAndDialogs`. Tests only read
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
  the screen: the pictures differ and three header checks fail ("the level pill..."). Check
  `[System.Windows.Forms.Screen]::AllScreens` before blaming a change, and never `look accept` on such a screen.
