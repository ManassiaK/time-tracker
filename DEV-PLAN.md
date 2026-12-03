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
