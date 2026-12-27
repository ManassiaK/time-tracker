# The windows: files, rules, look

For Claude. Read this before any UI change, then check it in light and dark at 90% (the `screenshots` skill). The rules
for all code are in `CLAUDE.md`; Progress and the badges are in `docs/GAME.md`.

## Sizes, themes, controls
- Every pixel value goes through `Theme.Px(v)` (96-DPI px); hand painting uses `* Theme.S`. Fonts go through
  `Theme.Pt()` or derive from `Theme.*` fonts; never multiply a font by `S`. `S` = DPI × the "Window size" setting
  (90–200, default 120).
- Changing the size, or Windows' light/dark, **rebuilds the main window** (`Program.RebuildWindow` → `NewForm()`): wire
  main-form hooks in `NewForm()`, never keep a reference to the old form. The new one takes over the day, filters and
  pages (`MainForm.HandOverView`) and doesn't come to the front by itself (`ShowQuietly`).
- **The narrowest window** (720 px wide) leaves a page about 500 px: nothing may be cut off there. `CheckPage` narrows the window for
  every page and fails on a control past the edge (in the smallest window, 640 px high); `$env:TIMETRACKER_SHOTS='narrow'` before `tools.bat shots` renders it. `'wide'`: as large as a maximised one. A value
  that may not fit gets smaller letters first (`UI.FitFont`), then an ellipsis.
- Check every UI change in dark and light at 90% (the `screenshots` skill; the user dropped the checks at 200%, a size
  the app still offers). **Dark is the look the user prefers**: design it first, and show it first. It has to
  work on a 4K monitor at ~160% and on a 1440×2560 portrait one.
- **A wide window is one column**: the header, cards and pages are at most `MainForm.MostWide` (1240) wide, centred beside the rail, and
  a page that is a form at most `DialogCatalog.FormWidth` (760; its row goes through `Form(…)`), as in Google's own settings. Pages with
  charts and lists use the whole card. What has to follow the width before the layout belongs in `CardTable.Fitting`, not in `OnResize`:
  there it lays the window out twice a step (a test counts).
- Text is measured with the Graphics it is drawn on, or with `UI.Measure` where there is none: without one `TextRenderer.MeasureText`
  ignores `NoPadding` and says some 14 px too much, and centred labels stand too far left.
- Menus come from `UI.MakeMenu`, filled with `UI.MenuItem`, `MenuHead`, `MenuLine` and `Submenu`, never `new ContextMenuStrip`: Windows works out
  a menu's size from its texts alone, so `ThemedMenu` says how much room there is, and its renderer draws the highlight, the tick
  (`ticks: true` keeps room for it) and the arrow. A name that isn't ours goes through `UI.MenuName` (its &). Combo boxes are `ThemedCombo` (or
  `Ui3.Combo`): a plain `ComboBox` draws a white border and button in dark mode, and a UI test fails for one. Windows
  hides `ShortcutKeyDisplayString` on items with submenus: put that text in `Text`. In button or menu text, `&&` shows
  `&`.
- Every multi-choice switch is a `Segmented`, tick boxes are `ThemedCheckList`, on/off is `Toggle`: no plain
  WinForms buttons-as-tabs, `CheckBox` or `CheckedListBox`.

## Google's shapes (the user asked for them; `TestShapes` checks them)
- **Depth is a lighter tone, never a shadow, a line or an outline.** From back to front: `Window`, `Bg` (the cards),
  `Surface1` (blocks), `Surface2` (boxes, unchosen buttons), `Surface3` (a text box on a block). In dark these are
  Google's own values: #131314, #1E1F20, #282A2C, #333537, #444746. `Accent` with `AccentText` (dark: #A8C7FA with navy
  text) is for what is chosen and for the main button, `AccentSoft` for softer choices.
