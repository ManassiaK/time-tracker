# Changelog

Versions are dates: year.month.day of the release (a second one that day gets .2). The version shows at the bottom
of Settings. Newest first.

## 2026.12.27.4
- Going from page to page no longer flashes black, and the fade runs evenly, also while the new page is still loading.
- Opening the window from the tray no longer flashes white: it appears once all of it is drawn.
- Games: the page opens in about half the time when there are many sessions.

## 2026.12.27.3
- Big windows: the app is one column in the middle of the window instead of stretching across the whole screen. Settings and other forms
  are a narrower one. In a tall window the chart gets taller.
- Messages and questions are a card in the middle of the app's window, in its own look, instead of a white box from Windows. Where
  something would be deleted, both Enter and Esc keep it.
- Home: the three cards line up, and the last seven days are called by their weekday. A list of names that doesn't fit ends in "+2 more"; hover
  over it for the rest. Choosing an hour fades the others, and a small tag beside Apps / Categories says what the list shows: click it
  to show everything again.
- Home: what you hover over in the chart stays lit when the numbers count on. It went dark every two seconds.
- Menus: all of them look the same now, the tray's too. The menu key or Shift+F10 opens the menu of the selected app.
- Lists are as tall as their rows, with their buttons right under them, and an empty page says why it is empty.
- Settings: a click anywhere on a row turns its switch. The long tabs have headings.
- Daily limits and Title rules: the boxes to fill in are at the top, with an example in each empty one.
- Records: a click anywhere on a day's row opens that day. So does one on the busiest day in Reports, and on the first and last day of a game.
- Progress: a bar shows how much is left as well as how far you are, a badge's tier can be read on every card, and the pictures
  under Customise are tidier.
- Insights: the numbers on Trends show when you hover over a month, an app's year and week are in its category's colour, and a game's
  sessions over noon or midnight are no longer cut off.
- Keyboard: Tab goes round every page and reaches the Back arrow.
- Fixed: a right-click no longer turns a switch, no scrollbar shows on a page that fits, and the first and last time of a day are
  whole in a narrow window.

## 2026.12.27.2
- Movement: a click in the side bar fades the old page straight into the new one. Before, the window went dark for a
  moment in between, and in a large window the steps were uneven. A second click on the way no longer makes it jump.
- Pages: they open faster (Games and Settings in about half the time) and stand still once they show. Progress starts at
  the same height as every other page.
- Buttons: the ones in a group, such as Today, 7 days and 30 days, are round pills now, chosen or not. So is the
  "more than the day before" note, on Home and in the tray's quick look.
- App list: it is drawn faster, so changing the period is smoother.
- Welcome and setup: a button no longer covers the last block, such as the "Start with Windows" switch of the welcome.
- Progress: the rewards on the way to your next levels show again in a window of the usual size.
- Lists: no stray scrollbar stays under them after you make the window narrower.
- Small things line up: "Pause tracking" and the dot at the top, the words in the menus, the calendar's year, the text
  in drop-down lists. Bars, switches and pills have clean edges, and the keyboard's focus ring shows on every button.

## 2026.12.27
- Badges: six go one tier higher, for when you are through with them: Big Day (15 hours in a day), Keyboard Warrior
  (60,000 keys in a day), Juggler (3,072 app switches in a day), XP Olympian (12,500 XP in a week), App-habet (an app
  for every letter, A to Z) and Quest Tourist (all 8 kinds of quest). Every badge you have stays.

## 2026.12.26
- Phone: Tools > Phone puts today's time, your history and your progress on your phone, in its browser. It is off until
  you choose "Set up" there; then show a code and scan it. The phone only shows, it can't change anything here.
- Phone, your privacy: what is sent is encrypted, and only a phone you paired can read it. The page in Tools > Phone
  lists what the phone gets and what never leaves this PC. "Turn off" deletes the online copy, and so does removing Time
  Tracker together with your tracked time.
- Games: RPG Maker games go by their own name instead of "RGSS3 Player" or "mkxp-z". A game you play with mkxp-z is one
  app with the game itself, and the time it already has moves there.
- All time: on the very first day it shows that day's numbers instead of stopping with an error.

## 2026.12.23
- App list: moving the mouse over an app no longer pops up a card. A daily limit is on the row as before, and the next
  hours milestone is in the app's details (double-click the app). The chart, timeline and badges keep their cards.

