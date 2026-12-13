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

- **Where the demo video goes** (2026-12-12): `release` now makes `source\tools\out\video\TimeTracker-demo.mp4` (1.2 MB, 20 s,
  made-up data) but nothing publishes it. Options: (a) a release asset (copy it to `release\` and add it to `release.yml`: +1.2 MB of
  git history per release, like the setup exe); (b) on the web page (`site\`, one file replaced each release, same cost on
  `gh-pages`); (c) keep it local and post it by hand where you like, as now.

## Done by the loop

| Idea | Commit | Notes |
|---|---|---|
| Split CLAUDE.md | 154054c | `docs/DATA.md` and `docs/TESTS.md`; `TestDocs` reads every `docs/*.md` for the file map. On the way, 6cb02cf: the confetti picture was taken from a shown form whose clock runs, so it differed every run |
| A shortcut key for the tray pop-up | c17c79a | Settings > General > Shortcut key: Ctrl+Alt+T toggles the quick glance, off by default. Pressed for real on a copy of the samples: opens, closes, clean log |
| Focus as a state | 221af05 | Header: "Focus · 18:32 left  ·  Tracking · app"; the quick glance shows the same and has a "Focus 25 min" / "Stop focus" button (the Focus page's defaults, one shared definition) |
| One page layout | 80f56c1 | Sites & docs, Keyboard & mouse, Search, Records and Reports now read note, period switch, content, actions like the small lists. Calendar: "All" plus every real category (custom too), each in its own colour; `CalendarDay` keeps seconds per category name |
| A demo video per release | 3a4adba | `tools.bat video` finds ffmpeg by itself (`TIMETRACKER_FFMPEG`, else PATH: winget's Gyan.FFmpeg is installed here); the `release` skill runs it after the build and says where the MP4 is. Not published anywhere yet: see "Needs a decision" |
| Settings rows as data | e9622d2 | The rows are `SettingRow`s in `SettingsDialog.Rows` (still one `add()` each: the controls are wired by hand, so a static table would not pay off). The UI test reads them: group is a tab, unique titles, a sentence each, no empty tab, each row visible only on its tab |
| Limits in the app list | 0683b74 | A ring and "20m / 1h" at the right of the name (the milestone's spot; the limit wins), muted / amber from 80% / red when reached, hover says what is left; the Time column is plain again. Right-click > "Set daily limit…" opens the app's details on the limit box (one home: the box that was already there) |
| Website limits | 36be02a | A `site:Name` key in the same `limits.tsv` (an older build keeps an unknown key and never reaches it, so no new file): the day is every browser's `site` stat for that name added up. Reached, notified, in the Records streak and the game like an app's; the Limits page picks from the forty biggest websites. Not on the app list's site rows: a row shows one browser's time, the limit spans all |
| Weekday and weekend limits | 5ac3864 | An optional third column in `limits.tsv` (`weekdays` / `weekends`): on its days that limit replaces the every-day one; an older build ignores the column and holds it every day, so no new file. `GetLimits(day)` gives the ones holding on a day (rows, notice, streak, game); the Limits page has an Every day / Weekdays / Weekends pill and lists each rule with its days |
| Tidy history | 8244295 | Settings > Data: "Keep window titles" Always / 1 / 3 / 6 / 12 months (`title_months`, written only when set) and "Data size". Once a day `Service.TidyHistory` folds the rows of days before the last N whole months into one per hour, app and rule category (`UsageStore.ForgetTitles`): the time stays, the month's file is rewritten |
| A category as a hub | d381d8d | Double-click or Details… on a category row in the Categories view opens `CategoryDialog`: apps, total, its daily limit and the Overview (`OverviewPanel`, shared with `AppDialog`; `Service.GetAppOverview` takes `cat:Name` too) |
| 15-minute bars for Today | 37e16bc | A single day with a timeline draws 96 quarter-hour bars (`Summary.Quarters`, `CoreQuarters.cs`): each hour spread over its quarters by the segments, adding up to the hours; same `HourAxis`, a click still picks the hour. Other periods and days without a timeline keep hours |
| Projects | 3af835a | `ProjectCollector` stores `prj␟exe␟name` from `Extract.ProjectOf` (VS Code family, Visual Studio, Zed, JetBrains, Sublime, and the folder of a path in the title, like Notepad++); `GetProjects` adds it up by name across apps, listed on Sites & docs. Office titles carry no folder, so Office documents give no project |

## Open ideas (not approved for the loop; each needs a go-ahead)

| Idea | Size | Notes |
|---|---|---|
| Ten years of data | tiny + medium + small + large | Four steps, each useful alone, measured and planned below ("Ten years of data: the plan"). Steps 0 and 1 can go any time; 2 and 3 when the start-up line in `tracker.log` says so |
| Code-signing certificate | costs money | The only thing that removes the "Windows protected your PC" warning (roughly $100 to $400 a year). The user's call |
| Ctrl+K "go to anything" | large | One box finds an app, site, page, setting or window title; replaces Search titles |

## Ten years of data: the plan (2026-12-13, not approved yet)

The app reads every saved day into memory when it starts and keeps it there. Nothing is wrong at today's size. This is
what happens later, and how to fix it in steps that each stand alone. No step changes a file: older builds and backups
keep working and `data_version` stays 1.

### What was measured

`tests\stress\stress.bat volume 10`: ten years of heavy use (3,651 days, 1.3 million usage rows with titles, 102 MB of
files) on this PC (16 cores), with the files already in Windows' cache.

| At start, today | |
|---|---|
| Reading the data | 2.3 s |
| The first window | 1.2 s more, 0.63 s of it the game replaying every day |
| Memory for the data | 368 MB: usage with its window titles 233, stats 93, timeline 41 (~400 MB with the window open) |
| Everything afterwards | fine: a refresh 5 to 40 ms, All time 0.2 s once and then cached, Search 0.16 s |

Both grow in a straight line: about 0.23 s and 37 MB for each year of heavy use. The stress test reports one problem at
10 years: the full game replay, 625 ms against a limit of 400 that was set for 3 years.

Then a scratch loader (not in the repo) read the same files into the same shapes in memory, to see what each idea buys
before building it:

| Change | Reading at start | Memory for the data |
|---|---|---|
| Today | 2.3 s | 368 MB |
| Read each line by hand (no `Split`, the date parsed once per day) | 0.75 s | 368 MB |
| + keep each text once (app names, stat keys, titles that repeat) | 0.65 s | 145 MB; 239 MB if no title ever repeated |
| + one month per processor core | 0.25 s (0.4 s if no title ever repeated) | the same |
| + titles in memory for the last 13 months only | 0.23 s | 107 MB; 117 MB if no title ever repeated |

The test data's titles repeat a lot (16,699 different strings in 2.7 million lines); real titles repeat less, so real
memory lands between the two numbers. Reading old titles back when asked is cheap: one month's file 3 ms, every usage
file searched for a text 0.23 s (0.04 s on all cores). The first window with the game already counted: 0.12 s.

### The goal

At ten years of heavy use: data read in under half a second, the window up within a second, under 150 MB.

| Step | Size | Gets (at ten years) | Touches |
|---|---|---|---|
| 0. A start-up line in the log | tiny | The real numbers on real data, without anyone opening it | `Program.cs`, the stress test |
| 1. A faster loader | medium | Reading 2.3 s to ~0.25 s, memory 368 to 145–239 MB | `StoreFiles.cs` only |
| 2. The window doesn't wait for the game | small | The first window 1.2 s to ~0.6 s | `CoreGameRun.cs`, the header, Progress |
| 3. Old titles stay on disk | large | ~110 MB whatever the titles are | `Store*.cs`, `docs/DATA.md` |

### Step 0: a start-up line in the log
- `Program` times `new UsageStore(dir)` and logs one line, like `loaded 3,651 days in 250 ms, about 145 MB`. This line on
  the real data decides when steps 2 and 3 are worth building; nobody has to copy or open the data to know.
- The stress test prints the load time and memory per kind of file (usage, timeline, stats), and its replay limit grows
  with the years, so `volume 10` passes when nothing is wrong.

### Step 1: a faster loader
Only `Load()`'s three loops over the `usage-*`, `sessions-*` and `stats-*` files change. Nothing on disk or on screen does.
- **By hand**: find the tabs with `IndexOf` instead of `Split`. The files are written day by day, so parse the date only
  when a line's first ten characters differ from the line before, and keep that day's dictionary at hand. Read `0.###`
  numbers digit by digit (the whole number divided by 10, 100 or 1000 is the same double `double.Parse` gives, which
  stays the fallback for anything else). No `Touch` and `_merged.Remove` per row.
- **Each text once**: app name, category, stat key and title go through one table (`ConcurrentDictionary<string, string>`,
  dropped when loading ends), so equal texts are one object instead of one per line.
- **One month per core**: `Parallel.For` over the months (in mscorlib: no new reference, fine for C# 5 and Mono). Each
  worker fills its own month; the months go into `_days`, `_segments` and `_stats` in order afterwards. An error in a
  worker must reach `Program` as today's does (unwrap the `AggregateException`).
- **Must stay as it is**: which lines are skipped (every check in today's loops), rows that appear twice add up, a day's
  timeline sorted by start, `RekeyGenericApps` last, `_epoch` and `_writeDay` as today's loader leaves them.
- **Safety net**: today's three loops move into the test project as the reference loader. A test loads `tests\samples`,
  the broken files of `Stress.Edges` and a made-up year both ways and compares every row, session and stat.

### Step 2: the window doesn't wait for the game
Read `docs/GAME.md` first. Today the first `GetGame` after start replays every day on the UI thread; later full replays
already run on a worker (`ReplayInBackground`).
- With `game_level` above 0 in settings.ini (the level last shown), the first replay goes to the worker too. Until it
  lands, `GetGame` returns a state marked as still counting: the header pill shows the saved level, Progress says it is
  adding up the history, and `NewGameEvents` (the game's notices) and `Celebrate` wait, so half a history never fires a
  level-up. Every `GetGame` caller has to cope with that state: the header, the quick glance, Progress, Records and the
  rewards (`CoreRewards.cs`, `GameRewards.cs`).
- With `game_level` 0 (a first run, or after "delete all") it stays as now: there is nothing to wait for.
- Tests and tools keep the synchronous default.

### Step 3: old titles stay on disk
- **In memory**, a day in a month older than "this month and the 12 before" keeps its rows without titles: one per hour,
  app and rule category, the shape `ForgetTitles` already leaves. The files keep everything. The loader skips the title
  text for those months and the store remembers which of them have titles on disk that memory doesn't (`_titlesOnDisk`,
  month to number of days).
- **Why 13 months**: Today, 7 and 30 days and every "Keep window titles" choice (1 to 12 months) stay inside it, so
  everyday use never reads an old file.
- **Untouched**: everything that reads `Rows()`. Summaries, Trends, Rhythm, reports, records, the calendar and the game
  see the same numbers, hours included. Timeline and stats stay in memory as now.
- **Two readers want titles**: `Titles()` (the app's Window titles tab) and `SearchTitles()`. For a month in
  `_titlesOnDisk` they read its usage file and add it up without putting it into the store. The list of months is taken
  under `_lock`, the files are read after it is released: the tracker must never wait on the disk.
- **Writers go through one door.** `Save` writes a month from memory, so a change to a day in such a month must bring its
  titles back first: read the file, replace those days' rows, drop the month from `_titlesOnDisk`. Writers get a day's
  rows from `DayForWrite(day)` and never from `_days` directly: `SetDayTotal`, `DeleteUsage`, `ShrinkUsage`, `Undo`,
  `RenameApp`, and `AddLocked` (a clock set back). 3 ms a month, so this one may happen under the lock.
- **`ForgetTitles`** on such a month needs no file: memory already is what should be written. Drop the month from
  `_titlesOnDisk`, mark it dirty, count its days. `ClearUsage` and a reload empty `_titlesOnDisk`.
- **The guard**: `Save` refuses to write a month that is still in `_titlesOnDisk` and logs an error. A writer someone
  forgot then costs one unsaved edit, never a month of titles.
- **Months only go cold at start-up.** One that leaves the 13 while the app runs, or was brought back by an edit, stays in
  memory until the next start: nothing moves at run time.
- **Tests**: on a store with days two years old, each writer above, then save and reload: every other title of that
  month is still in the file. `Rows()` is equal to the last digit before and after a month's titles come back. `Titles`
  and `SearchTitles` answer as they do with everything in memory. The stress test at 10 years is the proof of the numbers.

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

### When
- Step 0 with the next change that touches `Program.cs`.
- Step 1 whenever: invisible, and it pays at any size (three years of heavy use: reading ~0.7 s to under 0.1 s).
- Step 2 when the first window is felt to lag: the replay costs about 0.06 s per year of heavy use.
- Step 3 when the log line passes ~150 MB. After step 1 that is six to ten years of heavy use away, so it may never be
  needed; "Keep window titles" set to 12 months or less already gets the same memory by deleting the old titles.

## Still yours to do

- **Try the setup for real**: the tests install into temp folders only, and nobody has reported a real install yet. On a PC
  (a friend's, or yours) run `TimeTrackerSetup.exe`; check the desktop shortcut, the Apps-list entry, Settings > Uninstall.
- **Try an update for real**: someone with an installed 2026.12.4.7 or later should see "Update now" in Settings within a
  day of the next published release. Unproven until one person has done it.
- **GitHub's command-line tool** (optional): `gh` is not installed. With it, signed in once, Claude could read issues and
  test logs and change repository settings; without it only pushes and public pages work.
- **A licence** (optional): the public repository has none, so others may read the code but not reuse it.

## Decided (don't propose again)

- **C# 5 stays.** It builds on any Windows with nothing installed; the .NET SDK compiler is the backup only (`build-roslyn.bat`).
- **No sound effects.** Built in 2026.12.3.11 and removed the same day: the user didn't like them.
- **Two PCs, one history**: dropped (one PC only).
- **Goals** (the opposite of limits): dropped, daily quests cover it.
- **Break reminder** is off by default.
- **Quit** is in Tools and the tray menu, not a footer button.
- **The game stays a light extra**: no new main-window controls or notifications for it.
- **One public repository** (github.com/ManassiaK/time-tracker) for source, releases and the web page; commits use the
  GitHub noreply address. Releases are published only on the user's yes, each time.
- **Our own setup wizard**, not Inno Setup or similar: one build, matches the app. Revisit only for wide public distribution.
- **Releases are built and signed on this PC** (2026-12-13), the setup file committed to `release\` as now. GitHub only
  checks the hash and publishes. The release key never leaves this PC: no key as a repository secret, no signing on GitHub.
  If the repository grows heavy, the next step is identical-bytes builds with the SDK compiler, still signed here.
- **The update check** is on by default, once a day, sends nothing, and never installs without a click.
- **Left out on purpose**: cloud sync (the app goes online only for the update check), blocking or minimising apps, typing
  in offline activities.
