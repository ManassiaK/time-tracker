# TimeTracker: notes for Claude

A native Windows time tracker: .NET Framework 4.x WinForms, one exe, no dependencies. It counts only the **foreground**
window, sampled once a second. The same exe is its own setup wizard and uninstaller (`Setup.cs`). It goes online for one
thing only: the daily update check (`CoreUpdate.cs`), which sends nothing about the user and has a Settings switch.
Public on GitHub: source, releases, tests on every push, and a web page (see Hard constraints). User docs: `README.txt` (`source/README.txt` must stay an identical copy).
**Before touching the game** (XP, quests, streaks, badges, rewards, Progress, confetti), read `docs/GAME.md`.
Data files and formats: `docs/DATA.md`. Writing tests: `docs/TESTS.md`.
Skills for recurring jobs: `release`, `add-dialog`, `add-tracker` (count something new), `add-notice`, `add-setting`,
`add-badge`, `screenshots`.

## Hard constraints
- **C# 5 only** (Windows' own `csc.exe` v4.0.30319). Not allowed: `$""`, `?.`, `nameof`, `=>` members, `out var`, tuples,
  pattern matching, auto-property initializers. Lambdas and default parameters are fine.
- References: `System`, `System.Core`, `System.Drawing`, `System.Windows.Forms`. No NuGet.
- Core files (Model, Store, Tracker, Service, Extract and every `Core*.cs`) stay free of WinForms and Win32; Win32 goes only in
  `WinPlatform.cs`, `WinInput.cs` and `WinBrowser.cs`. Name a new core file `Core*.cs` and the build scripts pick it up.
- Big classes are `partial` across files (`Service`, `GameRun`, `Game`, `MainForm`, the test class `T`). Keep static
  initializers that read each other in one file: the order across files isn't defined.