## 2026.12.22.2
- Chart: a day's chart and timeline now fit the hours you used. Hours without any fold up into a thin strip, and the
  hour in progress grows as it passes. Settings > Display > "Fit the chart to your hours" turns it off.
- Look: closer to Google's apps, dark mode first. Switches are button groups with a filled choice, lists and settings
  lie on rounded blocks, and depth comes from lighter tones instead of lines.
- Movement: switches, buttons, the side bar, pages, the chart and the progress bars move on Google's springs. Buttons
  ripple and get squarer under a click. Nothing moves when "Animation effects" is off in Windows.
- Hover: everything the mouse explains is one card in the app's own look, instead of Windows' tooltips. The calendar's
  lists the biggest category first, and "How you earn XP" is a small table.
- Setup: install, update and remove look like the app. It can bring your tracked time along from another PC, repair an
  install, or go back to its version, and it no longer freezes while it works. If you delete your tracked time while
  removing, it goes to the Recycle Bin.
- Updates: "Update now" gets the newest version even if it came out after the daily check, needs no more clicks, and
  opens Time Tracker again. A copy you run from a folder of your own is updated where it is.
- Your data: a restore cut off by a power cut no longer leaves half your data: the next start offers to bring it back.
  Deleting and restoring stop and say so when the safety copy can't be complete. Forgetting old window titles asks
  first and keeps a copy.
- Counting: a maximized window no longer counts as full-screen, a quiet minute in a video isn't time away, keys aren't
  counted while paused, "Until I resume" lasts over a restart, and an app that updates itself into a new folder stays
  one app.
- Numbers: a running week, month or year is compared with the one before up to the same time of day, averages only use
  days that were recorded, and dates from another year say which year.
- Limits: a limit notice isn't repeated after a restart, and the limits streak starts with your first limit.
- Notifications: the weekly recap, app milestones, and levels and badges each have a switch in Settings.
- Fixed: on the first day of use the app kept a processor core busy while its window was open. Launchers (Epic, EA,
  Battle.net) are no longer listed as games in Year in review. The saved player card has smooth text in light mode.

## 2026.12.22
A round of fixes, from reading the code through.
- Backups: a restore that can't finish (a file in use, a full disk) now leaves your data as it was. Before, files could
  be missing from the data folder.
- Backups: Undo no longer adds time a second time after you restore a backup or delete all data. After restoring an older
  backup, apps get their names and icons back without a restart, and the backup's own settings apply at once.
- Timeline: removing a stretch of time also takes away the project time that went with it.
- Reports: today is compared with yesterday up to this time of day, not with all of yesterday. A year's busiest day also
  counts apps you no longer track, as its total does.
- Quests: a swap late in the day gives a quest you can still do, not one whose time has passed.
- Websites: Edge titles such as "Tips and Tricks - Reddit and 3 more pages" keep their site's name.
- Window: when Windows switches between light and dark while the window is minimized, it stays minimized. A maximized
  window opened from the tray after minimizing is maximized again.
- Updates: a check made while offline is tried again in an hour, not a day later.
- Time no longer goes to the wrong app when Windows gives a closed program's id to another one, and an error while adding
  up your XP can't count days twice.

## 2026.12.20.7
- Quests: a simpler set, from the day after you update. Each day has one quest for play or variety (an hour of games,
  5 apps, 5 websites or 15 minutes in 3 categories), one break (15 minutes, or three of 10 minutes) and one daily habit
  (start the PC by your usual time, or type about your usual number of keys). No more Work or focus quests. Today and
  every day before keep their quests, so your XP, level and badges stay as they are.
- Quests: each has its own picture in a ring that fills as you go, and turns green with a check when it's done; the dots
  at the top of the window fill the same way. Every quest is worth 50 XP, said once above the row.
- Quests: click one on Progress to swap it for another, once a day. A quest with a time ("start by 9 AM") says when it
  closes, and Progress says when the next quests come.
- Badges: Work Quest Master stops with the Work quests. You keep the tiers you earned, and it no longer shows if you never
  earned one. Quest Tourist now asks for up to 7 kinds of quest (from 11).

