# The code map: core, tracking, setup

For Claude. What each file in `source/src` does and what to watch out for, except the windows (`docs/UI.md`) and the game
(`docs/GAME.md`). The rules for all code are in `CLAUDE.md`.

## Start, tray, setup, updates
- **`Program.cs`**: `Main`, tray (click = `ToggleGlance`, double-click = window), `Chores()` (shows
  `Service.NextNotice`; the rules are in `CoreNotices.cs`), `NewForm()`/`RebuildWindow`,
  `Window()`/`Live()`/`FreeWindow` (the closed window is freed after two minutes). `OfferCutRestore`: the question at
  start when a backup's restore was cut off, before anything is tracked.
- **`Setup.cs`**: The setup for friends: `Installer` (copy to `%LOCALAPPDATA%\Programs\Time Tracker`, shortcuts, the
  Apps-list entry, uninstall; Settings shows "Uninstall" only in the installed copy, `IsInstalledCopy`), `SetupPaths` (tests
  point it at temp folders with `Real` off), `SetupRun` (what a run says as it goes, and what it leaves). The setup file is the
  same exe named `TimeTrackerSetup.exe` (`Installer.Mode`: a name with "setup", `--uninstall`, or `--setup --update` from
  Settings, which goes straight on and opens the program again; `--copy <exe>` with it names a copy that is run from a folder
  and is updated where it is, `SetupPaths.Loose`: only its exe changes). Its order matters: the exe is copied beside the old one and
  then swapped; whatever only makes it nicer (a shortcut) is a warning, not a failure; the Apps-list entry goes last, so a
  removal that failed can be tried again; with the tracked time the phone view's online copy is deleted first (`DeleteOnline`: three
  seconds at most, `SetupRun.OnlineGone` has its own row on the last page); the copy it closed is started again, new or old, so counting never stays off.
- **`SetupWizard.cs`**: its window and pages (listed at the top), laid out by `StepPage` (`docs/UI.md`). The work runs on a
  thread of its own (`Work`), and the window can't be closed until it is done.
- **`WinShell.cs`**: shortcuts (`IShellLink`: WScript.Shell loses other scripts and can be switched off), the Recycle Bin, and
  one setup at a time (`OnlySetup`).
- **`CoreSetup.cs`**: `DataFolder`: which days a data folder or backup holds, read without a `UsageStore` (which would make
  and lock files), found from whichever folder someone picks, and copied to a new PC (never onto tracked time).
