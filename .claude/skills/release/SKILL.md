---
name: release
description: Ship a new TimeTracker build to the user - bump the date version, write the changelog entry, test, build, commit, and give the copy command. Use when the user asks for a build, a release, a new exe, or to "ship" or "give me" a finished change.
---

# Release a build

Run from `C:\Users\manas\OneDrive\Desktop\TimeTracker\source` in PowerShell (`Set-Location` first: the scripts use relative paths).

1. **Version.** Today's date as `yyyy.M.d` (no leading zeros: `2026.12.3`). If `CHANGELOG.md` already has today's
   version, add `.2` (then `.3`...). Set all three lines in `src\AssemblyInfo.cs`:
   - `AssemblyVersion("<v>.0")` and `AssemblyFileVersion("<v>.0")`: four parts, so `2026.12.3.0`, or `2026.12.3.2` for a second release.
   - `AssemblyInformationalVersion("<v>")`: shown at the bottom of Settings.
2. **Changelog.** A new `## <v>` section at the top of `CHANGELOG.md` (below the intro), newest first. Plain words for the
   user, not code names: what they will notice, one bullet per change, grouped by area ("Progress: ...", "App list: ...").
   Take it from `git log` since the last release commit. Leave out pure refactors and test-only changes.
3. **Docs.** If a feature changed, check `README.txt` says so, and copy it over `source\README.txt` (they must be identical).
4. **Test**: `.\test.bat`. It must end in `All tests passed.` Delete `build\` afterwards.
5. **Build**: `.\build.bat` writes `source\dist\TimeTracker.exe` and the identical `TimeTrackerSetup.exe` (the setup file
   for friends). Copy `dist\TimeTrackerSetup.exe` over the top-level one yourself (it is never running); never run it.
   **For friends to get it** (publishing is public: only with the user's yes for that release). The downloads
   repo is https://github.com/ManassiaK/time-tracker (no source there). Git on this PC can push to it; a workflow in it
   turns a pushed tag into the release. From Git Bash, after the build:
   ```bash
   R=<scratchpad>/tt-rel; rm -rf "$R"; git clone -q https://github.com/ManassiaK/time-tracker.git "$R"; cd "$R"
   cp <project>/source/dist/TimeTrackerSetup.exe <project>/source/dist/version.txt release/
   # write release/notes.md: the changelog entry in plain words
   git add -A && git -c user.name=ManassiaK -c user.email=ManassiaK@users.noreply.github.com commit -m "Time Tracker <v>"
   git tag v<v> && git push origin main && git push origin v<v>
   ```
   Use that noreply address (never the user's real email: the repo is public). Both files must come from the same build.
   Then check `curl -sL https://github.com/ManassiaK/time-tracker/releases/latest/download/version.txt` shows `<v>`
   (it takes about half a minute). Installed copies offer the update within a day.
6. **Commit**: `git add -A` the version, changelog and docs, with the message `Release <v>` and a line on what's in it.
7. **Tell the user** to quit Time Tracker from the tray icon (right-click > Quit), then run this, then start it again:

   ```powershell
   Copy-Item "C:\Users\manas\OneDrive\Desktop\TimeTracker\source\dist\TimeTracker.exe" "C:\Users\manas\OneDrive\Desktop\TimeTracker\TimeTracker.exe" -Force
   ```

   Say that the new version shows at the bottom of Settings, and list anything the tests can't cover (the tray, real clicks,
   the live resize) for them to try by hand.

Never copy the exe yourself while the app may be running, and never touch `%APPDATA%\TimeTracker\`.
