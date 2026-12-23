# Plan 2: Time Tracker sends its totals to the phone

For a Claude Code session working on the Windows app. Read `docs/phone/README.md` (why, and what was decided) and
`docs/phone/PROTOCOL.md` (the contract: every byte this plan writes is specified there) first, then the docs that
`CLAUDE.md` names for each area you touch. The other half is `PLAN-COMPANION.md`.

**The job.** An opt-in feature, off by default: while it is on, the exe uploads an encrypted copy of its totals to the
relay every few minutes, and a page in the app shows a QR code that pairs a phone. The code is a one-time pairing
code: the key itself is never in a link. One way only, PC to phone.

**Already decided, don't reopen** (reasons in `README.md`): one feed per PC; end-to-end encrypted with the envelope in
PROTOCOL section 2; no account; pairing by a code that works once, for ten minutes (PROTOCOL section 1); the key lives
in a file that backups don't copy and that only this Windows account can open; no window titles, documents, paths,
exe names, input counts or timeline ever leave the PC (the whole list: PROTOCOL section 3); nothing online in tests,
tools or `--data` runs; the window may not exist while it uploads; no session ever pairs the user's real data folder.

## Where it can be built

| Step | Cloud session (Linux, Mono) | The user's PC (`.\test.bat`) |
|---|---|---|
| 0 room for it, 1 envelope, 2 feed, 3 link, state and sync, 5 QR encoder | yes: core files, core tests, the `phone` tool | yes |
| 4 transport and `Chores`, 6 the page, 7 texts, 8 uninstall, 9 release | no: window code is compiled and tested on Windows only | needed |