- **`CoreUpdate.cs`, `CoreWhatsNew.cs`, `Update.cs`**: `WhatsNew.All`: one or two sentences per release (the
  `whatsnew` notice once after an update, and Tools > What's new; the `release` skill adds the row). Updates:
  "Update now" looks once more first (`SettingsDialog.CheckAgain`): the page only ever has the newest setup, so the version found
  up to a day ago may be gone. `Updates` (the public downloads address, `version.txt` = version + SHA-256 of the setup file, `version.sig` = its
  signature checked against `Updates.PublicKey`, version compare) and the `Service` side (`UpdateCheckDue` once a day,
  `TakeManifest`, the `update` notice); `Updater` does the network part on a worker thread (fetch, download to temp,
  verify the hash, run the setup; `CleanUp` deletes used setup files from temp at a later start). Tests never go online.
- **`Msg.cs`**: Every message and question (`Msg.Show`, never `MessageBox.Show`): the tests put `Msg.Answer` in its place, read
  what it says and answer it. `MsgCard` is the card it shows over the app's window (rules: `docs/UI.md`).

## Tracking and Windows
- **`Tracker.cs`, `CoreCollectors.cs`**: `Tick` (credits the previous sample, drops gaps over 5 s), idle, pause, title
  rules, `LogicalDay`; private windows store `Tracker.PrivateTitle` only, and no rule sees their title. `Collector`s (sites, docs, title flags,
  other screens, `ProbeCollector`) give the stats keys each interval is credited to: a new tracked thing is one
  collector (the `add-tracker` skill).
- **`Extract.cs`**: Site/doc names from window titles, `TitleFlags`, `IsPrivateWindow`.
- **`WinPlatform.cs`, `WinInput.cs`**: Foreground sampling, idle, icons, autostart, single instance; input hooks,
  media detection. "Full-screen" (watching counts without input) is a borderless window over the whole screen:
  `MediaDetect.IsOrdinaryWindow` leaves out a maximized one. `SoundMemory` lets a video be quiet for a minute before it counts
  as away. Autostart also reads Task Manager's own switch (`StartupSwitchedOff`), which turning it on here clears.
- **`WinBrowser.cs`**: What a Chrome-like browser says about its window through UI Automation (COM declared by hand,
  on a worker thread: a hung browser must not stop the tracker): whether it is private, since Chrome's title doesn't
  say so (`Extract.IsPrivateName`, `Sample.Private`, `Sample.Hidden`; unknown counts as private), and the host in its
  address bar (`Sample.Host`; never for a private window, never the rest of the address). Firefox is not asked: its
  sites come from the tab title. **Never read anything of the page itself** (the `Document` and the views around it):
  that switches on Chrome's accessibility support and slows every page down.

## Names, categories, sites
- **`Model.cs`**: DTOs, `Settings`, `Categories` (exe→category, `Tone`; the automatic sorting rules are
  `CategoryGuess` in `CoreCategories.cs`: known program files (about 1,200; `Put` throws on a file listed twice), game
  folders, the Windows folder, then words in the name and folders, "Other" only as the last resort), `AppNames` (a
  folder names a generic `game.exe`; `KeyFor` puts that folder into the app key, `<folder>\game.exe`, so two such
  games are two apps: `FileOf(key)` for the bare file name, and `UsageStore.RekeyGenericApps` moves data stored under
  a bare one. `mkxp`, which plays an RPG Maker game, gets the key of that game's `game.exe`: for the file that is really
  running ask `Sample.FileName`, not the key), `HourAxis`, `Fmt`, `Log`, `Release.Version`.
- **`CoreAppNames.cs`**: The rest of `AppNames`, for a generic exe whose folder says nothing: `FromSteam` (the
  library's `appmanifest_*.acf`), `InstalledAt` (the pure match behind `WinPlatform.FromAppsList`, the Apps list in
  the registry), `FromGameIni` (an RPG Maker game's own title), `IsCryptic` (a hash or id as a folder), `FromTitle` (the
  window title, cleaned: the tracker's last resort in `Remember`), `KnownName` (names for program files that go by a
  code name, `TslGame.exe`: asked first by `WinPlatform.Describe`, so only apps seen from now on).
- **`CoreSites.cs`**: Which website an address is: `Sites.HostOf`, `DomainOf`, `NameOf` (its table of well-known sites
  spells them as the tab titles did and as `CoreKinds.cs` knows them for the badges: a site kind added there gets its
  domain here), `SiteNames` (a site keeps the name it has in the data, and one with a daily limit goes on counting; a
  site added to the table later, in `Later`, keeps what the data already calls it), `KnownName` (a site's table name
  from any spelling or address), `AddressGuard` (half-typed addresses don't count).
- **`SiteIcons.cs`**: The websites' own icons, built into the exe: `assets\site-icons.bin` (one block of PNGs, 64 px,
  for the names `Sites.Known()` lists), a resource in every build script
  (`/resource:assets\site-icons.bin,TimeTracker.site-icons.bin`). Fetched once on the dev machine by `tools.bat icons`
  (`tools\icons.cs`: the site's own icons, its `Overrides` for the ones it gets wrong, review sheets in
  `tools\out\icons`; run it again when sites are added). `SiteIcons.Load(name)` finds one by any spelling or address,
  `Backed` puts a dark logo on a pale tile in the dark theme (and the other way round; `Plate` says which need one); `MainForm.SiteIconFor` keeps
  them while the window is up, a letter tile for a site with none. The app never goes online for them.

## The store
Read `docs/DATA.md` before changing a day's usage or reading titles.
- **`Store.cs`, `StoreFiles.cs`, `StoreLoad.cs`, `StoreTitles.cs`, `StoreSettings.cs`, `StoreBackups.cs`,
  `StoreEdits.cs`**: `UsageStore`: in memory, thread-safe, `_merged` per-day cache; `StoreFiles`: loading, saving
  (atomic), the file formats, settings.ini text; `StoreLoad`: reading the usage, timeline and stats files at start (a
  worker per file, each line by hand, equal texts kept once); `StoreSettings`: the settings.ini table (`SettingDefs`);
  `StoreBackups`: backups and the extra copy; `StoreEdits`: `UndoRecord`, cutting time out of a day, `Undo`;
  `StoreTitles`: window titles older than 13 months stay in their files, not in memory.

## `Service`: the UI-free API
One class across these files; a feature's numbers, sentences and settings setters sit together.
- **`Service.cs`**: the summary for a period (`GetSummary`, the past part cached), comparison, one app's detail, edits
  of a day's time, categories, limits, the timeline, `GetRecap(kind, day)` (a day, week, month or year, for the
  Reports page), records, backups.
- **`CoreGlance.cs`**: `Glance`: what the main window and the quick glance say about the numbers (the chip, the tiles, the
  state line, an app's share and change, a limit's sentence), as pure functions. The phone's page has a port of these
  rules, tested against their answers.
- **`CoreFeatures.cs`**: the day's `HourAxis` (fitted to the hours used, or the night hours), title rules, focus start and stop, the day summary, sites,
  documents, search, input, play sessions and games, milestones, the calendar, forgetting old titles, window settings.
- **`CoreNotices.cs`**: notifications (`NextNotice`: one rule per kind, first wins; the `add-notice` skill).
- **`CorePeriod.cs`**: `Period` (Today / 7 / 30 / All time), read by every period switch.
- **`CoreFocus.cs`**: `FocusSession`, and `InputAggregator` (counts keys, clicks and mouse distance).
- **`CoreReport.cs`**: the printable report and Year in review (HTML). A period is only compared with one that was
  recorded (`Service.Recorded`: at most a fifth of its days empty), and averages start at the first recorded day.