## 2026.12.20.6
- Fixed: the round and outlined buttons (Back, the arrows beside the day, "Save card as image..." and the others)
  showed scraps of other parts of the window around them. They now show what is behind them, and the keyboard's focus
  ring around them is no longer cut off at the edges.

## 2026.12.20.5
- A new look, after Google's apps: Google's own font (built in, nothing to install), Google's colours in light and dark,
  and the summary, chart and app list on rounded cards.
- A bar down the left of the window takes you around: Home, Insights, Tools, Progress and Settings, plus Update when
  one is waiting. It lights up the page you are on, and replaces the row of buttons at the bottom.
- Round letters for apps without an icon, rounded buttons and switches, and arrow icons for what went up or down, in
  the window and in the tray's quick glance.
- Badges: every badge has a hand-drawn picture of its own, on a new medal in its tier's colour.

## 2026.12.20.4
- Website icons: websites show their own icon, as in a browser tab: in the app list when you open a browser's sites,
  on Sites & docs and in Limits. The icons are built in, nothing is downloaded; a site without one shows its letter.
- Time Tracker knows 580 websites by name (from about 140). A site you already use keeps the name it has in your data.
- Sharper app icons, and an app you uninstall keeps its icon instead of turning into a letter.
- Over 1,200 programs are sorted into a category on their own (from about 600), and games that go by a code name
  (TslGame, r5apex) get their real names.

## 2026.12.20.3
- Lighter in the background: two minutes after you close the window, Time Tracker lets go of it and gives its memory
  back to Windows, and when it starts with Windows it builds no window until you open one. Task Manager shows less
  than half the memory it did, and it no longer creeps up while the app sits in the tray.
- Fixed: after a change of window size or theme, the old window could stay in memory.

## 2026.12.20.2
- Settings > Data: "Keep window titles" now says that websites are always kept. Forgetting old window titles never
  takes away your time per website: it is kept for good, like your time per app.

## 2026.12.20
- Your data: every save is now forced onto the disk before it replaces the old file, so a power cut or a crash of Windows
  right after a save can no longer leave a month's file blank.
- Settings > Data: "Delete all data", and deleting all of one app's time, first save a "before delete" copy. Backups
  lists it at the top, with the "before restore" copy, so either can be brought back from the app. Restoring the
  "before restore" copy now swaps back to the data you had, instead of restoring nothing.
- Backups go back further: every day for the last 14 days, then the last one of each week for 8 weeks and of each month
  for a year. The extra copy in a folder you pick keeps the same ones.

## 2026.12.19
- Settings > Data: a new "Summary for other apps" switch, off unless you turn it on. While it is on, Time Tracker saves
  summary.tsv in its data folder about three times a day: your time on each day for every game, app, coding project and
  website, so a program of your own (a hobby log, a spreadsheet) can read it. It stays on your PC: nothing is sent. Turning
  it off deletes the file.
- Settings: the rows of a tab scroll properly when the window is too small for all of them, instead of running into
  each other at large sizes.

## 2026.12.17.3
- Progress: hover over anything on your player card for more about it. A badge in the Highest or Newest row shows the
  same tiers and progress as its card in the badge list; the level ring shows your XP and next reward; the streak its
  best and your freezes; the hours when tracking started; the top app its hours and share; the title where its words
  come from.

## 2026.12.17.2
- Closing the window no longer shows the "Still tracking in the background" notification. Time Tracker goes on counting from
  the tray as before, and the other notifications are unchanged.

## 2026.12.17
- Progress: your player card shows the badges you earned last in a "Newest" row under your highest ones, with their tier
  and when you got them. The saved image of the card has them too. The card is also about 15% shorter.
- Progress: today's quests are one row of small boxes instead of a list, so the badges get more room. Hover over a quest
  for its full text.
- Progress: scrolling down into the badges slides the rewards and quests out of the way; scrolling back up to the first
  badge brings them back. If you drag the scroll bar, they move when you let go. The page now always opens at the top.

## 2026.12.16
- Private windows: pages you open in a Chrome Incognito window are left out again. Chrome's window title doesn't say that
  it is private, so they were recorded like any other page. The app now asks the browser itself, and a window that can't
  answer yet counts as private. Guest windows are left out the same way. Pages recorded before this update stay in your
  data.
