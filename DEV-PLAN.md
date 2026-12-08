# Development plan: what's left

The cleanup and feature phases planned on 2026-12-03 are done (dev tools in the repo, split files, skills, the settings
table, collectors, notices, data versioning, the backup build, Trends, Rhythm, Breaks, Calls & sound, remove time, undo,
and the December 2026 UI sweep). On 2026-12-04 the app became shareable: a setup wizard and uninstaller in the exe, a
daily update check, the public GitHub repository with releases, tests on every push, and a web page. Their history is in
git and `CHANGELOG.md`. This file keeps only what is still open
and what was decided, so nothing gets proposed twice.

## Open ideas (none started; each needs a go-ahead)

| Idea | Size | Notes |
|---|---|---|
| A shortcut key for the tray pop-up | small | Opt-in setting (e.g. Ctrl+Alt+T), `RegisterHotKey` in `WinPlatform`, never on in tests |
| Projects | medium | Time per project across apps: the workspace name in code editors' titles plus Office documents by folder. Best effort from titles, stored going forward as `prj␟name` (a collector: the `add-tracker` skill) |
| 15-minute bars for Today | medium | From the timeline's exact segments; other periods keep hours. Needs care with `HourAxis` (night hours) |
| Website limits | medium | E.g. YouTube 1 h a day, from the site stats. First check how an older build reads an unknown key in `limits.tsv`; if badly, use a new file |
| Weekday and weekend limits | medium | Same compatibility check |
| Tidy history | medium | Optional "forget window titles older than N months", and the data size in Settings |
| Ten years of data | large | At 10 years the app starts in ~2.1 s and takes ~400 MB. Fix: load the last 13 months in full, older months as daily totals, titles on demand for search. Only when start-up on real data passes ~1 s |
| A demo video per release | small | `release` would run `tools.bat video` when an ffmpeg path is set |
| Settings rows as data | small | The rows are already one `add(group, title, text, control)` call each; a table would only pay off with many more settings |
| GitHub builds the release | small | The release workflow would run `build.bat` on the tagged source instead of taking the exe from `release\`: the built file stays out of history and the download provably matches the code |
| Code-signing certificate | costs money | The only thing that removes the "Windows protected your PC" warning (roughly $100 to $400 a year). The user's call |
| Fewer Insights pages | medium | From the 2026-12-08 brainstorm: about four pages with a pill switch each (Time: Calendar / Trends / Rhythm; Where: Sites / Games / Other screens / Calls; Habits: Breaks / Keyboard / Records; Reports), so the "More" side menu goes |
| App details as a hub | medium | The same components filtered to one app (its calendar strip, rhythm, sites or documents, records, limit); the same for a category from the Categories view |
| Limits in the app list | medium | "20m / 1h" where the milestone ring sits, amber near and red past the limit; right-click to set one |
| One summary engine | medium | The end-of-day notice, the Monday recap, Reports and the year in review as one Reports page with Day / Week / Month / Year |
| Breaks on the timeline | small | Hovering a gap says "Break · 12m" |
| Focus as a state | small | The header status shows "Focus · 18:32 left" while a session runs; start one from the tray pop-up |
| Ctrl+K "go to anything" | large | One box finds an app, site, page, setting or window title; replaces Search titles |
| One page layout | small | Note, period switch, content, actions in one place on every page; Calendar's metric lists the real categories |
| Split CLAUDE.md | small | Move its Data and Tests sections to `docs/` (about 1,000 fewer tokens a session). `TestDocs` reads the file maps, so update it too |

## Still yours to do

- **Fewer permission prompts**: Claude can't change its own permission settings. Run `/fewer-permission-prompts`, or add a
  project `.claude/settings.json` allowing `test.bat`, `build.bat`, `stress.bat`, the tools and `git status/diff/log/add/commit`.
- **Try the setup for real**: the tests install into temp folders only, and nobody has reported a real install yet. On a PC
  (a friend's, or yours) run `TimeTrackerSetup.exe`; check the desktop shortcut, the Apps-list entry, Settings > Uninstall.
- **Try an update for real**: someone with an installed 2026.12.4.7 or later should see "Update now" in Settings within a
  day of the next published release. Unproven until one person has done it.
- **Accept the Settings picture**: after a `test.bat` on the normal (wide) screen, `look accept dlg-settings` (new rows:
  Check for updates, and Update / Uninstall when shown). The session of 2026-12-04 ran on a narrow screen and could not.
- **GitHub's command-line tool** (optional): `gh` is not installed. With it, signed in once, Claude could read issues and
  test logs and change repository settings; without it only pushes and public pages work.
- **A licence** (optional): the public repository has none, so others may read the code but not reuse it.

## Decided (don't propose again)

- **C# 5 stays.** It builds on any Windows with nothing installed; the .NET SDK compiler is the backup only (`build-roslyn.bat`).
- **No sound effects.** Built in 2026.12.3.11 and removed the same day: the user didn't like them.
- **Two PCs, one history**: dropped (one PC only).
- **Goals** (the opposite of limits): dropped, daily quests cover it.
- **Break reminder** is off by default.
- **Quit** is in Tools and the tray menu, not a footer button.
- **The game stays a light extra**: no new main-window controls or notifications for it.
- **One public repository** (github.com/ManassiaK/time-tracker) for source, releases and the web page; commits use the
  GitHub noreply address. Releases are published only on the user's yes, each time.
- **Our own setup wizard**, not Inno Setup or similar: one build, matches the app. Revisit only for wide public distribution.
- **The update check** is on by default, once a day, sends nothing, and never installs without a click.
- **Left out on purpose**: cloud sync (the app goes online only for the update check), blocking or minimising apps, typing
  in offline activities.
