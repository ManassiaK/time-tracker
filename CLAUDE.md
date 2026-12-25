# TimeTracker: notes for Claude

A native Windows time tracker: .NET Framework 4.x WinForms, one exe, no dependencies. It counts only the **foreground**
window, sampled once a second. The same exe is its own setup wizard and uninstaller. It goes online for two things only:
the daily update check, which sends nothing about the user and has a Settings switch, and the phone view, off until the
user sets it up, which sends an encrypted copy of the totals (`docs/PHONE.md`).

This file is what every session needs. **Read the matching doc before you start:**

| Working on | Read first |
|---|---|
| Any window, dialog, control, colour or font | `docs/UI.md` |
| Core code: tracker, `Service`, names, sites, updates, setup, Windows and browser calls | `docs/MAP.md` (what each file does, and its traps) |
| XP, quests, streaks, badges, rewards, Progress, confetti | `docs/GAME.md` (badge pictures: `docs/BADGE-ART.md`) |
| `Store*` files, `StatKeys`, a setting, a file format, editing a past day, deleting data | `docs/DATA.md` |
| The phone view (`*Phone*.cs`, `CoreQr.cs`, `phone/`) | `docs/PHONE.md`; its contract: `docs/phone/PROTOCOL.md` |
| Tests | `docs/TESTS.md` |
| New ideas | `DEV-PLAN.md` (open, and decided against) |

Skills for recurring jobs: `release`, `add-dialog`, `add-tracker` (count something new), `add-notice`, `add-setting`,
`add-badge`, `screenshots`.

## Hard constraints
- **Never touch real data in `%APPDATA%\TimeTracker\`.** Run the app on a copy: `--data <dir>` (no single instance, hooks
  or show listener). `TIMETRACKER_THEME=dark|light` forces the theme.
- **C# 5 only** (Windows' own `csc.exe` v4.0.30319). Not allowed: `$""`, `?.`, `nameof`, `=>` members, `out var`, tuples,
  pattern matching, auto-property initializers. Lambdas and default parameters are fine.
- References: `System`, `System.Core`, `System.Drawing`, `System.Windows.Forms`. No NuGet.
- Core files (`Model.cs`, `Tracker.cs`, `Service.cs`, `Extract.cs` and every file starting with Store or Core) stay free of
  WinForms and Win32; Win32 goes only in the `Win` files. Name a new core file Core-something and the build scripts pick it up.
- Big classes are `partial` across files (`Service`, `GameRun`, `Game`, `MainForm`, the test class `T`). Keep static
  initializers that read each other in one file: the order across files isn't defined.
- `.gitattributes` has `* -text`: files mix LF, CRLF and BOMs, so keep each file's line endings and BOM.
- `README.txt` is the user's manual; `source/README.txt` must stay an identical copy.

## Git, GitHub, releases
- Branch `main`, remote `origin` = https://github.com/ManassiaK/time-tracker, **public**. **Commit on your own when a
  change is finished and `test.bat` passes, then `git push origin main`** (the user asked for both). One commit per change,
  saying what and why. Docs-only changes need no test run. Never commit half-done work or failing tests, never force-push.
- Everything pushed is public, and the user wants to stay anonymous in it: no real names beyond the git identity, no email
  addresses (commits use `ManassiaK@users.noreply.github.com`, set in this repo's config), no personal data or paths from
  `%APPDATA%`, no path with the Windows user name, nothing about the user's devices, habits or tastes. Commit messages
  too. Commit with `TZ=UTC` set, so the time zone isn't in it.
- After a push, check GitHub's run (`test.bat ci`: everything compiles, core tests pass, `build.bat` works; window tests are
  only reported, its screen is 1024x720): `curl -s "https://api.github.com/repos/ManassiaK/time-tracker/actions/runs?head_sha=<sha>"`,
  and for the reasons `.../actions/runs/<id>/jobs`, then `.../check-runs/<job id>/annotations`.
- **Building and publishing are the `release` skill.** Pushing a `v<version>` tag publishes to friends, whose installed
  copies then update themselves: only with the user's yes for that release. What isn't published reaches nobody. Versions
  are dates (`2026.12.3`, a second one that day `.2`). The user's own copy is the top-level `TimeTracker.exe`, never
  installed: they quit it and copy the new one over it.
- The web page is `site\` (https://manassiak.github.io/time-tracker/), in the app's own look, dark first: plain HTML, CSS and
  JS, no libraries, nothing loaded from elsewhere but the version number (GitHub's API). Its pictures (`.\tools\tools.bat site`,
  after `look accept`) and `demo.mp4` show the **published** release, on made-up data. Keep its claims true to that one.
  After a change: commit, push, `git subtree push --prefix site origin gh-pages`.
- That push also publishes `site\app\`, **the phone's page** (`docs/PHONE.md`), which does talk to the relay, may be ahead of the
  published exe, and must go on reading what every published exe writes. Every page on `manassiak.github.io` shares its storage:
  besides this repository's `site\`, publish nothing there that runs script (the user agreed), and keep both pages' policies.

## Build and test (PowerShell, in `source\`)
```powershell
.\test.bat
```
- About 13 s: builds with `/warnaserror+`, then runs the core tests, the window tests in five parts and the pictures side by
  side. Exit 0 only if all pass (`All tests passed.`); `SKIP:` means the screen is too small for a check. Delete `build\`
  afterwards. **Keep it fast** (the user asked; how: `docs/TESTS.md`).
- **Never start `uitests.exe`, `look.exe` or a tool's exe directly**, only through the batch files or `build\run.exe`: they
  run on a desktop that is never shown. Any shown window takes the focus from what is in front.
- **Pictures**: every view, light and dark at 90%, compared pixel for pixel with `tools\out\look\base` (local, tied to this
  screen's DPI; a first run makes the reference). A UI change fails on purpose: look at the before | after | difference PNGs in
  `tools\out\look\diff`, and only if every change is intended run `.\tools\tools.bat look accept` (or `look accept main,dlg-app`).
- CS0108 means a member named like a `Control` member (`Paint`, `Layout`): rename it.
- `.\build.bat` writes `source\dist\TimeTracker.exe` and the identical `TimeTrackerSetup.exe` (no tests).
  `build-roslyn.bat` is the backup build (the .NET SDK's compiler, still C# 5), checked by `test.bat` when an SDK is there.
- Dev tools instead of scratch programs: `.\tools\tools.bat shots | look | site | update | sim | glyphs | counts | phone | video | icons | pepper | art | sign`
  (usage at the top of `tools.bat`, output in `tools\out\`). `shots` is how to look at the UI.

Shell traps on this PC:
- Run the batch files from **PowerShell**, by path (`.\x.bat`, inside a batch file `%~dp0x.bat`): `cmd //c` from Git Bash fails,
  and there csc's `/flags` become paths.