- Websites: in Chrome, Edge and similar browsers they are now read from the address bar instead of guessed from the tab
  title, so far fewer end up under "Other sites" and website limits miss less time. Only the site's name is kept, never
  the full address. No browser extension is needed. Firefox still uses the tab title.
- Websites: well-known sites have their usual name, any other its domain (arxiv.org). A site keeps the name it already has
  in your data where the two match, and a limit you set on a website goes on counting.
- Settings opens in about half the time.

## 2026.12.15.2
- Progress: the badge list starts with "Recently earned", the badges you got last, with their medal, what each was for
  and when, and how many you earned in the last 7 days. Badges about your setup (renaming an app...) have no date, so
  they are not in it.
- New badges: the card in the window shows the badge's medal and tells more: which tier it is and how long it took since
  the one before, your first badge of a tier, the next tier's goal, and how much of the collection you have. It stays up
  for 10 seconds instead of 6. The Windows notification says the same in text.
- A level-up that comes with a badge now says what the badge was for too, not only its name.

## 2026.12.15
- Main window: the total sits on a coloured card. It takes its colours from the two categories with the most time, so a
  work day looks blue and a gaming day orange.
- Chart and Trends: the bars have round tops and are a little lighter at the top. In the main window they grow in when
  you pick another period, unless animation effects are turned off in Windows.
- App list: every icon sits on a tile in its app's colour, in place of the small dot next to it. An app without an icon
  shows its first letter there.
- Switches: the selected choice (Today, 7 days, Apps...) is in the accent colour, on every page.
- Timeline and tray pop-up: the coloured blocks and bars have round corners.

## 2026.12.13.2
- Look: slim scrollbars everywhere, a thin thumb with no track, in place of the wide Windows ones. The wheel and the
  keys scroll as before; the thumb can be dragged, and a click above or below it jumps there.
- Look: one arrow shape on Back, the Insights and Tools buttons, the day, year and report arrows, combo boxes, list
  rows, badge groups and the switch that folds the chart. The day arrows of the main window look like every other button.
- Focus: the page no longer has a second margin and a Close button next to Back.
- Badges: a long level name no longer runs under the level dots of a badge.
- Pages: the note at the top of every page wraps at the same width.
- Keyboard and mouse: the click map sits under its heading and fills only your real screens.
- Categories view: the first column of the list is headed "Category".

## 2026.12.13
- Starting up: with years of history the app starts several times faster and takes much less memory. In a test with ten
  made-up years of heavy use, reading the data went from 2.3 seconds to about 0.4, and the memory for it from about
  370 MB to about 110 MB.
- Starting up: the window no longer waits for the level, quests and streak to be counted. With a long history they
  appear in the header a moment after the window.
- Window titles older than 13 months now stay in their files instead of in memory. Nothing is deleted: an app's Window
  titles list and Search still show them.
- Updates: "Update available" now opens Settings on the tab with "Update now"; before, it could look as if nothing
  happened.
- tracker.log gets a line at every start: how many days were read, how long it took and how much memory they take.

## 2026.12.12.2
- Daily limits: a limit can hold every day, on weekdays only or at the weekend only, and a website in any browser can
  have one too (both on Tools > Daily limits). In the app list an app with a limit shows "20m / 1h" with a small ring,
  amber when close and red when past; right-click an app for "Set daily limit…".
- Categories: double-click a category (or "Details…" in its menu) for its own page: its apps and total, a daily limit
  for all of them together, and the overview an app has (this year's calendar, when in the week you use it, best day,
  longest session, top websites and documents).
- Chart: a single day shows quarter hours, placed where the timeline saw each app, instead of whole hours. Clicking a
  bar still narrows the list to that hour. Other periods keep their bars.
- Projects: Insights > Sites & docs lists time per project, the workspace or folder your editor's title names (VS Code,
  Visual Studio, JetBrains, Sublime, Zed, Notepad++), added up across editors. Counted from this version on.
- Settings > Data: "Keep window titles" can forget titles older than 1, 3, 6 or 12 months (the time stays), and "Data
  size" shows how much your data takes on disk.

## 2026.12.12
- Shortcut key: Settings > General can turn on Ctrl+Alt+T, which opens the quick look at today from any app, like a
  click on the tray icon.
