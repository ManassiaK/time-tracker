# The game: XP, quests, streaks, badges, rewards

Read this before touching anything in the game. CLAUDE.md has the rules for all code, `docs/UI.md` those for windows. The `add-badge` skill
gives the steps for a new badge, and `release` for shipping a build.

## Files
| File | What's in it |
|---|---|
| `CoreGame.cs` | DTOs, `Game` rules (XP, levels, `Hash`), `Service.NewGameEvents`/`GetPlayerCard`, milestones |
| `CoreQuests.cs` | `Quest`, both quest books (`QuestDef`, `PoolFor`, `QuestsFor`), `QuestBasis`/`QuestPast` (goals from your last two weeks), `ClockText`; the `Service` side: `QuestsFrom`, `QuestClock` (deadlines), `SwapQuest` |
| `CoreGameNews.cs` | What is said about an earned badge: `Game.BadgeEvent` (title, text and the story lines in `GameEvent.Details`), `BadgesEvent` (a big day in one), `RecentBadges`, `WhenText` |
| `CoreGameRun.cs` | `GameRun.Apply` (one day) and `ToState`; `Service.GetGame` with the replay cache (`FullReplay`, `Resume`, monthly `_gameMarks`) |
| `CoreGameFacts.cs` | `Service.Facts` builds a day's `DayFacts` from usage, input, names and focus |
| `CoreKinds.cs` | App and site kinds (AI, mail, PDF, DAW, 3D, meetings, news, shops...): `AppKind2`, `SiteKind`, cached |
| `CoreSpicy.cs` | Spicy content: `Spicy` (the guess from names, folders and the `spicy` title flag), `SpicyMarks` (yours, settings.ini `spicy_marks`), `Service.AddSpicy` (`DayFacts.Spicy`/`SpicyGames`/`SpicyNames`), `GameRun.TrackSpicy` |
| `CoreBadges.cs` | The badge table: `Game.Families` rows (`F()`/`T()`/`One()`), `Sections`, `BadgeCount`, `FamilyCount` |
| `CoreBadgeCount.cs` | `GameRun` counter fields, `Get`/`Inc`/`Add`/`Hi`, `CloneBadgeState`, `BeginDay`, `Track`, `Counted` |
| `CoreBadgeMore.cs` | `TrackMore` (rounds 3–4 counting, called at the end of `Track`) |
| `CoreCalendar.cs` | Easter, Lunar New Year, DST changes, the Epoch moment |
| `CoreRewards.cs`, `GameRewards.cs` | Level rewards: the table, perks, `GetLook`/`SetLook` (core); game colour, frames, `RewardTrack`, `RewardPicker`, `RewardsDialog` (UI) |
| `GameUi.cs` | `GamePaint`: flame, medals (`DrawMedal`: tier rim, pale face, the picture or the symbol), bars, `Glyphs`, `TierColor`, the game colour (`ColorKey`, `Xp`...) |
| `BadgeArt.cs` | The badges' own pictures: `assets\badge-art.bin`, made from `assets\badges\*.svg` by `tools.bat art` (`docs/BADGE-ART.md`); `Get(name, px, locked)` keeps each size drawn until the window is freed |
| `GameStrip.cs` | Header `GameStrip` (flame, level, quests; `FlameZone`/`LevelZone`/`QuestZone` + `TipAt`) and `QuestList` (Progress: one row of boxes; `PaintRows` = the tray pop-up's list) |
| `BadgeGrid.cs` | `BadgeGrid` (scrolls itself: all cards at 200% pass the 64K px a window can be) |
| `ProgressDialog.cs`, `Confetti.cs` | `PlayerCardPanel`, `ProgressPage`, `MilestoneBar`; `ConfettiForm` |
| `docs/BADGE-IDEAS.md` | Badge ideas dropped or changed on the way in (check before proposing one), and new ideas |

## The replay
- Everything is derived from history: `GetGame` replays every day from `FirstDay` (`GameRun.Apply`), so past data counts and edits re-score.
  The replay up to yesterday is cached, with a snapshot (`_gameMarks`) at each month's first day; only today is recomputed each refresh.
  A new day applies just yesterday; a change resumes from the snapshot before `UsageStore.EarliestChangeSince(epoch)` (day writes
  via `Touch` and focus sessions log their day; any other `_epoch++` means every day, so a full replay: safe by default).
  Settings in the key (sites, input, day start) or the first day changing also replay everything. `TestGameResume` checks a
  resumed replay equals a full one.
- `Epoch` bumps on edits, category/ignore changes, reloads, `SetRules`, `SetLimit` and any write to a day other than the last
  one written: a new mutation that can change past days must bump it.
- Only "seen" state is stored: `settings.ini` `game_level` (0 = not seeded, the first check is quiet; `ClearAll` resets it),
  `celebrate`, and `badge|<family>|<tier>` keys in milestones.tsv. Two choices change the game: `quests_from` (below) and the
  day's quest swap, `quest|swap|<yyyy-MM-dd>|<index>` in milestones.tsv.
- Speed (stress test, 3 years): full replay ~190 ms, a new day ~1 ms, an edit last week ~7 ms, cached ~0.5 ms. Keep them under 400 / 20 ms.
  At 10 years of heavy use: full replay ~530 ms, the monthly snapshots ~6 MB, everything else unchanged.
- In the app (`Service.ReplayInBackground`, set by `Program`) a full replay with an earlier result runs on a worker thread:
  `GetGame` returns the earlier result with today on top (`GameReplaying`), the worker builds a new run and marks in locals
  and swaps them in under `_gameLock` with the epoch it started from, so a change made meanwhile is resumed afterwards.
  `Resume` is skipped while it runs (the marks have one writer). A category change at
  10 years: the window waits ~28 ms instead of ~520. Tests and tools keep the synchronous default (`WaitForGameReplay`).
- The first replay after start has no earlier result to show. `GetGame` still does it on the caller's thread, except
  when the main window got there first: its refresh (`MainForm.RenderGame`) asks `GetGameIfCounted`, which starts the
  replay on the worker, waits `FirstReplayWaitMs` (40) and returns null if it isn't in: the window opens with an empty
  game strip (`_gameState` null, as every reader of it already allowed) and `Service.GameReplayed` >
  `MainForm.GameArrived` fills it in (10 years: ~0.5 s later). A `GetGame` during that time waits for the worker, so
  no caller ever sees half a history. Only the window's refresh may use `GetGameIfCounted`: anything that shows or
  announces numbers calls `GetGame`.

## XP, quests, streaks
- Numbers (all in `CoreGame.cs`): 1 XP/min (Work ×2); quests 50 (the first book's `work3h` and `focus` 75), +50 for all three; badge tiers 25/50/100/250/500/750/1000, special 50
  (`TierXp`, by `Family.TierOf`); focus 2 XP/min; streak 3/7/30/100 days = 50/150/750/2500. `XpForLevel(n) = 100(n-1) + 25(n-1)(n-2)`.
- Streak: a day counts with 1+ quest; a freeze per 7 days (max `FreezeMaxFor(level)`: 2, more at 25/60) covers a missed day; today never breaks it, and a day with under a minute tracked (`Game.StreakDaySeconds`: the PC was off) is skipped: no gain, no loss, no freeze used.
- Quests are picked from the date (`Game.Hash`), never random, so a day's quests are stable and checkable later. The user wants
  games treated as neutral: the games quest rewards playing over an hour; don't add "play less" quests.
- Two books (`CoreQuests.cs`): days before settings.ini `quests_from` keep the first one exactly (ids, goals, XP, picks and
  their order), so past XP, levels and badges never move. `Service.QuestsFrom` sets it once: today on a fresh install, else
  tomorrow, so today's quests don't change under you. It is in the replay's cache key; `DayFacts.NewQuests` says which book a
  day uses, and the second salts its hashes with `|2`. Never change the first book: a Work quest, one for play or variety
  (games on two days in three for a gamer), a habit (`focus`, `early`, `break`, `keys`).
- The second book (2026-12; the user asked for no Work or focus quests, and for it to be streamlined): one for play or
  variety (`games1h` as above, `apps5`, `sites5`, `allround`: 15 min in 3 categories, not System or Other), a break
  (`break` 15 min, `breaks3` three of 10 min) and a habit (`early`: by the half hour after you usually start, 3 PM at the
  latest; `keys`: 80% of your usual), then the bonus from level 30 (any of them not picked). All 50 XP (the bonus 25), so
  the boxes don't show XP: the heading says it once. The usual comes from `QuestBasis`: medians of the last 14 days kept in
  `GameRun.QuestPast` (part of the replay, so a day's goals depend only on the days before it), each needing 3 days, else
  the plain goal. Dropped on the way: goals for Work, deep Work, Work before noon / after 2 PM, beat-your-usual, the focus
  quest and a lunch break (a late riser could never do it).
- The quest badges count by `Quest.Kind` (work, play, habit), a day each, never the bonus. `workq` (Work Quest Master) is
  `RetireWhen` the second book starts (`GameRun.NewQuestBook`): not listed unless earned, its earned tiers kept and counted
  like any other (Gold Rush...), the rest marked `Badge.Retired` (out of the closest row, its hover text says it stops).
  Quest Tourist's tiers (3/5/6/7/8 kinds) end at the second book's 8 kinds (lowered from 4/7/9/11: lowering is safe, raising
  takes badges away).
- Deadlines: `QuestDef.Closes` (early at its goal; the first book's morning at noon and early at 10 AM). `Service.QuestClock`
  marks today's closed, undone ones `Missed` and fills `GameState.QuestSecondsLeft` ("New quests in 6h"), from
  `Service.Clock` (the tests' `Svc` sets it off today; a test that wants it sets its own).
- One swap a day: a click on a quest on Progress (`ProgressPage.FillQuestMenu`) calls `Service.SwapQuest(index)`, which
  stores the milestone; `QuestsFor` then puts another quest of that place's pool, not already on the list, in its place
  (`Hash(day|swap)`), keeping the bonus flag. Once that one's deadline has passed, a swap (`Quest.SwapLate`) is stored with
  `Game.LateSwap` (10) added to its place and picks from the quests without a deadline. Never a done quest; `Quest.Swappable` says another is free,
  `GameState.SwapUsed` that today's swap is spent.
- Adding a quest: a `QuestDef` in the second book's pools (`Variety`, `Rest`, `Habits` with `v2`), a Material icon in
  `Icons.cs` (a UI test checks each), plus any new `DayFacts` field filled in `Service.Facts`. Its short name (`Quest.Short`,
  16 letters at most, a test checks) is for the row on Progress: four boxes side by side at the window's normal size, where
  a longer name gets cut. A new kind counts toward Quest Tourist: check its pace (`tools.bat sim`).

## Badges
- Badges live in `CoreBadges.cs` (287 families, 893 badges, 43 secret, 12 `Sections`). `TestDocs` fails until that line and
  the README match the code (`tools.bat counts` prints the numbers). Adding one: see the `add-badge` skill.
- Ids are `family|index` (1-based). Tiers 1-7 = bronze, silver, gold, platinum, diamond, master (emerald), legend
  (crimson, gold inner ring; `Game.TopTier`); `Special` families are one-offs at `Game.SpecialTier` = 8 (pink). Rank tiers
  with `Game.TierWeight` (a one-off counts as gold), never the raw number. A family's tier count sets how high it goes
  (3 tiers before 2026-12-03 became 5 and top out at diamond; 5 became 7 and reach legend).
- Pacing (the user's rule): the tier below the top should take about a year for a regular user (~8 h/day), and the top
  tier is a long goal of about two years (about one for a heavy user); calendar facts by design are exempt (Anniversary
  730, a 730-day streak, Leap Day). Check with `tools.bat sim 5 2 <family>` (personas Regular / Heavy / Light through the
  real `GetGame`; full table in `tools\out\sim\sim-summary.tsv`).
  - On 2026-12-03 every tiered family got a new tier just below its old top and a new top above it, old numbers unchanged.
    Exceptions: Deep Diver (90 min is the longest focus option), Round the Clock and Twelve Months (capped at 24 hours /
    12 months: no new top), Better Than Yesterday and Upward Trend (whole numbers with no gap: one new top).
  - Keyboard tiers follow measured rates (Enter ~0.7% of keys, Tab ~0.15%, Shift ~2%, Space ~16%); System time is only minutes a day.
  - 2026-12-03 (later): Badge Hunter got a 7th tier, 500 badges (Regular ~680 days, Heavy ~395). Run the sim with 4+ seeds
    before acting on "fast"/"slow": with 2, Personal Best looked fast but takes ~3.8 years. Left alone on purpose:
    Sysadmin (the sim's persona uses File Explorer between apps, far more than a real user), XP Olympian (set by the
    badge flood of the first weeks, not by pace; a tier on top since), early tiers below a top that is on pace (raising a number could take back
    a badge already earned), and app-specific families (Spreadsheet Sage, Wordsmith: they depend on one app's use).
  - 2026-12-04: Dual Wielder, On Air and Background Music (`scr`, `call`, `aud` stats, summed over apps and capped at the
    day's total: `DayFacts.OtherScreen/Calls/BackSound`) are paced by estimate, the sim writes none of these stats. Same for Screensaver (`DayFacts.IdleOn`: the `on` stat minus the
    day's total). A fact capped by `f.Total` must be set after the usage loop in `Service.Facts`, where the total is added up.
  - 2026-12-27: one more tier on top of six families whose old top a heavy user can reach within weeks. Most are records of a
    day or a week, which one unusual day can finish: Big Day 15h (14h is YOLO), Keyboard Warrior 60,000, Juggler 3,072, XP
    Olympian 12,500 (no persona ever gets 15,000). App-habet (26 letters) and Quest Tourist (8 kinds, a test compares) now
    end at all there is. No higher tier is possible for Round the Clock (24 hours) and Minute Collector (1,440 minutes). For
    a record, look at what an hour of use gives, not at its share of the top: no persona gets to Desk Commute's 5 km in 5 years.
- Spicy badges (Scoville Scale, Spice Rack, Some Like It Hot, Fan Service, Three-Alarm Chili; `Game.Spice`, glyph `pepper`,
  drawn in `DrawMedal` from the pepper picture's mask, `PepperIcon.DrawMask`) are `Hidden` until there is spicy content (`CoreSpicy.cs`), so they never count toward
  sections and nobody without any sees them; `Game.SpicyBadgeCount`. They exist only while Settings > General > Spicy content
  is on (`spicy`, off by default and in the replay key); the README's badge count leaves them out on purpose. Paced by estimate:
  the sim has no spicy apps. Your marks are in the replay's key (`spicy_marks`): a mark replays everything. Title flags
  (`tf|exe|spicy`) exist only from that build; older days count spicy apps, websites and documents.
- `Secret` cards show "???" until earned. `Input` families are hidden when key counting is off and no keys were ever counted.
  `Env` families (your setup: renames, categories, rules, limits, from `GameEnv`) are checked on today only and have no date.
- The limit badges count days from `limit_badges_from` on (`docs/DATA.md`): days before there was any limit are not kept limits.
- In `Track`, anything that can still change before the day ends (a clean finish, limits, the time of day) waits for `!today`.
- Family flags: `Meta` (`AboutBadges`: counts other badges, checked in a second pass; `Counted()` keeps the section/gold+/secret
  tallies), `Hidden` (`HideWhen`: not listed while it can't be earned, e.g. no DST here, or the Epoch moment has passed; skipped
  in meta counts), `Retired` (`RetireWhen`: what it counts is gone; not listed unless earned, but counted like any other),
  `Decoy` (`Prank`: shows a fake name/glyph/target until earned).
- A new collection on `GameRun` must be copied in `CloneBadgeState`/`Clone()`. `GameRun.FamTiers` is the next tier per family
  (faster than `Earned` lookups); clone it too.
- Title flags (`tf` stats) exist only from the 2026-12 update: `UsageRow` has no title, so they can't be rebuilt from history.
  One-time facts with no daily data are milestones.tsv flags (`flag|paused`, `flag|card`, `flag|backupday`, `look|kind|key`),
  counted with `UsageStore.CountMilestones(prefix)` and passed in through `GameEnv`.
- `NewGameEvents` announces only badges earned today, best first, and folds more than 3 into "N badges unlocked!".
- A badge's news tells its story (`Game.BadgeEvent`): what it was for and its XP, then `Details`: the tier and how long
  after the one before, "your first Gold badge!", long times in days, the next tier's goal, the collection. The tray
  notification (`Service.GameText`) takes as many whole lines as fit `Notice.MaxText`; a test checks every badge fits.
- The badge list starts with "Recently earned" (`BadgeGrid.RecentSection`): the best tier of each family, newest first,
  two lines of slim cards. Setup badges (`NoDate`) have no day of their own, so they are never in it.
- The player card has two rows of three: "Highest" (`PlayerCard.Showcase`) and "Newest" (`PlayerCard.Recent`, from
  `RecentBadges`, with when you earned each). The second is left out while all of them are already in the first.
  Every part of the card has hover text (`PlayerCardPanel.Zones`, recorded while painting, + `TipAt`): the ring and XP
  line say `LevelTip`, the streak `StreakTip`, a medal what its card in the list says (`BadgeGrid.FamilyTip`).
- Pictures: each family's own drawing (`Badge.Art` = the family id, `<id>.decoy` while a prank shows its decoy, `many` for
  several at once, `question` for a secret not found yet), on a medal with a rim in the tier colour; `docs/BADGE-ART.md`.
  A family with no picture yet shows its glyph on the face instead.
- Glyphs: a Segoe MDL2 codepoint by name in `GamePaint.Glyphs` (a test checks every family has one); `tools.bat glyphs` shows
  the sheet (`used`, a range like `E700-E7FF`, or a list). Rewards and the lock use `Icons.cs` (`GamePaint.RewardIcon`).
- A tier's colour (`TierColor`) is for medals, dots and bars; its name goes through `GamePaint.TierText(tier, back)`, which changes it only until
  it can be read on what is behind it (4.5:1, tested for every tier in both themes).

## In the window
- Header: 3 columns (title + `_status`, `GameStrip`, pause). `FitHeader` (on resize and in `RenderGame`) switches the strip to
  compact (no XP bar) when narrow; `_status` ellipsizes. Game visuals reuse `GamePaint` (`TierColor`, `DrawFlame`, `DrawMedal`, `Pill`, `Bar`).
- App rows show their all-time milestone (ring + "46h of 50h") at the right of the name line only from 90% of the next
  one (`AppRow.MilestoneClose`); app details always have it. Data: `GameState.AppTotals`
  (`MainForm.AddMilestones`; so `RenderGame` runs before `RenderList`). Ring colour by hours (`Service.MedalHours`: 10 bronze,
  20 silver, 50 gold, 100 platinum, 200 diamond = `TierColor(5)`). Dropped when the name would get under 90 px.
- `ConfettiForm`: magenta `TransparencyKey` (so no anti-aliasing), click-through and no-activate, shown with `Show(this)` over the
  main form; only when `Celebrate` is on, and only the card (`Still()`) when Windows' animations are off. `MainForm.Celebrate(events)` holds the burst (`_pendingNews`) until the window is in
  front (`InFront`: active, or one of its dialogs is, but not while a `MsgCard` asks something), checked on `OnActivated` (400 ms later) and in `Poll`; it never brings the
  window forward. `SetNews` adds a card with what was earned (up to 3 events + "+N more", each with its medal or level pill; the first
  badge large, with its `Details`), up for `NewsSeconds`; a window too short for it gets fewer lines.
- `Program.Chores()`: `NewGameEvents` → `Notify("game")` + `_form.Celebrate()`; the "game" balloon opens Progress.
- Progress is a page of the main window, not a window of its own (the user asked: one window to close, not two).
  `MainForm.ShowProgress`/`HideProgress`/`ToggleProgress` (`MainFormMenus.cs`, "pages"; `docs/UI.md`): the header
  and rail stay, the rows between them are hidden and the page takes their place; the level pill toggles it, Back and
  Esc leave, and while it is up the main view's keys do nothing. Customise opens as a page over it. The badges get the room (the user asked: the
  quests are one small row for it): the reward track shows only when they keep 200 px (else its row is 0 high), and only a
  window too short for a heading and one line of cards (`BadgeGrid.LeastHeight`) scrolls as a whole (`FitPage`,
  `ScrollsWhole`), which puts a second scrollbar next to the badge list's: keep that from happening at the normal window
  size (840 x 880). The rewards and quests sit in a panel (`_fold`) that slides away under the card as you scroll into the
  badges, and back (the user asked). All wheel turns on the page go through `ProgressPage.ScrollPage`: down hides the panel, then
  moves the page if it is still too tall, then scrolls the badges; up is the reverse. A dragged scroll bar moves only the
  badges until it is let go (`Settle`), or the thumb would run from the mouse. `AutoScroll` is on only while the page
  doesn't fit. `ShowProgress` opens it at the top. The card's measures are shared by `PreferredHeight` and `PaintCard`. The `progress_size`
  setting is from when it was a window: still read and written back, no longer used.

## Level rewards
- The user wants them a light extra that never gets in the way: no new main-window controls or menu items, no new
  notifications (the level-up balloon just names what unlocked), confetti only under Celebrations. Everything lives in
  Progress (Rewards heading + `RewardTrack`, "Customise" → `RewardsDialog`).
- `Game.Rewards` is the whole table (immutable; unlocked = `level >= Level`, nothing stored). Kinds: color, confetti, frame,
  title (one level-1 default each) and perk. Only your choices are stored: `game_color/confetti/frame/title` in settings.ini
  ("" = default). `Service.GetLook(state)` checks them against the level (`Game.Equipped`: locked = default, choice kept);
  `SetLook` throws `UserException` for a locked one. They're not in the `GetGame` cache key.
- The colour is for game visuals only (pill, XP bars, level ring, card tint, track), via `GamePaint.ColorKey`/`Xp`/`XpText`/
  `BarXp`/`XpPen` (set in `MainForm.RenderGame`). Quest boxes and `MilestoneBar` stay on `Theme.Accent`. No orange or green colours.
- A new look needs: a row in `Game.Rewards` plus its drawing (`GamePaint.Palette`, `ConfettiForm.Styles`, `GamePaint.FrameTier`,
  or `Game.TitleWords`); a UI test checks every key has one. Update the reward count in `TestRewards` and the README.
- Pacing: rewards run to level 170, about 2 years for a Regular user (`tools.bat sim` prints the level at the end of each year:
  Regular 119 / 167 / 203, Heavy 141 / 198, Light 76 / 107). Never steepen the level curve instead: it would lower levels
  people already have. Frames follow the medal tiers (master emerald, legend crimson with a gold inner ring).
  Wardrobe stays at level 100 so nobody loses it; Couturier (`CouturierLevel`) waits for the last colour or frame, and a
  test checks it against `Rewards`: move it when a new look goes past 170.
- Perks follow `GameRun.DayLevel` (the level at the start of the day): `Game.FreezeMaxFor` (2 / 3 at 25 / 4 at 60) and the
  bonus quest from level 30 (`QuestsFor(..., bonus)`, appended last, `Quest.Bonus`, 25 XP). The bonus counts for the streak
  (`TodayCounts`) but never for "all three" or Clean Sweep; `QuestsDoneToday`/`MainQuestCount` count main quests; Glance hides it.

## Tests
- Game tests are in `tests\TestsGame.cs`. `WorkDay(st, day, hours)` writes a day that passes every Work quest; use a mutable
  "today" closure for rollovers. `GameFingerprint` compares two game states (`TestGameResume`).
- UI: `GameStrip.FlameZone`/`LevelZone`/`QuestZone` + `TipAt(p)` stand in for hover; `ConfettiForm.Step()` runs frames headless.
  Screenshots: `tools.bat shots dark progress,grid,card,confetti`.
