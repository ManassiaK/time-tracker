using System;
using System.Collections.Generic;
using TimeTracker;

static partial class T
{
    static double StatOf(UsageStore st, string day, string key)
    {
        double v;
        return st.StatSums(day, day, key).TryGetValue(key, out v) ? v : 0;
    }

    static void TestRemoveTime()
    {
        const string day = "2026-12-02";
        string dir = NewDir();
        var st = new UsageStore(dir);
        // code 9:30-10:30 (two titles in hour 9), chrome 10:30-11:00, spotify on another screen; 1:00-1:30 AM after midnight
        st.AddUsage(day, 9, "code.exe", "a", 1200); st.AddUsage(day, 9, "code.exe", "b", 600); st.AddUsage(day, 10, "code.exe", "a", 1800);
        st.AddSegment(day, "code.exe", 9.5 * 3600, 10.5 * 3600);
        st.AddUsage(day, 10, "chrome.exe", "x", 1800);
        st.AddSegment(day, "chrome.exe", 10.5 * 3600, 11 * 3600);
        st.AddUsage(day, 1, "game.exe", "", 1800);
        st.AddSegment(day, "game.exe", 25 * 3600, 25.5 * 3600);
        string site = StatKeys.Of(StatKeys.Site, "chrome.exe", "GitHub"), scr = StatKeys.Of(StatKeys.Screen, "spotify.exe");
        st.AddStat(day, site, 1800); st.AddStat(day, scr, 3600); st.AddStat(day, StatKeys.On, 7200);
        Tracker tr = MakeTracker(st);
        var svc = new Service(st, tr, () => new DateTime(2026, 12, 2));
        Check(svc.UndoText == null, "nothing to undo yet");

        // 10:00-10:45: half an hour of code (hour 10 only) and a quarter of chrome
        Near(2700, svc.RemoveTime(day, 10 * 3600, 10.75 * 3600), "seconds removed");
        Near(4500, Secs(st, day, day), "day total");
        Near(1800, AppSecs(st, day, "code.exe"), "code keeps hour 9");
        Near(900, AppSecs(st, day, "chrome.exe"), "chrome keeps 15 minutes");
        List<Segment> segs = st.Segments(day);
        Eq(3, segs.Count, "timeline: code, chrome, game");
        Near(10 * 3600, segs[0].End, "code ends where the cut starts");
        Near(10.75 * 3600, segs[1].Start, "chrome starts where the cut ends");
        Near(900, StatOf(st, day, site), "site time shrinks with chrome's");
        Near(3600 * 4500 / 7200.0, StatOf(st, day, scr), "other screens shrink with the day");
        Near(7200, StatOf(st, day, StatKeys.On), "PC-on time is kept");
        Check(svc.UndoText != null && svc.UndoText.StartsWith("Removed 10:00"), "undo text: " + svc.UndoText);

        // nothing there: no change, the undo stays
        Near(0, svc.RemoveTime(day, 15 * 3600, 16 * 3600), "an empty stretch removes nothing");
        Check(svc.UndoText != null && svc.UndoText.StartsWith("Removed 10:00"), "an empty removal keeps the undo");

        // tracking goes on, then undo: everything comes back and the new time stays
        st.AddUsage(day, 11, "chrome.exe", "x", 10);
        st.AddSegment(day, "chrome.exe", 11 * 3600, 11 * 3600 + 10);
        svc.Undo();
        Check(svc.UndoText == null, "undo used up");
        Near(7210, Secs(st, day, day), "all back, plus what was tracked since");
        segs = st.Segments(day);
        Eq(3, segs.Count, "pieces joined again");
        Near(9.5 * 3600, segs[0].Start, "code from 9:30"); Near(10.5 * 3600, segs[0].End, "to 10:30");
        Near(11 * 3600 + 10, segs[1].End, "chrome through the new time");
        Near(1800, StatOf(st, day, site), "site back");
        Near(3600, StatOf(st, day, scr), "other screens back");
        Near(7210, Secs(new UsageStore(dir), day, day), "undo is saved");

        // after midnight: 1:15-1:20 AM is clock hour 1
        Near(300, svc.RemoveTime(day, 25.25 * 3600, 25.25 * 3600 + 300), "after midnight");
        Near(1500, AppSecs(st, day, "game.exe"), "from hour 1");
        svc.Undo();
        Near(1800, AppSecs(st, day, "game.exe"), "after midnight undone");

        // deleting and changing an app's time can be undone too
        svc.DeleteUsage("code.exe", day);
        Near(0, AppSecs(st, day, "code.exe"), "deleted");
        Check(svc.UndoText != null && svc.UndoText.StartsWith("Deleted "), "delete undo text: " + svc.UndoText);
        svc.Undo();
        Near(3600, AppSecs(st, day, "code.exe"), "delete undone");
        Check(st.Segments(day).Exists(s => s.Exe == "code.exe"), "its timeline back");
        svc.SetUsage("code.exe", day, "2h");
        svc.Undo();
        Near(3600, AppSecs(st, day, "code.exe"), "a raised total undone");
        svc.SetUsage("code.exe", day, "15m");
        Near(900, AppSecs(st, day, "code.exe"), "lowered");
        svc.Undo();
        Near(3600, AppSecs(st, day, "code.exe"), "a lowered total undone");
        svc.Undo();
        Near(3600, AppSecs(st, day, "code.exe"), "undo with nothing left changes nothing");
    }

    static double AppSecs(UsageStore st, string day, string exe)
    {
        double t = 0;
        foreach (var r in st.Rows(day, day)) if (r.Exe == exe) t += r.Seconds;
        return t;
    }
}
