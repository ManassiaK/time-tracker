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

- **GitHub builds the release** (2026-12-12): not possible as written. `version.sig` signs `version.txt`, which holds the
  setup file's SHA-256, and installed copies refuse a download whose hash differs. Windows' `csc.exe` 4.0 is not reproducible
  (two builds of the same source hash differently, and it has no `/deterministic` flag), so an exe built on GitHub can never
  match the hash signed on this PC. Options, all yours: (a) sign on GitHub, with the release key as a repository secret
  (the key leaves this PC); (b) release with the SDK compiler (`build-roslyn.bat`, `/deterministic` + `/pathmap`) so GitHub and
  this PC build the same bytes, which changes "C# 5 with Windows' own compiler" for releases; (c) GitHub builds and uploads,
  then you sign its `version.txt` locally and upload `version.sig` as a second step; (d) keep the exe in `release\` as now.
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
| Ten years of data | large | At 10 years the app starts in ~2.1 s and takes ~400 MB. Fix: load the last 13 months in full, older months as daily totals, titles on demand for search. Only when start-up on real data passes ~1 s |
| Code-signing certificate | costs money | The only thing that removes the "Windows protected your PC" warning (roughly $100 to $400 a year). The user's call |
| Ctrl+K "go to anything" | large | One box finds an app, site, page, setting or window title; replaces Search titles |

## Still yours to do

- **Fewer permission prompts**: Claude can't change its own permission settings. Run `/fewer-permission-prompts`, or add a
  project `.claude/settings.json` allowing `test.bat`, `build.bat`, `stress.bat`, the tools and `git status/diff/log/add/commit`.
- **Try the setup for real**: the tests install into temp folders only, and nobody has reported a real install yet. On a PC
  (a friend's, or yours) run `TimeTrackerSetup.exe`; check the desktop shortcut, the Apps-list entry, Settings > Uninstall.
- **Try an update for real**: someone with an installed 2026.12.4.7 or later should see "Update now" in Settings within a
  day of the next published release. Unproven until one person has done it.
- **Accept the Settings picture**: after a `test.bat` on the normal (wide) screen, `look accept dlg-settings` (new rows:
  Check for updates, and Update / Uninstall when shown). The session of 2026-12-04 ran on a narrow screen and could not.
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
- **The update check** is on by default, once a day, sends nothing, and never installs without a click.
- **Left out on purpose**: cloud sync (the app goes online only for the update check), blocking or minimising apps, typing
  in offline activities.
