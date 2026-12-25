# Data: the files in `%APPDATA%\TimeTracker\`

For Claude. Read this before touching any Store file, `StatKeys`, a file format, a setting or anything that edits a past day.
`CLAUDE.md` has the rules for the rest of the app. **Never touch the real data folder**: run the app on a copy with `--data <dir>`.

## Files (UTF-8 TSV)
- `usage-YYYY-MM.tsv` (day, hour, exe, title, seconds, [rule category]); `sessions-YYYY-MM.tsv` (seconds from the *logical*
  midnight, can pass 24h); `stats-YYYY-MM.tsv` (keys joined by `\u001f`, `UsageStore.Sep`). Every key kind
  is in `StatKeys` (`CoreStatKeys.cs`); a new per-day number is a new key there (the `add-tracker` skill): older builds keep keys they don't know.
- These three kinds are read at start by `StoreLoad.cs`: a worker per file, so nothing in a reader may touch the store, and
  each line by hand. Which lines count is pinned by `TestLoader` (`tests\TestsLoad.cs`), which reads the same files with the
  plain loops every earlier build used: a change to what a line may look like goes into both.
- **Old titles stay on disk** (`StoreTitles.cs`). A usage file older than the newest one and the 12 before it is loaded
  without its title text: its days hold one row per hour, app and rule category (same totals), and the month is in
  `_titlesOnDisk`. The file keeps everything; `Save` writes a month from memory, so:
  - **Before changing a day's usage rows, call `WarmDay(day)`** (`WarmWhere` for many days) under the lock, before the
    first change: it reads the month back. Every writer does (`AddLocked`, `SetDayTotal`, `DeleteUsage`, `ShrinkUsage`,
    `Undo`, `RenameApp`, `ForgetTitles`); a new one must too. `Save` refuses to write a month still on disk and logs it.
  - **Never read `Title` from `_days` directly**: go through `PerTitledDay` (as `Titles` and `SearchTitles` do), which
    reads the old files with the lock released. Everything that reads `Rows()` needs nothing.
  - Data no build writes (a usage file with another name, a day in another month's file) keeps everything in memory.
  - `TestTitlesOnDisk` runs every reader and writer against a store that holds everything (`new UsageStore(dir, int.MaxValue)`,
    which is also what a test comparing `Lines()` wants): a new writer or title reader gets a line there.
- `title_months` (Settings > Data, 0 = keep) > 0: once a day the titles of every day before the last N whole months are
  dropped (`UsageStore.ForgetTitles`, run by `Service.TidyHistory` from `Program.Chores`): a day's rows fold into one per
  hour, app and rule category, the time stays, and the month's file is rewritten by the next save. The stats (websites,
  documents, projects...) are never forgotten: the user asked that site names stay for ever (`TestTidyHistory`).
  Settings asks first when the choice drops titles there are now (`Service.ForgetsTitles`), and makes `before-delete`.
- `pause_until` is an ISO time, or `resume` (`Tracker.UntilResumed`: no end, kept over a restart; older builds read it as not paused).
- `fit_hours` (`0` only: the chart keeps every hour in its place) is written only when off.
- `limits_shown`: today's limit notices, so a restart doesn't show them again. `limit_badges_from` (a day, set with the
  very first limit when no limit badge is earned): days before it don't count for the limit badges. Badges earned earlier stay.
- The folder in an app key loses its version (`some tool 1.2.3\game.exe` is `some tool\game.exe`, `AppNames.Versionless`): an
  update must not make a new app. Data stored under a versioned key is moved at load, like the generic ones.