- Git: repo at the top level, branch `main`, remote `origin` = https://github.com/ManassiaK/time-tracker (**public**: source,
  history and the downloads friends' copies update from). **Commit on your own when a change is finished and `test.bat`
  passes, then `git push origin main`** (the user asked for both). Docs-only changes need no test run. One commit per
  change, saying what and why. Never commit half-done work or failing tests. Everything pushed is public: no real names
  beyond the git identity, no email addresses (commits use `ManassiaK@users.noreply.github.com`, set in this repo's config),
  no personal data or paths from `%APPDATA%`. Never force-push. Pushing a `v<version>` tag publishes a release: only with
  the user's yes for that release (the `release` skill). `.gitattributes` has `* -text`: files mix
  LF, CRLF and BOMs, so keep each file's line endings and BOM when writing it.
- The public page is `site\` (one `index.html`, screenshots in `site\img` taken from `tools\out\look\base`, `light-90` and
  `dark-90`, after `.\tools\tools.bat look accept`; and `demo.mp4`,
  the published release's demo video, replaced by the `release` skill when it publishes; made-up data only),
  live at https://manassiak.github.io/time-tracker/. After changing it: commit, push, then
  `git subtree push --prefix site origin gh-pages` (GitHub Pages serves that branch). Keep its claims true when features change.
- Versions are dates (`2026.12.3`, a second release that day `.2`) in `AssemblyInfo.cs`; a build for the user gets a bump and
  a `CHANGELOG.md` entry (the `release` skill). The user's own copy is `TimeTracker.exe` at the top level, run from that folder (never installed);
  `TimeTrackerSetup.exe` next to it is the latest setup file. Friends run installed copies, which update themselves from
  the published release: what is built but not published reaches nobody.

## Build and test (PowerShell, with `source\` as the working directory)
```powershell
.\test.bat
```
- About 13 s. Builds `core.dll` + `tests.exe` and `app.dll` + `uitests.exe` with `/warnaserror+`, then runs the core tests, the
  window tests in four parts (`pages`, `actions`, `rest`, `start`) and the pictures side by side (`tests\run.cs`, which prints each one's time and runs them on a Windows desktop that is never shown, at below-normal priority: the user games on this PC, and a shown window, even off-screen, takes the focus; never start `uitests.exe`, `look.exe` or a tool's exe directly);
  exit 0 only if all of them pass (`ALL n CHECKS PASSED`). **Keep it fast** (the user asked): the rules are in `docs/TESTS.md`.
  Checks that need a bigger screen print `SKIP:` (`Skip(what, why)`, never to hide a real failure).
  Delete `build\` afterwards. A CS0108 means a member named like a `Control` member (`Paint`, `Layout`): rename it.
- GitHub runs `test.bat ci` on a Windows machine after every push (`.github/workflows/tests.yml`): everything must compile,
  the core tests must pass and `build.bat` must work; the window tests are only reported there (1024x720 screen). After a
  push, check it: `curl -s "https://api.github.com/repos/ManassiaK/time-tracker/actions/runs?head_sha=<sha>"` (status,
  conclusion), and for the reasons `.../actions/runs/<id>/jobs`, then `.../check-runs/<job id>/annotations`.
- The **pictures** (`tools\look.cs`): every view `shots` knows, in light and dark at 90%, on a fixed day, compared pixel
  for pixel with `tools\out\look\base` (local, not in git: ~10 MB and tied to this screen's DPI). It prints
  `ALL n PICTURES MATCH`, or `SKIP:` when there's no reference yet or the DPI changed (that run becomes the reference).
  A UI change makes it fail on purpose: Read the before | after | magenta PNGs in `tools\out\look\diff`, and only if every
  change is intended run `.\tools\tools.bat look accept` (or `look accept main,dlg-app`) before committing.
- `.\build.bat` writes `source\dist\TimeTracker.exe` and an identical `TimeTrackerSetup.exe` (the file to send to friends)
  plus `dist\version.txt` (no tests); `.\tools\tools.bat sign` then signs that as `dist\version.sig` with the release key
  (in this Windows user's key store, never in the repo: installed copies refuse an update without it). A release for friends = those two files uploaded to a new release on
  the repo (`release\`, published by `.github/workflows/release.yml` when a `v<version>` tag is pushed; publish only with the user's yes for that release, steps in the `release` skill). Then tell the user to quit the app from the tray and copy it
  over the top-level exe. `build-roslyn.bat` is the backup build (the .NET SDK's compiler, still C# 5); `test.bat` checks it
  compiles whenever an SDK is installed. Call batch files by path (`%~dp0x.bat`): this machine sets `NoDefaultCurrentDirectoryInExePath`.
- From a tool shell call them from **PowerShell** (`cmd //c` from Git Bash fails). In Git Bash csc's `/flags` become paths.
- Dev tools (`source\tools`, never shipped, output in `tools\out\`): `.\tools\tools.bat shots | look | sim | glyphs | counts | video | icons | pepper | art`
  (usage at the top of `tools.bat`; the ones with windows run through `tests\run.cs` too). Use them instead of scratch programs; `shots` is how to look at the UI. `video` makes
  a ~20 s demo MP4 on made-up data with the `ffmpeg.exe` on PATH (winget's Gyan.FFmpeg; `TIMETRACKER_FFMPEG` or an argument
  overrides; PNG frames without one). The `release` skill makes one per release and puts it on the page when it publishes.
- Shell gotchas: no Python. For exact multi-line edits from Git Bash, a perl script that reads the file raw and replaces
  with `index`/`substr` (dying when the text is missing) keeps BOMs and line endings. Prefer the Edit tool; sed/perl with `\|` or Windows paths misfire (grep after), and Git
  Bash's `sed -i` turns a CRLF file into LF (check `git diff --stat`). A batch file with labels stays CRLF: in an LF one cmd misses a label that falls on a 512-byte edge (`test.bat ci` once stopped on GitHub for it). PowerShell 5.1
  reads a BOM-less `.ps1` as ANSI (write a BOM or use `\uXXXX`). Never name a PowerShell function `R`, `rd`, `rm`.
- Run the app on a copy of the data with `--data <dir>` (no single instance, hooks or show listener).
  **Never touch real data in `%APPDATA%\TimeTracker\`.** `TIMETRACKER_THEME=dark|light` forces the theme.

## Where things live (`source/src`)
| File | What's in it |
|---|---|
| `Program.cs` | `Main`, tray (click = `ToggleGlance`, double-click = window), `Chores()` (shows `Service.NextNotice`; the rules are in `CoreNotices.cs`), `NewForm()`/`RebuildWindow`, `Window()`/`Live()`/`FreeWindow` (the closed window is freed after two minutes) |
| `Setup.cs` | The setup wizard for friends: `Installer` (copy to `%LOCALAPPDATA%\Programs\Time Tracker`, shortcuts, the Apps-list entry, uninstall; Settings shows "Uninstall" only in the installed copy, `IsInstalledCopy`), `SetupPaths` (tests point it at temp folders with `Real` off), `SetupWizard`. The setup file is the same exe named `TimeTrackerSetup.exe` (`Installer.Mode`: a name with "setup", or `--uninstall`) |
| `CoreUpdate.cs`, `CoreWhatsNew.cs`, `Update.cs` | `WhatsNew.All`: one or two sentences per release (the `whatsnew` notice once after an update, and Tools > What's new; the `release` skill adds the row). Updates: `Updates` (the public downloads address, `version.txt` = version + SHA-256 of the setup file, `version.sig` = its signature checked against `Updates.PublicKey`, version compare) and the `Service` side (`UpdateCheckDue` once a day, `TakeManifest`, the `update` notice); `Updater` does the network part on a worker thread (fetch, download to temp, verify the hash, run the setup). Tests never go online |
| `Glance.cs` | The tray pop-up. Its `Game` field hides the `Game` class: write `TimeTracker.Game.X` there |
| `Model.cs` | DTOs, `Settings`, `Categories` (exe→category, `Tone`; the automatic sorting rules are `CategoryGuess` in `CoreCategories.cs`: known program files (about 1,200; `Put` throws on a file listed twice), game folders, the Windows folder, then words in the name and folders, "Other" only as the last resort), `AppNames` (a folder names a generic `game.exe`; `KeyFor` puts that folder into the app key, `<folder>\game.exe`, so two such games are two apps: `FileOf(key)` for the bare file name, and `StoreFiles.RekeyGenericApps` moves data stored under a bare one), `HourAxis`, `Fmt`, `Log`, `Release.Version` |
| `CoreAppNames.cs` | The rest of `AppNames`, for a generic exe whose folder says nothing: `FromSteam` (the library's `appmanifest_*.acf`), `InstalledAt` (the pure match behind `WinPlatform.FromAppsList`, the Apps list in the registry), `IsCryptic` (a hash or id as a folder), `FromTitle` (the window title, cleaned: the tracker's last resort in `Remember`), `KnownName` (names for program files that go by a code name, `TslGame.exe`: asked first by `WinPlatform.Describe`, so only apps seen from now on) |
| `Store.cs`, `StoreFiles.cs`, `StoreLoad.cs`, `StoreTitles.cs`, `StoreSettings.cs`, `StoreBackups.cs`, `StoreEdits.cs` | `UsageStore`: in memory, thread-safe, `_merged` per-day cache; `StoreFiles`: loading, saving (atomic), the file formats, settings.ini text; `StoreLoad`: reading the usage, timeline and stats files at start (a worker per file, each line by hand, equal texts kept once); `StoreSettings`: the settings.ini table (`SettingDefs`); `StoreBackups`: backups and the extra copy; `StoreEdits`: `UndoRecord`, cutting time out of a day, `Undo`; `StoreTitles`: window titles older than 13 months stay in their files, not in memory (`docs/DATA.md` before changing a day's usage or reading titles) |
| `Tracker.cs`, `CoreCollectors.cs` | `Tick` (credits the previous sample, drops gaps over 5 s), idle, pause, title rules, `LogicalDay`; private windows store `Tracker.PrivateTitle` only. `Collector`s (sites, docs, title flags, other screens, `ProbeCollector`) give the stats keys each interval is credited to: a new tracked thing is one collector (the `add-tracker` skill) |
| `Extract.cs` | Site/doc names from window titles, `TitleFlags`, `IsPrivateWindow` |
| `CoreSites.cs` | Which website an address is: `Sites.HostOf`, `DomainOf`, `NameOf` (its table of well-known sites spells them as the tab titles did and as `CoreKinds.cs` knows them for the badges: a site kind added there gets its domain here), `SiteNames` (a site keeps the name it has in the data, and one with a daily limit goes on counting; a site added to the table later, in `Later`, keeps what the data already calls it), `KnownName` (a site's table name from any spelling or address), `AddressGuard` (half-typed addresses don't count) |
| `SiteIcons.cs` | The websites' own icons, built into the exe: `assets\site-icons.bin` (one block of PNGs, 64 px, for the names `Sites.Known()` lists), a resource in every build script (`/resource:assets\site-icons.bin,TimeTracker.site-icons.bin`). Fetched once on the dev machine by `tools.bat icons` (`tools\icons.cs`: the site's own icons, its `Overrides` for the ones it gets wrong, review sheets in `tools\out\icons`; run it again when sites are added). `SiteIcons.Load(name)` finds one by any spelling or address, `Backed` puts a dark logo on a pale tile in the dark theme (and the other way round); `MainForm.SiteIconFor` keeps them while the window is up, a letter tile for a site with none. The app never goes online for them |
| `Service.cs`, `CoreFeatures.cs`, `CoreFocus.cs`, `CoreReport.cs`, `CoreTrends.cs`, `CoreBreaks.cs`, `CoreScreens.cs`, `CoreStatKeys.cs`, `CorePeriod.cs`, `CoreNotices.cs`, `CoreRhythm.cs`, `CoreEdits.cs`, `CoreApps.cs`, `CoreQuarters.cs`, `CoreProjects.cs`, `CoreShare.cs` | The UI-free API: notifications (`NextNotice`: one rule per kind, first wins), `Period` (Today / 7 / 30 / All time, read by every period switch), summaries, comparison, limits, records, sites, games, calendar, focus, reports (`GetRecap(kind, day)`: a day, week, month or year, for the Reports page), one app at a glance (`GetAppOverview`), a day's quarter-hour bars (`Summary.Quarters`: the hours spread by the timeline's segments), trends (months as averages a day, past cached by Epoch), rhythm (weekday × hour averages, cached by Epoch), edits (`RemoveTime`, the session-long `Undo`), breaks (read from the timeline, no data of their own; `GapAt`/`GapText` for the timeline's hover), other screens (`scr` stats), projects (`prj` stats: an editor's workspace or a file's folder from the title, `Extract.ProjectOf`), the summary for other apps (`summary.tsv` in the data folder, three times a day while `share_summary` is on; Side Quests reads it), settings setters |
| `CoreGame*.cs`, `CoreQuests.cs`, `CoreBadge*.cs`, `CoreKinds.cs`, `CoreCalendar.cs`, `CoreRewards.cs`, `Game*.cs`, `BadgeGrid.cs`, `BadgeArt.cs`, `ProgressDialog.cs`, `Confetti.cs` | The game: see `docs/GAME.md`; the badges' pictures (`BadgeArt.cs`, drawn as SVGs in `assets\badges`, `tools.bat art`): `docs/BADGE-ART.md` |
| `CoreSpicy.cs` | Spicy content (the user asked: adult sites and videos, fan-service games): `Spicy.IsName`/`IsApp`/`IsTitle` guess from known titles, words, folders and the `spicy` title flag (`Extract.TitleFlags`), never online; `SpicyMarks` (right-click > Spicy, settings.ini `spicy_marks`) win; `Service.IsSpicyApp`/`IsSpicyName` feed the pepper on `AppList` rows (`AppRow.Spicy`, `GamePaint.DrawPepper`) and the spicy badges (`docs/GAME.md`). The pepper is a picture (`PepperIcon.cs`: `assets\pepper.png`, a resource in every build script like the site icons; about 25 KB: 15 sizes from 8 px, each about a fifth bigger, drawn on their own by `tools.bat pepper write`, `tools\pepper.cs`: a chili modelled in 3D up to 62 px, plus the medals' two-tone mask up to 88; `PepperIcon.Snap` picks the nearest, so it is drawn pixel for pixel). All of it, the `spicy` title flag included, is **off unless turned on** (settings.ini `spicy`, the last row of Settings > General), and kept out of the README, What's new, the changelog and the page on purpose (the user asked: keep it buried). Never put spicy items in the pictures' made-up data: they are on the public page |
| `Msg.cs` | Every message box (`Msg.Show`, never `MessageBox.Show`): the tests put `Msg.Answer` in its place, read what it says and answer it |
| `WinPlatform.cs`, `WinInput.cs` | Foreground sampling, idle, icons, autostart, single instance; input hooks, media detection |
| `WinBrowser.cs` | What a Chrome-like browser says about its window through UI Automation (COM declared by hand, on a worker thread: a hung browser must not stop the tracker): whether it is private, since Chrome's title doesn't say so (`Extract.IsPrivateName`, `Sample.Private`, `Sample.Hidden`; unknown counts as private), and the host in its address bar (`Sample.Host`; never for a private window, never the rest of the address). Firefox is not asked: its sites come from the tab title. **Never read anything of the page itself** (the `Document` and the views around it): that switches on Chrome's accessibility support and slows every page down |
| `MainForm.cs` | Main window: fields, `Build` (layout, the rail and its menus, `UpdateRail`), placement, drill down, period state, window state |
| `MainFormRender.cs` | `RefreshAll` → `RenderGame`/`RenderHero`/`RenderList`/..., news and `Celebrate`, `FitHeader` |
| `MainFormMenus.cs` | List actions, `BuildCategoryMenu`, `Open(id)` and the few `Open*` shortcuts, `ExportCsv` |
| `DialogCatalog.cs` | Every single-open dialog and rail menu item, in order: a new dialog is one row (menus, UI tests and pictures read it) |
| `Hero.cs` | `HeroPanel` (total, "vs before" chip, facts, category bar, on a card tinted by the two biggest categories) and `Segmented` (pill switch) |
| `ChartControl.cs`, `TimelineControl.cs`, `AppList.cs`, `Controls.cs` | The hourly chart (+ `LegendControl`), the timeline strip, the app list (+`AppRow`); `Controls.cs`: `Toggle`, `SimpleList` (`EmptyText` says why a list is empty; `Align` puts number columns on the right, `NeedsRow` turns a button off while no row is selected), `ListTail` (paints under the last row of a ListView: Windows draws column lines there), `ThemedCheckList`, the `UI` factory and its drawing helpers (`UI.FillBar`: chart bars, `UI.FillRound`: rounded blocks; use them instead of `FillRectangle`) |
| `SlimScroll.cs` | The app's scrollbars, a thin thumb and no track: `SlimLook` (the drawing, `Gutter` = the width taken from the content, use it instead of `SystemInformation.VerticalScrollBarWidth`), `SlimBar` (a control, for hand-painted lists), `SlimScroll.Attach(control)` (replaces the native vertical scrollbar of a ListView or an `AutoScroll` panel; horizontal ones stay native) |
| `Calendar.cs` | Insights > Calendar: `CalendarStrip` (a column per week, a year always fits), `CalendarDialog` |
| `Dialogs*.cs` | By topic: `Dialogs.cs` (`DialogBase`, `ListDialog` (note, period switch, list: the small Insights lists), `DialogUi`, `RangePicker`, `Ui3`, `AppDialog`: the app hub, Overview / Time per day / Window titles; `OverviewPanel`, the Overview both hubs share; `CategoryDialog`: a category's hub, from the Categories view), `DialogsSettings.cs`, `DialogsRecords.cs` (Limits, Records, Backups), `DialogsInsights.cs` (Games, Sites, Input + heatmaps, Search), `DialogsTools.cs` (Focus, Rules, `ReportDialog`: Day/Week/Month/Year with ‹ ›, opened by `MainForm.OpenReport` from the summary and recap notices), `DialogsTrends.cs` (`TrendChart`, `TrendList`, `TrendNotesView`; `RhythmGrid`, `RhythmDialog`), `DialogsBreaks.cs` (Breaks, Other screens), `DialogsWelcome.cs` (the first-run welcome: `Service.WelcomeDueAtStart`, shown once from `Program.ShowWelcome`) |
| `Theme.cs`, `Fonts.cs`, `Icons.cs` | Google's Material 3 look. Colours: `Window` behind the cards, `Bg` the cards, `Surface1`/`Surface2` for tiles and tracks, `Accent`/`AccentSoft` (filled and tonal), `Good`/`Bad`/`Warn` (`GoodSoft`: the chip's green container), `Series` (Google's chart colours). Fonts (`Base`, `BaseBold`, `Hero`...) are Google Sans Flex: `Fonts.cs` (`AppFonts`) loads `assets\fonts` (three weights, SIL OFL, resources in every build script like the site icons) from memory, never installed, Segoe UI if that fails. GDI+ can't turn such a font's handle back into a `Font`: .NET then gives up an owner-drawn list header, so `HeaderFiller` gives headers a system font. `Icons.cs`: Material icons as SVG path data (`Icons.Draw`/`DrawCentred`) for the rail, chips and buttons (`RoundButton.Icon`, `UI.MakeIconButton`). `Px`/`Pt` scaling, `Animate` (Windows' "Animation effects" switch; off in tests and pictures: check it before moving anything) |
| `NavRail.cs` | The rail on the left (`NavRail`, `RailButton`: Home, Insights, Tools, Progress; Update, only when one is found, and Settings at the bottom; `MainForm.UpdateRail` lights the one in use) and the cards: `CardTable.AddCard` paints a rounded card behind a run of `_root`'s rows, `CardPanel` (the page host), `PillRow` |

Data flow: `SampleForeground` → `Tracker.Tick` → `Commit` → `UsageStore` → `Save()`, through `FlushInBackground` (a worker
thread): the tracker must never wait on the disk, because `Tick` drops gaps over 5 s as sleep. Every `Service` read calls
`_tracker.Commit()` first. Threads: tracker (1 s), UI (`MainForm` polls every 2 s), input hooks, show listener.

## UI rules (break these and things go wrong at other sizes or themes)
- Every pixel value goes through `Theme.Px(v)` (96-DPI px); hand painting uses `* Theme.S`. Fonts go through `Theme.Pt()` or
  derive from `Theme.*` fonts; never multiply a font by `S`. `S` = DPI × the "Window size" setting (90–200, default 120).
- Changing the size **rebuilds the main window** (`Program.RebuildWindow` → `NewForm()`): wire main-form hooks in `NewForm()`,
  never keep a reference to the old form.
- **The window may not exist** (the user asked: heavy while open, minimal in the background). Closing it hides it and calls
  `MainForm.ClosedToTray` (hiding while closing raises no `VisibleChanged`); two
  minutes later `Program.FreeWindow` disposes it with its pages, drops the views' caches (`Service.DropViewCaches`) and
  gives the memory back (`WinPlatform.GiveMemoryBack`); a start with Windows builds none. Background chores (notices, the
  game's replay, the share file) must not keep the whole history around: `UsageStore.SecondsByApp`, `Rows(…, keep: false)`. `Program.Window()` builds it when
  something shows it or opens a page, `Program.Live()` is null without one (a refresh that only matters if it is up), and
  other threads reach the UI thread with `OnUi`, never through the window. So: the tray, notices and the quick glance work
  without it (the glance has its own colours and icons), and nothing may hold a disposed window. A menu, timer or event
  handler the window creates is disposed in `MainForm.Dispose`; `TestPages` fails when anything still holds it.
- Check every UI change in light and dark at 90% (the `screenshots` skill; the user dropped the checks at 200%, a size the app still offers). The user has a 4K monitor at ~160% and
  a 1440×2560 portrait monitor.
- `ContextMenuStrip`s and submenu `DropDown`s need `Font = Theme.Base`. Combo boxes are `ThemedCombo` (or `Ui3.Combo`): a plain
  `ComboBox` draws a white border and button in dark mode, and a UI test fails for one. Windows hides `ShortcutKeyDisplayString` on items
  with submenus: put that text in `Text`. In button or menu text, `&&` shows `&`.
- **`ChartControl.Axis` and `TimelineControl.Axis` must be the same `HourAxis`** (set in `RefreshAll`). Night hours (default
  0–8) are narrower: never place hours with `i/24` math, use `Left`/`Width`/`At`/`SlotAt`.
- Category colours are fixed (`MainForm.CategorySlot`: Work blue, Games orange, Browsing green, Entertainment amber, Social
  pink, System blue-grey (`Theme.SystemSlot`), Other grey). In the Apps view an app takes its category's colour: its slot is the category slot plus
  `Theme.ShadeStep` × 0–2 (the 2nd and 3rd app of a category are fainter); always go through `Theme.SlotColor(slot)`. `Categories.Tone` (Work +1; Social, Entertainment −1; Games neutral, the user's choice) makes
  arrows and the chip green for good news, red for bad.
- `AppList`: 44 px rows (the icon, or the first letter, on a round avatar in the app's colour; name line + share bar); columns App, Time, Share, Change (`Comparison.PreviousOf`, null for All time; blank for
  an app with nothing earlier). A row shows its hours milestone only from 90% of the next one (`AppRow.MilestoneClose`).
  Browsers and editors expand into site/doc rows whose `Exe` is a key (`parent␟kind␟name`): guard app actions with
  `row.IsDetail`. A click toggles the row; a double-click undoes that and opens the app's details.
- **Never set `Visible = false` on a control placed directly in `_root`** (a TableLayoutPanel without explicit cells): every
  row below shifts up. Size its row to 0 instead (the folded chart, `chart_folded`, does this). `FitChart` keeps ~170 px for
  the list; the hero row height comes from `HeroPanel.PreferredHeightNow()`.
- Drill down: `ClickBar` (hour/week bars set `_filterBucket`, day bars `ShowDay`), `ClickCategory` (`_filterCat`). `_data` is
  the whole period (hero); `_view` (chart, legend, list) may be one category. A new period drops `_filterBucket`; switching
  Apps/Categories drops both.
- **One home per action**: data actions (backups, export, data folder, delete all) are only on Settings > Data; title rules
  and limits only in Tools. **One period**: a page's period switch is a `RangePicker(app)`, which opens on the main window's
  period or past day and moves the main window when clicked. A number that has a page or a filter behind it is clickable
  (hero facts: `HeroPanel.FactClicks`; days: `DialogUi.Link` + `MainForm.ShowDay`, which closes the pages).
- Rail (`NavRail.cs`, the main window's left edge; no footer): Home, the `Insights` and `Tools` menus, Progress, and Settings at the bottom (Quit is the last Tools item, added in `MainForm.Build`). Insights pages come in groups (`DialogCatalog.Groups`, `CatalogEntry.Group`/`Tab`): one menu item per group opens the page last used in it, and every page of a group shows a pill switch to the others in place of its title (`DialogPage.Tabs`, `MainForm.SwitchPage`: the new page takes the old one's place). No side menus, and Progress is only on the rail. A new dialog is a row in `DialogCatalog` (menu, `Open(id)`, the
  UI test and the `dlg-<id>` picture, taken as a page, follow); a test fails for a `DialogBase` subclass missing from it.
- The `window` and `view` settings are written by the tracker's background flush, not at once.
- **One window** (the user asked: nothing to close twice). Progress and every dialog open as a *page* of the main window
  (`MainFormMenus.cs`, "pages"): the header and rail stay, the body rows are hidden and `_pageHost` takes their cells in
  `_root`. Dialogs are still `DialogBase` forms, written as before; `OpenSingle`/`OpenApp`/`OpenSettings` hand them to
  `ShowDialogPage`, which wraps them in a `DialogPage` (`Dialogs.cs`: Back + title, the form borderless inside, its 18 px
  margin and Close button dropped, scrolling when the window is smaller than the dialog's minimum size; one whose middle scrolls by itself calls `LeastHeight` after `Place`, or a big window size shows two scrollbars side by side). Never call
  `Show()` on a dialog in app code. Pages stack: `Open(id)` replaces what is up, `Open(id, true)` and the other `Open*`
  go on top, Back/Esc pops one. Only the welcome, the tray pop-up, confetti and the setup are windows of their own.
  `DrawToBitmap` (pictures, tests) draws overlapping siblings wrongly, so never lay a page over `_root`.

## Data and tests
- The data files, formats, `data_version` and cache rules: `docs/DATA.md`. Read it before touching `Store*.cs`, `StatKeys`, a setting
  or a file format.
- Writing tests (harness, UI tests, stress, what is not covered, the screen size trap): `docs/TESTS.md`.

## Conventions
- Errors for the user throw `UserException`; everything else goes to `Log.Error`, and background code never throws to the UI.
- Time is `double` seconds. Days are `yyyy-MM-dd` strings compared ordinally. `Fmt.Inv` for anything persisted.
- "Today" = `Tracker.LogicalDay(now, DayStartHour)`: the day starts at 4 AM by default, so 1 AM counts toward yesterday.
- When proposing visual options, show mockups or real screenshots, not ASCII.
- A date that can be from another year goes through `Fmt.ShortDay(day, today)`, which adds the year then. The app's texts are in British spelling (colour, Customise); a menu item or button ends in "…" only when it asks something first, not when it just opens a page.
- `Fmt.Dur` is for display only ("2,031h 05m"): never parse it back or persist it.
- Every multi-choice switch is a `Segmented` pill, tick boxes are `ThemedCheckList`, on/off is `Toggle`: no plain WinForms
  buttons-as-tabs, `CheckBox` or `CheckedListBox`.
- Decided by the user: no sound effects (tried in 2026.12.3.11, removed); Quit lives in Tools and the tray, not in the
  rail; the look is Google's Material 3 (asked for in 2026.12: Google Sans Flex, cards, the rail); Settings rows go on a tab (`SettingsDialog.Groups`, one tab each). Open ideas and dropped ones: `DEV-PLAN.md`.
