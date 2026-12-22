using System;
using System.Collections.Generic;
using System.IO;
using TimeTracker;

/// <summary>Bugs found by reading the code through (2026-12-22), each with the test that showed it.</summary>
static partial class T
{
    static string[] DataFiles(string dir)
    {
        var l = new List<string>();
        foreach (string f in Directory.GetFiles(dir)) if (f.EndsWith(".tsv") || f.EndsWith(".ini")) l.Add(Path.GetFileName(f));
        l.Sort(string.CompareOrdinal);
        return l.ToArray();
    }

    /// <summary>A restore replaces everything: no undo from before it, names learned again, and all or nothing.</summary>
    static void TestRestoreIsWhole()
    {
        const string day = "2026-12-02";
        string dir = NewDir();
        var st = new UsageStore(dir);
        var tr = MakeTracker(st, "Alpha");
        var svc = new Service(st, tr, () => new DateTime(2026, 12, 2));
        st.AddUsage(day, 9, "a.exe", "", 600); st.AddUsage("2026-11-02", 9, "a.exe", "", 60); st.AddUsage(day, 9, "b.exe", "", 300);
        svc.DeleteUsage("a.exe", null);
        Check(svc.UndoText != null, "a deleted app can be undone");
        svc.RestoreBackup(UsageStore.BeforeDelete);
        Near(960, Secs(st, null, null), "the copy brings it back");
        Check(svc.UndoText == null, "and the undo from before the restore is gone");
        svc.Undo();
        Near(960, Secs(st, null, null), "so its time can't come back twice");
        svc.DeleteUsage("a.exe", null);
        svc.ClearAll();
        Check(svc.UndoText == null, "deleting all data drops the undo too");
        svc.Undo();
        Near(0, Secs(st, null, null), "nothing comes back into the empty data");
        svc.RestoreBackup(UsageStore.BeforeDelete);

        // an app seen since the backup, gone from the restored data: it is named again when it is next in front
        st.CreateBackup("2026-12-01");
        var when = new DateTime(2026, 12, 2, 10, 0, 0);
        var s = new Sample("new.exe", @"C:\Apps\new.exe", "x", 0);
        tr.Tick(1, when, s); tr.Tick(2, when.AddSeconds(1), s);
        Eq("Alpha", st.GetApps()["new.exe"].Name, "a new app gets its name");
        svc.RestoreBackup("2026-12-01");
        Check(!st.GetApps().ContainsKey("new.exe") || st.GetApps()["new.exe"].Name == null, "the older data doesn't know it");
        tr.Tick(3, when.AddSeconds(2), s); tr.Tick(4, when.AddSeconds(3), s);
        AppInfo a;
        Check(st.GetApps().TryGetValue("new.exe", out a) && a.Name == "Alpha" && a.Path != null, "seen again after the restore, it gets its name and path back");

        // a backup that can't be read to the end: the data stays as it was, in memory and on the disk
        svc.Undo(); tr.Commit(); st.Save();
        double all = Secs(st, null, null);
        string[] before = DataFiles(dir);
        string src = Path.Combine(dir, "backups", "2026-12-01");
        string last = null;
        foreach (string f in Directory.GetFiles(src)) if (last == null || string.CompareOrdinal(f, last) > 0) last = f;
        using (new FileStream(last, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Throws(() => svc.RestoreBackup("2026-12-01"), "a backup file in use: the restore says so");
        Eq(string.Join(",", before), string.Join(",", DataFiles(dir)), "a restore that failed leaves every data file there");
        Near(all, Secs(st, null, null), "the data in memory is as before");
        Near(all, Secs(new UsageStore(dir), null, null), "and what a new start reads");
        Check(!Directory.Exists(Path.Combine(dir, "backups", "before-restore.new")), "no half-named copy left behind");
        svc.RestoreBackup("2026-12-01");
        Check(!st.GetApps().ContainsKey("new.exe"), "and the restore works once the file is free");
    }

    /// <summary>Removing a stretch takes the project time that went with it, and undo brings it back.</summary>
    static void TestRemoveTimeProjects()
    {
        const string day = "2026-12-02";
        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 12, 2));
        st.AddUsage(day, 9, "code.exe", "", 3600); st.AddSegment(day, "code.exe", 9 * 3600, 10 * 3600);
        string prj = StatKeys.Of(StatKeys.Project, "code.exe", "TimeTracker");
        st.AddStat(day, prj, 3600);
        svc.RemoveTime(day, 9 * 3600, 9.5 * 3600);
        Near(1800, StatOf(st, day, prj), "half the hour removed: half the project's time");
        svc.Undo();
        Near(3600, StatOf(st, day, prj), "undo brings it back");
    }