- No Python. Prefer the Edit tool. For exact multi-line edits use perl with `index`/`substr` on the raw file, dying when the
  text is missing. sed and perl misfire on `\|` and Windows paths, and `sed -i` turns a CRLF file into LF (check `git diff --stat`).
- A batch file with labels stays CRLF: in an LF one cmd can miss a label.
- PowerShell 5.1 reads a `.ps1` without a BOM as ANSI. Never name a function `R`, `rd` or `rm`.

## How it fits together
- **Data flow**: `SampleForeground` → `Tracker.Tick` → `Commit` → `UsageStore` → `Save()` on a worker thread
  (`FlushInBackground`): the tracker must never wait on the disk, because `Tick` drops gaps over 5 s as sleep. Every `Service`
  read calls `_tracker.Commit()` first. Threads: tracker (1 s), UI (`MainForm` polls every 2 s), input hooks, show listener.
- **`Service` is the UI-free API** (`Service.cs` and most Core files): numbers and sentences are made there and tested there,
  windows only show them.
- **The window may not exist** (the user asked: heavy while open, minimal in the background). Two minutes after it is closed
  `Program.FreeWindow` disposes it; a start with Windows builds none. `Program.Window()` builds it, `Program.Live()` is null
  without one, other threads use `OnUi`. The tray, notices and quick glance work without it, nothing may hold a disposed
  window, and background work must not load the whole history. Details: `docs/UI.md`.
- **One window**: every dialog opens as a page of the main window, from one row in `DialogCatalog`. Never call `Show()` on one.

## Conventions
- Errors for the user throw `UserException`; everything else goes to `Log.Error`, and background code never throws to the UI.
  Message boxes go through `Msg.Show`, never `MessageBox.Show`: the tests answer them.
- Time is `double` seconds. Days are `yyyy-MM-dd` strings compared ordinally. `Fmt.Inv` for anything persisted. `Fmt.Dur`
  ("2,031h 05m") is for display only: never parse or persist it.
- "Today" = `Tracker.LogicalDay(now, DayStartHour)`: the day starts at 4 AM by default, so 1 AM counts toward yesterday.
- A date that can be from another year goes through `Fmt.ShortDay(day, today)`, which adds the year then.
- Texts are in British spelling (colour, Customise). A menu item or button ends in "…" only when it asks something first.
- Anything that deletes data in bulk makes a `before-delete` backup first (`docs/DATA.md`).
- When proposing visual options, show mockups or real screenshots, not ASCII.
- Decided by the user: Google's Material 3 look; no sound effects; Quit lives in Tools and the tray, not on the rail.
- Spicy content stays off by default and out of the public texts and pictures (`docs/MAP.md`).
- A new `src` file gets a line in `docs/MAP.md`, `docs/UI.md` or `docs/GAME.md` (`TestDocs` fails otherwise). Keep this file
  short: what only matters in one area goes in that area's doc.