**In a cloud session** Mono is not installed, and `source/build.sh` does not run there (it wants
`/usr/lib/mono/4.8-api`; the container's Mono 6.8 has `/usr/lib/mono/4.5`). These lines do:

```sh
apt-get update && apt-get install -y --no-install-recommends mono-mcs
cd source
R=/usr/lib/mono/4.5; mkdir -p build
mcs -nologo -langversion:5 -target:library -out:build/core.dll -nostdlib \
    -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Core.dll \
    src/Model.cs src/Store*.cs src/Tracker.cs src/Service.cs src/Extract.cs src/Core*.cs
mcs -nologo -langversion:5 -out:build/tests.exe -r:build/core.dll tests/Tests*.cs
(cd build && mono tests.exe)
rm -rf build
```

- Before any change this ends with `2 FAILED, 2532 passed` and exit code 1. The two failures are "steam: the
  manifest's name for the install folder" and "steam: deeper inside, any case" (Linux paths, not yours). Yours must
  add none.
- The output must be in `source/build`: the tests look two folders up for the docs, the vectors and the fixtures.
- The `phone` tool (step 2) builds the same way:
  `mcs -nologo -langversion:5 -out:build/phone.exe -r:build/core.dll tools/phone.cs tests/TestsPhoneData.cs`.
- `mcs` is not the judge. GitHub's run (`test.bat ci`) compiles everything, the window files too, with Windows' own
  compiler and `/warnaserror+`, and runs the core tests: what `mcs` only warns about fails there. Check that run after
  every push, as `CLAUDE.md` says.

**How the work moves between sessions.**
- Sessions start from `main`, so this folder has to be there first (step 0).
- A cloud session works on the branch its session gives it and pushes there. With `claude/**` in the workflow's
  triggers (step 0) every push gets GitHub's run. It says in every commit that `test.bat` did not run. **It never
  pushes `main`, `gh-pages` or a tag**, and merging its branch into `main` is the user's call: a pull request they ask
  for, or a PC session that pulls the branch, runs `.\test.bat` and pushes `main` as `CLAUDE.md` says.
- A cloud session touches no window file, with the one exception that step 2 spells out.
- A PC session works as `CLAUDE.md` says. `main` stays releasable throughout: the feature is invisible while
  `PhoneLink.Relay` is empty (steps 4 and 6), so an unrelated release can ship in between.
- Pairing the real data folder is the user's own action in their own copy, never a session's (`CLAUDE.md`: never
  touch real data). Sessions test with `--data` copies, the fake relay (step 3) and the local listener (step 4).

## New files

| File | Kind | Holds |
|---|---|---|
| `src\CorePhoneCrypto.cs` | core | `PhoneCrypto`: HKDF, `Derive`, `AppId`, `Seal`, `Open`, gzip with its 4 MB stop, base64url, hex. Start from `docs/phone/reference/PhoneCrypto.cs`, which already passes the vectors. |
| `src\CoreGlance.cs` | core | `Glance`: the display rules that live in window files today, as pure statics (step 2). |
| `src\CorePhoneFeed.cs` | core, `Service` partial | Builds the `head`, `names` and month JSON, and the small JSON writer they need. |
| `src\CorePhone.cs` | core, `Service` partial | The key file and its static reader, the state file, pairing codes, when a run is due, one sync run through an injected transport, the status sentence. |
| `src\CoreQr.cs` | core | `Qr.Encode(string)`: the matrix as `bool[,]`. |
| `src\Phone.cs` | app | `PhoneLink`: the one place that talks HTTP for this feature, beside `Update.cs`. |
| `src\DialogsPhone.cs` | app | `PhoneDialog` and its `QrView` control. |
| `tests\TestsPhone.cs` | core tests | A `T` partial with the tests of steps 1, 2, 3 and 5; `Run(...)` each in `Main`. |
| `tests\TestsPhoneData.cs` | core tests and the tool | A static class of its own (`PhoneData`, not a `T` partial, and using none of `T`'s helpers): the made-up history and the fixture writer. It is in `tests.exe` through the `Tests*.cs` pattern and in the `phone` tool through its compile line. |
| `tools\phone.cs` | dev tool, core only | Writes `phone/fixtures/` (steps 2 and 5). |

- **No new `Win` file.** Windows' per-user protection (`CryptProtectData` and `CryptUnprotectData` in `crypt32.dll`)
  goes into `src\WinPlatform.cs`, which already holds everything that talks to Windows and is what `Setup.cs` calls:
  two statics, `WinPlatform.Protect(byte[])` and `WinPlatform.Unprotect(byte[])` (step 4). `ProtectedData` is no way
  round it: it lives in `System.Security.dll`, which the build does not reference.
- **Every new `src` file gets its line in the same commit as the file**, from step 1 on: its bare back-ticked name in
  `docs/MAP.md` (`docs/UI.md` for `DialogsPhone.cs`). `TestDocs` (`tests\TestsGame.cs`) fails otherwise, on Mono too.
  It reads `CLAUDE.md` and the files directly in `docs\`, not `docs\phone\`. It would take a star pattern as well:
  don't use one.
- Core files are picked up by the build scripts by their `Core` name; check `build.bat`, `build-roslyn.bat`,
  `test.bat` and `build.sh` once anyway. No new assembly reference: everything used is in `mscorlib`, `System` and
  `System.Core` (`HMACSHA256`, `Aes`, `RNGCryptoServiceProvider`, `GZipStream`, `HttpWebRequest`).
- Tests and tools see only what `core.dll` makes public (there is no `InternalsVisibleTo`): what `TestsPhoneData.cs`
  calls has to be public.

## Step 0. Room for it

- **This folder is on `main`.** It was written on a session's branch; the user merges it, or asks a session to open a
  pull request. If you started from `main` and are reading this there, it is done.
- **`.github/workflows/tests.yml`**: `on.push.branches` is `[main]` today. Add `claude/**` beside `main`, unless
  `PLAN-COMPANION.md`'s step 0 already did: without it a cloud session's pushes get no run at all. If the push is
  refused because it changes a workflow file, leave that file out and ask the user to make the change.
- **`phone/` at the repository's top** (beside `source/` and `site/`) is shared with the other half, which keeps the
  page and the relay there. This plan writes only `phone/fixtures/`. Nothing of either half appears under `site\`
  before the page goes live (`PLAN-COMPANION.md`, step 7).
- Run the core tests once before the first change, to see the two failures that are not yours.

## Step 1. The envelope (`CorePhoneCrypto.cs`)

- Move the reference class in as it is (`Derive`, `AppId`, `Seal`, `Open`, `Gzip`, `Gunzip`, `MaxPlain`, `B64Url`,
  `FromB64Url`, `Hex`, `FromHex`). K, W and every pairing code come from `RNGCryptoServiceProvider`, and so does a
  new IV for every `Seal`.
- Tests (`tests\TestsPhone.cs`): every entry of `docs/phone/reference/vectors.json` (find the repo's top as `TestDocs`
  does; skip when the file isn't there):
  - the derived keys, the id and the `app` key; each id in `appIds`;
  - `seal` byte for byte; `open` and `openFromBrowser` to the exact JSON and hash; all three `refuse` cases;
  - `pair`: the code gives its own keys and id; it opens its blob under the name `pair` to `pair.json`, whose `k` is
    `key`; the link key does **not** open that blob; `pair.link` ends in `#p=` and the code and is 70 characters long;
  - the RFC 5869 case (`hkdf`);
  - `Gunzip` gives null for a body that unpacks to one byte more than `MaxPlain`, and the bytes for exactly `MaxPlain`.

  Read the vectors with a few `IndexOf` calls or a tiny reader in the test: there is no JSON parser in the app and
  none is needed in it.

## Step 2. The feed (`CorePhoneFeed.cs`)

Build exactly what PROTOCOL section 3 lists. Three things come first, because the feed and its fixtures stand on them.

### First: the display rules move into core (`CoreGlance.cs`)

The other half ports the PC's display rules and tests its port against the PC's own answers (`expected.json`, below).
The tool that writes those answers references only `core.dll`, and these rules live in window files today. Move them,
**unchanged**, into `public static class Glance` as pure statics over core types (the window file `Glance.cs` holds
`GlanceForm`, `GlancePanel` and `GlanceRow`, so the name is free). Names are suggestions:

| Rule | Today in | In `Glance` |
|---|---|---|
| The chip's sentence and its tone | `MainForm.ChipFor` (`MainFormRender.cs`), a pure static already | `Chip(Comparison c, Summary cats, out int tone)`. `ChipFor` stays as a one-line forward: the quick glance and the window tests call it. |
| The state line: "Tracking · " and the name cut at 28, "Paused · you're away", the pause sentence, "Not tracking · ignored app", "Waiting for a window" | the `switch` in `GlanceForm.Fill` (`Glance.cs`) | `StateLine(Status st, string pausedText)`; the caller passes `_tracker.PausedText(now)`. |
| The top apps: not ignored, 30 s or more, the first five, the rest counted | the loop in `GlanceForm.Fill`, with `GlanceForm.TopApps` | `TopApps(List<AppTotal> apps, out int more)`; the constant moves with it. |
| "+1 more app" / "+n more apps" | `GlancePanel`'s paint (`Glance.cs`) | `MoreText(int more)` |
| The streak line: "No streak yet" / "57-day streak" | `GlancePanel.PaintGame` (`Glance.cs`) | `StreakLine(GameState s)` |
| The quests' countdown: "New quests in 11h 55m" | `GamePaint.QuestsLeft` (`GameUi.cs`) | `QuestsLeft(GameState s)`; `GamePaint.QuestsLeft` forwards. |
| An app row's change text ("" for a new app, "–" under a minute apart, else "▲ 40m" / "▼ 25m"), and what a new app is (under 1 s before, 60 s or more now) | `AppList.Text3` (`AppList.cs`) over the window's `AppRow`; `row.IsNew` where `MainForm` fills its list (`MainFormRender.cs`) | `IsNew(double now, double before)` and `ChangeText(double change, bool isNew)`; both places call them. |
| The busiest bucket (the first of the biggest; none on an empty period) and a day's four tiles: "Busiest hour", "Most used", "First – last", and the fourth, "PC on" from 60 s, else the number of apps | inside `MainForm.RenderHero` (`MainFormRender.cs`), between the tiles' clicks and tips | `Busiest(Summary d)` and `DayTiles(Summary d, DayLength dl, bool byCategory)`, which gives the labels and values; `RenderHero` takes its texts from them and keeps its clicks and tips. |

- **This is the one touch of window code a cloud session may make**: the logic moves to the letter, each window file
  keeps a call to it, and nothing else in a window file changes. Do the rows in this order; the last is the only one
  that is more than a one-line forward, so take the most care there.
- GitHub's run compiles it on Windows. The first PC session after it runs `.\test.bat`: **the pictures must come out
  unchanged**, with no `look accept`. A changed picture means the move was not faithful: fix the move.
- Not moved, and not in the feed in v1: a focus session replaces the state line on the PC (`focus.LeftText` in
  `GlanceForm.Fill`); the phone shows the state underneath it.
- When the other half reports a rule it could only test by hand (its step 2), add the case to `expected.json`, moving
  the rule into `Glance` the same way first if a window file holds it.

### Second: rows as the files hold them (`Store.cs`)

PROTOCOL wants the same day to give the same bytes before and after a restart. In memory a row is a raw `double`;
`usage-*.tsv` holds one line per day, hour, app, title and rule category, written with `"0.###"` (`StoreFiles.cs`).
`UsageStore.Rows` adds a day's title rows up as raw doubles, and hands back sums the window cached. So add one read to
the store (suggested: `StoredRows(start, end)`): like `Rows(start, end, false)`, but every stored value goes through
the file's format and back (`double.Parse(v.ToString("0.###", Fmt.Inv), Fmt.Inv)`) **before** the titles are added up,
and it neither reads nor fills the merged cache. The feed takes its rows from nowhere else. The same for a day's two
other values: a stat as `stats-*.tsv` holds it (`"0.###"`), a segment's start and end as `sessions-*.tsv` holds them
(`"0.#"`).

### Third: two things the feed needs from outside

- `Service.PhoneOffsetMinutes`, a `Func<DateTime, int>` beside `Clock` (`CoreQuests.cs`): the PC's offset from UTC at a
  moment, by default from `TimeZoneInfo.Local`. `at`, `off` and `until` use it. The tool and the tests set it to 60.
- The title of the player card. `GetPlayerCard` (`CoreGame.cs`) builds it as
  `Game.Rank(g.Level) + " " + (Game.TitleWord(GetLook(g).Title) ?? HabitTitle(the last 30 days))`, and its
  `HabitTitle` reads `_store.Rows(start, end)`, which keeps what it reads. Move those lines into one small `Service`
  method that `GetPlayerCard` and the feed both call, and give `HabitTitle` a `keep` parameter that it hands to
  `Rows`: `GetPlayerCard` passes true, as today, the feed false.

### What is read from where

All of these exist unless the lines above add them. Background work must not keep the whole history around
(`docs/UI.md`): the reads marked * keep nothing.

| Part | From |
|---|---|
| rows of a day or month | the stored-rows read above *, after `_tracker.Commit()`: one row per hour, app and rule category (`UsageRow.Cat`) |
| websites | `_store.StatsByDay(start, end, StatKeys.Prefix(StatKeys.Site))` *: keys are `site`, exe, name (`CoreStatKeys.cs`), as `Details` in `CoreFeatures.cs` splits them |
| PC on, first and last | `_store.StatSums(day, day, StatKeys.On)` and `_store.Segments(day)`: what `GetDayLength` (`CoreFeatures.cs`) reads, without its keeping `Rows` call. Segments count from the calendar midnight of the day, as `fl` does |
| `state`, `now`, `until` | `_tracker.State`, `_tracker.Current` (the exe only, **never the title**), `_tracker.PausedUntil`. Not `GetStatus()`: it carries the title |
| `limits` | `GetLimitStatuses(today)`, only those with `Today` set (it keeps today's rows, as the tray's `GetStatus()` does every 30 seconds anyway) |
| `game` | `GetGame()` only (`CoreGameRun.cs`); `Game.RecentBadges` (`CoreGameNews.cs`); the title method above. Never `NewGameEvents`, `GetPlayerCard` or any `Mark*`: they write, or load everything |
| `names` | `_store.SecondsByApp()` *, `_store.GetApps()`, `CategoryOf`, `AllCategories()`, `Launchers`, `AppInfo.Ignored` |
| `app`, `dayStart`, `today`, `first` | `Release.Version`, `DayStartHour`, `Tracker.LogicalDay(now, DayStartHour)`, `_store.FirstDay()` |

### Rules that are easy to get wrong

- **Same data, same bytes** (PROTOCOL, "Rules for the writer"): no whitespace, the listed key order, a key that does
  not apply left out, `Fmt.Inv`, `"0.###"` for every number of seconds. Sort with `string.CompareOrdinal`, never by
  culture, and add rows up in that sorted order, so a sum never depends on the order a dictionary gave. Only `first`
  and `game` are ever `null`.
- **No rounding in the writer** but `"0.###"`. No day total is sent: the phone adds the rows up.
- **Apps go by id**: `PhoneCrypto.AppId(keys, exe)` with the keys of K. The stored key and the exe's name are in no
  blob: not in `apps`, not in `names`, not in a limit, not in `game.top`. Should two keys give one id, the first key
  in ordinal order names it and their rows are added up. A blob's `apps` table is every id the blob uses: in its
  rows, in its `s` rows, and for `head` the app in front.
- **One helper names an app** wherever a name goes out (`names`, an `app` limit, `game.top`): `AppInfo.DisplayName`,
  except when that name is only the folder directly under `\Users\` in `AppInfo.Path`. Then it is the exe's stem in
  title case: `Fmt.TitleCase(Fmt.Stem(AppNames.FileOf(key)))`. (`AppNames.KeyFor` puts that folder in front of a
  generic `game.exe` that lies loose in a user's folder.)
- **One public static decides a website's name**: sent as stored when `Sites.KnownName(name) != null` or when the name
  is an address by PROTOCOL's rule (labels of letters, digits and `-`, at least one dot, not ending in one of the
  listed file endings, any case). Every other name was guessed from a tab's title or is a file's name: its seconds
  are added to that browser's `Extract.OtherSites` row. A `site` limit whose name does not pass is left out of
  `limits`.
- A row's category is not resolved here: send the rule category's index into `cats`, or -1 (PROTOCOL, `names`).
- **`limits`**: `kind` and `name` come from the limit's key (`Categories.IsKey` and `Categories.NameOf`, `SiteKey.Is`
  and `SiteKey.NameOf`, else the app's name by the helper above), not from `LimitStatus.Name`, which carries a
  "(category)" tail. `GetLimitStatuses` sorts by the PC's language: sort again by `kind`, then `name`, ordinally.
- **`game`**: everything but `title` from the `GameState` that `GetGame()` returns.
  - `left` is `QuestSecondsLeft`, or -1 when that is negative.
  - The typing quest (`Quest.Id` is `keys`) goes without its numbers, exactly as PROTOCOL writes it.
  - `recent`: take the `Badge.Input` badges and those of a family flagged `Spicy` (`Game.Families`, by `Badge.Family`)
    out of the list first, then `Game.RecentBadges(list, 8)`. `art` is `Badge.Family`, not `Badge.Art`.
  - `next` from `NextReward`, left out past the last reward. `seconds` and `top` from `AppTotals`.
  - `Game.Num`, `Game.ClockText` and `Tracker.PausedText` read the thread's culture. Build `game` with the thread's
    culture set to the invariant one (set before `GetGame()`, put back in a `finally`).
  - The first `GetGame()` after a start waits for the replay: fine on the worker, never on the UI thread. On any
    exception from the game, write `"game":null` and go on.
- The JSON writer escapes `"`, `\`, and everything under U+0020 as `\u00XX`, and nothing else; app and site names are
  user data. Make it a small public class, so that `TestsPhoneData.cs` writes `expected.json` with the same one.
- Measure when the writer exists: PROTOCOL's sizes were taken with one decimal. A heavy month must stay far under the
  relay's 64 KB a blob.

### The fixtures (`tools\phone.cs`, `tests\TestsPhoneData.cs`)

The made-up history and the fixture writer live in one file, `tests\TestsPhoneData.cs`, so that the tool and the core
test cannot drift apart. From that history it gives every fixture file as a name and its text; the tool writes them
to disk, the test compares them with what is committed.

- **Scripts.** `test.bat`: one line beside `counts`, so the tool cannot stop compiling:
  `"%CSC%" /nologo /warnaserror+ /out:build\phone.exe /r:build\core.dll /r:System.Core.dll tools\phone.cs tests\TestsPhoneData.cs || goto :fail`.
  `tools.bat`: a usage line at the top, `if /i "%TOOL%"=="phone" goto :core` beside the other core tools, and in
  `:core` a way to add this tool's second file to the compile line (a variable that is empty for the others). Both
  are CRLF files: keep that.
- **Where it writes.** `tools.bat` gives every tool `tools\out\<tool>` as its first argument; the `phone` tool writes
  there unless a second argument names another folder. The committed fixtures are `phone/fixtures/` at the
  repository's top: `.\tools\tools.bat phone ..\phone\fixtures` on the PC, or from `source/` under Mono
  `mono build/phone.exe tools/out/phone ../phone/fixtures`. Files are UTF-8 without a BOM, with LF.
- **What it writes.** The plain JSON of every blob (`head.json`, `names.json`, one `m-YYYY-MM.json` per month),
  `expected.json`, and three QR fixtures (step 5). **No sealed blob is committed**: gzip's bytes differ between Mono,
  .NET Framework and a browser. App ids are made with the vectors' key (`key` in `reference/vectors.json`).
- **Fixed surroundings.** The clock is Wednesday 23 December 2026, 16:05:11 on the PC, `PhoneOffsetMinutes` gives 60,
  the day starts at 4: so `at` is 1798038311, as in PROTOCOL's `head`. The tool and the test run under the invariant
  culture.
- **Everything is taken from a store that was saved and loaded again**: fill a store in a temporary folder, save it,
  load it, then ask. So the PC's answers and the feed stand on the same three-decimal rows.
- **The tool calls the PC's code for every answer and never restates a rule.** If an answer has no core code to call,
  move the rule first (above).

The made-up history must hold:
- seconds with more than three decimals in memory, and several titles of one app in one hour;
- a first day more than 92 days back that is not a Monday (20 August 2026, a Thursday), so all time has weekly bars
  and a first week cut short; one calendar month with no data at all; hours after midnight that belong to the day
  before;
- an app set to "not tracked" that has time, a launcher, a game by its app's category and a rule-made game (a title
  rule that puts a browser's rows in Games), one category of the user's own, one rule category;
- today: six apps over 30 s and one under, `on` seconds and a timeline; one past day with `on` under 60 s, and one
  with rows but no timeline;
- an app that is new in the last 7 days; periods that between them give a chip with a tone, a chip whose weighed
  change stays under five minutes, "About the same as …", and none;
- websites: a well-known one in two browsers, an address, and a browser's own "Other sites";
- limits: one of each kind that holds today, one of them reached, and one that does not hold today;
- the game: a streak, quests with one done, and earned badges of more than eight families;
- **nothing that the feed changes on the way out** (a name guessed from a title, a file's name as a site, an app named
  after the folder under `\Users\`, the typing quest, an input badge): those belong to the tests' own stores, where
  the test checks what the feed made of them. For the fixture data the PC's answers and the feed say the same;
- no real names, nothing spicy.

### `expected.json`

The PC's own answers for the fixture data, written with the feed's JSON writer: no whitespace, keys in this order,
seconds with `"0.###"`, a text that does not exist left out. Spaced out here to be read, with one example in each
list; the values show the form, the tool writes the real ones.

```json
{ "v": 1,
  "clock": { "at": 1798038311, "off": 60, "today": "2026-12-23", "dayStart": 4 },
  "dur": [{ "s": 3660, "dur": "1h 01m", "short": "1h 1m" }],
  "hourLabel": [{ "h": 13, "long": "1 PM", "short": "1p" }],
  "clip": [{ "text": "A very long application name, version 12", "max": 28, "out": "A very long application nam…" }],
  "span": [{ "s": 7311600, "text": "2,031h" }],
  "hourOrder": [4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 0, 1, 2, 3],
  "periods": [{
    "key": "7", "start": "2026-12-17", "end": "2026-12-23",
    "total": 91230.5, "totalText": "25h 20m", "days": 7, "avg": 13032.929, "avgText": "3h 37m",
    "cmp": { "label": "vs the 7 days before", "current": 91230.5, "previous": 87330.25 },
    "chip": { "text": "▲ 1h 05m more than the 7 days before", "tone": 1 },
    "kind": "day", "bars": [["2026-12-17", 12600.25]],
    "busiest": { "key": "2026-12-19", "s": 18120.5, "text": "5h 02m" },
    "cats": [{ "name": "Work", "s": 51000.5, "text": "14h 10m" }],
    "apps": [{ "id": "e5144438b471", "name": "Code", "s": 40000.25, "text": "11h 06m", "ignored": false,
               "change": "▲ 2h 10m" }],
    "sites": [{ "name": "YouTube", "s": 5400.5, "text": "1h 30m" }],
    "games": [{ "id": "7350a6fb783e", "name": "Star Miner", "s": 7200, "text": "2h 00m" }] }],
  "glance": { "total": "2h 39m",
              "top": [{ "id": "e5144438b471", "name": "Code", "s": 5412.5, "text": "1h 30m" }],
              "more": "+1 more app" },
  "dayTiles": [{ "d": "2026-12-23",
                 "tiles": [["Busiest hour", "10 AM · 50m"], ["Most used", "Code"],
                           ["First – last", "9:10 AM – 4:05 PM"], ["PC on", "7h 31m"]] }],
  "states": [{ "state": "paused", "name": "", "at": 1797951911, "off": 60, "until": 1798081200,
               "line": "Paused until Thu 4:00 AM" }],
  "limits": [{ "kind": "cat", "name": "Games", "limit": 7200, "used": 2880, "over": false,
               "usedText": "48m", "limitText": "2h 00m" }],
  "game": { "streak": [{ "streak": 0, "todayCounts": false, "line": "No streak yet" }],
            "countdown": [{ "left": 42889, "text": "New quests in 11h 55m" }] },
  "qr": { "qr-link.txt": "https://manassiak.github.io/time-tracker/app/#p=QEFCQ0RFRkdISUpLTE1OTw",
          "qr-v1.txt": "TimeTracker" } }
```

| Part | Holds | The PC's code it calls |
|---|---|---|
| `dur` | 0, 0.4, 0.5, 44.5, 59.5, 60, 3599.5, 3600, 3660, 86400, 7311600 | `Fmt.Dur`, `Fmt.DurShort` |
| `hourLabel` | every hour 0 to 23, both forms | `Fmt.HourLabel(h, false)` and `(h, true)` |
| `clip` | a name of 28 characters, one of 29 and a long one, at 28 and at 24 | `Fmt.Clip` |
| `span` | 59, 3600, 35999, 36000, 7311600 | `Game.Span` |
| `hourOrder` | the keys of today's 24 buckets | `GetSummary(today, today).Buckets` |
| `periods` | one for each of `Period.All` (`today`, `7`, `30`, `all`): start and end (`Period.Start`, `Period.End`; all time starts at the first day), the total, the days counted and the daily average; `cmp` and `chip`, each left out when there is none; `kind` and every bar; the busiest bar, left out on an empty period; categories, apps, websites and games, biggest first. An app's `change` is left out when nothing is compared, and is "" for a new app | `GetSummary(start, end)` and `(start, end, true)`, `GetComparison`, `Glance.Chip`, `Glance.Busiest`, `Glance.IsNew`, `Glance.ChangeText`, `GetSites`, `GetGameTimes`; ids by `PhoneCrypto.AppId` |
| `glance` | today's total as text, the top apps, and the "more" text (left out when nothing is left over) | `Glance.TopApps`, `Glance.MoreText` |
| `dayTiles` | today, the day whose `on` is under 60 s (its fourth tile is the number of apps) and the day without a timeline (no "First – last") | `Glance.DayTiles`, `GetDayLength` |
| `states` | every state; "Tracking · " with a name over 28 characters; "Paused"; "Paused until 3:40 PM"; "Paused until tomorrow, 4:00 AM"; "Paused until Thu 4:00 AM". Each case carries the `at`, `off` and `until` it was made with | `Glance.StateLine`, with `Tracker.PauseFor` and `Tracker.PausedText` at several moments |
| `limits` | today's limits in the feed's order, with both durations as text | `GetLimitStatuses`, `Fmt.Dur` |
| `game` | the streak line for no streak, a streak, and a first day that counts (0 with `todayCounts`); the countdown for 42889, 59, 0 and -1 (no text) | `Glance.StreakLine`, `Glance.QuestsLeft` |
| `qr` | each QR fixture's file name and the text it holds (step 5) | |

### Tests

- The made-up history gives exactly the committed plain JSON, `expected.json` and QR fixtures, **byte for byte**, and
  `phone/fixtures/` holds no other file (skipped while that folder isn't there). Sealing is checked by its way back:
  `Gzip`, `Seal`, `Open`, `Gunzip` give the same JSON for every blob, and each blob's hash is the one `head` names.
- Same bytes: built twice; built from the store **before** it is saved (raw values in memory) and after it is
  loaded again. Compare `names`, every month and `head`'s `day`; a limit's `used` and the game's numbers are the PC's
  live ones and may differ in the last digit.
- Built under another culture (one with other separators, `de-DE` for example): the same bytes.
- Nothing forbidden in any blob. Seed a store with all of it first: titles, paths, `doc` and `prj` names, input
  counts, a site name guessed from a title, a file's name as a site in lower and upper case (`x.pdf`, `X.PDF`,
  `notes.txt`), an app under `\Users\<name>\` with a generic exe, the typing quest with its count, an earned input
  badge. Then: none of those strings, no exe's file name and no number of the typing quest is in any blob; the
  guessed and file names' seconds are in "Other sites" and the day's website seconds add up to what was stored; the
  typing quest reads as PROTOCOL writes it.
- With spicy data and the setting off, and again with it on, no blob contains a spicy family's id or name.
- Apps set to "not tracked" are flagged, not dropped; a private window shows as the browser only; hours after
  midnight land on the right logical day; an empty store gives a valid `head` with `"first":null`.
- `title` equals `GetPlayerCard(g).Title`, and building it leaves nothing in the store's merged cache.

## Step 3. The link, the state and one sync run (`CorePhone.cs`)

### Two files in the data folder

Both are plain text through `UsageStore.WriteAtomic`, one `name=value` a line, and both have endings that
`UsageStore.IsDataFile` (`StoreBackups.cs`) does not take: no backup, extra copy or restore ever carries them (a
restore must not bring a revoked link back, and two PCs must never write one feed).

`phone.key`: the feature is on when this file is there and opens.

```
v=1
key=<K, protected, as base64url>
token=<W, protected, as base64url>
made=<Unix seconds>
```

- "Protected" is Windows' per-user protection, handed to `Service` as two `Func<byte[], byte[]>`
  (`PhoneProtect`, `PhoneUnprotect`): `Program` passes the `WinPlatform` pair, tests and Mono pass plain ones. While
  they are not set, the feature is unavailable.
- **A `phone.key` that cannot be opened on this PC and account** (the function refuses, a line is missing, `v` is not
  1) counts as off and is left alone: nothing is sent for it and nothing is deleted. "Set up" writes a new one over it.
- **There is no `settings.ini` row**: a restored or copied settings file cannot switch uploading on.
- Reading it is a public static that needs no store (`Service.ReadPhoneKey(dir, unprotect, out k, out w)`, say):
  `Service` uses it, and so does the uninstaller, which has no `Service` (step 8). The feed's id is
  `PhoneCrypto.Hex(PhoneCrypto.Derive(k).Id)`.

`phone.state`: what is on the relay. Losing it costs one full pass over the months, nothing else.

```
v=1
made=<the made= of the phone.key these lines belong to>
sent=<Unix seconds of the last head the relay confirmed>
head=<the hash of that head in its comparison form (below)>
today=<the today that head carried, yyyy-MM-dd>
all=<Unix seconds at which the first pass over all months was done>
names=<hash>
m-2026-11=<hash>
problem=<HTTP status, or 0 for no answer> <Unix seconds>
drop=<id, 32 hex digits> <that feed's W, protected, as base64url> <Unix seconds it was switched off>
```

- One `m-` line for every month blob on the relay; any number of `drop=` lines; a line that does not apply is not
  there (`all=` until the first pass is done, `problem=` after a success).
- When `made=` is not the one in `phone.key`, every line but the `drop=` lines is ignored.
- Hashes are PROTOCOL's: the first 8 hex digits of SHA-256 over the JSON.

Also:
- Never write K, W, a pairing code, an id, a link or a payload to `tracker.log`, an exception's text or a test's
  output. A blob's name and an HTTP status may be logged.
- Read-only data (`UsageStore.ReadOnly`): the feature shows as unavailable and does nothing.
- `Service.PhoneMaySend` is false until `Program` sets it (step 4). While it is false nothing is due and nothing is
  sent: tests, tools and `--data` runs are offline by construction.

### `Service` API

Names are suggestions; all take `now` or use `Clock()`, so tests set the time.

- `PhonePair()`: makes K and W, writes `phone.key`, starts an empty state, asks for a run at once. No network.
- `PhoneUnpair()` ("Turn off…"): moves the id and W to a `drop=` line, deletes `phone.key`, forgets what was sent and
  any code. No network.
- `PhoneDisconnect()` ("Disconnect phones…"): both in one step under the gate: the old feed goes to a `drop=` line, a
  new K and W are written, the state starts empty. Every phone has to scan a new code.
- `PhoneNewCode()` ("Show code"): makes a fresh pairing code P (16 random bytes) every time, seals
  `{"v":1,"k":"<K as base64url>"}` like any blob (gzip, then `Seal`) under the keys of `PhoneCrypto.Derive(P)` with
  the name `pair`, and keeps P and the sealed blob **in memory only**, as a code that waits. A code that waited or
  was shown before is forgotten.
- `PhoneCode`: what the page polls: `{ State: none | waiting | ready | failed, Link, Text }`. `Link` is the pairing
  link (`https://manassiak.github.io/time-tracker/app/#p=` and P as base64url, 70 characters) once the relay has the
  blob; `Text` says why it failed ("No connection: a code needs the internet for a moment.").
- `PhoneForgetCode()` ("Hide code", two minutes on screen, the page closing): forgets P and the blob. The relay's
  copy runs out by itself after ten minutes; there is nothing to withdraw.
- `PhoneStatus(now)`: `{ State: off | on | problem | unavailable, Text }`, the sentence made here, for the page.
- `PhoneDue(now)`: cheap, no store pass (it runs on the UI thread every 30 seconds). The times are below.
- `PhoneSync(now, send)`: one run, called on a worker. `send` is the transport, `Func<PhoneRequest, PhoneReply>`.
  - `PhoneRequest`: `Method`, `Path` (from `/v1/` on), `Token` (W, or null), `Body`.
  - `PhoneReply`: `Status` (0 = no answer at all), `Body`, `RetryAfter` (seconds, 0 without the header), `FromRelay`
    (the answer carries the relay's headers; one that doesn't is treated as no answer: PROTOCOL section 4).

### The gate

One gate (a private object, as `_shareGate` in `CoreShare.cs`) guards the key in memory, both files, the waiting code
and the due and status fields. **It is never held across `send`.**

- `PhoneSync` refuses to start while another run is going (a flag under the gate).
- A run takes a snapshot under the gate (K, W, the state) and works on it without the gate. After each confirmed
  request it takes the gate again and, **only if `phone.key` is still the one it started with**, merges that one
  result into the current state and writes `phone.state`. If the key has changed, the run ends there.
- Only `PhoneUnpair` and `PhoneDisconnect` add `drop=` lines. Only a confirmed delete, or 30 days, removes one, and
  that is merged whatever the key is now.

### One run, in order

1. **A waiting pairing code**: `POST /v1/p/{id of P}` with the sealed blob, no token. `201`: the code is `ready`.
   `409`: make another P and post once more. Anything else: the code is `failed` and forgotten.
2. **Waiting `drop=` lines**: `DELETE /v1/f/{id}` with that feed's token. Forget the line after `204` or `404`, or
   when it is 30 days old.
3. Not on, or stopped by a `401` (the table below): stop here.
4. Only a code or a `drop=` line brought this run, and no upload is due yet: stop here.
5. **Months**: build those to check (below), 12 at most. `PUT /v1/f/{id}/m-YYYY-MM` for each whose hash is not the
   one in the state. `DELETE /v1/f/{id}/m-YYYY-MM` for each that is in the state and now has no day before today.
6. **`names`**: build it every run; PUT when its hash differs.
7. **`head`**, with `names` and `months` as the state now holds them, so it never names a hash that isn't on the
   relay; `more` is true while there is no `all=` line. PUT it unless it is the same as the last one and that one is
   under 30 minutes old.

Any failed request ends the run; what was confirmed stays confirmed. PUT and DELETE carry W as the token; every body
is `Seal` of `Gzip` of the JSON under the blob's name, with a new IV.

**"The same" `head`.** `day.on` grows with every tick of the tracker, and `at` and `game.left` move with the clock,
so a `head` would differ every time. Its comparison form is the `head` with those three written as 0: when that
form's hash is the one in `head=`, nothing happened, and the `head` goes up only as the heartbeat, 30 minutes after
`sent=`.

**Which months to check.** The store has no version per day, so: hash what you build and compare.
- (a) Every run: every month from the month of `today=` through the month of yesterday. Normally that is yesterday's
  month alone, which makes the roll-over and late writes right by construction; after a sleep across a month's end it
  is two. These go first and are not counted against the 12.
- (b) Once after every start, after pairing, after a `201` for a feed thought to be there and when the state file was
  lost: **all months**, which is every month from `_store.FirstDay()`'s to yesterday's **and** every `m-` name in
  `phone.state` (so a month that lost its days, or everything after `ClearAll`, is still found and deleted). Newest
  first, 12 a run, beginning with the run after the first one, so the first run sends `names` and `head` and the
  phone has today at once. When the list is done for the first time, write `all=`.
- (c) When `_store.EarliestChangeSince(epochAtLastCheck)` (`Store.cs`) is not null: `""` means all months as in (b), a
  day means the months from that day's on. Take `_store.Epoch` **before** building and remember it, in memory, only
  when the run succeeded. (`SetCustomName` bumps nothing: that is why `names` is built every run.)

**When a run is due** (`PhoneDue`; `Chores` asks every 30 seconds, so every time is rounded up to that):
- at once: after a start, after `PhonePair`, `PhoneUnpair` and `PhoneDisconnect`, and while a code waits;
- 5 minutes after the last run: the routine run;
- 60 seconds after the last run when `_tracker.State` is no longer the `state` of the last `head` sent. Another app
  in front (`now`) is no reason: it waits for the routine run;
- 30 seconds after the last run while `more` is true;
- after a failed run: 2 minutes, then every 10; or what the table says when that is later;
- when the relay's last answer said `"every"` over 300 (read it from the body with `IndexOf`): each of these waits
  times `every / 300`;
- never while `PhoneMaySend` is false, the data is read-only, or a `401` stopped this key (a waiting `drop=` line or
  code still gets its run).

**What each answer does** (PROTOCOL section 4). The sentences are suggestions; show them to the user with the page.

| Answer | The run | The next run | `PhoneStatus` |
|---|---|---|---|
| `200` to a PUT | confirmed: the hash goes into the state; `every` is read | as planned | on: "Last sent 2 minutes ago."; while `more`: "Sending older months…" |
| `201` to a PUT, the state holding nothing of this feed | the same: this PUT made the feed | as planned | on |
| `201` to a PUT, the state holding blobs of this feed | the relay lost the feed: forget every hash and `all=`, keep this blob's; the run ends | 30 seconds: everything goes up again | on, `more` true again |
| `204` to a DELETE, or `404` | done: the month's line or the `drop=` line goes | as planned | |
| no answer, a time-out, an answer without the relay's headers | ends | 2 minutes, then every 10 | problem: "Couldn't reach the relay since 3:40 PM. Trying again." |
| `400` | ends; `Log.Error` with the status and the blob's name: a bug | as after a failure | problem: "The relay refused an upload." |
| `401` | ends, and this key uploads nothing more; `problem=401` keeps that over a restart | none until the key changes | problem: "The relay no longer accepts this PC's link. Choose Disconnect phones… to start again." |
| `403` | ends | in 6 hours | problem: "The relay isn't taking new PCs right now." |
| `409` to a code's POST | a new P, posted once more | | (the page still says "Getting a code ready…") |
| `413` | that blob is left until its hash changes; the run goes on with the rest | as planned | problem: "One part of your history is too big for the relay and was left out." |
| `429`, `503` | ends | after `RetryAfter`, at least 10 minutes | problem: "The relay is taking a break. Next try at 2:10 AM." |

A success takes the `problem=` line away. A code's POST that fails for any reason but `409` makes the code `failed`
with its sentence, and the user chooses "Show code" again.

### Tests

With a fake relay (a dictionary behind `send`), a fake clock, plain protect functions and `PhoneMaySend` true:

- pair -> the first run sends `names` and `head` with `more` true; the next runs, 30 seconds apart, the months,
  newest first, 12 a run; then `all=` is written and `more` is false;
- nothing changed, with `on` seconds added between two runs -> no request until the last `head` is 30 minutes old,
  then one `head`;
- `state` changes -> a run after 60 seconds, not sooner; another app in front -> not before the routine run;
- edit a past day (`SetDayTotal`, `DeleteUsage`) -> exactly that month and `head`; rename an app -> only `names` and
  `head`;
- the day rolls over -> yesterday's month goes up before `head`, with yesterday in it;
- the clock jumps from the 31st to the 2nd without a restart -> the old month goes up with the 31st in it;
- a whole month deleted -> a DELETE for its blob, and it is gone from `head.months`; `ClearAll` -> every month
  deleted, and a valid `head` with `"first":null`;
- a failing relay -> 2 minutes, then every 10, state `problem`, nothing lost; the first success clears it;
- every row of the table above, one by one, `RetryAfter` under and over 10 minutes included; `"every":600` -> every
  wait doubled;
- unpair -> a `drop=` line, deleted on the next run; with the relay down it stays and is tried again; after 30 days
  it is given up;
- unpair during a run (the fake `send` calls `PhoneUnpair`) -> no PUT after it, and the `drop=` line is still there
  when the run is over;
- a new key during a run (the fake `send` calls `PhoneDisconnect`) -> nothing of the old run reaches the new state;
  the next runs upload every month to the new feed and delete the old one;
- a new code -> the next run POSTs it first, under P's id; the blob opens with P under the name `pair` and holds K; K
  does not open it; `409` -> another P; a failed POST -> `failed`; after `PhoneForgetCode` nothing is left; neither
  file ever holds P;
- a backup made while paired contains neither file, and `RestoreBackup` leaves both alone;
- a `phone.key` that the unprotect function refuses -> off, no request, the file untouched; read-only data ->
  unavailable, nothing written; `PhoneMaySend` false -> nothing due and nothing sent, a waiting `drop=` included;
- after every run, the failed ones too: every blob the fake relay holds opens with K under its own name and matches
  PROTOCOL, and `head` names exactly the hashes of what the relay holds;
- `tracker.log` holds no K, W, P or id after all of the above.

## Step 4. Going online (`Phone.cs`, `Program.cs`, `WinPlatform.cs`)

- **`PhoneLink.Relay`** is a `public static string`, empty in the source until the relay is live (step 9). Not a
  `const`: comparing a constant with `""` is a warning, and warnings fail the build; test it with `.Length`. Tests and
  tools set it to a made-up address (`https://relay.invalid`).
- **The sender** takes the relay's address as a parameter: a method `PhoneLink.Http(string relay, PhoneRequest q)`,
  and a `public static Func<string, PhoneRequest, PhoneReply> Send` that holds it and that tests replace. Everything
  calls `Send`.
- `HttpWebRequest` as `Updater.Request` in `Update.cs` sets it up (the TLS 1.2 flag, `Timeout = 15000`,
  `ReadWriteTimeout = 30000`), plus:
  - `UserAgent = "TimeTracker/" + Release.Version`: Cloudflare turns requests without one away (PROTOCOL section 4).
    Leave `Updater.Request`'s own as it is;
  - `Method`; `ContentType = "application/octet-stream"` with a body; `Authorization: Bearer <W as base64url>` when
    the request has a token;
  - `ServicePoint.Expect100Continue = false`, and `AllowAutoRedirect = false`: the token goes nowhere but the relay.
- A `WebException` with a response is an answer: its status, its `Retry-After` as seconds, and `FromRelay` when it
  carries `Access-Control-Allow-Origin: https://manassiak.github.io`, as every answer of the relay does. Without a
  response it is `Status` 0. The sender never throws for the network.
- **`WinPlatform.Protect` and `Unprotect`**: P/Invoke of `CryptProtectData` and `CryptUnprotectData` with
  `CRYPTPROTECT_UI_FORBIDDEN`, for the current user (not the machine), the output freed with `LocalFree`.
  `Unprotect` gives null when Windows refuses. Test both in `TestWin32`: there and back, and null for other bytes.
- **`Program`**: hand the two functions to `Service`, and set `svc.PhoneMaySend` to "this is not a `--data` run and
  `PhoneLink.Relay.Length > 0`". The switch that keeps a `--data` run offline is `_checkUpdates = preview == null`:
  rename it to what it now means (`_online`), or add a twin. In `Chores()`, beside the update check:

  ```csharp
  if (_online && _svc.PhoneDue(now)) PhoneRun(now);
  ```
  ```csharp
  static void PhoneRun(DateTime now)
  {
      if (System.Threading.Interlocked.CompareExchange(ref _phoneRunning, 1, 0) != 0) return;
      System.Threading.ThreadPool.QueueUserWorkItem(delegate
      {
          try { _svc.PhoneSync(now, q => PhoneLink.Send(PhoneLink.Relay, q)); }
          catch (Exception ex) { Log.Info("phone: " + ex.Message); }   // offline is normal; never a key, a code or a link
          finally { System.Threading.Interlocked.Exchange(ref _phoneRunning, 0); }
      });
  }
  ```

  Failures go to `Log.Info`, not `Log.Error`: `UiTestsStart` fails on any "ERROR" line, and offline is not one.
- **`Program.PhoneNow`**, a `public static Action`: the page calls it to have a run at once (after "Set up", "Show
  code", "Disconnect phones…" and "Turn off…"). `Program` sets it to `PhoneRun(DateTime.Now)` when `_online`; the
  tests set it to one that runs `PhoneSync` inline against their fake relay. If a run is going already, the next
  `Chores` picks the work up within 30 seconds.
- Nothing in `Quit`, `SessionEnding` or suspend: no network there. The phone shows the age instead.
- **`tools\update.cs`** builds the real `Program.Main` under other names, and `update <last tag>` applies the same
  swaps to a tag that has no `Phone.cs`. So the swap for the relay has a minimum of 0 and a pattern that also matches
  an empty value: `Swap(text, @"(string Relay = "")[^""]*", "$1", 0);`. With a minimum of 0 a renamed field would slip
  through unseen: in the commit that fills the address in (step 9), add the relay's host to the tool's "still has a
  real name" check. Don't add a second `Interval = 15000`.

Tests:
- `UiTestsStart` passes with one more check: a `--data` run with a `phone.key` in its folder and a made-up relay
  address makes no request (`PhoneLink.Send` replaced by one that fails the test).
- A window test (`Run(...)` in `UiTests.cs`, in the "rest" part) runs the real `PhoneLink.Http` against a
  `TcpListener` on `127.0.0.1` that answers canned HTTP (no URL reservation needed): a PUT whose body and
  `Authorization` the listener saw; `200` with `{"every":300}`; `201`; `204`; `401` returned as a status, not thrown;
  `Retry-After` read; `FromRelay` true with the relay's header and false without; a closed port returned as `Status`
  0; a slow answer inside the time-outs; a `User-Agent` that starts with `TimeTracker/`. Loopback is not "online":
  this test is allowed where the others must stay offline.
- By hand, once the relay is live: see "By hand" at the end.

## Step 5. The QR code (`CoreQr.cs`)

Byte mode, error correction M, versions 1-10, all eight masks scored by the standard's penalty rules. The pairing link
is 70 characters: version 5, 37 x 37 modules. Write it from ISO/IEC 18004 or port a small permissively licensed
encoder and keep its licence notice in the file.

`tools\phone.cs` writes three fixtures into `phone/fixtures/`, each a matrix without its quiet zone as lines of `#`
(dark) and `.`, and names their texts in `expected.json`'s `qr`:

| File | Text | Size |
|---|---|---|
| `qr-link.txt` | `pair.link` of `reference/vectors.json` (70 characters) | version 5: 37 lines of 37 |
| `qr-v1.txt` | `TimeTracker` (11 characters) | version 1: 21 lines of 21 |
| `qr-v10.txt` | that link three times in a row (210 characters) | version 10: 57 lines of 57 |

The other half's tests decode all three with an independent decoder, and skip while a file is absent: that is what
proves the encoder.

Tests here: each matrix equals its committed fixture (when `phone/fixtures` is there); finder patterns, timing lines
and the dark module are where they belong; the format bits say M and the mask that was chosen; version 10 carries its
version information; a string of 214 bytes, one too long for version 10, throws.

## Step 6. The page (`DialogsPhone.cs`)

Follow the `add-dialog` skill and `docs/UI.md`. Mock-ups: `docs/phone/mockups/pc-phone-page-off.png` and `-on.png`.

- **Home: Tools > Phone**, one row in `DialogCatalog.All` after `rules`
  (`D("phone", "Tools", "Phone", f => new PhoneDialog(f))`). Not a Settings switch: `TestSettingsPage` flips every
  `Toggle` on Settings and expects it to act at once, and Settings > Data is the fullest tab (an eighth row changes
  all five `dlg-settings` pictures).
- **The row is left out of the menu while `PhoneLink.Relay` is empty**, so a release can ship before the relay is
  live and nobody sees a dead page. `DialogCatalog` has no way to do that today: `Menu = null` means "in no menu,
  ever". The smallest addition: a `Func<bool> Hidden` field on `CatalogEntry` (null for every other row), asked in
  the one loop that fills the two menus (`MainForm`'s constructor, `foreach (CatalogEntry e in DialogCatalog.All)`):
  a hidden row is skipped there and nowhere else. The row stays in `All`, so `MainForm.Open("phone")`, the page tests
  and the pictures still reach it. The menus are filled once, when the window is built: the address has to be set
  before that.
- **Tests and `tools\shots.cs` set a made-up relay address and `PhoneMaySend` before they build a window**, and
  replace `PhoneLink.Send`. So "Set up", the on state and the pictures don't depend on the real address, and the
  `menu-tools` picture changes once, now.
- **Both cards stay in both states**: "What your phone gets" and "What never leaves this PC". Their text must match
  PROTOCOL section 3's two lists. The first names: your totals by hour, app and category; the names of apps as this
  PC shows them; the names of websites it recognised; what the PC is doing right now (the app in front, away or
  paused, and when a pause ends); the first and last tracked time of each day; how long the PC was on; limits; level,
  streak, quests and newest badges. The second: window titles, documents and projects, file paths, key and mouse
  counts, the timeline.
- **The states**:

  | State | Shows | Buttons |
  |---|---|---|
  | Off | the two cards and what the feature does | "Set up" (filled) |
  | On, the code hidden | the status sentence (`BackupsDialog`'s Off / On / Problem block in `DialogsRecords.cs` is the pattern) | "Show code", "Disconnect phones…", "Turn off…" |
  | On, a code on its way | "Getting a code ready…"; when it failed, `PhoneCode.Text` (offline says so) | "Show code" again once it has failed |
  | On, the code shown | the QR code and "This code works once, for ten minutes." | "Hide code", "Copy link" |
  | Unavailable (read-only data, a `--data` copy, no relay) | the explanation | none |

- "Set up" calls `PhonePair()`. "Show code" calls `PhoneNewCode()`. "Disconnect phones…" and "Turn off…" ask first
  through `Msg.Show` with No as the default (they end in "…" for that reason; the others don't), and say what
  follows: every phone has to scan a new code; the online copy is deleted. Each of the four then calls
  `Program.PhoneNow`.
- The code hides itself after two minutes on screen (a timer of the page, disposed in `FormClosed`, as `FocusDialog`
  does) and when the page closes; hiding calls `PhoneForgetCode()`. Every "Show code" is a new code.
- `QrView`: user-painted like `Toggle` (`Controls.cs`), size from `Theme.Px`, **black on a white rounded tile in both
  themes**, four modules of quiet zone, whole device pixels per module, `SmoothingMode.None`.
- The page does no network and holds no state: it calls `Service`, and shows `PhoneStatus` and `PhoneCode` on a timer
  of its own while open. "Copy link" is a plain copy of `PhoneCode.Link` through a replaceable static
  (`PhoneDialog.Copy`), because the tests' desktop may have no clipboard. A plain copy is enough: what it carries is
  dead after one use and after ten minutes.

Tests: its place in `AllPages` (`UiTestsWindow.cs`): the row is absent from Tools with an empty `Relay` and there
with one; off -> "Set up" -> on; "Show code" -> "Getting a code ready…" -> the code (`Program.PhoneNow` running the
fake relay inline), a second "Show code" gives another link; it hides; a relay that fails gives the sentence;
"Disconnect phones…" and "Turn off…" answered inside `Boxes`, No as the default; `Copy` replaced and given the link;
unavailable with read-only data; `CheckPage` at the smallest window (about 500 px wide: the code and its text must
stack or shrink); the freed window is still collectable. Pictures: `dlg-phone` appears as new in the off state; add
one view to `tools\shots.cs` for the code shown, with the vectors' key and code and a fixed clock, so the QR is the
same every time. Look at both themes before `look accept`, never on a small screen (`docs/TESTS.md`).

## Step 7. Say it truthfully

"Everything stays on this PC" is said in many places. Each must be true of every exe that is published: it stays the
default, with the one exception named. The exe cannot upload while `PhoneLink.Relay` is empty, so these texts change
in the commit that fills the address in (step 9), not before.

| Where | Now |
|---|---|
| `README.txt` lines 3-4, 96-107, and `source\README.txt` (identical copy) | "everything it records stays on this PC", "Nothing is uploaded." Add the phone view to the privacy list: off unless switched on; what is sent, word for word what the page's first card says; what never is; that only a paired phone can read it, and that the relay still sees when this PC sends, how much, and from which network address (PROTOCOL section 4); how to switch it off, and that this deletes the online copy. Add a short "ON YOUR PHONE" section and the line for Tools > Phone under MORE FEATURES. |
| `DialogsWelcome.cs` | "Everything stays on this PC" / "No account, nothing uploaded. …" |
| `SetupWizard.cs` | "Everything it records stays on this PC." |
| `DialogsSettings.cs` | The update check's and the summary file's "Nothing is sent." are still true of those two: leave them. |
| `CLAUDE.md`, first paragraph | "It goes online for one thing only": now two, the second opt-in. Add a row to its table for the new doc. |
| `CLAUDE.md`, the web-page bullet, and the `release` skill's `git subtree push` step | Changed when the page goes live, by `PLAN-COMPANION.md`, step 7: the web page no longer loads "nothing from elsewhere but the version number", `site\app\` runs ahead of the published release, and nothing else that runs script is published under that host. Check that it was done. |
| `DEV-PLAN.md`, "Decided" | "Left out on purpose: cloud sync …" and "Two PCs, one history": reword to what holds now (one PC, one-way, opt-in, encrypted), and move this plan's leftovers into its open ideas. |
| `docs/MAP.md`, `docs/DATA.md`, `docs/UI.md` | `phone.key` and `phone.state` and why backups skip them; the page; the catalog's `Hidden`. (Each new file's own line came with the file.) Write `docs/PHONE.md` for future sessions (how it fits together, the traps above) and delete the two PLAN files when they are done. |
| `CoreWhatsNew.cs`, `CHANGELOG.md` | One row and one entry, at the release (`release` skill). |
| `README.md`, `site\index.html` | They describe the **published** release: change them in the publish step, not before. |

Nothing about the spicy setting in any of these texts.

## Step 8. Removing the program

`Installer.Uninstall` (`Setup.cs`), when the user ticks "delete my data": before the folder goes to the Recycle Bin,
delete the feed.

- Read `phone.key` in `p.DataDir` with the static reader of step 3 and `WinPlatform.Unprotect`. No file, one that
  does not open, or an empty `PhoneLink.Relay`: nothing to do, and nothing shown.
- One `DELETE /v1/f/{id}` through `PhoneLink.Send`, with the `User-Agent` like every request, **on a thread of its
  own**, waited for with `Join(3000)`, inside its own try/catch: nothing of it ever throws into `Uninstall` or holds
  it up longer.
- Its result goes into a **new field of `SetupRun`**, not into `run.Warning`: that one string belongs to the Recycle
  Bin's failure, and the Removed page shows it as "One thing didn't work" with a button to the data folder.
  `ShowRemoved` (`SetupWizard.cs`) gets a row of its own for it: the online copy for the phone was deleted, or it
  could not be reached now and deletes itself after 90 days without this PC.
- **No request when `p.Real` is false**, unless the test put its own sender in place.
- Without the tick the key stays with the data, as it should: installing again goes on where it stopped, and without
  that the online copy runs out after 90 days. Feeds still waiting on `drop=` lines are left to those 90 days too.

Test with `Real = false` and a replaced sender, as `UiTestsSetup.cs` does everything else: the DELETE was asked for
with the right id and token before the folder went; a sender that hangs costs three seconds and no more; a sender
that throws changes nothing else; both outcomes have their row; with no `phone.key` there is no request and no row.

## Step 9. Release order

1. The relay is live, and its public address is final for every published exe (`PLAN-COMPANION.md`, steps 1 and 7).
   Put it into `PhoneLink.Relay` and its host into `tools\update.cs`'s check (step 4), with step 7's texts, in one
   commit.
2. The page is online before the exe that needs it (PROTOCOL, Versions; `PLAN-COMPANION.md`, step 7), and reads what
   this exe writes.
3. `.\test.bat`, `.\tools\tools.bat update` and `update <last tag>`, then the `release` skill. Publishing needs the
   user's yes, as always.
4. In the publish step: `README.md`, `site\index.html` (the privacy sentences, the "Does it use the internet?" answer,
   a short "On your phone" part with a link to the page), the pictures.

## Ask the user, don't guess

- Before step 2's fixtures are final: website names as planned (recognised sites and addresses only), or none at all?
- Before step 6: Tools > Phone, or a button on Settings > Data beside Backups? (Recommended: Tools.) Show the mock-up.
- With step 6: the page's two cards and the status sentences of step 3, as pictures.
- Before step 9: the relay's address (they deploy it; `PLAN-COMPANION.md`, step 7).
- Before publishing: the new privacy wording, read out in full.
- Pairing their own data, and everything under "By hand": theirs to do, when they choose.

## By hand on the PC, because no test can

All of it needs the live relay and the user's own copy, so the user does it; a session writes the list out for them.

The real tray and window while an upload runs. A phone scanning the code off the screen in light and in dark; the
same code scanned a second time, and one left for ten minutes: both refused on the phone. "Copy link" opened in the
phone's browser. "Disconnect phones…": the old phone says this PC no longer shares with it, and a new code pairs.
Pulling the network cable: "problem", and the recovery. Switching off while offline, then going online. A day's
roll-over at 4 AM with the phone open. The data folder copied to another Windows account: the feature is off there.
Removing the program with "delete my data": the phone says the PC no longer shares.
