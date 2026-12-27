# Time Tracker

[![Tests](https://github.com/ManassiaK/time-tracker/actions/workflows/tests.yml/badge.svg)](https://github.com/ManassiaK/time-tracker/actions/workflows/tests.yml)

A small Windows program that shows how long you use each program. It counts only the window you are
actually using, runs quietly in the tray next to the clock, and keeps everything it records on your PC,
unless you set up the phone view.

**Website: https://manassiak.github.io/time-tracker/** (screenshots, a 20-second video, what it does, download)

## Download

**[Download TimeTrackerSetup.exe](https://github.com/ManassiaK/time-tracker/releases/latest/download/TimeTrackerSetup.exe)**

1. Open the downloaded file.
2. Windows may say "Windows protected your PC", because the file is not code-signed.
   Click **More info**, then **Run anyway**.
3. Click **Install**. No administrator rights are needed. Coming from another PC? Choose a backup there, and your tracked time comes along.

Works on Windows 10 and 11.

## Updates

Once a day Time Tracker checks this page for a newer version. It sends nothing about you or your PC.
When there is one, **Update** shows on the left of the window, above Settings; it opens Settings > General, where **Update now** does the rest:
it downloads the new version, checks it and opens again by itself. You can turn the check off there.
After an update, one notification says in a sentence what changed; **Tools > What's new** keeps the last few.
An update is only offered when it carries Time Tracker's signature, made with a key that is kept off this site.

## On your phone

If you want to: set it up in **Tools > Phone** and scan the code there, and your phone's browser shows today, your history and your progress.
It is off until you set it up. From then on Time Tracker sends an encrypted copy of your totals every few minutes, which only a phone you
paired can read; **Turn off** deletes that copy. [README.txt](README.txt) lists what is sent and what never leaves your PC.

## Removing it

In Time Tracker: Settings > General > Uninstall Time Tracker.
Or Windows Settings > Apps > Installed apps > Time Tracker > Uninstall.
Your tracked time is kept unless you choose to delete it, and even then it goes to the Recycle Bin.

## More

- [README.txt](README.txt): the user guide.
- [CHANGELOG.md](CHANGELOG.md): what changed in each version.

## Building it yourself

The source is in `source/`. It is C# 5 on the .NET Framework 4.x that comes with Windows, with no other dependencies,
so the compiler already on every Windows PC builds it. From PowerShell, in the `source` folder:

```powershell
.\build.bat
```

That writes `dist\TimeTracker.exe` and the setup file. `.\test.bat` runs the tests. `CLAUDE.md` and `docs/` are the
development notes.
