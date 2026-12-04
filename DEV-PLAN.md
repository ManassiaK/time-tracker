# Development plan: faster, cheaper, future-proof

Written 2026-12-03, after measuring where the time and tokens go. Each step is its own commit, with `test.bat` run after it.
Nothing here changes what the app does for you, except Phase 4's data safety.

## Where the time and tokens go now (measured)

| What | Measured | Cost |
|---|---|---|
| `CLAUDE.md` | 22.5 KB, loaded at the start of every session | ~5,500 tokens per session, needed or not (the game section alone is ~7 KB) |
| Biggest source files | CoreBadges.cs 81 KB, GameUi.cs 79 KB, MainForm.cs 75 KB, CoreGame.cs 74 KB, Store.cs 56 KB | ~20,000 tokens to read one whole; a badge change usually touches 3 of them |
| Throwaway tools | Each session rebuilds them in a temp folder: screenshots, the 5-year tier simulation, the glyph sheet, badge counts. This session wrote 6 | ~100 lines each to write and debug, then lost when the temp folder is cleared |
| Counts kept by hand | Badge and family counts in README (both copies) and CLAUDE.md; exact test counts in CLAUDE.md | Edited on almost every change, and easy to get wrong (824 vs the real 822 this week) |
| Tests | `test.bat` takes 10.5 s and prints 5 lines | Already cheap: no change needed |
| Build noise | 2 CS0108 warnings in every build, hidden with `/nowarn:108` in test.bat | A new real warning is easy to miss |

## Phase 1: quick wins (one session) — done 2026-12-03, except item 4 (yours to apply: see below)

1. **Keep the dev tools in the repo** (`source/tools/`, built by `tools.bat`, never shipped; output goes to `tools/out/`, ignored by git):
   - `shots`: PNGs of the main window or any dialog for a theme and size, scrolled where asked (`shots dark 200 progress`).
   - `sim`: the 5-year badge pacing simulation (Regular, Heavy, Light), printing days to each tier.
   - `glyphs`: the Segoe MDL2 icon sheet for choosing badge icons.
   - `counts`: families, badges, secret, special, input and setup counts.

   CLAUDE.md then says "run `tools\shots`" instead of "write a scratch exe". This is the biggest saving per UI or badge change.
2. **Docs that can't drift**: a test reads README.txt and checks that "N badges in M families" matches the code, and that
   `source\README.txt` is identical. CLAUDE.md stops listing exact test counts ("both suites pass").
3. **Warnings mean something**: rename `RangePicker.Paint` and `KeyboardHeatmap.Layout` (the two CS0108s), drop
   `/nowarn:108`, and build tests with `/warnaserror` so a new warning fails `test.bat`.
4. **Fewer permission prompts**: a project `.claude/settings.json` allowing `test.bat`, `build.bat`, `stress.bat`, the
   tools and `git status/diff/log/add/commit`. You approve the list once.
   Claude can't change its own permission settings, so this one is yours: the suggested file is in the chat where Phase 1
   was done, or run `/fewer-permission-prompts`.
5. **Fix the misleading stress label**: "RefreshAll (all, apps) x5 avg" prints the total for 5 runs (about 65 ms each),
   which looks like a 330 ms problem.

## Phase 2: make the code cheaper to read (1–2 sessions, same behaviour) — done 2026-12-03

Result: 13 new files (12 in `src`, plus `TestsGame.cs`), every one a pure move checked line for line, with `test.bat` passing after each commit. The four
game and window files went from 74–81 KB to 47 KB at most, and a badge change now reads `CoreBadges.cs` (the table) plus
`CoreBadgeCount.cs` or `CoreBadgeMore.cs`. The table kept its name (`CoreBadges.cs`), the confetti got its own file, and
`MainForm` became three files (layout / `MainFormRender.cs` / `MainFormMenus.cs`). Still over 40 KB and left alone
because nobody reads them whole: `Store.cs` (56 KB), `Controls.cs` (47 KB) and the badge table (47 KB, mostly one row per family).

