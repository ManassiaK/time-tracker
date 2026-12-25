# Development plan: what's left

The cleanup and feature phases planned on 2026-12-03 are done (dev tools in the repo, split files, skills, the settings
table, collectors, notices, data versioning, the backup build, Trends, Rhythm, Breaks, Calls & sound, remove time, undo,
and the December 2026 UI sweep). On 2026-12-04 the app became shareable: a setup wizard and uninstaller in the exe, a
daily update check, the public GitHub repository with releases, tests on every push, and a web page. Their history is in
git and `CHANGELOG.md`. This file keeps only what is still open
and what was decided, so nothing gets proposed twice.

## Approved for the loop (2026-12-12: every small and medium idea, in this order)

The user approved all of these at once; a `/loop` session takes the first row, builds it following `CLAUDE.md` and the
matching skill, runs `test.bat` and the pictures, commits and pushes when everything passes, and moves the row to
"Done by the loop". It never publishes a release (that stays the user's yes, each time) and never pushes a tag.
Anything that needs the user's judgment goes under "Needs a decision" and the loop takes the next row.

| Idea | Size | Notes |
|---|---|---|

## Needs a decision

Written by the loop when a row can't be finished without the user: a visible choice, a data-format question, a reverted
idea. Empty means nothing is waiting.

## Done by the loop

| Idea | Commit | Notes |
|---|---|---|
| Split CLAUDE.md | 154054c | `docs/DATA.md` and `docs/TESTS.md`; `TestDocs` reads every `docs/*.md` for the file map. On the way, 6cb02cf: the confetti picture was taken from a shown form whose clock runs, so it differed every run |
| A shortcut key for the tray pop-up | c17c79a | Settings > General > Shortcut key: Ctrl+Alt+T toggles the quick glance, off by default. Pressed for real on a copy of the samples: opens, closes, clean log |
| Focus as a state | 221af05 | Header: "Focus · 18:32 left  ·  Tracking · app"; the quick glance shows the same and has a "Focus 25 min" / "Stop focus" button (the Focus page's defaults, one shared definition) |
| One page layout | 80f56c1 | Sites & docs, Keyboard & mouse, Search, Records and Reports now read note, period switch, content, actions like the small lists. Calendar: "All" plus every real category (custom too), each in its own colour; `CalendarDay` keeps seconds per category name |
| A demo video per release | 3a4adba | `tools.bat video` finds ffmpeg by itself (`TIMETRACKER_FFMPEG`, else PATH: winget's Gyan.FFmpeg is installed here); the `release` skill runs it after the build and says where the MP4 is. On the web page since 2026-12-13 (`site\demo.mp4`, see "Decided") |
| Settings rows as data | e9622d2 | The rows are `SettingRow`s in `SettingsDialog.Rows` (still one `add()` each: the controls are wired by hand, so a static table would not pay off). The UI test reads them: group is a tab, unique titles, a sentence each, no empty tab, each row visible only on its tab |
| Limits in the app list | 0683b74 | A ring and "20m / 1h" at the right of the name (the milestone's spot; the limit wins), muted / amber from 80% / red when reached; the Time column is plain again. Right-click > "Set daily limit…" opens the app's details on the limit box (one home: the box that was already there) |
| Website limits | 36be02a | A `site:Name` key in the same `limits.tsv` (an older build keeps an unknown key and never reaches it, so no new file): the day is every browser's `site` stat for that name added up. Reached, notified, in the Records streak and the game like an app's; the Limits page picks from the forty biggest websites. Not on the app list's site rows: a row shows one browser's time, the limit spans all |
| Weekday and weekend limits | 5ac3864 | An optional third column in `limits.tsv` (`weekdays` / `weekends`): on its days that limit replaces the every-day one; an older build ignores the column and holds it every day, so no new file. `GetLimits(day)` gives the ones holding on a day (rows, notice, streak, game); the Limits page has an Every day / Weekdays / Weekends pill and lists each rule with its days |
| Tidy history | 8244295 | Settings > Data: "Keep window titles" Always / 1 / 3 / 6 / 12 months (`title_months`, written only when set) and "Data size". Once a day `Service.TidyHistory` folds the rows of days before the last N whole months into one per hour, app and rule category (`UsageStore.ForgetTitles`): the time stays, the month's file is rewritten |
| A category as a hub | d381d8d | Double-click or Details… on a category row in the Categories view opens `CategoryDialog`: apps, total, its daily limit and the Overview (`OverviewPanel`, shared with `AppDialog`; `Service.GetAppOverview` takes `cat:Name` too) |
| 15-minute bars for Today | 37e16bc | A single day with a timeline draws 96 quarter-hour bars (`Summary.Quarters`, `CoreQuarters.cs`): each hour spread over its quarters by the segments, adding up to the hours; same `HourAxis`, a click still picks the hour. Other periods and days without a timeline keep hours |
| Projects | 3af835a | `ProjectCollector` stores `prj␟exe␟name` from `Extract.ProjectOf` (VS Code family, Visual Studio, Zed, JetBrains, Sublime, and the folder of a path in the title, like Notepad++); `GetProjects` adds it up by name across apps, listed on Sites & docs. Office titles carry no folder, so Office documents give no project |

## Open ideas (not approved for the loop; each needs a go-ahead)

| Idea | Size | Notes |
|---|---|---|
| Code-signing certificate | costs money | The only thing that removes the "Windows protected your PC" warning (roughly $100 to $400 a year). The user's call |
| Ctrl+K "go to anything" | large | One box finds an app, site, page, setting or window title; replaces Search titles |
| Time Tracker on your phone | large | The user's idea (2026-12-23). The PC's half is built and invisible until a relay is online: `docs/phone/GO-LIVE.md` has what is left. The plan: `docs/phone/README.md`. An opt-in, one-way, encrypted copy for a web app on the phone. It reverses "cloud sync" under Decided on purpose; that line is reworded when the feature ships |

## A heavier window, a light background (2026-12-20)

The user allowed a much bigger exe and heavier use while the window is open, as long as the app stays minimal in the
background. The rule: heavy work (analyses, indexes, animation, big caches) runs only while the window is open and is
freed when it closes; the tracker records nothing new every second (no screenshots, faster sampling or page content).

### Step 1, built: the closed window is freed
Closing the window hid it, and the hidden window kept everything and refreshed every 30 s. Now, two minutes after it is
closed, `Program.FreeWindow` disposes it with its pages, drops the views' caches and hands the memory back to Windows; a
start with Windows builds no window at all. `docs/UI.md` ("The window may not exist") has the rules. On the way: the
window's seven menus were never disposed, and a shown one kept the whole window alive (also the old window after every
size or theme change); `TestPages` now fails when anything holds a freed window. Measuring the real exe found two more:
a window open longer than two minutes was never freed (hiding while closing raises no `VisibleChanged`: now
`MainForm.ClosedToTray`), and background chores pulled the whole history back in (the milestone check every five minutes
copied every row; the game's replay at start and the share file filled the per-day cache for good: now
`UsageStore.SecondsByApp` and `Rows(…, keep: false)`).

Measured on 2026-12-20: the release exe before and after, on an invisible desktop with made-up data, in Task Manager's
"Memory" column (the private working set; private bytes in brackets):

| Made-up data | Before | After |
|---|---|---|
| One year of heavy use, started with Windows, 12 min later | 60 MB (79), still climbing | 23 MB (53) |
| One year, the window used, then closed: 4.5 min later | 60 MB (79) | 9 MB (55) |
| Three days, started with Windows, 4.5 min later | 13 MB (33) | 4 MB (30) |
| Three days, the window used, then closed: 4.5 min later | 18 MB (38) | 5 MB (35) |

Right after the window is freed it reads 2 to 6 MB. Within about ten minutes it settles near the size of the data held in
memory (`tracker.log` says it at start: "about 21 MB in memory" for that year) and stays there: the garbage collector
walks what is still held. A copy in daily use read 35 MB (62 private) before this change. **The background budget**: after
a close or a start with Windows, the "Memory" column stays near the data's own size plus a few MB. A heavier window may
cost what it likes while it is open, as long as freeing it brings the number back here, and a chore that runs without the
window keeps nothing of its own.

### What's next, in this order (each needs a go-ahead)
| Idea | Notes |
|---|---|
| Zoomable day | Drag across the timeline to zoom from 24 hours to minutes and see every app switch; scrub a day as a replay |
| Attention | How long you stay in one app before switching, switches per hour, longest focused stretches, per app and day |
| Every day in one picture | A row per day, a pixel per minute, coloured by category; also saved as a PNG card to send |
| ~~Site icons and a list of known programs~~ | Built 2026-12-20: 580 well-known sites (from about 140) with their own icons (`assets\site-icons.bin`, 1.2 MB, fetched once by `tools.bat icons`; the app never goes online), drawn in the app list's site rows, Sites & docs and Limits; app icons at 64 px and kept in the data folder's `icons\` for uninstalled apps; 1,211 program files with categories (from about 600) and names for code-named ones. The exe is about 2.2 MB |
| Later | Patterns found for you (counted once on a worker, cached by Epoch), what leads to what, forecasts and what-ifs, compare two periods or apps, an all-time map, motion (one picture per chart, only the hover redrawn), badge and level art last |

What the data can tell: the timeline is the app in front (and its category) to the second, short gaps joined, on days
recorded since it existed; sites and documents are only totals per day, window titles per hour. So "what leads to what"
and "attention" are between apps, not tabs ("after Discord, Chrome", not "after Discord, YouTube").

The cost of a bigger exe: every release commits the setup exe to `release\` (24 releases, 5.7 MB of history so far).
Images and compressed data don't compress again in git, so try two builds with the big part before committing to it,
aim for about 3 to 5 MB, and keep bulky data in one compressed block that rarely changes. The web page says "Under 1 MB": the
site icons make the exe about 2.2 MB, so the publish that brings them changes it ("About 2 MB"). A bundled font, dropped at first, came with the Google look (2026.12): Google Sans Flex, three static weights, about 0.4 MB more.

## Ten years of data: the plan (2026-12-13: all four steps built)

The app reads every saved day into memory when it starts and keeps it there. Nothing is wrong at today's size. This is
what happens later, and how to fix it in steps that each stand alone. No step changes a file: older builds and backups
keep working and `data_version` stays 1.

### What was measured

`tests\stress\stress.bat volume 10`: ten years of heavy use (3,651 days, 1.3 million usage rows with titles, 102 MB of
files), all measured on one PC.

| At start | Before | Now, with all four steps |
|---|---|---|
| Reading the data | 2.3 s | 0.4 s the first time the files are read, 0.28 s once they are in Windows' cache |
| The first window | 1.2 s more, 0.63 s of it the game replaying every day | 0.25 s more; the game strip fills in about half a second later |
| Memory for the data | 368 MB: usage with its window titles 233, stats 93, timeline 41 | 107 MB: 42, 44 and 23 (145 before step 3) |
| With the window open | ~400 MB | ~150 MB |
| Everything afterwards | fine: a refresh 5 to 40 ms, All time 0.2 s once and then cached, Search 0.16 s | the same; Search 0.09 s (the old files are read on all cores), an app's page 0.065 s instead of 0.04 (its all-time titles come from the files) |

At three years: 0.12 s and 44 MB. A first start on the sample files takes 4 ms longer than before (77 against 73).

The test data's titles repeat a lot (16,699 different strings in 2.7 million lines); real titles repeat less, so real
memory is higher. A scratch loader that kept every title as its own text measured 239 MB at ten years, and 117 MB with
titles in memory for the last 13 months only (step 3). Reading old titles back when asked is cheap: one month's file
3 ms, every usage file searched for a text 0.23 s (0.04 s on all cores). The first window with the game already
counted: 0.12 s.

### The goal

At ten years of heavy use: data read in under half a second, the window up within a second, under 150 MB.

| Step | Size | Gets (at ten years) | Touches |
|---|---|---|---|
| 0. A start-up line in the log | built | The real numbers on real data, without anyone opening it | `Program.cs`, the stress test |
| 1. A faster loader | built | Reading 2.3 s to 0.3–0.4 s, memory 368 to 145 MB (more with titles that never repeat) | `StoreLoad.cs` |
| 2. The window doesn't wait for the game | built | The first window 0.8 s to 0.25 s (same run of the stress test) | `CoreGameRun.cs`, `MainFormRender.cs`, `Program.cs` |
| 3. Old titles stay on disk | built | Memory 145 to 107 MB on the test data; titles that never repeat no longer cost memory past 13 months | `StoreTitles.cs`, `Store*.cs`, `docs/DATA.md` |

### Built
- `tracker.log` gets a line at every start, like `loaded 3,651 days in 250 ms, about 160 MB in memory` (`Program.cs`).
  The memory is counted before a clean-up, so at ten years it reads 15 to 20 MB high. This line on the real data
  decides when steps 2 and 3 are worth building; nobody has to copy or open the data to know.
- The loader is `StoreLoad.cs`: a worker per file, each line read by hand, equal texts kept once. `TestLoader`
  (`tests\TestsLoad.cs`) reads the sample files, a file of odd lines and a made-up year with it and with the plain loops
  it replaced, and compares every row, timeline piece and stat.
- The stress test times the load twice (the first read, then from Windows' cache) and per kind of file, and its load and
  replay limits grow with the years: `volume 10` reports no problems.
- Step 2, built simpler than first planned: only the window's refresh stops waiting. With `ReplayInBackground` on,
  `Service.GetGameIfCounted` (used by `MainForm.RenderGame` alone) starts the first replay on the worker and returns
  null when it isn't in within 40 ms; the header's game strip stays empty until `Service.GameReplayed` fires and
  `Program` passes it to `MainForm.GameArrived`. Every other caller (Progress, the quick glance, Records, the
  rewards, `NewGameEvents`) still calls `GetGame`, which waits for that worker: they get the whole game or wait the
  rest of the half second, so there is no "still counting" state to show, no saved level to trust and no way for
  half a history to fire a level-up. A history counted within the 40 ms (a few months) opens with the game in
  place, as before. The stress test times it: "first window as the app starts".

### Step 3 as built: old titles stay on disk
The rules are in `docs/DATA.md` ("Old titles stay on disk") and at the top of `StoreTitles.cs`. What differs from the plan:
- **Which months**: the newest month *with a usage file* and the 12 before it stay whole, not "this month": the store has
  no clock, and tests stay the same whatever today is. `new UsageStore(dir, months)` chooses another number.
- **One door became two calls**: a writer calls `WarmDay(day)` (or `WarmWhere` for many days) before it changes anything,
  instead of fetching rows from a `DayForWrite`. `Changed(day)` no longer marks the usage file of a month on disk, so a
  timeline-only or stats-only edit of an old day leaves that file alone.
- **Odd data keeps everything in memory**: a usage file not named `usage-YYYY-MM.tsv`, or one holding another month's
  day. "The month's file" is then not where a day's titles are, so nothing goes to disk, as in every earlier build.
- **`ForgetTitles`** reads a month only when the cut-off day is in the middle of it.
- **A file that can't be read back** refuses the edit (`UserException`, nothing changed); for a reader of titles that
  month is answered without titles and the error is logged.
- **Tests** (`TestTitlesOnDisk`): three made-up years, each reader and each writer run on a store with everything in
  memory and on one with 23 months on disk; rows, answers and saved files must be the same byte for byte.
- Totals are the same to the last digit for files the app wrote. A hand-made file with the same hour, app, title and
  category twice in a day can differ in the last digit of a sum until its month is brought back.

### Looked at and left out
- **Older months as daily totals** (the first idea here): Rhythm, a past day's hourly chart, reports and the game's
  hour badges need the hours. Rows without titles keep them and cost about 30 MB at ten years.
- **A totals file per old month, so start-up skips the old usage files**: a second copy of the truth that can go stale, to
  save about 0.1 s. Worth another look only if a cold start (after a reboot, the 100 MB not yet in Windows' cache)
  proves slow on a real disk; step 0's line will show it.
- **Loading old months after the window is up**: All time, the game and the daily chores ask for everything anyway, and
  every reader would have to wait for the loader.
- **Past days packed into arrays** (stats 43 MB, timeline 22 MB, usage about 30 MB after step 3): maybe half of that back,
  for a second set of shapes in every reader.
- **A database**: the app is one exe with no dependencies, and its files open in Notepad.

## Still yours to do

- **Try the setup and an update on a friend's PC**: install, update and removal run for real here with stand-ins under other names
  (`tools.bat update`, 2026-12-22), and every published version reads the live downloads page and accepts its signature. What
  only another PC can show: Windows' warning about an unknown program, antivirus, the shortcut on a real desktop.
- **GitHub's command-line tool** (optional): `gh` is not installed. With it, signed in once, Claude could read issues and
  test logs and change repository settings; without it only pushes and public pages work.
- **A licence** (optional): the public repository has none, so others may read the code but not reuse it.

## Decided (don't propose again)

- **C# 5 stays.** It builds on any Windows with nothing installed; the .NET SDK compiler is the backup only (`build-roslyn.bat`).
- **No sound effects.** Built in 2026.12.3.11 and removed the same day: the user didn't like them.
- **Two PCs, one history**: dropped (one PC only; a phone shows one PC, too).
- **Goals** (the opposite of limits): dropped, daily quests cover it.
- **Break reminder** is off by default.
- **Quit** is in Tools and the tray menu, not a footer button.
- **The game stays a light extra**: no new main-window controls or notifications for it.
- **One public repository** (github.com/ManassiaK/time-tracker) for source, releases and the web page; commits use the
  GitHub noreply address. Releases are published only on the user's yes, each time.
- **Our own setup wizard**, not Inno Setup or similar: one build, matches the app. Revisit only for wide public distribution.
  Left out of it on purpose: choosing the folder, installing for all users, an install without a window.
- **Releases are built and signed on this PC** (2026-12-13), the setup file committed to `release\` as now. GitHub only
  checks the hash and publishes. The release key never leaves this PC: no key as a repository secret, no signing on GitHub.
  If the repository grows heavy, the next step is identical-bytes builds with the SDK compiler, still signed here.
- **The demo video goes on the web page** (2026-12-13), under "Watch it for 20 seconds": `site\demo.mp4`, one file
  replaced each time a release is published (about 1.2 MB of git history per release). Not a release asset.
- **The update check** is on by default, once a day, sends nothing, and never installs without a click.
- **Left out on purpose**: cloud sync (the one exception is the phone view: opt-in, one-way, encrypted, one PC), blocking or minimising apps, typing
  in offline activities.
