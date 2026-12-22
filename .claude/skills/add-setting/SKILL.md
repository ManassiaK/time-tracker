---
name: add-setting
description: Add a new persisted setting to TimeTracker (settings.ini) - a Settings field, one row in the settings table, a setter and a test. Use when a feature needs to remember a choice, a toggle, a size or any value between runs.
---

# Add a setting

A setting lives in `%APPDATA%\TimeTracker\settings.ini` as `key=value`. A new one doesn't change `data_version`: older
builds keep keys they don't know and write them back.

1. **Field** in `Settings` (`src\Model.cs`), with a default and a short comment:
   `public bool Celebrate = true;           // confetti in the window on a level-up or a new badge`
2. **Row** at the end of `SettingDefs` (`src\StoreSettings.cs`). Keys are lower_snake_case. Pick the helper:
   - `Bool("celebrate", s => s.Celebrate, (s, v) => s.Celebrate = v)`
   - `Int("summary_hour", -1, 23, get, set)`: out of range is ignored; add `v => v > 0` to write only when set
   - `Day(key, get, set)` (yyyy-MM-dd or nothing), `Text(key, maxLength, get, set)` (written when not empty),
     `Look(key, get, set)` (a reward key)
   Reading and writing both come from the row, so the two can't disagree. Add rows at the end: the write order is
   pinned by `tests\samples` (`TestSampleFiles`), so a new key also needs the samples renewed (see `docs/DATA.md`).
3. **Setter** on `Service` (`src\CoreFeatures.cs`, or the feature's own `Core*.cs`):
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
- **Game?** If the setting changes what the game counts, add it to the `key` string in `Service.GetGame`
  (`CoreGameRun.cs`, kept as `_gameKey`): a change then replays everything. Look settings stay out (see `docs/GAME.md`).
- **UI**: in `SettingsDialog` (`src\DialogsSettings.cs`) build the control, then
  `add("Tracking", "Title", "One short line saying what it does.", control);` (about 60 characters: it must not wrap) with one of `SettingsDialog.Groups` (Tracking,
  Display, Notifications, General, Data). That call is the row's data (`SettingsDialog.Rows`, a `SettingRow` each): the UI
  test checks every row's group is a tab, its title is unique, its text is a sentence ending in a period, and that it shows
  only on its tab. A new row needs no height change: the window sizes itself from the fullest tab (each group is a tab). Or put it in the feature's dialog. Call the setter through `App.Svc`. Follow the UI rules in CLAUDE.md and check it with the `screenshots` skill.
- **Test** in `tests\TestsStore.cs` (or the feature's `Tests*.cs`, run with `Run(TestX)` from `Main`): default value, set
  it, then load a new `UsageStore` on the same dir and check it survived.
- If the user should know about it, add a line to `README.txt` and copy it over `source\README.txt`.
- `.\test.bat`, then commit.
