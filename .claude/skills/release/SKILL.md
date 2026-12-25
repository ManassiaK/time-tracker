---
name: release
description: Ship a new TimeTracker build - bump the date version, write the changelog entry, test, build, commit, push, give the copy command, and (only on the user's yes) publish it on GitHub so friends' copies update, with the web page kept in step. Use when the user asks for a build, a release, a new exe, to "ship" or "give me" a finished change, or to publish a version.
---

# Release a build

Run from this checkout's `source` folder in PowerShell (`Set-Location` first: the scripts use relative paths).

1. **Version.** Today's date as `yyyy.M.d` (no leading zeros: `2026.12.3`). If `CHANGELOG.md` already has today's
   version, add `.2` (then `.3`...). Set all three lines in `src\AssemblyInfo.cs`:
   - `AssemblyVersion("<v>.0")` and `AssemblyFileVersion("<v>.0")`: four parts, so `2026.12.3.0`, or `2026.12.3.2` for a second release.
   - `AssemblyInformationalVersion("<v>")`: shown at the bottom of Settings.
2. **Changelog.** A new `## <v>` section at the top of `CHANGELOG.md` (below the intro), newest first. Plain words for the
   user, not code names: what they will notice, one bullet per change, grouped by area ("Progress: ...", "App list: ...").
   Take it from `git log` since the last release commit. Leave out pure refactors and test-only changes.
   Then the short version in `WhatsNew.All` (`src\CoreWhatsNew.cs`): one row `E("<v>", "...")` at the top, at most 200
   characters, the one or two things a friend will notice. It is the tray notification after the update and the first
   entry of Tools > What's new. A first row with the version `""` was written ahead by the changes themselves: give it
   `<v>` and tighten it. `TestWhatsNew` fails while the newest changelog version has no row.
3. **Docs.** If a feature changed, check `README.txt` says so, and copy it over `source\README.txt` (they must be identical).
4. **Test**: `.\test.bat`. It must end in `All tests passed.` Delete `build\` afterwards. (On a small screen a few window
   checks fail and the pictures are skipped: see `docs/TESTS.md`. Say so in the commit and to the user.)
   Before publishing also `.\tools\tools.bat update` and `.\tools\tools.bat update <the last published tag>`: friends' copies must be
   able to update themselves to this build. Both must end in `The update works.`
5. **Build**: `.\build.bat` writes `source\dist\TimeTracker.exe` and the identical `TimeTrackerSetup.exe` (the setup file
   for friends). Then `.\tools\tools.bat sign` writes `dist\version.sig`, the release key's signature of `dist\version.txt`
   (it fails if this PC has no key or the wrong one: never work around that, never make a new key, tell the user). Copy `dist\TimeTrackerSetup.exe` over the top-level one yourself (it is never running); never run it.
   Then the **demo video** of this release: `.\tools\tools.bat video` (about 25 s) writes `tools\out\video\TimeTracker-demo.mp4`
   with the ffmpeg on PATH (or `TIMETRACKER_FFMPEG`); if it prints `No ffmpeg.exe found`, say so to the user and go on
   (never download one for a release). It goes on the web page when the release is published (step 8), not before.
6. **Commit**: `git add -A` the version, changelog and docs, with the message `Release <v>` and a line on what's in it.
7. **Push**: `git push origin main`, then check GitHub's test run for that commit passed (CLAUDE.md has the curl lines).
8. **Publish for friends** (public: only with the user's yes for that release). Copy `source\dist\TimeTrackerSetup.exe`,
   `source\dist\version.txt` and `source\dist\version.sig` (same build: version.txt holds that exe's hash, version.sig signs
   version.txt; `TestReleaseFiles` fails for an unsigned `release\`) into `release\`, write `release\notes.md` (the
   changelog entry in plain words), commit ("Publish <v>"), then `git tag v<v>`, `git push origin main`, `git push origin v<v>`.
   The workflow checks the hash and the tag and creates the release. After about half a minute
   `curl -sL https://github.com/ManassiaK/time-tracker/releases/latest/download/version.txt` must show `<v>`.
   The web page's Download buttons and version line follow by themselves (the line can take two minutes: GitHub's API lags):
   check it on the live page, before changing the page.
   Installed copies offer the update within a day. Do not rebuild between the build and this step: every build has a
   different hash. In the same step bring the public wording in line with what the download now does: `README.md` and
   `site\index.html` (its version and size come from GitHub by themselves), run `.\tools\tools.bat site` for its pictures (look at
   the page in dark and light afterwards), and copy this build's demo video, `source\tools\out\video\TimeTracker-demo.mp4`, over
   `site\demo.mp4` (the page plays that one file; when step 5 found no ffmpeg, leave the old one). If its size changed
   (`ffprobe`, or the file's details in Explorer), set the `width` and `height` of the page's `<video>` to match, and
   keep the sentence under "Watch it for 20 seconds" true to what the video shows. Commit, push, then
   `git subtree push --prefix site origin gh-pages`. Until a version is published, the readme, the page and its video
   describe the published one, not the newest code. The one exception is `site\app\`, the phone's page: the same push
   publishes it as it is on `main` (`docs/PHONE.md`), so its tests (`npm test` in `phone\`) have to pass first.
9. **Tell the user** to quit Time Tracker from the tray icon (right-click > Quit), then run this, then start it again
   (put this checkout's full path in for `<repo>` in the chat only: it holds the Windows user name, and this file is public):

   ```powershell
   Copy-Item "<repo>\source\dist\TimeTracker.exe" "<repo>\TimeTracker.exe" -Force
   ```

   Say that the new version shows at the bottom of Settings, where the demo video is (`source\tools\out\video\TimeTracker-demo.mp4`,
   made on made-up data; on the web page too once the release is published), and list anything the tests can't cover
   (the tray, real clicks, the live resize) for them to try by hand.

Never copy the exe yourself while the app may be running, and never touch `%APPDATA%\TimeTracker\`.