Split the big files along the seams they already have, using `partial` classes, so a typical change reads 15–25 KB
instead of 75+. These are pure moves: one file per commit, `test.bat` after each, no logic edits.

| Today | Becomes |
|---|---|
| CoreBadges.cs (81 KB) | `CoreBadgeTable.cs` (the `Families` rows), `CoreBadgeCount.cs` (`Track`/`TrackMore` counters), `CoreCalendar.cs` (Easter, Lunar New Year, DST, Epoch) |
| CoreGame.cs (74 KB) | `CoreGame.cs` (XP, levels, quests), `CoreGameFacts.cs` (`DayFacts`, `Service.Facts`, sources), `CoreGameRun.cs` (`Apply`, replay and resume, `ToState`), `CoreKinds.cs` (app and site lists) |
| GameUi.cs (79 KB) | `GamePaint.cs`, `GameStrip.cs`, `BadgeGrid.cs`, `ProgressDialog.cs` (with the player card and confetti) |
| MainForm.cs (75 KB) | `MainForm.cs` (layout, refresh) and `MainFormMenus.cs` (footer and category menus, `Open*`) |
| Tests.cs (2,000 lines) | `Tests.cs` and `TestsGame.cs` |

- `test.bat` builds core.dll from `src\Core*.cs` plus the named non-Core files, so a new core file needs no edit.
- CLAUDE.md's file table is updated in the same commits. The goal: no source file over ~40 KB.

## Phase 3: a smaller CLAUDE.md, with recipes loaded only when needed (one session) — done 2026-12-03

Result: CLAUDE.md went from 25 KB to 11 KB (about 3,500 fewer tokens per session). `docs/GAME.md` (11 KB) holds the game,
and the two badge records are in `docs/`. The four skills are in `.claude/skills/`. `TestDocs` now also checks that every
source file is in one of the two file maps.

- **CLAUDE.md keeps** the hard constraints, build and test, the file map, the UI rules, the conventions and the commit
  rule (target ~9 KB, down from 22.5).
- **The game section moves to `docs/GAME.md`** (XP numbers, badge rules, pacing, rewards). CLAUDE.md keeps one line:
  read it before touching the game.
- **`BADGE-IDEAS.md` and `badge-tier-changes.md` move to `docs/`**: kept as records, read only when needed.
- **Project skills in `.claude/skills/`**, step lists that load only when used and run the same way every time:
  - `release`: bump the version, write the changelog entry, test, build, commit, and give you the copy command.
  - `add-badge`: table row, counter, glyph, pacing check with `tools\sim`, counts, tests.
  - `add-setting`: the 4 required changes, plus a test.
  - `screenshots`: which views to check, light and dark, at 90% and 200%.

## Phase 4: future-proofing (1–2 sessions) — done 2026-12-03, except the worker thread in item 5 (see below)

Result:
- **Items 1–2:** unknown settings.ini keys are kept and written back; `data_version=1` is written first, and data with a
  higher number opens read-only (no saves, backups or restores; the header says "Read-only" and a warning shows at start).
  An older exe from before today still drops unknown keys and rewrites everything: the protection works from this build on.
- **Item 3:** `source/tests/samples` pins all 10 files, checked both ways (written byte for byte, read back value by value).
- **Item 4:** `build-roslyn.bat` builds the same exe in ~0.5 s; `test.bat` checks it compiles whenever an SDK is installed.
- **Item 5**, `stress.bat volume 10` (3,651 days, 1.36 million usage rows, 102 MB of files, a heavier user than a real one):
  - Full game replay: 526 ms (the guess was 650). Monthly snapshots: ~6 MB.
  - Loading: 2.1 s at start. Memory: ~370 MB for the data, ~400 MB in all.
  - Today / 7 / 30 days refresh: 4–7 ms.
  - All time, Apps: was 213 ms every 2 s, because `GetSummary` re-added every row each time. **Fixed the same day:**
    the past part of a summary is cached until the store's Epoch moves (`Service.SummaryPast`). Now 40 ms at 10 years
    (13.7 ms at 3), with All time Categories at 2.2 ms; a cached summary itself takes under 1 ms. Most of the 40 ms left
    is `DetailsByApp` (the browser and editor rows, 28 ms): the next thing to cache if it ever matters.
  - The replay's worker thread was left alone: half a second, once, after a category or rule change, isn't worth the
    threading risk.

