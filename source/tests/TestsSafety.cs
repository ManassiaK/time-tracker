using System;
using System.Collections.Generic;
using System.IO;
using TimeTracker;

// When things go wrong: files in use, a save or a backup that fails, the clock jumping, settings nobody can have chosen.
static partial class T
{
    /// <summary>A second goes to the day it ends in: time, timeline and PC-on time, for days that start at midnight and at 4 AM.</summary>
    static void TestDayRollover()
    {
        foreach (int h in new[] { 0, 4 })   // the day starts at midnight, or at 4 AM
        {
            int startHour = h;
            var st = new UsageStore(NewDir());
            st.EditSettings(x => x.DayStartHour = startHour);
            var tr = MakeTracker(st);
            DateTime edge = new DateTime(2026, 12, 3, h, 0, 0);
            for (int i = -2; i <= 1; i++) tr.Tick(10 + i, edge.AddSeconds(i), S("a.exe"));
            tr.Commit();
            string what = "day starting at " + h + ": ";
            Near(1, Secs(st, "2026-12-02", "2026-12-02"), what + "the second before it belongs to the old day");
            Near(2, Secs(st, "2026-12-03", "2026-12-03"), what + "the interval ending on it and the next go to the new one");
            Check(st.Rows("2026-12-03", "2026-12-03").TrueForAll(r => r.Hour == startHour), what + "in its first hour");
            Near(1, st.StatSums("2026-12-02", "2026-12-02", StatKeys.On)[StatKeys.On], what + "PC-on time, old day");
            Near(2, st.StatSums("2026-12-03", "2026-12-03", StatKeys.On)[StatKeys.On], what + "PC-on time, new day");
            Near((24 + h) * 3600 - 1, st.Segments("2026-12-02")[0].End, what + "the old day's timeline ends there");
            var seg = st.Segments("2026-12-03");
            Check(seg.Count == 1 && seg[0].End == h * 3600 + 1, what + "the new day's timeline starts");
        }
    }

    /// <summary>A file that can't be written is written by the next save, for each of the nine kinds: nothing is lost on the way.</summary>
    static void TestFailedSaves()
    {
        if (Path.DirectorySeparatorChar != '\\') return;   // elsewhere an open file can be replaced
        string dir = NewDir(), twinDir = NewDir();
        var st = new UsageStore(dir); var twin = new UsageStore(twinDir);
        WriteSampleData(st); WriteSampleData(twin); st.Save(); twin.Save();
        string[] files = { "usage-2026-11.tsv", "sessions-2026-11.tsv", "stats-2026-11.tsv", "rules.tsv", "milestones.tsv",
                           "focus.tsv", "limits.tsv", "apps.tsv", "settings.ini" };
        string logWas = Log.Path; Log.Path = null;
        try
        {
            for (int n = 0; n < files.Length; n++)
            {
                int i = n;
                Action<UsageStore> edit = s =>
                {
                    s.AddUsage("2026-11-02", 9, "code.exe", "n" + i, 10);
                    s.AddSegment("2026-11-02", "code.exe", 40000 + i * 100, 40010 + i * 100);
                    s.AddStat("2026-11-02", "in.keys", 1);
                    s.SetRules(new List<TitleRule> { new TitleRule { Contains = "r" + i, Exe = "", Category = "Work" } });
                    s.AddMilestone("m|" + i);
                    s.AddFocus(new FocusRecord { Start = new DateTime(2026, 11, 3, 9, 0, 0).AddHours(i), Minutes = 25, Focused = 60 });
                    s.SetLimit("game.exe", 3600 + i);
                    s.SetCustomName("code.exe", "N" + i);
                    s.SetIdleMinutes(10 + i);
                };
                var was = new Dictionary<string, string>();
                foreach (string f in files) was[f] = File.ReadAllText(Path.Combine(dir, f));
                edit(st); edit(twin); twin.Save();
                using (new FileStream(Path.Combine(dir, files[i]), FileMode.Open, FileAccess.Read, FileShare.Read))   // readable, not replaceable
                {
                    st.Save();
                    foreach (string f in files)
                        Check((File.ReadAllText(Path.Combine(dir, f)) == was[f]) == (f == files[i]),
                              "save with " + files[i] + " in use: " + f + (f == files[i] ? " keeps its old content" : " is written"));
                }
                st.Save();   // nothing changed since: only the retry
                string diff = FirstFileDifference(twinDir, dir);
                Check(diff == null && File.ReadAllText(Path.Combine(dir, "settings.ini")) == File.ReadAllText(Path.Combine(twinDir, "settings.ini")),
                      "saved again once " + files[i] + " is free: nothing was lost (" + diff + ")");
            }
            Eq(0, Directory.GetFiles(dir, "*.tmp").Length, "no temp files left after failed saves");
        }
        finally { Log.Path = logWas; }
    }