- Focus: while a focus session runs, the window's header leads with the time left ("Focus · 18:32 left"), and the quick
  look from the tray has a button to start a 25-minute session or stop the one running.
- Pages: Sites & docs, Keyboard & mouse, Search, Records and Reports now read like the other pages: the note first, then
  the period switch, the content, the buttons.
- Calendar: the switch over the year offers every category you have, custom ones too, not only Work and Games. The year
  is shaded in that category's colour, and hovering a day lists every category with a minute or more.

## 2026.12.10
- Games: a game whose program file is generic (game.exe) and whose folder says nothing either (a code, a hash, a
  Store package folder) now gets its real name from Steam's own records for that install folder, from the Apps
  list Windows keeps, or, failing those, from its window title with version numbers and brackets removed. A
  folder that only looks like a code never names a game any more.

## 2026.12.9
- Games: two games whose program file has the same generic name (Steam ships several as game.exe) are two apps
  again. Before, the second one's time was added to the first, and its icon took the first one's place. Time already
  recorded that way stays with the game it was named after; the other game gets its own entry the next time it runs.

## 2026.12.8.2
- Insights: the menu is shorter. Over time (calendar, trends, rhythm), Where it goes (sites, games, other screens,
  calls) and Habits (records, breaks, keyboard) each open one page with a switch at the top to move between them.
  A group opens on the page you used last. The "More" side menu is gone.
- App details: opens on an Overview of that app: its total, days used, best day (click to open it), longest
  session, this year's calendar, when in the week you use it, and its top websites and documents. Time per day and
  Window titles are one click away on the same switch.
- Reports: one page for a day, a week, a month or a year, with arrows to step back. It shows the total, the change
  against the same days before, the daily average, the busiest day, the longest session, top categories and top
  apps, and can be printed. The end-of-day notification and the Monday recap open it; the old weekly recap window
  is gone.
- Timeline: hovering a gap says what it was, e.g. "1:05 PM – 1:17 PM · Break · 12m", or "Away" for two hours or
  more.
- Pages follow the main window's period: Sites & docs, Keyboard & mouse, Other screens and Calls open on the
  period or day the window shows, and picking another one there changes the window too.
- Settings: a new Data tab holds Backups, Export CSV, the data folder and Delete all data. Tools no longer repeats
  them.
- Clickable numbers: the busiest hour, day or week drills in, the most used app opens its details, and a day in
  Records opens that day.
- Undo: also takes back a category change and Stop / Track again.
- Dark mode: the scrollbar on the app Overview is dark too.

## 2026.12.8
- Start with Windows: Time Tracker now always starts quietly in the tray when you sign in. Before, the window could
  pop up if Windows started it twice (for example from a second startup entry). Opening it yourself still brings
  the window forward.

## 2026.12.7
- Categories: far more apps sort themselves, so very little is left in Other. Time Tracker now knows about 600
  common programs, recognises Windows' own tools, and reads hints in an app's name and folders (an installer, a
  player, a studio, a known publisher). Other is only for apps it really can't place. Categories you picked
  yourself stay as they are; guessed ones are re-sorted for past days too.
- What's new: after an update, one notification says in a sentence what changed. Click it, or open Tools > What's
  new, to see the last few updates. A new install says nothing.

## 2026.12.5.7
- App names: games whose program file is just "game.exe", "launcher.exe" or similar (some games
  on Steam, many Unreal games) no longer show up as "Game". They are now named after the folder they
  are installed in, e.g. the game's folder in your Steam, Epic, GOG or Xbox library. A "Game" you already have
  shows the new name right away; names you set yourself are kept.

## 2026.12.5.6
- Updates: when a newer version is out, an "Update available" button now shows at the bottom of the main window,
  next to Settings, until you update. Click it to open Settings, where "Update now" installs it. Before, there was
  one notification and after that you had to look in Settings.

## 2026.12.5.5
- One window: everything that used to pop up as a separate window now opens inside the main window, like Progress
  does. That is every Insights and Tools page (Records, Calendar, Trends, Games, Sites, Keyboard & mouse, Search,
  Rhythm, Breaks, Other screens, Calls & sound, Reports, Focus, Daily limits, Title rules, Backups), Settings, an
  app's details, the weekly recap and Customize. Back (top left) or Esc returns; Customize returns to Progress.