1. **Settings survive a version mix-up**: today an older exe saving settings.ini **drops every key it doesn't know**,
   so running an old build once loses newer settings. Keep unknown keys and write them back. Test: load an unknown
   key, save, and check it's still there.
2. **A data format version**: `data_version=1` in settings.ini. If the data is newer than the app understands, the
   app opens it read-only and says so, instead of rewriting it. This protects your history if an old exe is started.
3. **Sample files pinned by a test**: a checked-in sample of every file format (usage, sessions, stats, apps, limits,
   rules, focus, milestones, settings, as written today) that the tests load and check. A change that would stop old
   files from reading fails at once.
4. **A second way to build**, already checked: the .NET SDK installed here (10.0.404) has a newer C# compiler that built
   the whole app as C# 5 against the Windows framework files in 0.5 s, and that exe ran. A `build-roslyn.bat` is used
   only if Windows' own `csc.exe` is ever missing, and `test.bat` builds with it too (when present) so it keeps working.
5. **Ten years of data**: run `stress.bat volume 10` once. A full game replay grows ~65 ms a year (~190 ms at 3 years),
   so ~650 ms at 10. It now runs only for changes that reach every day (categories, rules, settings), but at that
   size it should run on a worker thread while the window shows the last result. Also measure the memory the monthly
   snapshots take at 10 years.
6. **Off-machine copy**: the git history lives in OneDrive, so it's already synced off this PC. A private GitHub copy
   stays optional: it needs the GitHub CLI and your sign-in.

### Risks checked and left alone

- **.NET Framework 4.8.1 and Windows' `csc.exe`**: both ship with Windows 11 and are supported as long as it is.
  Low risk, and item 4 covers the case where the compiler goes away.
- **No outside dependencies**: nothing to break when a package updates.

## A decision for you (not part of the plan)

- **Modern C#?** The newer compiler would also allow newer C# (`$"..."`, `?.`, `=>` members), which makes code shorter.
  The cost: building would need the .NET SDK, which a bare Windows doesn't have.
- **Recommendation**: stay on C# 5, which builds on any Windows, and keep the newer compiler as the backup only.

## Order and payoff

| Phase | Size | Payoff |
|---|---|---|
| 1. Quick wins | 1 session | Every UI or badge change: no scratch tools to write, no counts to fix, fewer prompts |
| 2. Split big files | 1–2 sessions | Typical change reads ~⅓ as much code |
| 3. Slim CLAUDE.md, skills | 1 session | ~3,500 fewer tokens at the start of every session; recipes followed the same way every time |
| 4. Future-proofing | 1–2 sessions | Old exes can't damage data, old files stay readable, the build survives losing `csc.exe` |

Phases 1 and 4.1–4.3 matter most. Phase 2 is the largest token saving for big changes. Phase 3 should follow
Phase 2, so the file map is written once.

## Phase 5: improvements the cleanup made possible (planned 2026-12-03)

Done before it: picture comparison in `test.bat` (`tools\look.cs`) and two checks for the `_root` rule. Order: 6, then 3,
then 8. Smallest and most contained first; 3 is the biggest. Each step gets its own commit, with tests and pictures passing.

### Step 6: the game's full replay on a worker thread (done)
- Today a change that reaches every day (a category, a rule, a setting in the cache key) replays all history on the UI
  thread: ~190 ms at 3 years, ~530 ms at 10, and the window stops for that long.
