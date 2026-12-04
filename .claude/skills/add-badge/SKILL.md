---
name: add-badge
description: Add or retune a TimeTracker badge family - table row, counter, glyph, pacing check with the simulation, counts in the docs, tests. Use when the user wants a new badge, a badge idea from docs/BADGE-IDEAS.md built, or a badge's tiers changed.
---

# Add (or retune) a badge family

Read `docs/GAME.md` first (Badges section): tiers, pacing rules, family flags, `!today` waits.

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
6. **Pacing**: `.\tools\tools.bat sim 5 2 <family>`. Goal for the Regular persona: the tier below the top in ~365 days,
   the top in ~730 (Heavy about half). Calendar facts are exempt. Adjust the numbers until it fits; for a retune, keep
   the old tier numbers and say what moved.
7. **Counts**: `.\tools\tools.bat counts`, then update "N badges in M families" in `README.txt` (copy it over
   `source\README.txt`) and the "(F families, B badges, S secret" line in `docs/GAME.md`. `TestDocs` fails until they match.
8. **Test**: a check in `TestsGame.cs` that a crafted day earns it (and one that doesn't), using `WorkDay` and a fake
   "today". Then `.\test.bat`.
9. **Look**: `.\tools\tools.bat shots dark 200 grid` and check the card. If the idea came from `docs/BADGE-IDEAS.md`, remove it there (or note what changed).
10. Commit. If it goes to the user, use the `release` skill.