- Only the first-run welcome, the tray pop-up and Windows' own file and question boxes are still separate.

## 2026.12.5.4
- Progress: it now opens inside the main window instead of as a second window. Click the level in the header (or
  Insights > Progress & badges) to see it, and Back, Esc or the level again to return to your tracked time. One
  window to close instead of two.

## 2026.12.5.3
- Safer updates: every release is now signed with a key that is kept off the internet, and Time Tracker only offers
  an update that carries that signature. Someone who broke into the downloads page could no longer push a fake
  update to your PC.

## 2026.12.5.2
- Safer: Time Tracker and its setup file now load Windows' own libraries only from the Windows folder. Before, a
  look-alike file placed in the same folder as a downloaded setup file could have been loaded instead.

## 2026.12.5
- Lighter on the disk: your time is now saved once a minute instead of every 10 seconds, and only about every
  10 minutes while nobody is at the PC. Going to sleep, shutting down and quitting still save at once, so only a
  crash or a power cut can lose anything, and then at most the last minute.
- Fixed: trying the app on a copy of your data no longer changes which copy starts with Windows.

## 2026.12.4.12
- Badges: 12 new ones, 864 in all. They count things Time Tracker already recorded but no badge used:
  time with an app on another screen (Dual Wielder), in calls (On Air), with sound playing behind your work
  (Background Music, Soundtrack) and with the PC on and nobody at it (Screensaver).
- Badges: Tuesday, Thursday and Saturday get one each (Taco Tuesday, Friday Eve, Saturday Morning Cartoons), and
  there are two new special days: International Cat Day and Black Friday.
- Badges: Right Where You Left Off, for coming back after 3 or more days with the PC off and carrying your streak
  on, and Paper Trail, for exporting your usage as a CSV file.

## 2026.12.4.11
- Streak: a day with the PC off no longer breaks it or uses a freeze. The streak waits and carries on with your
  next quest. Freezes now only cover days you used the PC without finishing a quest.

## 2026.12.4.10
- Look: buttons, text boxes and drop-downs have rounded corners, like the switches and cards already had. On
  Windows 11 the menus are rounded too.
- Settings: four tabs (Tracking, Display, Notifications, General) instead of one long page to scroll.
- New installs: a short welcome opens once, saying what is counted, where the tray icon is and that nothing leaves
  the PC. Anyone who already has tracked time never sees it.
- Insights menu: 10 items in three groups instead of 14. Rhythm, Breaks, Other screens and Calls & sound are under
  "More"; "Year in review" and "Printable report" are both in "Reports...".
- Main window: the how-to lines ("Double-click an app to edit it" and the one under the chart) show during your
  first week only.

## 2026.12.4.9
- Menus (Insights, Tools, right-click, the tray icon) now follow the theme: dark in dark mode instead of white.
- Trends > Apps: each app has its category's colour, the same as in the main window (it used to be coloured by rank).
- Text boxes and the category box: the text no longer sits right against the border.
- Daily limits, Title rules, Reports, Search and the app details window: boxes, drop-downs and buttons in one row now
  share a centre line.
- Calendar: room between the colour key and "More". Weekly recap: a time like "4h 23m" is never split over two lines.
- Settings no longer opens with the first box's text selected. Small wording fixes in Records and Search.

## 2026.12.4.8
- Settings > General: "Uninstall Time Tracker" in the installed copy. It opens the same remove window as Windows' Apps
  list: it asks first, and your tracked time is kept unless you tick the box to delete it.

## 2026.12.4.7
- Updates: once a day Time Tracker looks for a newer version on its downloads page. When there is one, a single tray
  notification says so and Settings > General shows "Update now": it downloads the setup, checks it is the genuine file
  and opens it. Nothing about you is sent, and nothing installs without your click.
- Settings > General: "Check for updates" turns this off.

## 2026.12.4.6
- Setup: the window now looks like the app: the "Time Tracker" header with the colour bar, choices as Settings-style rows
  with a note under each, buttons under a line. The button says "Installing..." while it works.
- Setup fix: removing from Windows' Apps list could leave the program file behind if the last page stayed open for a
  few seconds. It is now deleted when the window closes.