- Change: `Service.ReplayInBackground` (off by default, so tests and tools stay synchronous; `Program` turns it on).
  When a full replay is needed and a previous result exists, `GetGame` starts a worker and returns the previous result
  with today applied on top. The worker builds a new run and new monthly marks in local variables and swaps them in under
  `_gameLock`, with the epoch it started from. A change made in the meantime is then resumed as usual. The 2-second poll
  shows the new state. The first replay at start stays synchronous: there is nothing to show before it.
- Safe because the store is locked and the kind caches are locked. While the worker runs, `Resume` is skipped, so the
  marks have one writer only.
- Tests: a background replay ends equal to a synchronous one (`GameFingerprint`). A change during the replay is still
  picked up. `GetGame` returns in a few ms while a replay runs.
  Stress: time a category change at 10 years.

### Step 3: Trends (Insights > Trends) (done)
- Core, `CoreTrends.cs`: `Service.GetTrends(months)` gives, per month, the **average per day** (fair to the current
  partial month and to the first month of history), for categories and apps.
  - For each series: values per month, the last 3 months vs the 3 before, and this month vs the same month last year.
  - Highlights: up to 4 plain sentences, such as "Excel: 49m a day, down 30% from Jun–Aug". Only for time that matters
    (≥ 15 min a day), and coloured by `Categories.Tone`, as the rest of the app does.
  - Completed months are cached until the store's epoch moves; only the current month is recounted.
- Dialog (`DialogsTrends.cs`, in the Insights menu):
  - a stacked monthly chart, in the fixed category colours;
  - the highlights;
  - a list with a 12-month sparkline per row, the average a day, the 3-month change, and the change vs last year;
  - an Apps / Categories switch, and 12 months / 2 years / all.
- Tests: core numbers on fixed data, including partial months, no history last year, ignored apps and rule
  categories. Also the dialog in `TestMainFormAndDialogs`, `HasColour` checks, `dlg-trends` in `shots`, the pictures
  in light and dark at 90%/200%, and stress timing at 10 years.
- `shots`' fake data gets about 14 months of history, so the dialog has something to show. That changes some reference
  pictures (All time, calendar, records): review them, then accept.

### Step 8: game balance, checked with `tools.bat sim` before anything ships (done)
The sim (Regular ~8 h/day, Heavy, Light, 5 years) found two things:
- **The level rewards run out after about 9 months.** The last reward is at level 100, and a Regular user reaches it at
  ~0.75 years (level ~115 after 1 year, 258 after 5). Lowering levels would take back what people have, so instead the
  reward table is extended past 100. Mostly titles and colours, a few frames and confetti styles, spaced so the track
  lasts about 2 years for a Regular user (about level 250). It all stays in Progress: no new notifications or
  main-window controls, and no orange or green colours.
- **Badge tops that come within a year**, against the user's rule (the tier below the top in ~1 year, the top in ~2):
  Personal Best, Badge Hunter, XP Olympian and Sysadmin. Each gets a new top tier appended at the end. Appending never
  shifts badge ids and never takes back an earned badge.
  - Left alone, by the existing exemptions: Big Day (a day only has so many hours), Twelve Months, Deep Diver, Better
    Than Yesterday, Upward Trend, Quest Tourist (capped by nature).
  - Also left alone: families whose tier below the top comes early but whose top is on pace. Fixing those would mean
    raising a number added on 2026-12-03, which could take back a badge already earned. An early badge does no harm.
  - Also left alone: the "slow" app families (Spreadsheet Sage, Wordsmith, Couch Critic...). They depend on how much
    someone uses that one app, which the personas only guess.
- Checks: the sim before and after, the counts in README and `docs/GAME.md` (`TestDocs`), a drawing for every new reward
  key (UI test), and the pictures of Progress and Rewards.
