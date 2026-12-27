# Tests (`source/tests`)

For Claude. Read this before writing or changing a test. How to run them is in `CLAUDE.md` (Build and test).

- **Keep the whole run fast** (about 13 s, more on a busy PC; the user asked, after it had grown to 71 s). The runner prints each program's
  time: when one grows by seconds, shorten it before committing. What made it slow, so don't bring it back: running the
  window tests again at another size, opening the same dialog in
  several tests (every open costs 50-250 ms: put a page's checks in its one place in `TestPages`), `GetPixel` in a loop
  (`Pixels(bmp)` reads it all at once), and fixed `Sleep`s (wait for the condition in short steps, or start the slow thing
  first and look at it at the end, as `TestSetup` does). Running more of it side by side doesn't help: Windows lets one
  program at a time touch windows, so other open programs (a busy browser) slow it down too.
- `tests\run.cs` starts the programs side by side at below-normal priority. A check that needs a bigger screen prints `SKIP:`
  (`Skip(what, why)`), never to hide a real failure.
- `UiTests.cs`, `shots.cs` and `video.cs` call `SetCompatibleTextRenderingDefault(false)`, as `Program.Main` does. Without it labels
  are measured and drawn another way (GDI+), and the pictures and checks are of an app nobody sees.
- Harness: `Check`, `Eq`, `Near`, `Throws` (for `UserException`), `NoThrow`. Write a `TestX()` and add `Run(TestX);` to `Main`: a `Test*` method that never runs fails the suite.
- `Tests*.cs`: core, also runs on Mono. `Tests.cs` (harness, `Main`), `TestsTracker`, `TestsStore` (files, backups, samples), `TestsLoad` (the loader against the plain loops it replaced), `TestsTitlesOnDisk` (old titles left in their files: every reader and writer against a store that holds everything), `TestsFeatures` (the biggest), `TestsReports`, `TestsEdits`, `TestsSweep`, `TestsEdges` (the first and last of a range, after midnight, exactly the limit, New Year), `TestsSafety` (files in use, saves and backups that fail, the clock jumping), `TestsGame`, `TestsQuests`, `TestsSpicy`, `TestsPhone` (the phone view, against `docs/phone/reference/vectors.json`; its QR codes are read back by a decoder in the test), `TestsPhoneFeed` (what the phone gets and what it must never get), `TestsPhoneSync` (what is sent and when: `PhoneRig`, a data folder with a clock and a fake relay; every rig writes a few files, so use one for several cases), `TestsPhoneData` (the made-up history behind `phone/fixtures`, shared with `tools\phone.cs`). Temp dirs (`NewDir()`, deleted at the end of the run), fake times and samples, "today" injected into `Service`.
- **`phone/fixtures/` holds what this program says about a made-up history**, byte for byte: the feed's blobs, `expected.json`
  (which the phone's page is tested against), `icons.json` (made-up icons, apart: the feed's head names none) and QR codes. So a change to a game rule, a badge's or quest's text, `Fmt` or a
  `Glance` rule fails `TestPhoneFixtures` until they are written again: run `.\tools\tools.bat phone ..\phone\fixtures`, look at
  the diff, copy its blobs to `site/app/demo/` (the page's sample data, compared by its tests), and commit both with the change.
  The history itself must keep certain cases (`PhoneHistoryHolds`).
- **The phone's page and relay** (`phone/`, once `npm ci`): `npm run test:unit` (also on GitHub), `npm run test:e2e` (a headless browser
  on a pretend phone, the relay's real code behind it; about 40 s, its files side by side; only on this PC, before a push that changes `site/app` or `phone/relay`).
  No test browser can reach the internet. What the service worker does is tested behind a real connection (`server.mjs`): Playwright can't answer the browser's own look for a newer one.
  Every state of the page is a row in `phone/test/e2e/states.mjs`, which the tests and the pictures share: `node tools/shots.mjs [state…]`
  writes them to `phone/test/out/shots`, dark and light, two widths. Look at them after a change; nothing compares them.
- `UiTests*.cs` (`UiTestsWindow.cs`: `TestMainWindow` and `TestPages`, both on a `SampleWindow`): show forms at (-30000, -30000), location set **before** `Show()` (and `test.bat` runs them through `tests\run.cs` on a desktop that is never shown, as `tools.bat` does its window tools: a shown window takes the focus, from a game too, and a menu is pulled back onto the screen; run `build\uitests.exe` by hand only through `build\run.exe`), and
  call `StopPolling(form)`: the window's own 2-second refresh would otherwise land in the middle of a check now and then (`SampleWindow` does it). Assert content with `HasColour(bmp, ...)`.
  Everything runs at 120%; `TestControls` and `TestSmallWindow` once more in dark at 90%. `TestPages` opens every
  dialog once: `OpenPage(form, dlg)` / `ClosePage`, or `CheckPage` for one opened from a menu, carry the checks every page
  must pass, and a row of `DialogCatalog` that no check opened is opened at the end. `test.bat` runs `uitests.exe` in five
  parts side by side: `pages` (that test), `actions`, `setup`, `rest` and `start`; without an argument it runs everything. Tests
  never write to the registry (`svc.GetAutostart`/`SetAutostart` are replaced) or start the hooks.
- `UiTestsActions.cs`: what the buttons, menus, switches and the mouse do. `Press(page, "Set limit")` clicks a button or menu item by
  its text and fails when it is missing or off; `Raise(control, "MouseMove", args)`, `ClickAt`, `Leave` and `Key` hand a control
  the event (real mouse messages don't reach a hidden desktop). `TestSettingsPage` has a table of every switch and drop-down on
  Settings: a new row fails until it is in there. A message box (`Msg.Show`) fails the test unless it is pressed inside
  `Boxes(answer, () => ...)`, which returns its text; `boxDefault` is the button Enter presses (a question that deletes: No).
- **What the hidden desktop can't show**: Windows never puts its picture together, so a window that is black, white or empty for a moment
  looks right in every test and picture (the page fade was black at first, and the user saw it). Such things are asked about instead: does
  a see-through window still wait to be painted (`GetUpdateRect`; for any other window off the screen the answer is always no), was the window cloaked while it came, how solid is it (`PageFade.Solid`), who takes the steps
  (`CheckPageMotion`). Don't put a window on the user's own desktop to look, not even far off the screen: it comes up and takes the focus.
- Motion is off in the tests and pictures. `Moving(() => ...)` turns it on with a clock of its own, `Steps(seconds)` moves it on
  (`TestMotion`, `CheckPageMotion`). `tools.bat shots dark 90 motion` writes every movement picture by picture (`motion-setup`: an install).
- `UiTestsPhone.cs`: the phone view's requests (`PhoneLink.Http`), the real thing against a listener on 127.0.0.1
  (`CannedRelay`), and Tools > Phone with every button of it (`PhonePage`, run by `TestPages` on its window, against `PageRelay`).
  Everything else asks a fake through `PhoneLink.Send`: a test never reaches a relay. Pictures: `dlg-phone` (off), `dlg-phone-on`,
  `dlg-phone-code` (always the same code, from the vectors' key).
- Pictures of pages in use: `dlg-limits-set`, `dlg-rules-set`, `dlg-input-used`; `dlg-focus-on` and `dlg-backups-on` only come from `shots` (they show the
  clock and a path). `empty-<id>`: ten pages with no data at all. `msg-delete`, `msg-info`: the message card. It is asked for real in
  `TestMessageCard` (`UiTestsSetup.cs`).
- `UiTestsGame.cs`: the game's strip, Progress, badges, rewards, confetti. `UiTestsStart.cs`: `Program.Main` itself on a throwaway folder (`--data`), in a process
  of its own: welcome, tray menu, the window freed and built again, a new size, each notification's click, Quit. It prints where
  the app is when it hangs.
- `TestDocs` checks the README copy, the badge counts in the README and `docs/GAME.md`, and that every `src` file is named in a file map
  (`docs/MAP.md`, `docs/UI.md`, `docs/GAME.md`). A pattern with a star counts for every file it fits, so don't write one that
  fits all core files: a new one would pass without a line.
- Stress: `tests\stress\stress.bat [volume [years] | conc | edges | long | all]`. All-time `RefreshAll` stays under ~20 ms on
  3 years of data (~40 ms at 10; the past part of the summary is cached); slow work (backups) goes on a worker thread, never the UI thread.
  `volume` times the load (10 years: ~0.4 s and 107 MB) and what each kind of file costs; the limits on the load and the
  game's full replay grow with the years, so `volume 10` passes when nothing is wrong. It also times the first window as
  the app starts (the game counted on its worker: ~0.25 s at 10 years, ~0.8 s when it waits for the game).
- Never run the setup for real here (`TimeTrackerSetup.exe`, `--setup`, `--uninstall`): it writes the registry and asks the
  user's running app to quit. Exercise `Installer` with a `SetupPaths` in temp folders and `Real = false`, as `UiTestsSetup.cs`
  does. There `OtherRegistry` gives what does write the registry an empty key of the test's own, and `Installer.Recycle` is
  replaced: nothing of a test's goes into the user's Recycle Bin.
- **A whole install, "Update now" and removal, for real**: `.\tools\tools.bat update` (about 16 s, hidden). It builds the source under
  other names (registry keys, folders, mutex, signing key, a downloads page on this PC), starts it and clicks its buttons.
  `tools.bat update v2026.12.20.7` starts from a published version instead: what friends' copies will do with this source. Run
  both after a change to the setup or the update, and before a release. It stops when a real name is left in the source.
- Not covered: the real tray icon, live resize, the file pickers (Export, the extra copy's folder), what opens another program
  (Open folder, Print, Year in review in the browser). Ask the user to try these by hand.
- **The screen matters.** On a narrow screen (a remote or phone session, under ~1300 px wide) dialogs are capped to
  the screen: the pictures differ, and a few window checks fail ("the track is shown"). Check
  `[System.Windows.Forms.Screen]::AllScreens` before blaming a change, and never `look accept` on such a screen.
