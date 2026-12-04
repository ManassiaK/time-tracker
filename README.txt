TIME TRACKER  (native Windows version)
======================================
Tracks how long each program is in the FOREGROUND (the window you are actually using).
Background apps are not counted. Shows per-app time, a chart, and lets you edit the data.

HOW TO USE
  1. Double-click TimeTracker.exe. It runs from wherever it is - no Python, no admin rights.
     Or use TimeTrackerSetup.exe (see GIVING IT TO SOMEONE ELSE): a short setup window that installs it
     and puts a shortcut on the desktop.
  2. The window shows today's usage. Closing it keeps tracking in the tray (bottom-right clock area);
     click the tray icon for a quick glance at today (total, change vs yesterday, streak, quests, top apps), double-click it
     for the window, right-click it for Open / Pause / Quit. "Pause tracking" is also at the top right of the window.
     Pausing asks for how long: 15 minutes, 1 hour, until tomorrow (when the next day starts) or until you resume.
     A timed pause ends by itself, even across a restart; the header says until when. The quick glance's Pause
     button pauses until you resume.
     The window remembers its size, position, range and Apps/Categories choice between runs.
     It is light or dark like your Windows apps, and switches when Windows does.
  3. Settings (button in the window): pause-when-away minutes, track window titles, start with Windows,
     window size (90-200%, default 120%; the window redraws at the new size straight away).
     The version (e.g. 2026.12.3, the date of the release) is at the bottom of Settings; CHANGELOG.md lists
     what changed in each one.

GIVING IT TO SOMEONE ELSE
  Send them TimeTrackerSetup.exe (it is the same program under another name). They double-click it,
  choose whether they want a desktop shortcut and "Start with Windows", and click Install. Nothing to
  type, no admin rights. It installs for their Windows user only, in
  %LOCALAPPDATA%\Programs\Time Tracker, adds Start menu and desktop shortcuts, and shows up in
  Windows Settings > Apps, where it can be removed again (removing asks whether to delete the tracked
  time too; by default it is kept). Running a newer TimeTrackerSetup.exe later updates the install: it
  closes the running copy first, and tracked time and settings are kept.
  Their data stays on their PC; nothing of yours is in the file.

UPDATES
  Once a day Time Tracker reads one small text file from its downloads page
  (github.com/ManassiaK/time-tracker) to see whether a newer version exists. Nothing about you or the
  PC is sent. When there is one, a single tray notification says so and Settings > General shows
  "Version ... is available" with an "Update now" button: it downloads the setup, checks it is the
  genuine file, and opens it. Click Update there; the running copy closes, is replaced and starts
  again with your tracked time and settings kept. Nothing installs without those clicks.
  Turn it off with Settings > General > Check for updates.

REQUIREMENTS
  Windows 10 or 11 (the .NET Framework 4.x that comes with Windows is all it uses).

FIRST-RUN WARNINGS
  The exe is not code-signed, so Windows SmartScreen may say "Windows protected your PC".
  Click "More info" -> "Run anyway". Some antivirus tools are also wary of unsigned programs that read
  the foreground window; if yours blocks it, add TimeTracker.exe to its allow list.

WHAT IT TRACKS
  - One sample per second of the foreground program. Sleep / standby gaps are never counted.
  - Pauses automatically after N minutes with no keyboard, mouse OR game-controller (Xbox/XInput)
    input (default 5; 0 = never). Lock screen is ignored.
  - Optional: window titles (e.g. browser tab / document names), capped at 200 per app per day.
  - Private browsing stays private: in a private / incognito / InPrivate window the time counts for the
    browser, but no page titles or websites are saved (titles show as "(private window)").
  - Friendly names and icons come from the program itself; rename any app by double-clicking it.