- **Done (2026-12-03).** What was measured and changed:
  - Rewards go on past 100: Archivist title 110, Sapphire colour 120, Master frame 130, Snowfall confetti 140, Chronarch
    title 150, Nebula colour 160, Legend frame 170. Level 170 is about 2 years for a Regular user (sim levels at the end of
    each year: Regular 119 / 167 / 203, Heavy 141 / 198, Light 76 / 107), not level 250 as guessed above.
  - Only Badge Hunter gets a 7th tier (500 badges: Regular ~680 days, Heavy ~395). With 4 seeds instead of 2, Personal
    Best was not fast at all (its top takes ~3.8 years). XP Olympian is set by the badge flood of the first weeks, not by
    pace, and Sysadmin by the sim persona's File Explorer time. All three were left alone.
  - Wardrobe stays at level 100, so nobody loses it, with a new one-off, Couturier, at 170 for the last colour and frame.

## Phase 6: breaks and other screens (2026-12-03)

Both stay compatible with older builds and need no `DataVersion` change:
- **Breaks** (`CoreBreaks.cs`): read from the timeline segments that are already saved, so there's no new data and past
  days show too. A break is a gap of 3 min or more (`Service.BreakGap`); a stretch is the time between two breaks.
- **Other screens** (`CoreScreens.cs`, sampled in `WinPlatform.OtherScreens`): three points per non-foreground screen,
  saved as stats keys `scr␟exe`, which older builds load and write back as they are. Exe names only, never titles,
  and no total changes.
- One dialog file for both (`DialogsBreaks.cs`), under Insights. Not done: a break reminder (it would need a setting
  and a notification: ask first, see the game-stays-unobtrusive note).

## Phase 7: modular foundations, so a change touches 1–2 files (planned 2026-12-03)

Goal: adding or changing a feature means one new file (or one table row) plus a test, instead of edits spread over
5–7 files that each have to be read first. Measured on today's code:

| Change | Places touched today | After Phase 7 |
|---|---|---|
| A new dialog in Insights or Tools | 6: the dialog, the menu in `MainForm.Build`, `Open*` in `MainFormMenus`, the `makers` list in `UiTests`, the `shots` views, the CLAUDE.md map (+ README) | 2: the dialog file with one catalog line, README |
| A new setting | 5 spots in 3 files: `Settings` field, the `Load` parse chain (27 branches), `SettingsText` (28 lines), `KnownSettings`, a setter (+ a dialog row) | 2: the field and one table row (the dialog row included) |
| Something new tracked every second (calls, music) | `Sample`, `Tracker.Tick` (a prev field, the credit, the decide step), `WinPlatform.SampleForeground`, stats key strings in 2–3 files | 1 collector file and one registration line |
| A new notification | `Program.Chores`, a 90-line method nothing tests | 1 rule in core, with a test |
| A new list insight (like Other screens) | ~130 lines of layout copied from another dialog | ~30 lines on a shared base |
| A new core test | write it and remember to call it from `Main` | write it: a test that is never run fails the suite |

Rules for every step: one commit each; pure refactors must pass `test.bat` with `ALL n PICTURES MATCH` **without** accepting
new pictures (that proves the UI didn't change), and `tests\samples` must stay byte for byte (the files didn't change).
`DataVersion` stays 1 throughout.

### 7.1 No forgotten tests (small) — done
- Each suite records which `Test*` methods ran; at the end it fails with the names of any `static void Test*()` that never
  ran (found by reflection). The explicit order in `Main` stays, since some tests share setup.
- Payoff: a new test can't silently not run.

### 7.2 File names that say what's inside (pure moves, 1 session) — done
- `Controls.cs` (970 lines, 47 KB) becomes `ChartControl.cs`, `TimelineControl.cs`, `AppList.cs` and `Controls.cs` (Toggle,
  SimpleList, the `UI` factory).