- Also `apps.tsv`, `limits.tsv` (exe, `cat:Name` or `site:Name`: a website in any browser, from the `site` stats; an optional third column `weekdays` or `weekends` makes a limit for those days only, replacing the every-day one there: older builds ignore the column and hold it every day), `rules.tsv`, `focus.tsv`, `milestones.tsv`, `settings.ini`, `backups\`
  (plus an optional copy in `backup_copy`: `CopyBackupOut` never creates that folder and never throws).
- `backups\`: a dated folder a day, pruned by `UsageStore.BackupsToKeep` (the last 14, then the last of each of 8 weeks and
  of 12 months; the extra copy the same way), and two never pruned: `before-delete` (made by `Service.ClearAll` and by
  deleting all of an app's time) and `before-restore`. A restore is all or nothing (`PutFilesBack`). Its copy is called `before-restore.new` until it is done: one that is
  there at start means a restore was cut off, and `Program.OfferCutRestore` asks before anything is tracked. Yes puts it back; No (or another restore)
  renames it `restore-cut-off`, listed in Backups until it is restored, never pruned. Anything new that deletes data in bulk makes `before-delete` first.
  A restore that worked but whose copy couldn't be renamed (a file in use) leaves a `restored.txt` in it, and the next start renames it
  without asking (`NameRestoreCopy`). A backup that fails removes its `.partial` (`DropPartial`) and is tried again after 30 minutes.
  Every data file is written by `WriteAtomic`: a `.tmp` flushed to the disk, then swapped in.
- `icons\`: a PNG per app (`MainForm.LoadAppIcon`, `KeptIcon`), its exe's icon, written when the window first shows the
  app and again after a month; read only when the exe gives none (uninstalled, moved). A cache: not in the backups or the
  extra copy (they take the top folder's files only), safe to delete. Only the phone view's icons (`PhoneIcons.cs`) read it, too.
- `summary.tsv`: only while `share_summary` is on (Settings > Data > Summary for other apps). `CoreShare.cs` writes it three
  times a day from `Program.Chores`, on a worker thread, for other programs on the PC;
  TimeTracker never reads it back, and switching the setting off deletes it. The format is at the top of `CoreShare.cs`:
  a change another program would misread raises the `v1` in its first line.
- `phone.key` and `phone.state`: only once the phone view is set up. The link's secrets, protected for this Windows account,
  and what is on the relay; the format is at the top of `CorePhone.cs`. Their endings keep them out of `IsDataFile`, so no
  backup, extra copy or restore carries them: a restore must not bring a link back that was cut. Don't add `.key` or
  `.state` there. `phone.state` can be lost (everything is looked at again); without `phone.key` the feature is off.
- Changing a past day must `_merged.Remove(day)` **and** bump `_epoch` (or write through `Touch(day)`), or the game and
  the cached past part of long summaries (`Service.SummaryPast`, checked by `TestSummaryCache`) go stale.
- A new setting is a `Settings` field plus one row in `SettingDefs` (`StoreSettings.cs`): the `add-setting` skill.
- `milestones.tsv` is a set of keys, one a line, written by the game: badges seen (`badge|<family>|<tier>`), the day's quest
  swap (`quest|swap|<yyyy-MM-dd>|<index>`, 10 higher for a late one) and other one-time marks. `limits_from` (settings.ini, a day): when the first daily limit was set; the "Within your daily limits" streak in Records counts from it (missing = limits older than this setting: every day counts). `quests_from` (settings.ini, a day) is when the second
  quest book starts (`docs/GAME.md`): days before it keep their old quests. Older builds keep both and ignore them.
- The setup (`DataFolder`, `Installer`): a first install can bring a backup over, all or nothing, only where no time is tracked yet
  (settings already there go to `before-restore`). Removing the program keeps the data; when asked it goes to the Recycle Bin
  as a whole, never deleted for good, and the extra copy's folder is never touched.
- Other versions: settings.ini keys this build doesn't know are kept and written back. `data_version`
  (`UsageStore.DataVersion`, now 1) goes up only when a file format changes in a way older builds would misread: data with a
  higher number opens **read-only** (`UsageStore.ReadOnly`: no saves, backups or restores; the header says so).
  `tests\samples` pins every file as written today (`TestSampleFiles`); after a deliberate format change, copy the new files
  from `tools\out\samples-now` and decide whether `DataVersion` must go up.