VIEWS
  - Apps / Categories switch above the list. Apps are sorted into Games, Work, Browsing, Social,
    Entertainment, System or Other automatically (games are spotted by their install folder, e.g.
    steamapps). Change an app's category, or type your own, in its details window. In the Categories
    view, right-click a category to see which apps are in it and move any of them to another category.
  - Several apps at once: Ctrl+click or Shift+click apps in the list, then right-click one of them to set
    their category or stop tracking them in one go.
  - In the Apps view, browsers and editors show a small arrow and "N sites" / "N documents". Click the
    app to open the list of websites or documents under it (time and share of that app); click again
    to close it. Double-clicking still opens the app's details.
  - Today's timeline: the strip under the chart shows which app was in front at each moment.
    Hover over it for exact times.
    Drag across it to pick a stretch (someone else used the PC, or you forgot to pause), then choose
    "Remove": that time goes from the timeline, the apps and their sites. PC-on time and input stay.
  - Click to drill down: click an hour bar to list just that hour's apps, a day bar (7 / 30 days) to open
    that day, or a category in the top bar (Work, Games, ...) to see only its apps; the chart narrows too.
    Click again, press Esc in the list, or click "✕ Show all" above the list to go back.
  - Fold the hourly chart: click the small ▾ left of the chart's legend to hide it, and the app list gets that
    room (about twice as many apps fit). The timeline stays. Click "▸ Show hourly chart" to bring it back;
    the choice is remembered.
  - Night hours (default 12-8 AM; change or turn off in Settings) are drawn narrower and shaded on
    today's chart and timeline, so the rest of the day gets more room. Time used at night still shows.
  - At the top: the total in large type, a chip saying how it compares with the period before, a few
    facts on the right, and a bar splitting the time by category (hover it for details). For today, it
    compares with yesterday up to the same time of day, so a half-finished day is compared fairly.
  - Each app in the list has a bar showing its share, and a Change column (vs the period before).
    Arrows are green when the change is good news (more Work time, or less Social / Entertainment
    time), red when it is not, and grey for everything else (games included: playing isn't bad news).
  - Each category has its own colour everywhere: Work blue, Games orange, Browsing green, ...
  - Keyboard: 1 / 2 / 3 / 4 pick Today, 7 days, 30 days, All time; Left / Right go a day back or on
    (in Today); C switches Apps / Categories; Ctrl+F opens Search; Ctrl+, opens Settings;
    Ctrl+Z undoes the last edit.

MORE FEATURES  - at the bottom of the window: Insights ▾ and Tools ▾ menus, Settings (Quit is the last item in Tools)
  Tools > Focus     A Pomodoro-style focus session (15-90 min). Switching to an app in a category you
                    marked as distracting gives a gentle notification; at the end you get a summary.
  Insights > Games  Every game (apps in the Games category): total, play sessions, first/last played,
                    average and longest session. A session ends after 15 minutes away from the game.
  Insights > Sites & docs (websites & documents)
                    Time per website (from browser tab titles, no extension needed) and per document
                    (Word, Excel, VS Code, Notepad++, Acrobat and similar). Best guess from titles.
  Insights > Keyboard & mouse
                    Keys pressed, clicks, scrolls, mouse distance, keys/clicks per app, a keyboard
                    heatmap and a click heatmap. Only counts are kept - never what you type or the
                    order of keys. It uses a system-wide keyboard/mouse hook; some antivirus tools flag
                    that, so it can be turned off in Settings.
  Insights > Search titles Search websites, documents and (if title tracking is on) window titles.
  Insights > Calendar   The year at a glance: a square per day, shaded by hours (All, Work or Games).
                    Hover a day for its time, click it to open it. Days used, total, best day and the
                    longest run of days in a row are underneath; the arrows switch years.
  Insights > Trends     Month by month, as an average a day: a chart by category (or top apps), a few
                    lines on what changed most ("Excel: 49m a day lately, down 30% from 1h 10m"), and
                    per app or category the last 3 months against the 3 before and the last 30 days
                    against a year ago. Green is good news (more Work, less Social/Entertainment).
  Insights > Rhythm     When in the week you usually use the PC: a weekday x hour grid of the average time,
                    over the last 4, 12 or 52 weeks, for everything or one category, with your busiest and
                    quietest days. Hover a cell for its average. Read from the hourly usage, so past weeks show.
  Insights > Breaks     Today's breaks (3 minutes or more with nothing tracked: away, locked, asleep or
                    paused), time away, the longest stretch without a break and how long since your
                    last one; then the last 30 days. Read from the timeline, so past days show too.
                    A gap of 2 hours or more is time away, not a break: listed, but not counted.
  Insights > Other screens
                    With more than one screen: the apps that showed on the screens you weren't working
                    on, while you used the PC (Today, 7 days, 30 days, All time). Only app names are
                    kept, and it never changes any total, which counts only the window in front.
  Insights > Calls & sound
                    Calls: time per app with the microphone or camera on (Teams, Zoom, Discord...), even
                    with the call behind another window. It reads the record Windows keeps for its privacy
                    settings; Store apps show by their package name. Sound: apps playing sound while you
                    used another one (music, a video in the background). Both count while you're at the
                    PC (not while away), never change a total, and are counted from 2026.12.3.10 on.
  Insights > Printable report / Year in review
                    Clean reports that open in your browser; print them to save a PDF. A "year in
                    review" notice appears on Dec 31 evening / in the first week of January.
  Tools > Title rules    e.g. "title contains YouTube in Chrome = Entertainment". Changes the Categories
                    view, category limits and the timeline; app totals stay the same.
  Day length        In the Today view: first and last activity, and how long the PC was on.
  End-of-day summary     A notification at a time you choose (default 10 PM, can be turned off).
  Break reminder    Off by default. In Settings, pick 45 minutes to 2 hours: after that long at the PC without a
                    break (3 minutes away counts as one), one quiet notification. Clicking it opens Breaks.
  Milestones        A notification when an app passes 10, 20, 50, 100, 200, 500... hours. When an app is close to
                    the next one (90% there), the app list shows its progress (e.g. "46h / 50h") right of
                    its name, with a ring coloured by its hours: bronze 10h, silver 20h, gold 50h, platinum
                    100h, diamond 200h. Hover any app for its milestone. Records lists the ones reached.
  Media keeps you active  Watching a video or playing full-screen without touching anything no longer
                    pauses tracking: sound from the app in front, or a full-screen window, counts as
                    activity (music playing in the background does not).
  New day starts at 4 AM  Late nights count toward the day before (changeable in Settings: 12-6 AM).

