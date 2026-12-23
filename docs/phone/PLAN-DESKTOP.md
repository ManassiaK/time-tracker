# Plan 2: Time Tracker sends its totals to the phone

For a Claude Code session working on the Windows app. Read `docs/phone/README.md` (why, and what was decided) and
`docs/phone/PROTOCOL.md` (the contract: every byte this plan writes is specified there) first, then the docs that
`CLAUDE.md` names for each area you touch. The other half is `PLAN-COMPANION.md`.

**The job.** An opt-in feature, off by default: while it is on, the exe uploads an encrypted copy of its totals to the
relay every few minutes, and a page in the app shows a QR code that pairs a phone. One way only, PC to phone.

**Already decided, don't reopen** (reasons in `README.md`): one feed per PC; end-to-end encrypted with the envelope in
PROTOCOL section 2; no account; the key lives in a file that backups don't copy; no window titles, documents, paths,
input counts or timeline ever leave the PC; nothing online in tests, tools or `--data` runs; the window may not exist
while it uploads.

## Where it can be built

| Step | Cloud session (Linux, Mono: `source/build.sh`) | The user's PC (`.\test.bat`) |
|---|---|---|
| 1 crypto, 2 feed, 3 state and sync, 5 QR encoder | yes: core files and core tests | yes |
| 4 transport and `Chores`, 6 the page, 7 texts, 8 uninstall, 9 release | compiles nowhere on Linux | needed |

On Mono the core tests end with two failures that are not yours ("steam: the manifest's name for the install folder",
"steam: deeper inside, any case": Linux paths). A session without Windows must say in its commit that `test.bat` did
not run, and must not touch UI code.

## New files

| File | Kind | Holds |
|---|---|---|
| `src\CorePhoneCrypto.cs` | core | `PhoneCrypto`: HKDF, `Seal`, `Open`, gzip, base64url, hex. Start from `docs/phone/reference/PhoneCrypto.cs`, which already passes the vectors. |
| `src\CorePhoneFeed.cs` | core, `Service` partial | Builds the `head`, `names` and month JSON, and the small JSON writer they need. |
| `src\CorePhone.cs` | core, `Service` partial | The link (key file), the state file, when an upload is due, one sync run through an injected transport, the status sentence. |
| `src\CoreQr.cs` | core | `Qr.Encode(string)`: the matrix as `bool[,]`. |
| `src\Phone.cs` | app | `PhoneLink`: the one place that talks HTTP, beside `Update.cs`. |
| `src\DialogsPhone.cs` | app | `PhoneDialog` and its `QrView` control. |
| `tools\phone.cs` | dev tool, core only | Writes a sample feed and the PC's own numbers for it (step 2). |

Every `src` file gets its line in `docs/MAP.md` or `docs/UI.md` by name (`TestDocs`), not through a star pattern.
Core files are picked up by the build scripts by their `Core` name; check `build.bat`, `build-roslyn.bat`, `test.bat`
and `build.sh` once anyway. No new assembly reference: everything used is in `mscorlib`, `System` and `System.Core`
(`HMACSHA256`, `Aes`, `RNGCryptoServiceProvider`, `GZipStream`, `HttpWebRequest`).

## Step 1. The envelope (`CorePhoneCrypto.cs`)

- Move the reference class in. Keys from `RNGCryptoServiceProvider`; a new random IV for every `Seal`.
- Tests (`tests\TestsPhone.cs`, a new `T` partial; `Run(...)` each in `Main`): every entry of
  `docs/phone/reference/vectors.json` (find the repo's top as `TestDocs` does; skip when the file isn't there): the
  derived keys and id, `seal` byte for byte, `open` and `openFromBrowser` to the exact JSON and hash, all three
  `refuse` cases, the RFC 5869 case. Read the vectors with a few `IndexOf` calls or a tiny reader in the test: there is
  no JSON parser in the app and none is needed in it.