- The numbered dialog files go by topic. `Dialogs.cs` keeps `DialogBase` and `AppDialog`, plus:
  - `DialogsSettings.cs`;
  - `DialogsRecords.cs` (Limits, Records, Recap, Backups);
  - `DialogsInsights.cs` (Games, Sites, Input, Search);
  - `DialogsTools.cs` (Focus, Rules, Report, `RangePicker`).
- `Store.cs` (1,178 lines) becomes:
  - `Store.cs` (state, locking, epoch, reads);
  - `StoreFiles.cs` (loading and saving every format);
  - `StoreSettings.cs`;
  - `StoreBackups.cs`.
- `Tests.cs` (1,630 lines) splits by area into `TestsStore.cs`, `TestsTracker.cs` and `TestsFeatures.cs`. `UiTests.cs`
  (1,020) splits into `UiTests*.cs`. The globs change in `test.bat`, and in `build-roslyn.bat` and `build.sh` if they list
  tests.
- Payoff: Claude finds code from the file name instead of grepping and reading the map. No file is left over ~30 KB.

### 7.3 One catalog for dialogs (small) — done
- A `DialogCatalog` table, one row per dialog: id, menu (Insights or Tools), label, maker, and where separators go.
- Everything that lists dialogs reads it: `MainForm.Build` makes the menus from it in order, `OpenSingle` uses the id,
  `UiTests` builds every entry (the `makers` list keeps only extra variants, such as an unknown app), and `shots` adds
  `dlg-<id>`.
- Ids match today's picture names (`dlg-sites`...), so no picture changes.
- A test checks that every `DialogBase` subclass is in the catalog or on a short exempt list (Progress, Calendar, Recap:
  opened from other places).

### 7.4 One table for settings (medium) — first part done (the dialog rows are still hand-built)
- A `SettingDef` list in `StoreSettings.cs`. Each row has a key, how to write it, and how to read it back (with clamping).
  `Load`, `SettingsText` and `KnownSettings` all come from it.
- The write order stays today's order, so `settings.ini` doesn't change (the samples test checks it byte for byte).
- Typed `Service` setters stay where they check input (`UserException`). A plain toggle needs no setter of its own.
- Second part: `SettingsDialog` rows declared as data (label, toggle/number/choice, get, set), checked against the
  pictures (they must match).
- Payoff: the `add-setting` skill goes from 5 steps to 2.

### 7.5 Stats keys in one place (small) — done
- `CoreStatKeys.cs`: constants and builders/parsers for every per-day key (`on`, `site␟`, `doc␟`, `tf␟`, `in.`, `scr␟`), each
  with the version it appeared in.
- The raw strings in `Tracker`, `Service`, the game and `Store.DeleteUsage` all go through it.
- The rule in its header: a new per-day number is a new key, and older builds keep keys they don't know.

### 7.6 Collectors in the tracker (medium; the step to be most careful with) — done (`CoreCollectors.cs`)
- Today, every new tracked thing edits `Tick`, `Sample` and `SampleForeground`.
- Instead: a `Collector` base class with `Capture(sample)` (for the active sample) and `Credit(store, day, dt)` (for the
  interval that just ended). The tracker loops over its list, and each collector catches its own exceptions.
- A collector can take a probe, a `Func<...>` that `WinPlatform` provides (as `OtherScreens` does), run only while you're
  active. `Sample` then stops growing.
- These move into collectors: sites/docs/title flags, and other screens. Usage rows, segments and `on` stay inline (the
  hot path).
- `TestTracker`, `TestTitles` and `TestOtherScreens` must pass unchanged. That is the guarantee.

### 7.7 Notifications out of `Program` (medium) — done (`CoreNotices.cs`)
- `CoreNotices.cs`: `Service.DueNotices(now)` returns what to show (kind, title, text, what a click opens). Each rule is a
  small function (limit reached, weekly recap, day summary, year in review, milestones, game), with the "already sent"
  state kept in one place.