    /// <summary>Today's report is set against yesterday up to this time of day, whenever the day starts.</summary>
    static void TestTodaysReport()
    {
        var st = new UsageStore(NewDir());
        var today = new DateTime(2026, 12, 9);
        var svc = Svc(st, today);
        svc.Clock = () => today.AddHours(12);
        st.AddUsage("2026-12-08", 9, "code.exe", "", 1800);
        st.AddUsage("2026-12-08", 20, "code.exe", "", 3600);
        st.AddUsage("2026-12-09", 9, "code.exe", "", 600);
        Near(1800, svc.GetRecap("day", today).PrevTotal, "at noon: yesterday's morning, not its evening");
        st.EditSettings(x => x.DayStartHour = 0);
        Near(1800, svc.GetRecap("day", today).PrevTotal, "the same with a day that starts at midnight");
        svc.Clock = () => today.AddHours(23);
        Near(5400, svc.GetRecap("day", today).PrevTotal, "late at night: the evening too");
        svc.Clock = () => today.AddDays(-300);
        Near(5400, svc.GetRecap("day", today).PrevTotal, "a clock on another day: all of yesterday");

        // an app no longer tracked still counts in the year's total, so in its busiest day too (as in a month's)
        st.AddUsage("2026-12-01", 9, "old.exe", "", 9000);
        svc.SetIgnored("old.exe", true);
        Eq("2026-12-01", svc.GetRecap("month", today).BusiestDay.Day, "the month's busiest day");
        Eq("2026-12-01", svc.GetRecap("year", today).BusiestDay.Day, "is the year's as well");
        Near(9000, svc.GetRecap("year", today).BusiestDay.Seconds, "with the same time");
    }

    /// <summary>Edge's "and N more pages" is cut off the end only.</summary>
    static void TestEdgePages()
    {
        Eq("Tips and Tricks - Reddit", Extract.StripBrowser("Tips and Tricks - Reddit and 3 more pages - Personal - Microsoft\u200b Edge"), "an \"and\" in the page's own title stays");
        Eq("The Verge", Extract.SiteOf("msedge.exe", "Phones and Tablets - The Verge and 12 more pages - Personal - Microsoft\u200b Edge"), "so its site is found");
        Eq("The Verge", Extract.SiteOf("msedge.exe", "Phones - The Verge and 1 more page - Personal - Microsoft\u200b Edge"), "two tabs: \"1 more page\"");
        Eq("Read this and more pages", Extract.StripBrowser("Read this and more pages"), "no number: part of the title");
    }

    /// <summary>A swap late in the day never hands out a quest whose time has passed.</summary>
    static void TestLateSwap()
    {
        var today = new DateTime(2026, 12, 9);
        int tried = 0, bad = 0;
        for (int i = 0; i < 12; i++)
            for (int at = 0; at < 3; at++)
            {
                DateTime d = today.AddDays(i);
                var st = new UsageStore(NewDir());
                st.EditSettings(x => x.QuestsFrom = "2026-12-01");
                var svc = Svc(st, d);
                svc.Clock = () => d.AddHours(18);
                Quest q = svc.GetGame().Quests[at];
                if (q.Done || !q.Swappable) continue;
                Quest got = svc.SwapQuest(at);
                tried++;
                if (got.Missed || got.Id == q.Id || !got.Swapped) bad++;
                if (Svc(new UsageStore(st.Dir), d).GetGame().Quests[at].Id != got.Id) bad++;   // the replay agrees after a restart
            }
        Check(tried > 10, "swaps at 6 PM: " + tried);
        Eq(0, bad, "every one gives a quest that can still be done, and keeps it");
    }
}