- **`CoreTrends.cs`**: months as averages a day, the past cached by Epoch.
- **`CoreRhythm.cs`**: weekday × hour averages, cached by Epoch.
- **`CoreBreaks.cs`**: breaks, read from the timeline (no data of their own); `GapAt`/`GapText` for the timeline's
  hover; the break reminder.
- **`CoreScreens.cs`**: other screens (`scr` stats), calls and sound.
- **`CoreEdits.cs`**: `RemoveTime` and the session-long `Undo`.
- **`CoreApps.cs`**: one app at a glance (`GetAppOverview`).
- **`CoreQuarters.cs`**: a day's quarter-hour bars (`Summary.Quarters`: the hours spread by the timeline's segments).
- **`CoreProjects.cs`**: projects (`prj` stats: an editor's workspace or a file's folder from the title,
  `Extract.ProjectOf`).
- **`CoreShare.cs`**: the summary for other apps (`summary.tsv` in the data folder, three times a day while
  `share_summary` is on).
- **`CoreStatKeys.cs`**: every kind of per-day stats key.

## The phone view (how it fits together: `docs/PHONE.md`)
An opt-in, encrypted copy of the totals for the user's phone. `docs/phone/PROTOCOL.md` is the contract: change it first.
- **`CorePhoneCrypto.cs`**: `PhoneCrypto`: the keys (HKDF), the apps' ids, the envelope (AES-CBC, then HMAC; the tag is
  checked before anything is decrypted), gzip that stops at 4 MB. The page has the same in JavaScript; both are held to
  `docs/phone/reference/vectors.json`.
- **`CoreQr.cs`**: `Qr.Encode(text)`: a QR code as a matrix (byte mode, correction M, versions 1 to 10), for the pairing
  link. No quiet zone: whoever paints it leaves four light modules.
- **`CorePhoneFeed.cs`**: what the phone gets, as plain JSON: `Service.PhoneHead` (today, the state, the limits, the game),
  `PhoneNamesBlob` and `PhoneMonth`; `PhoneNames` (which website names may leave the PC, never the Windows user's name);
  `PhoneJson`, the writer. The same data must give the same bytes: rows come from `UsageStore.StoredRows` (as the files
  hold them, nothing cached), everything is sorted ordinally, the game's texts are made in the invariant culture.
- **`CorePhoneIcons.cs`**, **`PhoneIcons.cs`**: the icons. The first says who gets one (the most used apps and well-known
  sites), packs them into the blobs `i-0` to `i-f` and sends them; the second makes the small PNGs from the window's icons
  (`Service.PhoneIconOf`, which only `Program` sets). Making them reads files, so it happens only when that list changed or a
  month began, never in a routine run.
- **`CorePhone.cs`**: the link and the sending: `phone.key` and `phone.state` (in no backup, on purpose), pairing codes,
  `PhoneStatus` (the sentence the page shows), `PhoneDue` (cheap, asked every 30 seconds) and `PhoneSync`, one run through a
  transport it is given. The key can change while the relay is asked: a run notes what was confirmed only while its key
  is still the one (`PhoneNote`), and the lock is never held during a request. Nothing secret goes to the log.
- **`Phone.cs`**: the only part that goes online: `PhoneLink.Http`, one request and its answer (0 when there is none, never
  an exception for the network). `PhoneLink.Relay` is the relay's address, final; where it is empty (tests, the update tool)
  nothing is sent and Tools has no Phone (`DialogsPhone.cs`, `docs/UI.md`). `Program.Chores` asks `PhoneDue`, `Program.PhoneRun` runs `PhoneSync` on a worker; a `--data` run
  (`_online` false) never does. The keys are protected by `WinPlatform.Protect` (DPAPI).

## Spicy content
- **`CoreSpicy.cs`**: an optional marker for adult sites, videos and games:
  `Spicy.IsName`/`IsApp`/`IsTitle` guess from known titles, words, folders and the `spicy` title flag
  (`Extract.TitleFlags`), never online; `SpicyMarks` (right-click > Spicy, settings.ini `spicy_marks`) win;
  `Service.IsSpicyApp`/`IsSpicyName` feed the pepper on `AppList` rows (`AppRow.Spicy`, `GamePaint.DrawPepper`) and
  the spicy badges (`docs/GAME.md`). The pepper is a picture (`PepperIcon.cs`: `assets\pepper.png`, a resource in
  every build script like the site icons; about 25 KB: 15 sizes from 8 px, each about a fifth bigger, drawn on their
  own by `tools.bat pepper write`, `tools\pepper.cs`: a chili modelled in 3D up to 62 px, plus the medals' two-tone
  mask up to 88; `PepperIcon.Snap` picks the nearest, so it is drawn pixel for pixel). All of it, the `spicy` title
  flag included, is **off unless turned on** (settings.ini `spicy`, the last row of Settings > General), and kept out
  of the README, What's new, the changelog and the page on purpose. Never put spicy
  items in the pictures' made-up data: they are on the public page.