LEVELS, QUESTS, STREAKS AND BADGES
  At the top of the window, next to the title: your streak flame, level with its XP bar, and three dots
  for today's quests. Hover any of them for details; click (or Insights > Progress & badges) for more.
  XP                1 a minute you use the PC (Work counts double), plus quests, badges, finished focus
                    sessions (2 a minute) and streak milestones. Each level needs a bit more XP than the
                    last. Your history counts: you start at the level your past use has earned.
  Daily quests      Three a day: one for Work, one for play or variety (if you play games, often "play
                    games for over an hour"), and one habit (a break, an early start, a focus session...).
                    50-75 XP each, +50 for all three. They stay the same all day.
  Streak            A day counts when you finish at least one quest. The flame is grey until today counts,
                    then lights up; it grows and changes colour at 3, 7, 30 and 100 days (orange, gold,
                    blue, purple), with bonus XP. Every 7 days you earn a freeze (up to 2; 3 from
                    level 25, 4 from level 60): it is used
                    by itself on a missed day so the streak survives. Evenings, the tray pop-up reminds
                    you if no quest is done yet.
  Badges            824 badges in 270 families, grouped in sections: Time, Rhythm, Calendar, Balance,
                    Apps & web, Games, Keyboard & mouse, Focus, Progress, Special days, Secret and Setup.
                    Most have tiers: bronze, silver, gold, platinum, diamond, master (emerald) and legend
                    (crimson, with a gold ring), worth 25 / 50 / 100 / 250 / 500 / 750 / 1,000 XP. The top
                    tier of a badge is a long goal (about two years of regular use); the one below it is
                    about a year. One-off badges (Special days such as Friday the 13th or New Year's Eve) are
                    pink and worth 50. Secret badges show "???" until you earn one. Setup badges are for
                    naming apps, setting categories, rules and limits. Keyboard badges only show when key
                    counting is on. "Closest to unlocking" at the top shows the badges you are nearest
                    to; click a section heading to fold it, hover a card for details. Badges your history
                    already earned unlock quietly; new ones get a notification (several at once are
                    grouped into one). Badges about window titles (a 404 page, a new tab, a frozen window...)
                    need "Track websites" on and count only from version 2026.12.3 on.
  Player card       In Progress: level, a title from your habits (e.g. "Seasoned Code Wizard"), hours,
                    top app and your best badges. "Save card as image" makes a PNG.
  Celebrations      A burst of confetti on a level-up or a new badge, with a card naming what you earned.
                    If the window is not in front, it waits and plays when you next switch to it (it never
                    pops the window up by itself). Settings to turn off.
  Level rewards     Levels unlock looks and small perks; Progress shows the next few ("Rewards") and the
                    level-up notification names what you got. Progress > Customize... picks a colour for
                    the level pill, XP bars and card (Lagoon at 5 up to a Nebula gradient at 160), a confetti
                    style (stars, your colour, fireworks, gold shower, snowfall), a card frame (bronze up to
                    legend at 170) and a title word ("Rising Timekeeper"). Rewards keep coming for about two
                    years of regular use. Perks: more streak freezes
                    (above) and, from level 30, an optional bonus quest (+25 XP) that keeps a streak going
                    but is never needed for the +50. Perks follow your level at the start of the day, and
                    like everything else they count over your whole history.

DAILY LIMITS
  Tools > Daily limits (or an app's details window): set a daily limit for an app or a whole category.
  When you reach it you get one Windows notification that day, and the time turns orange in the list.

RECORDS AND WEEKLY RECAP
  Insights > Records & streaks: your top 5 days, most used app, longest unbroken session, streaks (days in a row
  within your limits, using the PC, finishing a quest) and the latest app milestones. Every Monday from 8 AM a notification sums up last week (if the PC was off, it shows the next time the app runs that week);
  click it, or use "Last week's recap" in Records, for the details.

BACKUPS
  Your data is copied to %APPDATA%\TimeTracker\backups once a day and the last 14 days are kept.
  Settings > Backups lets you back up now, open the folder or restore a day's copy (the current data
  is saved as a "before-restore" copy first).
  Extra copy: in the same window, pick a folder (OneDrive or a USB drive is a good choice) and every
  backup is also copied into a "Time Tracker backups" folder inside it, keeping the last 14 there too.
  To get your history back on a new PC, copy the files of one dated folder into %APPDATA%\TimeTracker
  (with Time Tracker closed).

EDITING YOUR DATA
  Double-click an app: rename it, set or delete the time for any past day, see top window titles,
  stop tracking it, or delete all its data. Time formats: 1h 30m, 90m, 1:30, 45 (= minutes).
  Undo: right after removing time, deleting an app's time or changing a total, the line above the
  list says "Undo" for a minute; Ctrl+Z undoes the last of these until you quit. Time tracked in
  between is kept.
  Export CSV and Delete-all are in Settings (Export is also in Tools).

WHERE YOUR DATA LIVES
  %APPDATA%\TimeTracker\   (paste that into Explorer's address bar, or use Tools > Open data folder)
    usage-YYYY-MM.tsv   one text file per month (day, hour, app, title, seconds)
    sessions-YYYY-MM.tsv  the timeline (when each app was in front)
    stats-YYYY-MM.tsv     websites, documents, keyboard/mouse counts, PC-on time
    rules.tsv, focus.tsv, milestones.tsv, reports\ (generated HTML reports)
    apps.tsv, limits.tsv, settings.ini, tracker.log, backups\
  Plain text, so you can back it up by copying the folder. Saves are atomic (no half-written files).
  Older and newer versions (from 2026.12.3.2 on): settings a version doesn't know about are kept, not
  dropped. If the data was saved by a newer version with a changed file format, an older exe opens it
  read-only ("Read-only" at the top, and a warning at start): nothing is recorded or saved until you
  start the newer exe again.

UNINSTALL
  Installed with TimeTrackerSetup.exe: Settings > General > Uninstall Time Tracker in the app, or
  Windows Settings > Apps > Installed apps > Time Tracker > Uninstall. Both open the same window, which
  asks first and keeps your tracked time unless you tick the box to delete it.
  Just the exe in a folder: turn off "Start with Windows" in Settings, quit from the tray, delete TimeTracker.exe and, if you
  want your data gone too, the %APPDATA%\TimeTracker folder. Nothing else is installed.

DIFFERENCES FROM THE PYTHON VERSION
  The browser dashboard is gone (everything is in the window). Data is stored as text files instead of
  SQLite, which is what lets this be a single dependency-free exe. Old Python-version data is not imported.

REBUILDING FROM SOURCE (optional)
  On Windows: run build.bat (uses the C# compiler already built into Windows) -> dist\TimeTracker.exe
  If that compiler is ever missing: build-roslyn.bat does the same with the .NET SDK (https://dot.net).
  On Linux/macOS with Mono: ./build.sh (also runs the unit tests).
  Layout: src\ (app), tests\ (unit tests of the core logic), assets\ (icon + manifest).