## Step 2. The feed (`CorePhoneFeed.cs`)

Build exactly what PROTOCOL section 3 lists, from these reads (all exist; the ones marked * keep nothing in memory,
which background work must respect: `docs/UI.md`, "must not keep the whole history around"):

| Part | From |
|---|---|
| rows of a day or month | `_store.Rows(start, end, false)` * after `_tracker.Commit()`; add up by day, hour, exe, rule category (`UsageRow.Cat`) |
| websites | `_store.StatsByDay(start, end, …)` * for the `site` keys (`CoreStatKeys.cs`), as `ShareText` in `CoreShare.cs` does; drop names ending in `.pdf` |
| PC on, first and last | `_store.StatSums(day, day, StatKeys.On)`, `_store.Segments(day)`: what `GetDayLength` (`CoreFeatures.cs`) reads, without its keeping `Rows` call |
| state, app in front | as `GetStatus()` (`Service.cs`) does, **without the title** |
| limits | `GetLimitStatuses(today)` |
| game | `GetGame()` only (`CoreGameRun.cs`), `Game.RecentBadges` (`CoreGameNews.cs`); the title only if it needs no pass over the history, else leave the key out. Never `NewGameEvents`, `GetPlayerCard` or any `Mark*`: they write or load everything |
| names | `_store.GetApps()`, `_store.SecondsByApp()` *, `CategoryOf`, `AllCategories()`, `Launchers`, `AppInfo.DisplayName`, `AppInfo.Ignored` |

Rules that are easy to get wrong:
- **Same data, same bytes.** Sort before writing, fixed key order, `Fmt.Inv`, `"0.#"` for seconds. Test it: build twice,
  compare; build after reloading the store from disk, compare.
- A row's category is not resolved here: send the rule category or -1 (PROTOCOL, `names`).
- `t` is `Math.Round` of the day's exact sum, so the phone's headline equals `GetSummary(day, day).Total` through `Fmt.Dur`.
- The first `GetGame()` after a start waits for the replay: fine on the worker, never on the UI thread. On any
  exception from the game, write `"game": null` and go on.