- **What is chosen stands out by fading the rest** (`Theme.Blend(colour, Theme.Bg, 0.40)`): the category bar, its legend, the chart's bars. No line
  under it. In an open drop-down list the row under the mouse is only lighter, the chosen one has `AccentSoft` and a tick.
- **What can be clicked as a whole shows it**: the hand, and `Theme.Over` under the mouse. A list: `Clickable`; a switch's block:
  `BlockRow.FlipAnywhere`; a fact with a day behind it: `BlockGrid.Opens`, instead of `DialogUi.Link` on its label.
- **What fills up has a see-through track** (`GamePaint.Track`), so it shows on any ground. The level ring, the XP bars and the milestone bar
  have a gap between the two (`Bar(…, apart: true)`), as Google's; no stop dots, and no gap on the small bars of badge cards.
- **`Segmented`** is Google's standard button group: every piece a full pill, chosen or not, 6 px apart as buttons are, and only
  `Accent` tells which is chosen. Not the connected group: beside round buttons its nearly square inner corners look like a mistake.
- **A pill is one all the way**: a radius of half its height, on whole pixels and with `PixelOffsetMode.Half` (`UI.FillRound`
  sets that), or its ends look flat and its edges soft. The keyboard's focus ring lies inside the edge, `UI.RingLine` thick; on a
  filled one in its text's colour (`UI.FocusRing`). `IsPill` in the tests checks a new one. Not pills on purpose: text
  boxes, a form's drop-downs, cards, blocks, fact boxes.
- **Lists, settings and facts are blocks** 2 px apart, round (16) at the ends of the run and nearly square (4) between:
  `UI.FillBlock`. `SimpleList`, `ThemedCheckList` and `TrendList` do it themselves; a setting is a `BlockRow` (title, one
  line, its control), a label with its value a `DialogUi.Fact` in a `BlockGrid`. `UI.ScrollRoom` keeps room for the
  scrollbar only when the rows don't all fit. The app list on Home stays compact, without blocks.
- **An empty list says why** (`SimpleList.EmptyText`) and has no headings meanwhile; one that is the page also has an `EmptyIcon`, in the
  middle. Say it once: Breaks hides its upper list when the line above already says there were no breaks.
- **A list is as tall as its rows** (`HeightFor`): with a form the form is at the top and the button for the rows right under them
  (`ListWithButtons`); of lists one above the other the shorter gets at most 45% when not all fit (`ListFit.Rows`). What is left over
  stays at the bottom of the page. A page of blocks that may be taller than the window goes through `DialogScroll.Of(grid)`; never
  `AutoScroll` on a `TableLayoutPanel` itself, which counts far too much.
