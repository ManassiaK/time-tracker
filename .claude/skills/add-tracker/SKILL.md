---
name: add-tracker
description: Make TimeTracker count something new while you use the PC (calls, music, projects, a kind of window...) - a stats key, a Collector (or a ProbeCollector fed by WinPlatform), the Service read, tests, the sample files and the data_version decision. Use when a feature needs a new per-day number recorded by the tracker.
---

# Track something new

The tracker credits each one-second interval to the window in front. Anything extra goes into `stats-YYYY-MM.tsv` as
stats keys, from a **collector** (`src\CoreCollectors.cs`). `Tracker.Tick` and `Sample` don't change.

1. **Stats key.** Add a kind to `StatKeys` (`src\CoreStatKeys.cs`) with a comment giving its shape and the version that
   started it:
   `public const string Call = "call";   // call|exe: seconds in a voice or video call (2026.12.5)`
   Keep it short (it's written on every row) and new. Put the exe in its own part, so deleting an app's data deletes
   these too. Build keys with `StatKeys.Of(kind, parts...)` and read them with `StatKeys.Prefix(kind)`.
2. **Collector.**
   - **From the title or the exe** (what `Sample` already has): subclass `Collector`. In `Capture(sample, info, keys)`,
     add the keys for the interval that starts now. Respect `info.Private` (no names from private windows),
     `info.Ignored` and the Settings switches.
   - **From Windows** (audio, the microphone, other windows): write the Win32 call in `WinPlatform.cs` (never in core),
     and pass it in as a probe: `new ProbeCollector(StatKeys.Call, s => WinPlatform.CallApps())`, added to
     `_tracker.Collectors` in `Program.Main` after the tracker is made, before `Start()`. The probe runs every second
     while you're active, on the tracker thread: keep it under about 1 ms (cache, or poll every few seconds).
   - **A built-in one** (no probe) goes in `Collector.Standard()`, at the **end** of the list: the order is the order keys
     are written, and `tests\samples` pins it.
   - Collectors run only while you're active, so idle, paused, ignored and locked time is never counted. A collector
     that throws is logged once and skipped; the others still count.
3. **Read it** in `Service`, in the feature's own `Core*.cs` (`CoreScreens.cs` is the example):
   `_tracker.Commit()` first, then `_store.StatSums(start, end, StatKeys.Prefix(StatKeys.Call))`, and exes into names
   with `AppName(_store.GetApps(), exe)`.
   It's per day, so a period is `Period.Start/End` (`CorePeriod.cs`).
4. **Tests** in `tests\TestsTracker.cs` (`TestCollectors` and `TestOtherScreens` are the templates):
   - tick a `Tracker` from `MakeTracker(st)` with fake times and `Sample`s, with the probe as a lambda;
   - check the credited seconds, and that idle, ignored and private samples give nothing;
   - check that `svc.DeleteUsage(exe, null)` removes the keys.
   Add `Run(TestX);` to `Main`.
5. **Sample files and `DataVersion`.** A new stats key is not a format change: older builds keep keys they don't know.
   To pin it, add one line for it to `WriteSampleData` (`tests\TestsStore.cs`). `TestSampleFiles` then fails and
   leaves today's files in `tools\out\samples-now`: copy the changed stats file over `tests\samples`.
   `UsageStore.DataVersion` goes up **only** when older builds would misread a file (a new column, a changed meaning).
   That makes older builds read-only, so it is almost never right for a tracker.
6. **Show it**: a dialog (the `add-dialog` skill) or a line in an existing one. Add a README line saying it's
   "counted from this version on", and a CHANGELOG line at release.
7. `.\test.bat`, then commit.