- Setup fix: the installed copy no longer carries Windows' "downloaded from the internet" mark from the setup file.
- Setup: if an older Time Tracker from another folder is still running after an install, the last page says to quit it.
  Removing when nothing is installed just says so. A refused shortcut no longer leaves an install that can't be removed.

## 2026.12.4.5
- Setup for friends: `TimeTrackerSetup.exe` opens a short setup window. One click installs Time Tracker for that person
  (no admin rights, nothing to type), with a desktop shortcut, a Start menu entry and optional "Start with Windows".
- Setup: running a newer setup file updates the install. It closes the running copy first; tracked time and settings stay.
- Setup: an installed copy is listed in Windows Settings > Apps and can be removed there. Removing keeps the tracked time
  unless you tick the box to delete it.
- Your own `TimeTracker.exe` still runs from its folder as before.

## 2026.12.4.4

- Footer: the Quit button is gone from the bottom of the window, where it sat one stray click from stopping the
  tracker. "Quit Time Tracker" is now the last item in Tools, and still in the tray menu.
- Wording: "from this version on" is gone from the notes in Games, Websites & documents, Records, Other screens
  and Calls & sound. Long times read "2,031h 00m" instead of "2031h 00m".
- Progress: the note about XP is one line; hover it for the numbers.
- Records: the window is as tall as its content, without an empty band at the bottom.
- Games: the session list gets more of the width.

## 2026.12.4.3

- Main window: the label above the total now shows the date ("Friday, December 4") instead of a third "Today".
- App list: a row shows its hours milestone only when the next one is close (90% there). Hover a row for the
  milestone at any time; app details still show it. The hint above the list is shorter.
- Focus session: the tick boxes follow the theme instead of plain white boxes.
- Websites & documents, Keyboard & mouse: the Today / 7 days / 30 days / All time switch is the same pill as
  in the main window.

## 2026.12.4.2

- Breaks: a gap of 2 hours or more (out, asleep, PC off) is now time away, not a break. It still ends a stretch
  and is listed with "(away)", but no longer adds to the number of breaks or the time away.
- Settings: grouped under four headings: Tracking, Display, Notifications, General.
- App details: one Save button for the name, category and daily limit, instead of one each. Enter in any of the
  three fields saves too.

## 2026.12.4

- Colours: in the Apps view every app now has its category's colour (Work blue, Games orange...) in the chart,
  the timeline, the legend and the list, the same as the bar above and the tray pop-up. A category's second and
  third app are a shade fainter so they still differ.
- App list: the Change column stays empty when there is nothing earlier to compare with, instead of "new" on
  every row.
- Lists: no more stray vertical lines under the last row, and an empty list says so ("No limits yet.").
  Search shows "Nothing found" in the list instead of a message box.

## 2026.12.3.10

- Insights > Calls & sound (new): how long each app had the microphone or camera (calls and meetings, even
  with the call window behind another one), and how long apps played sound while you used another one (music,
  a video in the background). Counted from this version on, kept apart from every total.
- Remove time (new): drag across Today's timeline to pick a stretch, then choose Remove. That time goes from the
  timeline, the apps and their sites; PC-on time and input stay. Handy when someone else used the PC or you
  forgot to pause.
- Undo (new): right after removing time, deleting an app's time or changing a total, the line above the app list
  offers Undo for a minute, and Ctrl+Z undoes the last of these until you quit. Time tracked in between is kept.

## 2026.12.3.9

- Dark mode: drop-down boxes (Settings, Rhythm, Limits, Rules, Reports, Focus, app details) are dark now, with a
  proper arrow, instead of white boxes.

## 2026.12.3.8

- Insights > Rhythm (new): when in the week you usually use the PC, as a weekday x hour grid of the average
  time over the last 4, 12 or 52 weeks, for everything or one category, with your busiest and quietest days.
  Hover a cell for its average. It reads the hourly usage you already have, so past weeks show at once.
- Break reminder (new, off by default): in Settings, pick 45 minutes to 2 hours. After that long at the PC
  without a break (3 minutes away counts as one), you get one quiet notification; clicking it opens Breaks.
- App list: Ctrl+click or Shift+click several apps, then right-click to set their category or stop tracking
  them in one go.
- Games, Other screens and Daily limits now show each app's icon.

## 2026.12.3.7

