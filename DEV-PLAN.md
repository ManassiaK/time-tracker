# Development plan: what's left

The cleanup and feature phases planned on 2026-12-03 are done (dev tools in the repo, split files, skills, the settings
table, collectors, notices, data versioning, the backup build, Trends, Rhythm, Breaks, Calls & sound, remove time, undo,
and the December 2026 UI sweep). Their history is in git and `CHANGELOG.md`. This file keeps only what is still open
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
| Split CLAUDE.md | small | Move its Data and Tests sections to `docs/` (about 1,000 fewer tokens a session). `TestDocs` reads the file maps, so update it too |

## Still yours to do

- **Fewer permission prompts**: Claude can't change its own permission settings. Run `/fewer-permission-prompts`, or add a
  project `.claude/settings.json` allowing `test.bat`, `build.bat`, `stress.bat`, the tools and `git status/diff/log/add/commit`.
- **Try the setup once for real** (2026.12.4.5): the tests install into temp folders only. On a PC (a friend's, or yours)
  run `TimeTrackerSetup.exe`, check the desktop shortcut, the Apps-list entry and Uninstall. The exe is not code-signed, so
  SmartScreen warns on first run; a certificate costs money and was not bought.
- **Publish releases** (from 2026.12.4.7): friends' copies update from github.com/ManassiaK/time-tracker. Each release you
  want them to get: upload `source\dist\TimeTrackerSetup.exe` and `version.txt` there (the `release` skill has the steps).
  After a normal-screen `test.bat`, the Settings picture needs `look accept dlg-settings` (two new rows).
- **Off-machine copy**: the repo lives in OneDrive, so it is synced. A private GitHub copy is optional (needs your sign-in).

## Decided (don't propose again)

- **C# 5 stays.** It builds on any Windows with nothing installed; the .NET SDK compiler is the backup only (`build-roslyn.bat`).
- **No sound effects.** Built in 2026.12.3.11 and removed the same day: the user didn't like them.
- **Two PCs, one history**: dropped (one PC only).
- **Goals** (the opposite of limits): dropped, daily quests cover it.
- **Break reminder** is off by default.
- **Quit** is in Tools and the tray menu, not a footer button.
- **The game stays a light extra**: no new main-window controls or notifications for it.
- **Left out on purpose**: cloud sync and update checks (the app never goes online), blocking or minimising apps, typing
  in offline activities.