- The JSON writer escapes `"`, `\`, and everything under U+0020 as `\u00XX`; app and site names are user data.

`tools\phone.cs` (and `tools.bat phone`, built by `test.bat` like the other tools): from a small fixed made-up history
(no real names, nothing spicy) and a fixed clock, key and IVs it writes into `phone\fixtures\` the plain JSON of every
blob, the sealed blobs, and `expected.json`: the PC's own answers for that data (`GetSummary` totals for today, 7 and
30 days and all time, per category and per app, `GetComparison` current and previous, the busiest hour, `Fmt.Dur` and
`Fmt.DurShort` of a list of awkward values, the hour order). The page's tests read these files, so the two halves
cannot drift apart. It references only `core.dll`, so it also builds with `mcs` in a cloud session.

Tests: the made-up history above gives exactly the committed fixtures (when `phone\fixtures` exists); no blob contains
a title, a path, a `doc` or `prj` name, an input number or a `.pdf` site (seed the store with all of them first);
ignored apps are flagged, not dropped, and the day's `t` equals `GetSummary`'s total; a private window shows as the
browser only; with spicy data and the setting off, no blob contains a spicy family's id or name; hours after
midnight land on the right logical day; an empty store gives a valid `head`.

## Step 3. The link, the state and one sync run (`CorePhone.cs`)

**Files in the data folder**, both plain text through `UsageStore.WriteAtomic`, both with endings that
`UsageStore.IsDataFile` (`StoreBackups.cs`) does not take, so that no backup, extra copy, restore or move to another PC
ever carries them (a restore must not bring a revoked link back, and two PCs must never write one feed):
- `phone.key`: `v=1`, `key=`, `token=`, `made=`. Exists = the feature is on. **There is no `settings.ini` row**: a
  restored or copied settings file cannot switch uploading on.
- `phone.state`: what is on the relay (`name=hash` lines), the last good upload, the last problem, and feeds still to
  delete (`drop=<id> <token> <since>`). Losing it costs one full re-check, nothing else.
- Never write K, W, the id, the link or a payload to `tracker.log`, an exception text or a test's output.
- Read-only data (`UsageStore.ReadOnly`): the feature shows as unavailable and does nothing.

**`Service` API** (names are suggestions; all take or use `Clock()`/`now` so tests set the time):
- `PhonePair()`: makes K and W, writes `phone.key`, asks for an upload at once. Does no network.
- `PhoneUnpair()`: moves id and W to a `drop=` line, deletes `phone.key`, forgets what was uploaded. No network.
- `PhoneNewLink()`: both, in that order.
- `PhoneLinkText`: the pairing link, for the QR and "Copy link". `PhoneStatus`: `{ State: off | on | problem |
  unavailable, Text }`, the sentence made here, for the page (for example "Last sent 2 minutes ago.").
- `PhoneDue(now)`: cheap, no store pass: on, and the next time has come (PROTOCOL section 5: 5 minutes, sooner on a
  state change but never under 60 s, 2 then 10 minutes after a failure, the relay's `every` if larger, 30 s while
  months are still going up for the first time), or a `drop=` is waiting.
- `PhoneSync(now, send)`: one run, called on a worker. `send` is the transport:
  `Func<PhoneRequest, PhoneReply>` (method, path, token, body -> status, body). Order:
  1. Send waiting `drop=` deletes; forget one after `204`/`404`, or after 30 days.
  2. Not paired: stop.
  3. Build `names`, the month that holds yesterday, and up to 12 months from the to-check list; PUT those whose hash
     differs from the state file; DELETE months that now have no days.
  4. Build `head` with the index of what is on the relay; PUT it unless nothing but `at` changed and the last PUT is
     under 30 minutes old.
  5. Save the state file. Any failed request ends the run; what was confirmed stays confirmed.

  Before every request check that the link is still the one the run started with (the user may have switched it off).

**Which months to check.** The store has no version per day, so: hash what you build and compare.
- Every run: the month of yesterday (cheap, and it makes the roll-over and late writes right by construction).
- Once after every start: all months from `_store.FirstDay()`, newest first, 12 a run, beginning a minute after the
  first `head` so the start stays light.
- When `_store.EarliestChangeSince(epochAtLastCheck)` (`Store.cs`) is not null: `""` means all months, a day means the
  months from that day on. Take `_store.Epoch` **before** building and remember it only when the run succeeded.
  (`SetCustomName` bumps nothing: that is why `names` is rebuilt every run.)

Tests, with a fake relay (a dictionary) as `send` and a fake clock: pair -> first run sends `head`, later runs the
months, `more` goes false; nothing changed -> no request until the heartbeat; edit a past day (`SetDayTotal`,
`DeleteUsage`) -> exactly that month and `head`; rename an app -> only `names` and `head`; day roll-over -> yesterday's
month; delete a whole month -> a DELETE; a failing relay -> retry times, state `problem`, no data lost; unpair -> a
`drop`, deleted on the next run, and again later when the relay was down; unpair during a run -> no PUT after it; a
backup made while paired contains neither file, and `RestoreBackup` leaves both alone; `ClearAll` empties the feed;
every blob the fake relay holds opens with K under its own name and matches PROTOCOL.

## Step 4. Going online (`Phone.cs`, `Program.cs`)

- `PhoneLink.Send`: `HttpWebRequest` as `Updater.Request` in `Update.cs` sets it up (the TLS 1.2 flag, `UserAgent`,
  `Timeout = 15000`, `ReadWriteTimeout = 30000`), plus `Method`, `ContentType = "application/octet-stream"`, the
  `Authorization` header, `ServicePoint.Expect100Continue = false`. A `WebException` with a response is an answer
  (return its status); without one it is "offline".
- `const string Relay = "…"` in `PhoneLink`. Empty means the feature is unavailable (the page says so): ship it empty
  until the relay is live.
- `Program.Chores()`: beside the update check, and behind the same switch that keeps a `--data` run offline
  (`_checkUpdates = preview == null`; rename it to what it now means, or add a twin):

  ```csharp
  if (_online && _svc.PhoneDue(now) && System.Threading.Interlocked.CompareExchange(ref _phoneRunning, 1, 0) == 0)
      System.Threading.ThreadPool.QueueUserWorkItem(delegate
      {
          try { _svc.PhoneSync(now, PhoneLink.Send); }
          catch (Exception ex) { Log.Info("phone: " + ex.Message); }   // offline is normal; never the key or the link
          finally { System.Threading.Interlocked.Exchange(ref _phoneRunning, 0); }
      });
  ```

  Failures go to `Log.Info`, not `Log.Error`: `UiTestsStart` fails on any "ERROR" line, and offline is not one.
- Nothing in `Quit`, `SessionEnding` or suspend: no network there. The phone shows the age instead.
- `tools\update.cs` builds the real `Program.Main` under other names: give `Relay` a `Swap` to an empty string and add
  the relay's host to its "still has a real name" check. Don't add a second `Interval = 15000`.

Tests: `UiTestsStart` still passes untouched (a `--data` run with a `phone.key` in its folder makes no request: assert
it with a `PhoneLink.Send` replaced by one that fails the test). By hand on the PC, once the relay is live: pair, see
the blobs arrive, pull the network cable, see "problem" and the recovery.

## Step 5. The QR code (`CoreQr.cs`)

Byte mode, error correction M, versions 1-10, all eight masks scored by the standard's penalty rules. The pairing link
is 91 characters: version 6, 41 modules. Write it from ISO/IEC 18004 or port a small permissively licensed encoder and
keep its licence notice in the file.

Tests: the matrix for the vector link equals a committed one (`phone\fixtures\qr-link.txt`, 41 lines of `#` and `.`),
and that fixture is proven by the other half's tests, which decode it with an independent library; finder patterns and
timing lines are where they belong; a string too long for version 10 throws; versions 1, 6 and 10 round-trip there too.