- `Program.Chores` becomes a loop that shows them.
- Tests first pin today's timing (summary at its hour, recap on Monday, year in review from Dec 31 evening) with a fake
  clock. Then the move.
- Payoff: notifications get tested for the first time, and a new one (the break reminder) is one rule.

### 7.8 Shared parts for list dialogs (small) — done (`CorePeriod.cs`, `ListDialog`)
- `Period` in core: Today / 7 / 30 / All with labels and start/end. It is now written out 3 times (`MainForm`,
  `RangePicker`, `ScreensDialog`).
- A `ListDialog` base: note, optional period switch, `SimpleList`, empty text, Close. `ScreensDialog` moves onto it as the
  first user.
- Text that's worth testing moves to core (for example the Breaks facts line), so the cheap core tests cover it.

### 7.9 Docs and skills last (small, docs only) — skills done (`add-dialog`, `add-tracker`, `add-notice`); the CLAUDE.md split is still to do
- New skills:
  - `add-dialog`: catalog row, README, accept the new pictures.
  - `add-tracker`: collector, stats key, sample file, the `DataVersion` decision.
- CLAUDE.md (13 KB, loaded every session): its Data and Tests sections move to `docs/DATA.md` and `docs/TESTING.md`,
  read only when needed. A 6-row "where to change what" table goes at the top. Target ~9 KB, about 1,000 fewer tokens a
  session. `TestDocs` checks the pointers.

Order: 7.1 → 7.2 → 7.5 → 7.3 → 7.4 → 7.8 → 7.6 → 7.7 → 7.9. The pure moves come first, so the later steps edit small files.
About 3 sessions.

## Phase 8: features and quality of life (planned 2026-12-03)

Each item says what you'd see, how it's built, and how it stays compatible. Small = under an hour, medium = a session,
large = several. Everything stays in the app's rules: no network, no new notifications unless you turn them on, the game
stays a light extra.

### A. Quick quality of life (small)
1. **Pause for a while** (done). Pause becomes a choice: 15 minutes, 1 hour, until tomorrow, or until I resume. It resumes by
   itself, and the header says "Paused until 3:40 PM". Today a forgotten pause loses the rest of the day. Core:
   `Tracker.PausedUntil`, kept in `settings.ini` (`pause_until`) so a restart honours it. Tests in core.
2. **Keyboard shortcuts in the main window** (done; in the README, not the menus):
   - 1–4 pick the period, and ← → step days (today only buttons do);
   - Ctrl+F opens Search, Ctrl+, opens Settings;
   - C switches Apps/Categories.
   Shown in the menus and the README.
3. **Follow Windows' light/dark live** (done). When Windows switches, the window rebuilds in the new theme (the same path as a size
   change, `Program.RebuildWindow`), unless `TIMETRACKER_THEME` forces one. Today it needs a restart.
4. **A shortcut key for the quick glance** (opt-in setting, e.g. Ctrl+Alt+T), using `RegisterHotKey` in `WinPlatform`.
   Never on in tests.
5. **App icons in the small lists** (done) (Games, Other screens, Limits), from the icon cache the app list already uses.
6. **Tools > Open data folder** (done) (and the log), for backups by hand or a bug report.
7. **Several apps at once** (done): select several rows in the app list and set their category, or ignore them, in one go.

### B. New insights (medium)
8. **Insights > Rhythm** (done). A weekday × hour grid averaged over the last 4, 12 or 52 weeks, per category: when you usually
   work, play or browse. It comes from the hourly usage you already have (no new data) and is cached by Epoch like Trends.
9. **Break reminder (opt-in, off by default)** (done). One quiet notification after a stretch you choose (e.g. 90 minutes)
   without a break, using `BreakInfo.SinceBreak`. Built on 7.4 and 7.7.
10. **Calls and meetings** (done: Insights > Calls & sound). Windows records which app has the microphone or camera, and since when (the
    `CapabilityAccessManager\ConsentStore` keys). A collector (7.6) credits `call␟exe`, which shows call time per app
    even when the call window is in the background. Stats key: compatible.