- Pause for a while: Pause tracking (the switch at the top right, or the tray menu) now asks for how long:
  15 minutes, 1 hour, until tomorrow or until you resume. A timed pause ends by itself, even across a restart,
  and the header says until when ("Paused until 3:40 PM").
- Keyboard shortcuts in the main window: 1 / 2 / 3 / 4 pick Today, 7 days, 30 days, All time; Left / Right go a
  day back or on; C switches Apps / Categories; Ctrl+F opens Search; Ctrl+, opens Settings.
- Light and dark: the window now follows Windows when it switches, without a restart.
- Tools > Open data folder: your data files (and the log) in Explorer, for a backup by hand or a bug report.

## 2026.12.3.6

- Insights > Breaks (new): today's breaks with their times, how long you were away, your longest stretch without a
  break and how long since your last one, plus a row per day for the last 30 days. A break is 3 minutes or more
  with nothing tracked (away, locked, asleep or paused). It reads the timeline you already have, so past days
  show too.
- Insights > Other screens (new): with more than one screen, the apps that showed on the screens you weren't
  working on while you used the PC (Today, 7 days, 30 days, All time). Only app names are kept, and no total
  changes. Counted from this version on.

## 2026.12.3.5

- Insights > Trends (new): your history month by month, as time a day. A stacked chart by category, a few plain
  notes on what changed ("Work: 1h 00m a day lately, down 50% from 2h 00m"), and a list of categories or apps with
  a small 12-month chart, the change over the last 3 months and the change from a year ago. Shows 12 months,
  2 years or all of it.
- No more freezes after changing a category, a rule or a game setting: the game recounts your history in the
  background, and the window keeps working and updates a moment later.
- Progress: level rewards no longer stop at level 100. Seven more run up to level 170 (about two years of regular
  use): the Archivist and Chronarch titles, the Sapphire and Nebula colours, the Master and Legend card frames, and
  a Snowfall confetti.
- Badges: Badge Hunter has a new top tier at 500 badges, and a new badge, Couturier, is earned at level 170 for
  unlocking every colour and frame. Wardrobe still unlocks at level 100. 824 badges in all.

## 2026.12.3.4

- Main window: in 7 days, 30 days and All time the layout no longer falls apart. The app list had shrunk to about
  two rows, the Apps/Categories switch was cut off, and the bottom buttons floated up into the middle of the window.
  This was in every earlier version; Today was never affected.

## 2026.12.3.3

- "All time" refreshes much faster as your history grows: past days are added up once and reused, and only today
  is counted on each refresh. With 10 years of data the window's refresh went from about 0.2 s to 0.04 s (Apps)
  and 0.002 s (Categories), so it stays smooth.

## 2026.12.3.2

Nothing new to look at: this one protects your data from mix-ups between versions.

- Settings this version doesn't know about (written by a newer one) are kept instead of being dropped when it saves.
- The data now carries a format number. If a future version ever changes a file format, an older exe started by
  mistake opens the data read-only: "Read-only" shows at the top of the window, a warning appears at start, and
  nothing is recorded, saved, backed up or restored, so your history can't be damaged.
- Under the hood: every data file format is pinned by a test so old files keep reading, there's a second way to
  build the exe if Windows' compiler ever goes away, and the code is split into smaller files for quicker changes.

## 2026.12.3

The first date-numbered version. Earlier builds were numbered informally (the README spoke of v1.3) and their
history wasn't kept.

- Badges: rounds 3 and 4 of new badges, now 822 badges in 269 families (42 secret). What was built, dropped or changed
  is in `docs/BADGE-IDEAS.md`.
- Badge tiers: every tiered badge got a new tier just below its old top and a new, harder top (about two years of regular
  use).
- Badges about window titles (a 404 page, a new tab, a frozen window...) need "Track websites" on and count from this
  version on.
- Progress: the badge grid scrolls itself, so every section can be reached at large window sizes (at 200% the cards
  were taller than Windows allows a window to be, and the last sections were cut off).
- Progress remembers its size. Earned medals have a stronger glow.
- App list: all-time milestones (a ring and "42h / 50h") next to each app.
- Faster game updates: a new day or a change to a recent day no longer replays all your history (a new day went from
  about 190 ms to about 1 ms on 3 years of data).
- Tests: checks that need a bigger screen are skipped, not failed, so `test.bat` passes on any monitor.
