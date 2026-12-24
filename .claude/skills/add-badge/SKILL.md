---
name: add-badge
description: Add or retune a TimeTracker badge family - table row, counter, glyph, pacing check with the simulation, counts in the docs, tests. Use when the user wants a new badge, a badge idea from docs/BADGE-IDEAS.md built, or a badge's tiers changed.
---

# Add (or retune) a badge family

Read `docs/GAME.md` first (Badges section): tiers, pacing rules, family flags, `!today` waits.

## Fast path (most badges need only this)
A badge on data the game already has is three edits and one test run; batch several badges into one round.
- **What a day already knows** (`DayFacts`, `CoreGame.cs`): totals by category (`Cats`), by clock hour (`Hours`, `WorkHours`,
  `GameHours`, `EntHours`), by kind of app or site (`Kind("code")`, `"shop"`, `"chat"`...: `CoreKinds.cs`), title flags
  (`Flag("cat")`), `FirstHour`/`LastHour`, `LunchBreak`, breaks, switches, focus, limits, every key and click count, and
  `OtherScreen`/`Calls`/`BackSound`/`IdleOn` (the `scr`, `call`, `aud`, `on` stats). In `Track`: `d` (date), `dow` (0 = Sunday),
  `used` (1 min+), `seen` (15 min+), `quest`, `runBefore`, `_dayIndex` (every calendar day gets a `Track` call, days off too).
- **Edits**: one row in `Game.Families` (reuse a name from `GamePaint.Glyphs`: no glyph step), one line in `Track`
  (`If(cond, "id")` counts days, `Add("id", seconds)` sums, `Hi("id", v)` keeps the best), one check in `TestsGame.cs`
  (a small store, `Svc(st, today)`, then `g.Badges.Find(b => b.Id == "id|1")`: `.Progress`, `.Earned`, `.EarnedDay`).
- **A user action** (exported, saved, opened): `_store.AddMilestone("flag|x")` in a `Service.NoteX()` called by the UI, an
  `int` in `GameEnv` filled in `CoreGameRun.cs` with `HasMilestone`, and an `Env(One("Setup", ...))` row.
- **Counts**: add the new tiers to the two numbers by hand, then let `tools.bat counts` confirm (it prints the exact line).
- **Traps**: a fact capped by `f.Total` goes after the usage loop in `Service.Facts` (the total is 0 before it). Test locals
  share one long method: pick fresh names. The sim writes no `scr`/`call`/`aud`/`on`/title-flag stats: pace those by estimate
  and say so in `docs/GAME.md`. `shots ... grid` shows only the top and bottom of the grid, not every section.
- **Where the gaps are**: grep `StatKeys` for stats no counter reads, look for weekdays/months without a badge in Calendar
  and Special days, and for app features (`DialogCatalog`) with no Setup badge.

## Every step
1. **Idea.** Check `docs/BADGE-IDEAS.md` (maybe it's there, or was dropped for a reason) and that no family already counts
   the same thing (grep `CoreBadges.cs` for the metric).
2. **Data.** The counter reads `DayFacts` (built in `Service.Facts`, `CoreGameFacts.cs`). If the fact isn't there, add a
   field and fill it. One-time facts with no daily data are milestones.tsv flags passed through `GameEnv`.
3. **Row** in `Game.Families` (`CoreBadges.cs`), in the right section (`Sections`):
   - `F(section, id, name, glyph, C(7, 30, ...), t => "Use your PC on " + Days(t), metric)`: a tiered count.
   - `T(..., H(10, 100, ...), t => Hours(t) + " of Work", r => r.WorkSecs)`: a tiered time (hours, `IsTime`).
   - `One(section, id, name, glyph, "text", metric, target = 1)`: a one-off (`Special`).

   The metric is a `GameRun` field, or `M("my.id")` for a counter `Track` keeps. Flags as needed: `Secret`, `Input`
   (keyboard/mouse), `Env` (setup, today only), `Meta`, `Hidden`, `Decoy`. Tier count: 7 tiers reach legend, 5 diamond.
4. **Counter** in `GameRun.Track` (`CoreBadgeCount.cs`) or `TrackMore` (`CoreBadgeMore.cs`): `Inc`/`Add`/`Hi` on the id.
   Anything that can still change before the day ends waits for `!today`. A new collection on `GameRun` must be copied in
   `CloneBadgeState`/`Clone()`.
5. **Glyph**: pick one with `.\tools\tools.bat glyphs used` (or a range such as `E700-E7FF`), view the PNG in
   `tools\out\glyphs\`, and add the name to `GamePaint.Glyphs` (`GameUi.cs`). A test fails until every family has one.
   Then its **picture**: draw `assets\badges\<id>.svg` in the style of `docs/BADGE-ART.md` and run `.\tools\tools.bat art <id>`;
   check `tools\out\art\sizes-light.png` and `sizes-dark.png` (the 25 px one too), commit the SVG with `assets\badge-art.bin`.
6. **Pacing**: `.\tools\tools.bat sim 5 2 <family>`. Goal for the Regular persona: the tier below the top in ~365 days,
   the top in ~730 (Heavy about half). Calendar facts are exempt. Adjust the numbers until it fits; for a retune, keep
   the old tier numbers and say what moved.
7. **Counts**: `.\tools\tools.bat counts`, then update "N badges in M families" in `README.txt` (copy it over
   `source\README.txt`) and the "(F families, B badges, S secret" line in `docs/GAME.md`. `TestDocs` fails until they match.
8. **Test**: a check in `TestsGame.cs` that a crafted day earns it (and one that doesn't), using `WorkDay` and a fake
   "today". Then `.\test.bat`. If `TestPhoneFixtures` fails (a badge or its text reached the phone view's made-up feed), run
   `.\tools\tools.bat phone ..\phone\fixtures`, look at the diff and commit `phone/fixtures/` with the badge.
9. **Look**: `.\tools\tools.bat shots dark grid` and check the card. If the idea came from `docs/BADGE-IDEAS.md`, remove it there (or note what changed).
10. Commit. If it goes to the user, use the `release` skill.