    /// <summary>A backup that can't copy everything is none, and nothing is deleted without its safety copy.</summary>
    static void TestFailedBackups()
    {
        DateTime d1 = new DateTime(2026, 12, 1), d2 = new DateTime(2026, 12, 2);
        // restoring an older backup must not make today's again: it still holds what there was before the restore
        var r = new UsageStore(NewDir());
        r.AddUsage("2026-12-01", 9, "a.exe", "", 100); r.AutoBackup(d1);
        r.AddUsage("2026-12-01", 9, "a.exe", "", 500); r.AutoBackup(d2);
        r.RestoreBackup("2026-12-01");
        Near(100, Secs(r, null, null), "the older backup is back");
        Check(!r.AutoBackup(d2), "today's backup isn't made again after a restore");
        r.RestoreBackup("2026-12-02");
        Near(600, Secs(r, null, null), "so it still holds what there was before it");

        if (Path.DirectorySeparatorChar != '\\') return;
        string dir = NewDir(), backups = Path.Combine(dir, "backups");
        var st = new UsageStore(dir);
        Service svc = Svc(st, d2);
        st.AddUsage("2026-12-01", 9, "a.exe", "", 600);
        Check(st.AutoBackup(d1), "a first backup");
        string usage = Path.Combine(dir, "usage-2026-12.tsv");
        Func<Action, bool> fails = a => { try { a(); } catch (IOException) { return true; } return false; };
        using (new FileStream(usage, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Check(fails(() => st.AutoBackup(d2)) && !st.ListBackups().Contains("2026-12-02"), "a backup that can't copy a file is no backup");
            Check(fails(() => st.CreateBackup("2026-12-01")) && File.Exists(Path.Combine(backups, "2026-12-01", "usage-2026-12.tsv")),
                  "and an earlier one of that name stays whole");
            Check(fails(svc.ClearAll), "delete everything stops when its safety copy can't be made");
            Check(fails(() => svc.DeleteUsage("a.exe", null)), "deleting an app too");
            Near(600, Secs(st, null, null), "and nothing was deleted");
        }
        // time that isn't on the disk yet and can't be put there would be missing from the safety copy
        st.AddUsage("2026-12-01", 9, "a.exe", "", 5);
        string log = Log.Path;
        Log.Path = null;
        using (new FileStream(usage, FileMode.Open, FileAccess.Read, FileShare.Read))   // can be copied, not replaced
        {
            Throws(svc.ClearAll, "delete everything with unsaved time that can't be saved");
            Throws(() => svc.DeleteUsage("a.exe", null), "deleting an app then");
            Throws(() => st.RestoreBackup("2026-12-01"), "a restore then");
        }
        Log.Path = log;
        Near(605, Secs(st, null, null), "and all of it is still there");
        st.SetDayTotal("a.exe", "2026-12-01", 600);
        Eq("2026-12-01", st.GetSettings().LastBackup, "the failed backup isn't remembered as made");
        Check(st.AutoBackup(d2) && File.Exists(Path.Combine(backups, "2026-12-02", "usage-2026-12.tsv")), "so the next try makes it");
        Near(600, Secs(new UsageStore(dir), null, null), "and a new start reads everything");
    }

    /// <summary>A restore that can neither finish nor be taken back keeps every copy there is.</summary>
    static void TestRestoreStuck()
    {
        if (Path.DirectorySeparatorChar != '\\') return;
        string dir = NewDir(), kept = Path.Combine(dir, "backups", "before-restore.new");
        var st = new UsageStore(dir);
        st.AddUsage("2026-12-01", 9, "a.exe", "", 100); st.CreateBackup("2026-12-01");
        st.AddUsage("2026-12-01", 9, "a.exe", "", 500); st.Save();
        string files = string.Join(",", DataFiles(dir)), logWas = Log.Path;
        Log.Path = null;
        try
        {
            using (new FileStream(Path.Combine(dir, "usage-2026-12.tsv"), FileMode.Open, FileAccess.Read, FileShare.Read))   // can be copied, not deleted
                Throws(() => st.RestoreBackup("2026-12-01"), "a data file in use: the restore says so");
        }
        finally { Log.Path = logWas; }
        Near(600, Secs(st, null, null), "the data in memory is as before");
        Eq(files, string.Join(",", DataFiles(dir)), "every data file is there");
        Check(File.Exists(Path.Combine(kept, "usage-2026-12.tsv")), "the copy from just before is kept");
        Near(600, Secs(new UsageStore(dir), null, null), "a new start reads it all");
        st.RestoreBackup("2026-12-01");
        Near(100, Secs(st, null, null), "the restore works once the file is free");
        Check(!Directory.Exists(kept), "and no half-named copy stays");
    }

    /// <summary>A restore that worked is no failure when only its copy's folder can't get its final name (open in Explorer).</summary>
    static void TestRestoreNamedLater()
    {
        if (Path.DirectorySeparatorChar != '\\') return;
        string dir = NewDir(), root = Path.Combine(dir, "backups"), last = Path.Combine(root, UsageStore.BeforeRestore), logWas = Log.Path;
        var st = new UsageStore(dir);
        st.AddUsage("2026-12-01", 9, "a.exe", "", 100); st.CreateBackup("2026-12-01");
        st.AddUsage("2026-12-01", 9, "a.exe", "", 500);
        st.RestoreBackup("2026-12-01");   // makes a before-restore, held open below
        Log.Path = null;
        try
        {
            using (new FileStream(Path.Combine(last, "usage-2026-12.tsv"), FileMode.Open, FileAccess.Read, FileShare.Read))
                st.RestoreBackup("2026-12-01");
            Near(100, Secs(st, null, null), "the restore is done all the same");
            Check(Directory.Exists(Path.Combine(root, UsageStore.RestoreUnfinished)), "its copy waits under the other name");
            var next = new UsageStore(dir);
            Eq(null, next.UnfinishedRestore(), "the next start doesn't take it for one that was cut off");
            Check(Directory.Exists(last) && !Directory.Exists(Path.Combine(root, UsageStore.RestoreUnfinished)), "and gives it its name");
            Eq(0, Directory.GetFiles(last, "*.txt").Length, "with nothing extra in it");
        }
        finally { Log.Path = logWas; }
    }

    /// <summary>A backup that fails halfway leaves no half copy: on a full disk it would hold the room the data needs.</summary>
    static void TestFullDiskBackup()
    {
        if (Path.DirectorySeparatorChar != '\\') return;
        string dir = NewDir(), root = Path.Combine(dir, "backups");
        var st = new UsageStore(dir);
        st.AddUsage("2026-12-01", 9, "a.exe", "", 100); st.Save();
        using (new FileStream(Path.Combine(dir, "usage-2026-12.tsv"), FileMode.Open, FileAccess.Read, FileShare.None))   // can't be copied
            try { st.CreateBackup("2026-12-01"); Check(false, "a file that can't be copied: the backup fails"); }
            catch (Exception ex) { Check(!(ex is NullReferenceException), "a file that can't be copied: the backup fails"); }
        Eq(0, Directory.Exists(root) ? Directory.GetDirectories(root, "*.partial").Length : 0, "and leaves nothing half made");
        st.CreateBackup("2026-12-01");
        Check(Directory.Exists(Path.Combine(root, "2026-12-01")), "the next one works");
    }

    /// <summary>A data folder as a power cut in the middle of restoring a backup leaves it: 600 s before the restore, a backup
    /// of 100 s, the old files gone and only some of the backup's there.</summary>
    static string CutOffRestore()
    {
        string dir = NewDir(), backups = Path.Combine(dir, "backups");
        var st = new UsageStore(dir);
        st.AddUsage("2026-12-01", 9, "a.exe", "", 100); st.CreateBackup("2026-12-01");
        st.AddUsage("2026-12-01", 9, "a.exe", "", 500); st.SetLimit("a.exe", 3600);
        st.CreateBackup(UsageStore.RestoreUnfinished, true);
        foreach (string f in DataFiles(dir)) File.Delete(Path.Combine(dir, Path.GetFileName(f)));
        File.Copy(Path.Combine(backups, "2026-12-01", "apps.tsv"), Path.Combine(dir, "apps.tsv"));
        return dir;
    }

    /// <summary>A restore cut off by a power cut: the copy from just before is offered, survives whatever comes next, and
    /// brings everything back.</summary>
    static void TestRestoreCutOff()
    {
        string dir = CutOffRestore(), backups = Path.Combine(dir, "backups");
        var st = new UsageStore(dir);
        Near(0, Secs(st, null, null), "after the power cut the time is missing");
        Eq(UsageStore.RestoreUnfinished, st.UnfinishedRestore(), "the copy from just before is found");
        Eq(UsageStore.RestoreUnfinished, string.Join(",", st.SafetyCopies().ToArray()), "and listed");
        st.RestoreBackup(UsageStore.RestoreUnfinished);
        Near(600, Secs(st, null, null), "it brings the time back");
        Eq(1, st.GetLimits().Count, "and the limits");
        Near(600, Secs(new UsageStore(dir), null, null), "for the next start too");
        Eq(null, new UsageStore(dir).UnfinishedRestore(), "which has nothing to offer any more");
        Eq(UsageStore.BeforeRestore, string.Join(",", st.SafetyCopies().ToArray()), "only the usual copy of what was replaced is left");

        // cut off a second time, while the copy was being put back: it is still the good copy that is offered
        dir = CutOffRestore(); backups = Path.Combine(dir, "backups");
        st = new UsageStore(dir);
        st.CreateBackup(UsageStore.BeforeRestore + ".cut", true);
        foreach (string f in DataFiles(dir)) File.Delete(Path.Combine(dir, Path.GetFileName(f)));
        st = new UsageStore(dir);
        Eq(UsageStore.RestoreUnfinished, st.UnfinishedRestore(), "cut off again: offered again");
        string log = Log.Path;
        Log.Path = null;
        try
        {
            using (new FileStream(Path.Combine(backups, UsageStore.RestoreUnfinished, "usage-2026-12.tsv"), FileMode.Open, FileAccess.Read, FileShare.None))
                Throws(() => st.RestoreBackup(UsageStore.RestoreUnfinished), "a copy that can't be read right now: said so");
        }
        finally { Log.Path = log; }
        Eq(UsageStore.RestoreUnfinished, st.UnfinishedRestore(), "and kept for another try");
        st.RestoreBackup(UsageStore.RestoreUnfinished);
        Near(600, Secs(new UsageStore(dir), null, null), "with all the time");
        Check(!Directory.Exists(Path.Combine(backups, UsageStore.BeforeRestore + ".cut")), "no half-named copy stays");

        // left alone: it gets a name of its own, and other restores don't touch it
        dir = CutOffRestore();
        st = new UsageStore(dir);
        Eq(UsageStore.CutRestore, st.KeepUnfinishedRestore(), "a No keeps the copy");
        Eq(null, st.UnfinishedRestore(), "without asking again");
        st.RestoreBackup("2026-12-01"); st.RestoreBackup(UsageStore.BeforeRestore);
        Check(st.SafetyCopies().Contains(UsageStore.CutRestore), "other restores leave it there");
        st.CreateBackup(UsageStore.RestoreUnfinished); st.AddUsage("2026-12-01", 9, "b.exe", "", 7); st.Save();
        st.RestoreBackup("2026-12-01");   // a second unfinished one nobody was asked about
        Check(st.SafetyCopies().Contains(UsageStore.CutRestore + "-2"), "a second one gets the next name");
        st.RestoreBackup(UsageStore.CutRestore);
        Near(600, Secs(st, null, null), "and it can be restored any time later");
        Check(!st.SafetyCopies().Contains(UsageStore.CutRestore), "after which it is gone: its data is the data again");

        // cut off before anything was replaced: nothing is missing, so nothing is asked
        st.Save(); st.CreateBackup(UsageStore.RestoreUnfinished);
        st = new UsageStore(dir);
        Eq(null, st.UnfinishedRestore(), "a copy that says the same as the data isn't offered");
        Check(!st.SafetyCopies().Contains(UsageStore.RestoreUnfinished), "and goes");
    }

    /// <summary>A save cut off half-way, the clock changing twice a year, sleep and the idle limit to the second.</summary>
    static void TestClockEdges()
    {
        string dir = NewDir();
        var a = new UsageStore(dir); a.AddUsage("2026-12-02", 9, "a.exe", "", 60); a.Save();
        string tmp = Path.Combine(dir, "usage-2026-12.tsv.tmp");
        File.WriteAllText(tmp, "2026-12-02\t9\ta.exe\t\t99");   // a crash in the middle of a save
        Near(60, Secs(new UsageStore(dir), null, null), "a half-written .tmp is ignored");
        Check(!File.Exists(tmp), "and removed");

        var st = new UsageStore(NewDir()); var tr = MakeTracker(st);   // the day starts at 4 AM
        tr.Tick(0, new DateTime(2026, 11, 1, 1, 59, 58), S("a.exe")); tr.Tick(1, new DateTime(2026, 11, 1, 1, 59, 59), S("a.exe"));
        tr.Tick(2, new DateTime(2026, 11, 1, 1, 0, 0), S("a.exe")); tr.Tick(3, new DateTime(2026, 11, 1, 1, 0, 1), S("a.exe"));
        tr.Commit();
        Near(3, Secs(st, "2026-10-31", "2026-10-31"), "clocks back: every second counts once");
        double len = 0; foreach (Segment g in st.Segments("2026-10-31")) len += g.Length;
        Near(3, len, "clocks back: and once on the timeline");

        st = new UsageStore(NewDir()); tr = MakeTracker(st);
        tr.Tick(0, new DateTime(2026, 3, 8, 1, 59, 59), S("a.exe")); tr.Tick(1, new DateTime(2026, 3, 8, 3, 0, 0), S("a.exe"));
        tr.Commit();
        Near(1, Secs(st, null, null), "clocks forward: the skipped hour isn't counted");

        st = new UsageStore(NewDir()); st.SetIdleMinutes(5); tr = MakeTracker(st);
        DateTime t = new DateTime(2026, 12, 2, 10, 0, 0);
        tr.Tick(0, t, S("a.exe")); tr.Tick(5, t.AddSeconds(5), S("a.exe")); tr.Commit();
        Near(5, Secs(st, null, null), "a 5 s gap still counts");
        tr.Tick(10.5, t.AddSeconds(10.5), S("a.exe")); tr.Commit();
        Near(5, Secs(st, null, null), "a longer one is sleep");
        Near(5, st.StatSums(null, null, StatKeys.On)[StatKeys.On], "for PC-on time too");
        tr.Tick(11, t.AddSeconds(11), S("a.exe", "", 299.9)); Eq("active", tr.State, "just under the idle limit");
        tr.Tick(12, t.AddSeconds(12), S("a.exe", "", 300)); Eq("idle", tr.State, "at the idle limit");
    }

    /// <summary>A value outside its range in settings.ini is as if it weren't there.</summary>
    static void TestSettingsOutOfRange()
    {
        Func<string, Settings> load = line => { string d = NewDir(); File.WriteAllText(Path.Combine(d, "settings.ini"), line + "\n"); return new UsageStore(d).GetSettings(); };
        Settings normal = load("idle_minutes=5");   // the default
        foreach (string line in new[] { "idle_minutes=241", "idle_minutes=-1", "day_start_hour=7", "ui_scale=49", "ui_scale=301", "summary_hour=24",
                                        "night_start=24", "night_end=24", "break_reminder=601", "title_months=121", "title_months=-1", "recap_week=soon" })
        {
            Settings got = load(line);
            string changed = "";
            foreach (System.Reflection.FieldInfo f in typeof(Settings).GetFields())
                if (!object.Equals(f.GetValue(normal), f.GetValue(got))) changed += f.Name + " ";
            Eq("", changed, "settings.ini " + line + " is ignored");
        }
        Check(load("title_months=120").TitleMonths == 120 && load("idle_minutes=240").IdleMinutes == 240 && load("summary_hour=-1").SummaryHour == -1, "the ends of a range are fine");
    }

    /// <summary>A day with less than a minute of use doesn't end a quest streak.</summary>
    static void TestStreakMinute()
    {
        foreach (int secs in new[] { 59, 60 })
        {
            var st = new UsageStore(NewDir());
            for (int i = 1; i <= 3; i++) WorkDay(st, "2026-11-0" + i, 4);
            st.AddUsage("2026-11-04", 12, "notepad.exe", "", secs);
            Eq(secs < 60 ? 3 : 0, Svc(st, new DateTime(2026, 11, 5)).GetGame().Streak, "a quest-less day of " + secs + " s");
        }
    }
}