## Step 6. The page (`DialogsPhone.cs`)

Follow the `add-dialog` skill and `docs/UI.md`. Mock-ups: `docs/phone/mockups/pc-phone-page-off.png` and `-on.png`.

- Home: **Tools > Phone**, one row in `DialogCatalog.All` after `rules`
  (`D("phone", "Tools", "Phone", f => new PhoneDialog(f))`). Not a Settings switch: `TestSettingsPage` flips every
  `Toggle` on Settings and expects it to act at once, and Settings > Data is the fullest tab (an eighth row changes
  all five `dlg-settings` pictures). The `menu-tools` picture changes.
- Off: what it does, what is sent and what never is, one filled button "Set up". On: the status sentence
  (`BackupsDialog`'s Off / On / Problem block in `DialogsRecords.cs` is the pattern), "Show code" / "Hide code",
  "Copy link", "New link…", "Turn off…". The last two ask first through `Msg.Show` with No as the default (they end in
  "…" for that reason; the others don't).
- The code is hidden until asked for and hides itself after two minutes (a timer of the page, disposed in
  `FormClosed`, as `FocusDialog` does) and when the page closes. Say that the code is the key.
- `QrView`: user-painted like `Toggle` (`Controls.cs`), size from `Theme.Px`, **black on a white rounded tile in both
  themes**, four modules of quiet zone, whole device pixels per module, `SmoothingMode.None`.
- The page does no network and holds no state: it calls `Service` and shows `PhoneStatus`. It refreshes with a timer
  of its own while open. Clipboard through a replaceable static (`PhoneDialog.Copy`), because the tests' desktop may
  have none.
- When `PhoneLink.Relay` is empty or the data is read-only: the explanation and no button.

Tests: its place in `AllPages` (`UiTestsWindow.cs`): off -> "Set up" -> on, the code appears and hides, "Turn off…"
answered inside `Boxes`, No as default, `Copy` replaced; `CheckPage` at the smallest window (about 500 px wide: the
code and its text must stack or shrink); the freed window is still collectable. Pictures: `dlg-phone` appears as new in
the off state; add one view to `tools\shots.cs` for the on state with the vector key and a fixed clock, so the QR is
the same every time. Look at both themes before `look accept`, never on a small screen (`docs/TESTS.md`).

## Step 7. Say it truthfully

"Everything stays on this PC" is said in many places. Each must become true again in the commit that ships the
feature: it stays the default, with the one exception named.

| Where | Now |
|---|---|
| `README.txt` lines 3-4, 96-107, and `source\README.txt` (identical copy) | "everything it records stays on this PC", "Nothing is uploaded." Add the phone view to the privacy list: off unless switched on, what is sent, what never is, that only the phone can read it, how to switch it off and that this deletes the online copy. Add a short "ON YOUR PHONE" section. |
| `DialogsWelcome.cs` | "Everything stays on this PC" / "No account, nothing uploaded. …" |
| `SetupWizard.cs` | "Everything it records stays on this PC." |
| `DialogsSettings.cs` | The update check's and the summary file's "Nothing is sent." are still true of those two: leave them. |
| `CLAUDE.md`, first paragraph | "It goes online for one thing only": now two, the second opt-in. Add a row to its table for the new doc. |
| `DEV-PLAN.md`, "Decided" | "Left out on purpose: cloud sync …" and "Two PCs, one history": reword to what holds now (one PC, one-way, opt-in, encrypted), and move this plan's leftovers into its open ideas. |
| `docs/MAP.md`, `docs/DATA.md`, `docs/UI.md` | The new files; `phone.key` and `phone.state` and why backups skip them; the page. Write `docs/PHONE.md` for future sessions (how it fits together, the traps above) and delete the two PLAN files when they are done. |
| `CoreWhatsNew.cs`, `CHANGELOG.md` | One row and one entry, at the release (`release` skill). |
| `README.md`, `site\index.html` | They describe the **published** release: change them in the publish step, not before. |

Nothing about the spicy setting in any of these texts.

## Step 8. Removing the program

`Installer` (`Setup.cs`): when the user ticks "delete my data", read `phone.key` in `p.DataDir` before the folder goes
to the Recycle Bin and send one `DELETE` for the feed, three seconds at most. Offline or failed: a line in
`run.Warning` that the online copy deletes itself after 90 days. Without the tick the link stays with the data, as it
should. Test with `Real = false` and a replaced sender, as `UiTestsSetup.cs` does everything else.

## Step 9. Release order

1. The relay is live and its address is in `PhoneLink.Relay` and in the page (`PLAN-COMPANION.md`, step 7).
2. The page is on `gh-pages` (it can read what this exe writes).
3. `.\test.bat`, `.\tools\tools.bat update` and `update <last tag>`, then the `release` skill. Publishing needs the
   user's yes, as always.
4. In the publish step: `README.md`, `site\index.html` (the privacy sentences, the "Does it use the internet?" answer,
   a short "On your phone" part with a link to the page), the pictures.

## Ask the user, don't guess

- Before step 6: Tools > Phone, or a button on Settings > Data beside Backups? (Recommended: Tools.) Show the mock-up.
- Before step 4 goes live: the relay's address (they deploy it; `PLAN-COMPANION.md`).
- Before publishing: the new privacy wording, read out in full.

## By hand on the PC, because no test can

The real tray and window while an upload runs; a phone scanning the code off the screen in light and in dark; "Copy
link" into a messenger; switching off while offline, then going online; a day's roll-over at 4 AM with the phone open.
