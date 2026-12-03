# TimeTracker: notes for Claude

A native Windows time tracker: .NET Framework 4.x WinForms in a single exe with no dependencies. It counts only the
**foreground** window, sampled once a second. User docs are in `README.txt`, and `source/README.txt` must stay an identical copy.

## Hard constraints
- **C# 5 only** (it's built with Windows' own `csc.exe` v4.0.30319). Not allowed: `$""`, `?.`, `nameof`, `=>` members, `out var`,
  tuples, pattern matching, auto-property initializers. Lambdas and default parameters are fine.
- References: `System`, `System.Core`, `System.Drawing` and `System.Windows.Forms` only. No NuGet.
- Core files (Model, Store, Tracker, Service, Extract and every `Core*.cs`) stay free of WinForms and Win32.
  Win32 goes only in `WinPlatform.cs` and `WinInput.cs`. Name a new core file `Core*.cs` and `test.bat`, `build.sh` and `tools.bat` pick it up; any other name needs adding to all three.
- Big classes are split into `partial` files along their seams (`Service`, `GameRun`, `Game`, `MainForm`, the test class `T`). Keep static
  initializers that read each other in one file: the order across files isn't defined.
- A local git repo (the top-level folder, branch `main`, no remote), there as undo and history.
  **Commit on your own when a change is finished and `test.bat` passes** (the user asked for this; the known small-screen
  200% failures don't count). Docs-only changes need no test run. One commit per finished change, with a message saying
  what changed and why. Never commit half-done work or failing tests, and never add a remote or push unless asked.
  Build output (`build\`, `dist\`, `*.exe`, `*.dll`) is ignored; `.gitattributes` has `* -text` so files stay byte for byte
  (this machine's git has `core.autocrlf=true`, and the files mix LF, CRLF and BOMs). `git diff` is the quick way to see what changed.
- Versions are dates (`2026.12.3`; a second release that day adds `.2`), set in the three version lines of `AssemblyInfo.cs`
  and read with `Release.Version` (Model.cs; shown at the bottom of Settings). When a build goes to the user, bump them and add
  an entry to `CHANGELOG.md` (top level, newest first, in plain words).
- The shipped build is `TimeTracker.exe` at the top level. `build.bat` writes `source\dist\TimeTracker.exe`.
  After a build, tell the user to quit the app from the tray and copy that exe over the top-level one.

## Build and test (from `source\`, in PowerShell)
```powershell
.\test.bat
```
```powershell
.\build.bat
```
- `test.bat` builds `build\core.dll` + `tests.exe` and `app.dll` + `uitests.exe`, runs both, and exits 0 only if both pass
  (both print `ALL n CHECKS PASSED`; no need to note the numbers anywhere; on a screen too small for a test window, such checks print `SKIP:` and count as skipped, not failed: use `Skip(what, why)` for that, never to hide a real failure). `build.bat` doesn't run the tests. Delete `build\` afterwards.
- From a tool shell, call it by full path from **PowerShell**: `& "<path>\source\test.bat"` (`cmd //c` from Git Bash fails).
  There are no warnings: `test.bat` builds with `/warnaserror+`, so any warning fails it. A CS0108 usually means a member
  named like a `Control` member (`Paint`, `Layout`, `Select`...): rename it (e.g. `PaintRows`) instead of using `new`.
- Run `build.bat` and `test.bat` with `source\` as the working directory (`Set-Location` first): they use relative paths.

## Dev tools (`source\tools`, never shipped; output in `tools\out\`, ignored by git; fake data in temp folders only)
Use these instead of writing scratch programs. `test.bat` compiles them, so they keep up with the code.
```powershell
.\tools\tools.bat shots
```
- `shots [themes] [scales] [names]`: PNGs of the main window (plain, folded, hour, games, expanded, categories, header),
  menus, glance, player card, confetti, badge grid (top, Secret, bottom) and every dialog (`dlg-*`). Default light,dark at
  90,200 (the UI rule), about 10 s. Names match by prefix: `shots dark 200 progress,grid` or `shots light 120 dlg-settings`.
  Read only the PNGs you need. Scrolled panels draw unscrolled in `DrawToBitmap`: render the control itself instead.
- `sim [years=5] [seeds=2] [family,...]`: the badge pacing simulation (Regular / Heavy / Light) through the real `GetGame`,
  ~3 s. Prints a pace summary (tier below the top ~1 year, top ~2 for Regular); with families, their tiers and days.
  Full table: `tools\out\sim\sim-summary.tsv`. Run it for every new or retuned badge family.
- `glyphs [used | E700-E7FF | E715,E736]`: an icon sheet (default: every glyph the badges use, by name) for picking a glyph.
- `counts`: badges, families, secret, one-off, input, setup and per-section counts.
- Shell gotchas on this machine:
  - There's no Python.
  - Prefer the Edit tool for source edits. Perl/sed one-liners with `\|`, `\x27` or Windows paths (`\C`) misfire or edit
    the wrong spot; grep afterwards if you use them.
  - In Git Bash, csc's `/flags` get rewritten into paths. Run csc from PowerShell instead.
  - PowerShell 5.1 reads a `.ps1` saved without a BOM as ANSI, which garbles `·`, `–`, `▲` and `›` (into `Â·`, `â€“`, `â–²`, `â€º`). Write such scripts with a
    UTF-8 BOM, or use `\uXXXX` escapes in C#.
  - Never name a PowerShell function `R`, `rd`, `rm` and so on: the built-in alias wins.
- Run the app on a copy of the data with `--data <dir>`, which skips the single instance, the hooks and the show listener.
  Never touch real data in `%APPDATA%\TimeTracker\`. `TIMETRACKER_THEME=dark|light` forces the theme.

## Where things live (`source/src`)
| File | What's in it |
|---|---|
| `Program.cs` | `Main`, tray (click = `ToggleGlance`, double-click = window), notifications, `Chores()` timers (`NewGameEvents` → `Notify("game")` + `_form.Celebrate()`; the "game" balloon opens Progress), `NewForm()`/`RebuildWindow` |
| `Glance.cs` | `GlanceForm`/`GlancePanel`: the tray's quick-glance pop-up (today, chip via `MainForm.ChipFor`, streak/level/quests/nudge, top apps). Its `Game` field hides the `Game` class: write `TimeTracker.Game.X` there |
| `CoreGame.cs` | The game (UI-free): DTOs, `Game` rules (XP, levels, quests), `Service.NewGameEvents`/`GetPlayerCard`, milestones |
| `CoreGameRun.cs` | `GameRun.Apply` (one day) and `ToState`; `Service.GetGame` with the replay cache (`FullReplay`, `Resume`, monthly `_gameMarks`) |
| `CoreGameFacts.cs`, `CoreKinds.cs` | `Service.Facts` builds `DayFacts` from a day's usage; app and site kind lists (`AppKind2`, `SiteKind`) |
| `CoreBadges.cs` | The badge table: `Game.Families` rows, `Sections`, counts (`BadgeCount`, `FamilyCount`) |
| `CoreBadgeCount.cs`, `CoreBadgeMore.cs` | Badge counters: `GameRun` fields, `BeginDay`, `Track` / `TrackMore` (rounds 3–4), `CloneBadgeState` |
| `CoreCalendar.cs` | Date facts for badges: Easter, Lunar New Year, DST changes, the Epoch moment |
| `CoreRewards.cs`, `GameRewards.cs` | Level rewards: the table, perks, `GetLook`/`SetLook` (core); game colour, frames, `RewardTrack`, `RewardPicker`, `RewardsDialog` (UI) |
| `GameUi.cs` | `GamePaint` (flame, medals, bars, glyphs, tier colours) |
| `GameStrip.cs` | Header `GameStrip` (flame, level, quests; hover zones) and `QuestList` |
| `BadgeGrid.cs` | `BadgeGrid` (scrolls itself: all cards at 200% pass the 64K px a window can be) |
| `ProgressDialog.cs`, `Confetti.cs` | `PlayerCardPanel`, `ProgressDialog`, `MilestoneBar`; `ConfettiForm` |
| `Model.cs` | DTOs, `Settings`, `Categories` (exe→category map, `Tone`), `HourAxis`, `Fmt`, `Log` |
| `Store.cs` | `UsageStore`: in-memory, thread-safe, atomic saves, file formats, settings.ini, backups. `_merged` caches merged rows per day: anything that changes a day's usage must `_merged.Remove(day)` |
| `Tracker.cs` | `Tick` (credits the previous sample, drops gaps over 5 s), idle, pause, title rules, site/doc stats, title flags (`Extract.TitleFlags`: new tab, 404, hung... stored as `tf␟exe␟flag` stats, only with site tracking on), `LogicalDay`. Private browser windows (`Extract.IsPrivateWindow`) store `Tracker.PrivateTitle` and no site/doc/flags |
| `Calendar.cs` | Insights > Calendar: `CalendarStrip` (a column per week; squares shrink so a year always fits; `CellRect`/`DayAt`/`TipAt`) and `CalendarDialog`. Data: `Service.GetCalendar` → `CalendarYear` (CoreFeatures.cs) |
| `Service.cs`, `CoreFeatures.cs` | The UI-free API: summaries, comparison, limits, records, sites, games, settings setters |
| `WinPlatform.cs`, `WinInput.cs` | Foreground sampling, idle time, icons, autostart, single instance; input hooks, media detection |
| `MainForm.cs` | Main window: fields, `Build` (layout, footer menus), placement, drill down, period state, window state |
| `MainFormRender.cs` | `RefreshAll` → `RenderGame`/`RenderHero`/`RenderList`/..., `Celebrate` and news, `FitHeader` |
| `MainFormMenus.cs` | List actions, `BuildCategoryMenu`, `Open*` dialogs, `ExportCsv` |
| `Hero.cs` | `HeroPanel` (total, "vs before" chip, facts, category split bar) and `Segmented` (pill switch) |
| `Controls.cs` | `ChartControl`, `TimelineControl`, `AppList` (+`AppRow`), `Toggle`, `SimpleList`, `UI` factory |
| `Dialogs*.cs` | `AppDialog`, `SettingsDialog` / Limits, Records (quest streak, app milestones), Recap, Backups / Focus, Games, Sites, Input, Search, Rules, Report |
| `Theme.cs` | Colours (incl. `Good`/`Bad`/`Warn`), fonts (`Base`, `BaseBold`, `Hero`...), `Px`/`Pt` scaling |

Data flow: `SampleForeground` → `Tracker.Tick` → `Commit` → `UsageStore` → `Save()`. The tracker saves through `FlushInBackground` (a worker thread): it must never wait on the disk, because `Tick` drops gaps over 5 s as sleep. Every `Service` read calls `_tracker.Commit()` first.
Threads: the tracker (1 s), the UI (`MainForm` polls every 2 s), the input hooks, and the show listener.

## UI rules (break these and things go wrong at other sizes or themes)
- **Sizes**: every pixel value goes through `Theme.Px(v)` (96-DPI px), and hand painting uses `* Theme.S`.
  **Fonts** go through `Theme.Pt()` or derive from `Theme.*` fonts. Never multiply a font by `S`.
  `S` = DPI × the "Window size" setting (`UiScale`, default 120, offered 90–200).
- Changing the size **rebuilds the main window** (`Program.RebuildWindow` → `NewForm()`). Wire main-form hooks in `NewForm()`,
  always go through `Program._form`, and never keep a reference to the old form.
- Test every UI change in light and dark, and at 90% and 200%.
  The user has a 4K monitor at about 160% Windows scaling plus a 1440×2560 portrait monitor.
- `ContextMenuStrip`s and submenu `DropDown`s need `Font = Theme.Base`. Windows hides `ShortcutKeyDisplayString` on items
  that have submenus, so put that text in `Text`. In button or menu text, `&&` shows `&`.
- Hourly chart and timeline: **`ChartControl.Axis` and `TimelineControl.Axis` must be the same `HourAxis`** (set in `RefreshAll`).
  Night hours (default 0–8, settings `night_start`/`night_end`) are drawn narrower. Never place hours with `i/24` math: use `Left`/`Width`/`At`/`SlotAt`.
- Colours carry meaning:
  - Category colours are fixed (`MainForm.CategorySlot`: Work blue, Games orange, Browsing green, Entertainment amber,
    Social pink, System/Other grey), so the hero bar, the Categories chart and the list agree.
  - `Categories.Tone` (Work +1; Social and Entertainment −1; Games neutral, at the user's request) makes change arrows and the chip green when it's
    good news and red when it isn't.
- App list (`AppList`):
  - Rows are 38 px: a name line, then a share bar (`BarSpace`). Columns: App, Time, Share, Change.
  - Change comes from `Comparison.PreviousOf(key)`, which is null for All time.
  - Browsers and editors expand into site/doc rows (`DetailsByApp`). A detail row's `Exe` is a key
    (`parent␟kind␟name`), not an app, so guard app actions with `row.IsDetail`.
  - A single click toggles the row; a double-click undoes that toggle and opens the app's details.
  - App rows show their all-time milestone (ring + "42h / 50h") at the right of the name line, from `GameState.AppTotals`
    (`MainForm.AddMilestones`; so `RenderGame` runs before `RenderList`). Ring colour by hours (`Service.MedalHours`: 10 bronze, 20 silver, 50 gold, 100 platinum, 200 diamond = `TierColor(5)`). Shown from 1h, dropped when the name would get under 90 px.
- `FitChart` shrinks the chart so the app list keeps about 170 px at large sizes. The chart can be folded (`chart_folded`, `SetChartFolded`): its row goes to 0 height.
- **Never set `Visible = false` on a control placed directly in `_root`** (a TableLayoutPanel without explicit cells): it gives up its cell and every row below shifts up one. Size its row to 0 instead.
- The hero row height comes from `HeroPanel.PreferredHeightNow()`.
- Header: 3 columns (title + `_status`, `GameStrip`, pause). `FitHeader` (on resize and in `RenderGame`) switches the strip to
  compact (no XP bar) when narrow; `_status` ellipsizes. Game visuals reuse `GamePaint` (`TierColor`, `DrawFlame`, `DrawMedal`, `Pill`, `Bar`).
- `ConfettiForm`: magenta `TransparencyKey` (so no anti-aliasing), click-through and no-activate, shown with `Show(this)` over the
  main form; only when `Celebrate` is on. `MainForm.Celebrate(events)` holds the burst (`_pendingNews`) until the window is in front (`InFront`: active, or one of its dialogs is), checked on `OnActivated` (400 ms later) and in `Poll`; it never brings the window forward. `SetNews` adds a card naming what was earned (up to 3 titles + "+N more"), up for `NewsSeconds`.
- Drill down: `ClickBar` (hour/week bars set `_filterBucket`, day bars `ShowDay`) and `ClickCategory` (hero part sets `_filterCat`).
  `_data` is the whole period (hero); `_view` (chart, legend, list) may be narrowed to one category via `GetSummary(..., onlyCategory)`.
  A new period drops `_filterBucket`; switching Apps/Categories drops both.
- Footer: `Insights` and `Tools` menus (`AddItem`) plus Settings and Quit; a new dialog goes in one of the menus.
- The window remembers `window` (bounds + `Theme.S`, rescaled by `FitPlacement`) and `view` settings; both are written by the
  tracker's background flush, not at once. Progress remembers its size the same way (`progress_size`, 96-DPI px, via `DialogBase.RestoreSize`/`SizeText`).

## Data and settings (`%APPDATA%\TimeTracker\`, UTF-8 TSV)
- `usage-YYYY-MM.tsv` (day, hour, exe, title, seconds, [rule category]).
- `sessions-YYYY-MM.tsv`: timeline seconds from the *logical* midnight, so they can exceed 24h.
- `stats-YYYY-MM.tsv`: keys use the `\u001f` separator (`UsageStore.Sep`), e.g. `site␟exe␟name`, `doc␟exe␟name`, `in.*`.
- Also `apps.tsv`, `limits.tsv` (exe or `cat:Name`), `rules.tsv`, `focus.tsv` (finished sessions), `milestones.tsv`
  (app milestones `exe|hours` and `badge|family|tier`), `settings.ini` and `backups\`.
- Extra backup copy: `backup_copy` in settings.ini (a folder, "" = off). `UsageStore.CopyBackupOut` copies each backup into
  `<folder>\Time Tracker backups\<day>` and prunes only dated folders there. It never creates the chosen folder (an unplugged
  drive) and never throws (see `CopyError`). It runs after `AutoBackup` and `BackupNow`; `SetBackupCopy` copies the newest backup at once.
- Store mutations: changing a past day must `_merged.Remove(day)` **and** bump `_epoch` (or write through `Touch(day)`), or the game cache goes stale.
- **A new setting needs 4 changes**: a field in `Settings` (Model.cs), parsing in `UsageStore.Load`, output in `SettingsText`
  (Store.cs), and a setter on `Service`.

## Tests (`source/tests`)
- A hand-rolled harness (`Check`, `Eq`, `Near`, `Throws` for `UserException`, `NoThrow`). Write a `TestX()` and call it from `Main`.
- `Tests.cs` + `TestsGame.cs` (core, also runs on Mono; game tests in the second): use temp dirs (`NewDir()`), fake times and samples, and inject "today" into `Service`.
- `UiTests.cs` (Windows only):
  - Show forms at (-30000, -30000), setting the location **before** `Show()`. Unshown forms don't lay out.
  - Assert real content with `HasColour(bmp, ...)`, not "not blank".
  - `TestScale` reruns everything at 90% and 200%.
  - A new dialog goes into the `makers` list in `TestMainFormAndDialogs`.
  - Tests only read state: never write to the registry or start the hooks.
- Game tests: `WorkDay(st, day, hours)` writes a day that passes every Work quest; use a mutable "today" closure for rollovers.
  UI: `GameStrip.FlameZone`/`LevelZone`/`QuestZone` + `TipAt(p)` stand in for hover; `ConfettiForm.Step()` runs frames headless.
- Stress test: `tests\stress\stress.bat [volume [years] | conc | edges | long | all]` (temp dirs only; `long` takes minutes). Keep all-time `RefreshAll` under ~100 ms on 3 years of data
  (`GetGame` full replay is ~190 ms with 269 families, a new day ~1 ms, an edit last week ~7 ms, cached ~0.5 ms; keep them under 400 / 20 ms); slow work (backups) goes on a worker thread, never the UI thread.
- Not covered: real clicks and hover, MessageBoxes, the tray, `Program.Main`, the live resize. Tell the user to try these by hand.
- To look at the UI, run `tools\tools.bat shots` (see Dev tools); don't write a scratch exe. A view it lacks: add it to `tools\shots.cs`.

## Conventions
- Errors for the user throw `UserException`. Everything else goes to `Log.Error`, and background code never throws to the UI.
- Time is `double` seconds. Days are `yyyy-MM-dd` strings compared ordinally. Use `Fmt.Inv` for anything persisted.
- "Today" = `Tracker.LogicalDay(now, DayStartHour)`. The day starts at 4 AM by default, so 1 AM counts toward yesterday.
- When proposing visual options, show inline mockups or real screenshots, not ASCII.

## The game (XP, quests, streaks, badges)
- Everything is derived from history: `GetGame` replays every day from `FirstDay` (`GameRun.Apply`), so past data counts and edits re-score.
  The replay up to yesterday is cached, with a snapshot (`_gameMarks`) at each month's first day; only today is recomputed each refresh.
  A new day applies just yesterday; a change resumes from the snapshot before `UsageStore.EarliestChangeSince(epoch)` (day writes
  via `Touch` and focus sessions log their day; any other `_epoch++` means every day, so a full replay: safe by default).
  Settings in the key (sites, input, day start) or the first day changing also replay everything. `TestGameResume` checks a
  resumed replay equals a full one.
  `Epoch` bumps on edits, category/ignore changes, reloads and any write to a day other than the last one written: a new
  mutation that can change past days must bump it.
- Quests are picked from the date (`Game.Hash`), never random, so a day's quests are stable and checkable later. The user wants
  games treated as neutral: the games quest rewards playing over an hour; don't add "play less" quests.
- Only "seen" state is stored: `settings.ini` `game_level` (0 = not seeded, the first check is quiet; `ClearAll` resets it),
  `celebrate`, and `badge|<family>|<tier>` keys in milestones.tsv.
- Numbers (all in `CoreGame.cs`): 1 XP/min (Work ×2); quests 50–75, +50 for all three; badge tiers 25/50/100/250/500/750/1000, special 50
  (`TierXp`, by `Family.TierOf`); focus 2 XP/min; streak 3/7/30/100 days = 50/150/750/2500. `XpForLevel(n) = 100(n-1) + 25(n-1)(n-2)`.
  Streak: a day counts with 1+ quest; a freeze per 7 days (max `FreezeMaxFor(level)`: 2, more at 25/60) covers a missed day; today never breaks it.
- Adding a quest: a `QuestDef` in the right slot pool in `QuestsFor` (Work / play-variety / habit), plus any new `DayFacts`
  field filled in `Service.Facts`.
- Badges live in `CoreBadges.cs` (269 families, 822 badges, 42 secret, 12 `Sections`). Unbuilt ideas wait in `BADGE-IDEAS.md` (top level). Adding one: an `F()`/`T()`/`One()` row in
  `Families` (its `Metric` reads a counter, `r.Get(id)`), the counting in `GameRun.Track` (CoreBadgeCount.cs; `Inc`/`Add`/`Hi` on `C`, from
  `DayFacts`), and a glyph name in `GamePaint.Glyphs` (a Segoe MDL2 codepoint, picked with `tools.bat glyphs`; a test checks every family has one); check its pace with `tools.bat sim 5 2 <family>`.
  The README and the line above quote the counts: a test (`TestDocs`) fails until they match the code. A new collection on `GameRun` must be copied in `CloneBadgeState`/`Clone()`.
  - Ids are `family|index` (1-based). Tiers 1-7 = bronze, silver, gold, platinum, diamond, master (emerald), legend
    (crimson, gold inner ring; `Game.TopTier`); `Special` families are one-offs at `Game.SpecialTier` = 8 (pink). Rank tiers
    with `Game.TierWeight` (a one-off counts as gold), never the raw number. A family's tier count sets how high it goes
    (3 tiers before 2026-12-03 became 5 and top out at diamond; 5 became 7 and reach legend).
  - Pacing (the user's rule): the tier below the top should take about a year for a regular user (~8 h/day), and the top
    tier is a long goal of about two years (about one for a heavy user); calendar facts by design are exempt (Anniversary
    730, a 730-day streak, Leap Day). On 2026-12-03 every tiered family got a new tier just below its old top and a new
    top above it, with the old numbers unchanged, checked with a 5-year simulation through `GetGame` (personas Regular /
    Heavy / Light). Exceptions: Deep Diver (90 min is the longest focus option), Round the Clock and Twelve Months (capped
    at 24 hours / 12 months: no new top), Better Than Yesterday and Upward Trend (whole numbers with no gap: one new top).
    Keyboard tiers follow measured rates (Enter ~0.7% of keys, Tab ~0.15%, Shift ~2%, Space ~16%); System time is only minutes a day.
  - `Secret` cards show "???" until earned. `Input` families are hidden when key counting is off and no keys were ever counted.
    `Env` families (your setup: renames, categories, rules, limits, from `GameEnv`) are checked on today only and have no date.
  - In `Track`, anything that can still change before the day ends (a clean finish, limits, the time of day) waits for `!today`.
    Rounds 3/4 counting lives in `GameRun.TrackMore` (CoreBadgeMore.cs), called at the end of `Track`.
  - Family flags: `Meta` (`AboutBadges`: counts other badges, checked in a second pass; `Counted()` keeps the section/gold+/secret
    tallies), `Hidden` (`HideWhen`: not listed while it can't be earned, e.g. no DST here, or the Epoch moment has passed; skipped
    in meta counts), `Decoy` (`Prank`: shows a fake name/glyph/target until earned). `GameRun.FamTiers` is the next tier per family
    (faster than `Earned` lookups); clone it too.
  - Title flags (`tf` stats) exist only from the 2026-12 update: `UsageRow` has no title, so they can't be rebuilt from history.
    One-time facts with no daily data are milestones.tsv flags (`flag|paused`, `flag|card`, `flag|backupday`, `look|kind|key`),
    counted with `UsageStore.CountMilestones(prefix)` and passed in through `GameEnv`.
  - App and site kinds (AI, mail, PDF, DAW, 3D, meetings, news, shops...) are lists in CoreKinds.cs (`AppKind2`, `SiteKind`, cached).
  - `NewGameEvents` announces only badges earned today, best first, and folds more than 3 into "N badges unlocked!".
  - `SetRules` and `SetLimit` bump `Epoch` too.
- Level rewards (`CoreRewards.cs` rules, `GameRewards.cs` drawing). The user wants them a light extra that never gets in the way:
  no new main-window controls or menu items, no new notifications (the level-up balloon just names what unlocked), confetti only
  under Celebrations. Everything lives in Progress (Rewards heading + `RewardTrack`, "Customize…" → `RewardsDialog`).
  - `Game.Rewards` is the whole table (immutable; unlocked = `level >= Level`, nothing stored). Kinds: color, confetti, frame,
    title (one level-1 default each) and perk. Only your choices are stored: `game_color/confetti/frame/title` in settings.ini
    ("" = default). `Service.GetLook(state)` checks them against the level (`Game.Equipped`: locked = default, choice kept);
    `SetLook` throws `UserException` for a locked one. They're not in the `GetGame` cache key.
  - The colour is for game visuals only (pill, XP bars, level ring, card tint, track), via `GamePaint.ColorKey`/`Xp`/`XpText`/
    `BarXp`/`XpPen` (set in `MainForm.RenderGame`). Quest bars and `MilestoneBar` stay on `Theme.Accent`. No orange or green colours.
  - A new look needs: a row in `Game.Rewards` plus its drawing (`GamePaint.Palette`, `ConfettiForm.Styles`, `GamePaint.FrameTier`,
    or `Game.TitleWords`); a UI test checks every key has one. Update the reward count in `TestRewards` and the README.
  - Perks follow `GameRun.DayLevel` (the level at the start of the day): `Game.FreezeMaxFor` (2 / 3 at 25 / 4 at 60) and the
    bonus quest from level 30 (`QuestsFor(..., bonus)`, appended last, `Quest.Bonus`, 25 XP). The bonus counts for the streak
    (`TodayCounts`) but never for "all three" or Clean Sweep; `QuestsDoneToday`/`MainQuestCount` count main quests; Glance hides it.
  - Progress folds the reward track (row height 0) when the badges would get under ~150 px.