- A page's key numbers are a `KeyNumbers`: the number over a small caption, each as wide as its text.
- **Text boxes, drop-downs, button groups and buttons are all `Theme.FieldHeight` tall**, filled, with no outline until
  the keyboard is in them. What goes into a box is its hint (`UI.MakeTextBox(width, hint)`), not a line under it. Text boxes come from `UI.MakeTextBox` (`RoundTextBox` makes the room around its text a
  non-client area: Windows can't centre a line itself). A label beside one is a `UI.FieldLabel`. A drop-down that changes
  something at once is `Tonal` (Settings, the filters of Calendar and Rhythm); one that is part of a form is not.
- **One filled button a page** (`UI.MakeButton(…, true)`): the thing the page is for. The rest are outlined. One that is turned off is grey;
  one that is off because it is at work is `Busy` and keeps a readable text.
- **A message or a question is a card in the middle of the window** (`MsgCard` in `Msg.cs`), which goes dark behind it. Always through `Msg.Show`;
  a question passes its two verbs ("Delete", "Cancel"), never Yes and No. One that deletes or replaces data has
  `MessageBoxDefaultButton.Button2`: Enter is the safe answer. Esc and closing
  always are: Cancel, but Save for the one question whose Enter saves. The card is one window exactly over the
  inside of the app's: it paints a darkened picture of it with the card on top, so no see-through window. With no window on the
  screen it is still Windows' own box.
- **An explaining text is one short line**: the test fails for a setting's line that wraps.
- The rail's icons are outlined, and filled for the page you are on: a new one needs an `<icon>_outline` twin in `Icons.cs`.
- Different from Google on purpose: a chart colour per category, streaks and levels.
- **Everything the mouse explains is one hover card, `HoverTip`** (the user asked: one look, not Windows'): `Surface2` with a
  `Surface3` hairline, a heading in the medium weight, small lines under it, values at the right edge, a dot in the colour a
  line has in the chart. A control calls `HoverTip.Set(this, text)` on every mouse move (null: nothing there), or
  `HoverTip.Attach` for one text; `HoverText.Of` reads "heading\nline\tvalue". Never a `ToolTip`, `ShowItemToolTips` or
  `AutoEllipsis` (a `ClipLabel` says what is cut off, `SimpleList` does it itself), and no line of text that changes with
  the mouse: tests fail for the first three. Only the tray icon's text is Windows' own: the taskbar draws it. **The app list on
  Home shows no card at all** (the user asked: distracting); what a row leaves out is in the app's details.

- **What moves is on one of Google's springs** (`Motion.cs`; the calm "standard" set, nothing bounces). A control has a `Motion` per
  thing that moves, calls `To(target)` and paints from `Value`/`Part`: never a timer of its own. Where something is and how big it is:
  a `Spatial` spring (`Fast`: switches, button groups, the rail's pill, the hover card, which leaves the way it came; `Default`: the
  chart, the list's bars, folding with its chevron). Colour and fading: an `Effects` spring. Progress bars (XP, milestones):
  `Spring.Progress`. Hover highlights are there at once, numbers don't roll, menus just open. `Motion.Possible`
  is false with Windows' "Animation effects" off (`Theme.Animate`), and for a control that can't be seen: then `To` jumps, so the end
  must look exactly like the control without motion. One timer runs only while something moves.
- **Where Google's numbers come from** (checked in December 2026; look there before changing one): the springs and which part takes
  which in androidx `compose/material3` (`Switch.kt`, `ToggleButton.kt`, `Button.kt`, `NavigationRail.kt`, `Tooltip.kt`,
  `ProgressIndicator.kt`, `tokens/StandardMotionTokens.kt`, `tokens/StateLayerTokens.kt`), the ripple's times in material-web
  `ripple/internal/ripple.ts`, a page's slide in material-components-android `transition/` (`MaterialSharedAxis`),
  when to use which on m3.material.io (Motion > Transitions). The app's own: the flame, the level's glow, confetti.
- **Everything that is a button has a `Press`** (`Press.cs`; the user asked for Google's ripple and squeeze): `Down(point)`, `Up()`,
  `Leave()` with the mouse, `Clicked()` in `OnClick` (the keyboard's wave comes from the middle), `Paint` over its colour and under
  its text, `Corner(usual, pressed)` for its shape. Only buttons and the pieces of a `Segmented` change shape; the side menu, the
  level, switches, filled drop-downs and quest boxes only wave. Rows, charts and menus don't.
- **Nothing in the header moves when the status text changes** (the user saw it): what fits beside it depends on the window's
  width alone (`FitHeader`).
- **From page to page goes through `MainForm.ChangePage(way, change)`** (`PageFade`, a picture of the old page over the window):
  `Way.Top`, another part of the app (the rail, its menus, a group's pills): the old page fades straight into the new one in 0.2 s.
  Not Google's "fade through" (the old one out, then the new one in): over the bare ground a dark window blinked black (the user saw it:
  "jarring and janky"). Only how solid the picture's window is changes, which is Windows' compositor's work: **never paint the whole
  page at a step of a fade**, at 4K that alone takes longer than the step. **The picture and how solid it is go to Windows in one
  step** (`UpdateLayeredWindow`, before the window is shown): a layered window that waits for its first `WM_PAINT` is solid black until the
  UI thread has made the new page (the user saw it: "it still flashes"). **The steps have a thread of their own**, one for each picture of
  the screen (`DwmFlush`): the UI thread is still busy then, and its timer makes 64 steps a second, too few for a fast screen. The tests'
  hidden desktop shows none of this, as Windows never puts that one together (`docs/TESTS.md`).
  `Way.Forward`, one step deeper (`ShowDialogPage`, `Open(id, true)`), and `Way.Back` from there: the old page goes, then the new one comes, and both slide 30 px. What slides is a
  picture of the new page, taken once it is all in place, so its bars are full at once; it does paint, so in a window over half a 4K
  screen it only fades (`MostSlide`). Changes inside a change count as one, and one that comes while a fade runs goes on from what is
  on the screen.
- **A main window that comes is cloaked until it is painted** (`MainForm.SetVisibleCore`, `Theme.Cloak`): Windows shows a window at once
  and each part of it white until its turn comes, a white flash in dark mode.
- **What moves on a page that is just coming paints only itself** (the level card: its ring and its bar, not the card), and a `SimpleList`
  gets its rows with drawing off: with it on, a long list alone held the page up for a fifth of a second.

## The window and its pages
- **The window may not exist** (the user asked: heavy while open, minimal in the background). Closing it hides it and
  calls `MainForm.ClosedToTray` (hiding while closing raises no `VisibleChanged`); two minutes later
  `Program.FreeWindow` disposes it with its pages, drops the views' caches (`Service.DropViewCaches`) and gives the
  memory back (`WinPlatform.GiveMemoryBack`); a start with Windows builds none. Background chores (notices, the game's
  replay, the share file) must not keep the whole history around: `UsageStore.SecondsByApp`, `Rows(…, keep: false)`.
  `Program.Window()` builds it when something shows it or opens a page, `Program.Live()` is null without one (a
  refresh that only matters if it is up), and other threads reach the UI thread with `OnUi`, never through the window.
  So: the tray, notices and the quick glance work without it (the glance has its own colours and icons), and nothing
  may hold a disposed window. A menu, timer or event handler the window creates is disposed in `MainForm.Dispose`;
  `TestPages` fails when anything still holds it.
- **One window** (the user asked: nothing to close twice). Progress and every dialog open as a *page* of the main
  window (`MainFormMenus.cs`, "pages"): the header and rail stay, the body rows are hidden and `_pageHost` takes their
  cells in `_root`. Dialogs are still `DialogBase` forms, written as before; `OpenSingle`/`OpenApp`/`OpenSettings`
  hand them to `ShowDialogPage`, which wraps them in a `DialogPage` (`Dialogs.cs`: Back + title, the form borderless
  inside, its 18 px margin and Close button dropped, scrolling when the window is smaller than the dialog's minimum
  size; one whose middle scrolls by itself calls `LeastHeight` after `Place`, or a big window size shows two
  scrollbars side by side). Never call `Show()` on a dialog in app code. A page that shows numbers another page can
  change refills in `DialogBase.Again()`, called when it is on top again. One with typed fields says so in `Unsaved` and saves
  in `SaveTyped`: closing asks first. Esc belongs to an open drop-down first (`UI.DropDownOpen`), then to the page, then to
  Home's filters. Pages stack: `Open(id)` replaces what is up,
  `Open(id, true)` and the other `Open*` go on top, Back/Esc pops one. Only the welcome, the tray pop-up, confetti,
  the message card and the setup are windows of their own. `DrawToBitmap` (pictures, tests) draws overlapping siblings wrongly, so never
  lay a page over `_root`.
- Rail (`NavRail.cs`, the main window's left edge; no footer): Home, the `Insights` and `Tools` menus, Progress, and
  Settings at the bottom (Quit is the last Tools item, added in `MainForm.Build`). Insights pages come in groups
  (`DialogCatalog.Groups`, `CatalogEntry.Group`/`Tab`): one menu item per group opens the page last used in it, and
  every page of a group shows a pill switch to the others in place of its title (`DialogPage.Tabs`,
  `MainForm.SwitchPage`: the new page takes the old one's place). No side menus, and Progress is only on the rail. A
  new dialog is a row in `DialogCatalog` (menu, `Open(id)`, the UI test and the `dlg-<id>` picture, taken as a page,
  follow); a test fails for a `DialogBase` subclass missing from it.
- **Never set `Visible = false` on a control placed directly in `_root`** (a TableLayoutPanel without explicit cells):
  every row below shifts up. Size its row to 0 instead (the folded chart, `chart_folded`, does this). `FitChart` keeps
  ~170 px for the list; the hero row height comes from `HeroPanel.PreferredHeightNow()`.
- The `window` and `view` settings are written by the tracker's background flush, not at once.
- **One home per action**: data actions (backups, export, data folder, delete all) are only on Settings > Data; title
  rules and limits only in Tools. **One period**: a page's period switch is a `RangePicker(app)`, which opens on the
  main window's period or past day and moves the main window when clicked. A number that has a page or a filter behind
  it is clickable (hero facts: `HeroPanel.FactClicks`; days: `DialogUi.Link` + `MainForm.ShowDay`, which closes the
  pages). Settings rows go on a tab (`SettingsDialog.Groups`, one tab each).

## The main view
- **`ChartControl.Axis` and `TimelineControl.Axis` must be the same `HourAxis`** (set in `RefreshAll`): never
  place hours with `i/24` math, use `Left`/`Width`/`At`/`SlotAt`. It follows the day (`HourAxis.Fit`, the user asked): the
  hours used share the room, each run of unused ones and those still to come fold up into a tinted strip (`IsNarrow`),
  and today's hour in progress widens as it passes. It is made from the day's whole summary, so a category filter doesn't
  move the hours. With `fit_hours` off, or an empty day, only the night hours (default 0–8) are narrower. A chart with room
  labels its quarters ("9:15"). Pictures: `main-early` (a day two hours old), `main`, `main-pastday`.
- **A refresh keeps what is under a resting mouse** (it comes every two seconds): only another period clears a chart's hover.
- The contents of the three cards start and end 20 px from the card's edge (`CardPad`, `HeroPanel.PadX`); the hours begin at
  `ChartControl.PlotLeft`, which the timeline shares. Within a week the bars are called Mon to Today.
- A bar split into parts is laid out by `SplitPart.Lay` (Home, the tray pop-up): a part too short to be round is a dot. A legend shows whole
  entries only and ends in "+2 more", whose hover card lists the rest; the hero's entries do what the parts of its bar do.
- Beside Apps / Categories stands a `ListNote`: `Hint` for a how-to, `Say` for a filter or an undo, with a chip to click. It never wraps.
- Category colours are fixed (`MainForm.CategorySlot`: Work blue, Games orange, Browsing green, Entertainment amber,
  Social pink, System blue-grey (`Theme.SystemSlot`), Other grey). In the Apps view an app takes its category's
  colour: its slot is the category slot plus `Theme.ShadeStep` × 0–2 (the 2nd and 3rd app of a category are fainter);
  always go through `Theme.SlotColor(slot)`. A page about one app or
  category paints its calendar and rhythm in that colour (`Tint`). `Categories.Tone` (Work +1; Social, Entertainment −1; Games neutral, the
  user's choice) makes arrows and the chip green for good news, red for bad.
- `AppList`: 44 px rows (the icon, or the first letter, on a round avatar in the app's colour; name line + share bar);
  columns App, Time, Share, Change (`Comparison.PreviousOf`, null for All time; blank for an app with nothing
  earlier). A row shows its hours milestone only from 90% of the next one (`AppRow.MilestoneClose`). Browsers and
  editors expand into site/doc rows whose `Exe` is a key (`parent␟kind␟name`): guard app actions with `row.IsDetail`.
  A click toggles the row; a double-click undoes that and opens the app's details.
- Drill down: `ClickBar` (hour/week bars set `_filterBucket`, day bars `ShowDay`), `ClickCategory` (`_filterCat`).
  `_data` is the whole period (hero); `_view` (chart, legend, list) may be one category. A new period drops
  `_filterBucket`; switching Apps/Categories drops both.

## Files
- **`MainForm.cs`**: Main window: fields, `Build` (layout, the rail and its menus, `UpdateRail`), placement, drill
  down, period state, window state.
- **`MainFormRender.cs`**: `RefreshAll` → `RenderGame`/`RenderHero`/`RenderList`/..., news and `Celebrate`,
  `FitHeader`.
- **`MainFormMenus.cs`**: List actions, `BuildCategoryMenu`, `Open(id)` and the few `Open*` shortcuts, `ExportCsv`.
- **`DialogCatalog.cs`**: Every single-open dialog and rail menu item, in order: a new dialog is one row (menus, UI
  tests and pictures read it). `CatalogEntry.Hidden`: the menu leaves the item out while it says so (Phone, while the exe
  knows no relay's address); `Open(id)`, the tests and the pictures still have it.
- **`NavRail.cs`**: The rail on the left (`NavRail`, `RailButton`: Home, Insights, Tools, Progress; Update, only when
  one is found, and Settings at the bottom; `MainForm.UpdateRail` lights the one in use) and the cards:
  `CardTable.AddCard` paints a rounded card behind a run of `_root`'s rows, `CardPanel` (the page host), `PillRow`.
- **`Hero.cs`**: `HeroPanel` (total, "vs before" chip, facts, category bar, on a card tinted by the two biggest
  categories) and `Segmented` (the button group).
- **`ChartControl.cs`, `TimelineControl.cs`, `AppList.cs`, `Controls.cs`**: The hourly chart (+ `LegendControl`), the
  timeline strip, the app list (+`AppRow`, and `CellBuffer`, which its cells are drawn in: GDI+ is slow on Windows' own buffer for a list); `Controls.cs`: `Toggle`, `SimpleList` (`EmptyText` says why a list is
  empty; `Align` puts number columns on the right, `NeedsRow` turns a button off while no row is selected), `ListTail`
  (paints under the last row of a ListView: Windows draws column lines there), `ThemedCheckList`, `RoundTextBox`,
  `ThemedCombo`, `BlockRow`, `BlockGrid`, the `UI` factory and its drawing helpers (`UI.FillBar`: chart bars,
  `UI.FillRound`, `UI.FillBlock`: rounded blocks; use them instead of `FillRectangle`).
- **`Press.cs`**: What a click does to a button: squarer corners and Google's ripple.
- **`Motion.cs`**: What makes things move: `Spring` (Google's), `Motion` (a number on a spring), `PageFade` (from page to page).
- **`HoverTip.cs`**: The hover card: `HoverText`/`HoverRow` (what it says), `HoverTip` (when and where it shows; `Live` is off in
  tests and pictures, which read `TextOn`/`CardOn`), `ClipLabel`. Pictures: `main-hover`, `hover` (every kind of card).
- **`SlimScroll.cs`**: The app's scrollbars, a thin thumb and no track: `SlimLook` (the drawing, `Gutter` = the width
  taken from the content, use it instead of `SystemInformation.VerticalScrollBarWidth`), `SlimBar` (a control, for
  hand-painted lists), `SlimScroll.Attach(control)` (replaces the native vertical scrollbar of a ListView or an
  `AutoScroll` panel; horizontal ones stay native).
- **`Calendar.cs`**: Insights > Calendar: `CalendarStrip` (a column per week, a year always fits), `CalendarDialog`; `Shades`, what it and the
  Rhythm grid share (the ring under the mouse, the Less to More scale).
- **`Glance.cs`**: The tray pop-up. Its `Game` field hides the `Game` class: write `TimeTracker.Game.X` there.
- **Dialogs**, by topic:
  - `Dialogs.cs`: `DialogBase`, `ListDialog` (note, period switch, list: the small Insights lists), `DialogPage`, `DialogUi`,
    `RangePicker`, `Ui3`; `AppDialog` (the app hub: Overview / Time per day / Window titles), `CategoryDialog` (a category's
    hub, from the Categories view) and `OverviewPanel`, the Overview both share.
  - `DialogsSettings.cs`: Settings (a long tab is split into runs, each under a heading: `SettingRow.Run`); `DialogScroll`; `EdgeLabel`, a text
    without the room WinForms leaves around it.
  - `DialogsRecords.cs`: `ListWithButtons`, Limits, Records, Backups, What's new.
  - `DialogsInsights.cs`: Games, Sites, Input and heatmaps, Search; `ListFit`, the heights of lists one above the other.
  - `DialogsTools.cs`: Focus, Rules, `ReportDialog` (Day/Week/Month/Year with ‹ ›, opened by `MainForm.OpenReport` from the
    summary and recap notices).
  - `DialogsTrends.cs`: `TrendChart`, `TrendList`, `TrendNotesView`; `RhythmGrid`, `RhythmDialog`.
  - `DialogsBreaks.cs`: Breaks, Other screens, Calls & sound.
  - `DialogsPhone.cs`: Tools > Phone (`PhoneDialog`): blocks that lay themselves out (`PhonePage`, `PhoneBlock`), and the code
    (`QrView`: black on white in both themes, whole pixels per module). It does no network and keeps nothing: twice a second
    it shows what `Service` says (`PhoneStatus`, `PhoneCodeNow`), and `PhoneLink.Now` has a run at once. The code goes, and is
    taken back from the relay, after two minutes, with the page, and with the window. What it says is sent and what isn't is
    `Service.PhoneGets` and `PhoneKeeps`: true to `docs/phone/PROTOCOL.md`, section 3, and word for word in
    `README.txt` (`TestDocs` compares).
  - `DialogsWelcome.cs`: the first-run welcome (`Service.WelcomeDueAtStart`, shown once from `Program.ShowWelcome`).
  - `StepPage.cs`: how the welcome and every page of the setup (`SetupWizard.cs`) look: tile, large heading and a line on the
    left, `BlockRow`s on the right, the filled button last in the lower right corner. The size is the same for every page
    (`WidthPx` x `HeightPx`): a page has room for about four blocks. `Row` makes a block, `Done` puts everything in its place,
    `Stack` again after a text changed.
- **`Theme.cs`, `Fonts.cs`, `Icons.cs`**: Google's Material 3 look. Colours: `Window` behind the cards, `Bg` the
  cards, `Surface1` to `Surface3` one tone up each, `Accent`/`AccentSoft` (filled and tonal), `Good`/`Bad`/`Warn`
  (`GoodSoft`: the chip's green container), `Series` (Google's chart colours). Fonts (`Base`, `BaseBold`, `Hero`...)
  are Google Sans Flex: `Fonts.cs` (`AppFonts`) loads `assets\fonts` (three weights, SIL OFL, resources in every build
  script like the site icons) from memory, never installed, Segoe UI if that fails. GDI+ can't turn such a font's
  handle back into a `Font`: .NET then gives up an owner-drawn list header, so `HeaderFiller` gives headers a system
  font. `Icons.cs`: Material icons as SVG path data (`Icons.Draw`/`DrawCentred`) for the rail, chips and buttons
  (`RoundButton.Icon`, `UI.MakeIconButton`). `Px`/`Pt` scaling, `Animate` (Windows' "Animation effects" switch; off in
  tests and pictures: check it before moving anything).
