---
name: add-setting
description: Add a new persisted setting to TimeTracker (settings.ini) - the four required code changes plus a test. Use when a feature needs to remember a choice, a toggle, a size or any value between runs.
---

# Add a setting

A setting lives in `%APPDATA%\TimeTracker\settings.ini` as `key=value`. It needs **four changes** (and a `KnownSettings`
entry); missing one means it silently resets on the next start. A new setting doesn't change `data_version`: older builds
keep keys they don't know. `celebrate` is a short example to copy (grep for it).

1. **Field** in `Settings` (`src\Model.cs`), with a default and a short comment:
   `public bool Celebrate = true;           // confetti in the window on a level-up or a new badge`
2. **Parse** in `UsageStore.Load` (`src\StoreFiles.cs`, the `else if (k == "...")` chain):
   `else if (k == "celebrate") _settings.Celebrate = v == "1";`
   Numbers: parse with `Fmt.Inv` / `CultureInfo.InvariantCulture` and clamp to a sane range; text: keep as is.
3. **Write** in `SettingsText` (`src\StoreFiles.cs`): `sb.Append("celebrate=").Append(b(s.Celebrate)).Append('\n');`
   Numbers with `Fmt.Inv`. Keys are lower_snake_case.
   Also add the key to `KnownSettings` (top of `UsageStore`): unknown keys are kept and written back as they were, so a
   key missing there would be written twice after a bad value (`TestOtherVersions` catches keys it sees written).
4. **Setter** on `Service` (`src\CoreFeatures.cs`, or the feature's own `Core*.cs`):
   ```csharp
   public void SetCelebrate(bool on)
   {
       _store.EditSettings(s => s.Celebrate = on);
       _store.Save();
   }
   ```
   For something written often (window size, positions), skip `_store.Save()`: the tracker's background flush saves it.
   Bad input from the user throws `UserException`.

Then:
- **Game?** If the setting changes what the game counts, add it to the `key` string in `Service.GetGame` (`CoreGameRun.cs`, kept as `_gameKey`): a change then replays everything.
  Look settings for rewards stay out of the key (see `docs/GAME.md`).
- **UI**: the control goes in `SettingsDialog` (`src\DialogsSettings.cs`) or the feature's dialog, calling the setter through
  `App.Svc`. Follow the UI rules in CLAUDE.md (`Theme.Px`, light/dark, 90%/200%) and check it with the `screenshots` skill.
- **Test** in `tests\TestsStore.cs` (or the feature's `Tests*.cs`, run with `Run(TestX)` from `Main`): default value, set it, then load a new `UsageStore` on the same dir and
  check it survived. Call the test from `Main`.
- If the user should know about it, add a line to `README.txt` and copy it over `source\README.txt`.
- `.\test.bat`, then commit.