11. **Listening time** (done: the Sound column of Calls & sound). An app playing sound while it isn't in front (music, a video in the background) is credited as
    `aud␟exe`, through the same audio check `MediaDetect` already uses. Shown next to Other screens.
12. **Projects.** Time per project across apps: the workspace name in code editors' titles, plus documents grouped by
    folder where the title shows it. It's best effort from titles, labelled so, and stored going forward as `prj␟name`.
    Your choice which apps count.
13. **Finer than an hour for Today.** Today's chart could use 15-minute bars from the timeline's exact segments (other
    periods keep hours). It needs care with `HourAxis` (night hours).

### C. Control over your data (medium)
14. **Remove a stretch of time** (done: drag across the timeline) (someone else used the PC, or you forgot to pause): select a range on Today's timeline,
    then "Remove this time".
    - Usage rows of those hours shrink by the segments inside the range; sites/docs (daily) shrink in proportion.
    - The day is written through `Touch`, so the game and caches follow.
    - Backups cover mistakes, plus item 15.
15. **Undo** (done: the list hint for a minute, Ctrl+Z all session) the last delete or edit for the rest of the session ("Undo" right after it), by keeping the removed rows in
    memory.
16. **Goals, the opposite of limits.** For example "at least 3 h of Work on weekdays". Progress shows in the quick glance
    and the hero chip; no notification unless you turn one on. They go in a new `goals.tsv`, because older builds would
    read a goal row in `limits.tsv` as a limit.
17. **Website limits** (e.g. YouTube 1 h a day), from the site stats. Before choosing between a `site:` key in
    `limits.tsv` and a new file, check how an older build reads an unknown key there.
18. **Weekday and weekend limits**, under the same check.
19. **Tidy history:** an optional "forget window titles older than N months" (privacy), and the data size in Settings.

### D. Bigger projects (large; ask first)
20. **Two PCs, one history.** Each PC writes its own subfolder (fits OneDrive), and the views merge them, with a PC filter.
    Only the PC's own files are ever written. It needs a data layout decision (`DataVersion` 2 or not). Only worth it if
    you use more than one PC.
21. **Ten years and beyond.** At 10 years the app starts in 2.1 s and takes ~400 MB. The fix: load the last 13 months in
    full and older months as daily totals, with titles read on demand for search. Do it only when start-up on your real
    data passes ~1 s.
22. **A demo video per release** (idea 7 from before): `release` runs `tools.bat video` when an ffmpeg path is set.

### Left out on purpose
Cloud sync and update checks (the app never goes online), blocking or minimising apps (too intrusive), more game features
(the game stays a light extra), and typing in offline activities (not a PC tracker's job).

## Recommended order (Phases 7 and 8)

| Session | Work | Why then |
|---|---|---|
| 1 | 7.1, 7.2, 7.5, 7.3 | Pure moves and small registries: every later change reads less |
| 2 (done) | 7.4, then A1 Pause for a while, A2 shortcuts, A3 live theme, A6 | The settings table pays off at once (A1 and A4 need settings) |
| 3 (done) | 7.8, 7.6, 7.7 | Collectors and notices, each with its tests pinned first |
| 4 (done) | B9 break reminder, B8 Rhythm, A5, A7 | Built on 7.6–7.8 |
| 5 (done) | B10 calls, B11 listening, C14 remove time, C15 undo | Collectors and data editing |
| later | C16–C19, B12, B13, then D items if you want them | Each needs a choice from you |

Each feature gets a release once it's tested (the `release` skill), so you can try it before the next one starts.

### Decisions (answered 2026-12-03)
- **Two PCs (D20):** one PC only, so D20 is dropped.
- **Projects (B12):** both code editors and Office documents count.
- **Goals (C16):** dropped: daily quests cover it.
- **Break reminder (B9):** off by default.
