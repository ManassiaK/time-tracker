using System;
using System.Collections.Generic;
using System.IO;
using TimeTracker;

// The edges of the features: the first and last day of a range, the hours after midnight, exactly the limit, New Year.
static partial class T
{
    /// <summary>Removing a stretch takes the project, document and title-flag time that went with it, and its share of calls and sound; undo brings it back.</summary>
    static void TestRemoveTimeStats()
    {
        const string day = "2026-12-02";
        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 12, 2));
        st.AddUsage(day, 9, "code.exe", "", 3600); st.AddSegment(day, "code.exe", 9 * 3600, 10 * 3600);
        st.AddUsage(day, 10, "chrome.exe", "", 3600); st.AddSegment(day, "chrome.exe", 10 * 3600, 11 * 3600);
        string prj = StatKeys.Of(StatKeys.Project, "code.exe", "TimeTracker"), doc = StatKeys.Of(StatKeys.Doc, "code.exe", "a.cs");
        string flag = StatKeys.Of(StatKeys.TitleFlag, "code.exe", "404"), other = StatKeys.Of(StatKeys.TitleFlag, "chrome.exe", "404");
        string call = StatKeys.Of(StatKeys.Call, "teams.exe"), aud = StatKeys.Of(StatKeys.Sound, "spotify.exe");
        st.AddStat(day, prj, 3600); st.AddStat(day, doc, 3000); st.AddStat(day, flag, 40); st.AddStat(day, other, 40);
        st.AddStat(day, call, 1200); st.AddStat(day, aud, 600); st.AddStat(day, StatKeys.Keys, 500);
        Near(1800, svc.RemoveTime(day, 9 * 3600, 9.5 * 3600), "half of code's hour");
        Near(1800, StatOf(st, day, prj), "half its project time");
        Near(1500, StatOf(st, day, doc), "half its document's");
        Near(20, StatOf(st, day, flag), "half its title flag's");
        Near(40, StatOf(st, day, other), "another app's stays");
        Near(900, StatOf(st, day, call), "calls shrink with the day (a quarter gone)");
        Near(450, StatOf(st, day, aud), "sound too");
        Near(500, StatOf(st, day, StatKeys.Keys), "keys are kept");
        svc.Undo();
        Near(3600, StatOf(st, day, prj), "undo: project"); Near(3000, StatOf(st, day, doc), "undo: document"); Near(1200, StatOf(st, day, call), "undo: calls");
        svc.SetUsage("code.exe", day, "15m");   // less than its timeline says
        Near(900, svc.RemoveTime(day, 9 * 3600, 10 * 3600), "never more than there was");
        Near(3600, Secs(st, day, day), "chrome untouched");
    }

    /// <summary>All time on the very first day is one day, by the hour like Today: its facts are a day's, not "the busiest day",
    /// which read the hour's key as a date and left the window half drawn. From the second day on it has days.</summary>
    static void TestAllTimeFirstDay()
    {
        const string day = "2026-12-03", next = "2026-12-04";
        DateTime today = new DateTime(2026, 12, 3);
        var st = new UsageStore(NewDir());
        var svc = new Service(st, MakeTracker(st), () => today);
        Period all = Period.Find("all");
        Func<bool, string> tiles = byCategory =>
        {
            Summary d = svc.GetSummary(all.Start(today), all.End(today), byCategory);
            return Tiles(Glance.PeriodTiles(d, d.Kind == "hour" ? svc.GetDayLength(d.Start) : null, today, byCategory, Fmt.Inv));
        };
        Eq("Most used=\u2014, Apps=0", tiles(false), "all time before anything is recorded");
        st.AddUsage(day, 9, "code.exe", "", 700); st.AddUsage(day, 11, "chrome.exe", "", 300);
        st.AddSegment(day, "code.exe", 9 * 3600, 9 * 3600 + 700); st.AddSegment(day, "chrome.exe", 11 * 3600, 11 * 3600 + 300);
        Eq("Busiest hour=9 AM \u00b7 11m, Most used=Code, First \u2013 last=9:00 AM \u2013 11:05 AM, Apps=2", tiles(false), "all time on the first day");
        st.AddStat(day, StatKeys.On, 7200);
        Eq("Busiest hour=9 AM \u00b7 11m, Most used=Work, First \u2013 last=9:00 AM \u2013 11:05 AM, PC on=2h 00m", tiles(true), "all time on the first day, by category");
        today = today.AddDays(1);
        st.AddUsage(next, 9, "code.exe", "", 60);
        Check(tiles(false).StartsWith("Daily average=8m, Busiest day=", StringComparison.Ordinal), "all time from the second day on: " + tiles(false));
    }

    /// <summary>A weekend limit replaces the every-day one on Saturday and Sunday, in the statuses and in the streak.</summary>
    static void TestWeekendLimits()
    {
        string dir = NewDir();
        var st = new UsageStore(dir);
        DateTime sun = new DateTime(2026, 12, 6);
        var svc = Svc(st, sun);
        svc.SetLimit("chrome.exe", "2h");
        svc.SetLimit("chrome.exe", "30m", LimitScope.Weekends);
        Near(7200, st.GetLimits(new DateTime(2026, 12, 4))["chrome.exe"], "Friday: the every-day limit");
        Near(1800, st.GetLimits(new DateTime(2026, 12, 5))["chrome.exe"], "Saturday: the weekend one");
        Near(1800, st.GetLimits(sun)["chrome.exe"], "Sunday too");
        Near(7200, st.GetLimits(new DateTime(2026, 12, 7))["chrome.exe"], "Monday: every day again");
        Check(new UsageStore(dir).GetLimitRules().Exists(l => l.Scope == LimitScope.Weekends && l.Seconds == 1800), "a weekend limit reloads");
        st.EditSettings(x => x.LimitsFrom = null);   // every day counts
        st.AddUsage("2026-12-04", 9, "chrome.exe", "", 3600);
        st.AddUsage("2026-12-05", 9, "chrome.exe", "", 3600);
        st.AddUsage("2026-12-06", 9, "chrome.exe", "", 1800);
        Records r = svc.GetRecords(sun);
        Eq(1, r.CurrentStreak, "Saturday broke it, and exactly the limit on Sunday is within it");
        Eq(1, r.BestStreak, "Friday alone before that");
    }

    /// <summary>What makes a day of use, and what ends the run of them.</summary>
    static void TestActiveStreak()
    {
        var st = new UsageStore(NewDir());
        foreach (string d in new[] { "2026-11-20", "2026-11-21", "2026-11-22" }) st.AddUsage(d, 9, "a.exe", "", 60);
        st.AddUsage("2026-11-23", 9, "a.exe", "", 59);
        st.AddUsage("2026-11-30", 9, "a.exe", "", 600); st.AddUsage("2026-12-01", 9, "a.exe", "", 600);
        var svc = Svc(st, new DateTime(2026, 12, 2));
        Records r = svc.GetRecords(new DateTime(2026, 12, 2));
        Eq(2, r.ActiveStreak, "today without use yet doesn't break the streak");
        Eq(3, r.BestActiveStreak, "a minute is a day of use, 59 seconds isn't");
        Eq(5, r.DaysTracked, "days with a minute or more");
        Eq(0, svc.GetRecords(new DateTime(2026, 12, 3)).ActiveStreak, "a whole day missed does");
    }

    /// <summary>The hours between midnight and 4 AM belong to the day before: the comparison, the day summary and its text.</summary>
    static void TestAfterMidnight()
    {
        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 12, 2));
        st.AddUsage("2026-12-01", 23, "a.exe", "", 600);
        st.AddUsage("2026-12-01", 1, "a.exe", "", 1200);    // the night after Dec 1
        st.AddUsage("2026-12-01", 2, "a.exe", "", 500);
        st.AddUsage("2026-12-02", 9, "a.exe", "", 600);
        Comparison c = svc.GetComparison("2026-12-02", "2026-12-02", new DateTime(2026, 12, 3, 1, 30, 0));
        Near(1200, c.Previous, "at 1:30 AM: all of 11 PM, half of 1 AM, none of 2 AM");
        Eq("vs yesterday at this time", c.Label, "still the running day");

        var st2 = new UsageStore(NewDir());
        var svc2 = Svc(st2, new DateTime(2026, 12, 2));
        svc2.UpdateSettings2(null, null, null, null, null, 1);   // the day's summary at 1 AM
        st2.AddUsage("2026-12-02", 9, "a.exe", "", 600);
        Check(svc2.DueDaySummary(new DateTime(2026, 12, 2, 23, 59, 0)) == null, "summary at 1 AM: not before midnight");
        Eq("10m today. Top: A 10m.", svc2.DueDaySummary(new DateTime(2026, 12, 3, 1, 0, 0)), "due at 1 AM, about the day before");
        svc2.MarkDaySummaryShown(new DateTime(2026, 12, 3, 1, 0, 0));
        Check(svc2.DueDaySummary(new DateTime(2026, 12, 3, 3, 59, 0)) == null, "once");
        Check(svc2.DueDaySummary(new DateTime(2026, 12, 3, 4, 0, 0)) == null, "a new day isn't due at its start");

        var st3 = new UsageStore(NewDir());
        var svc3 = Svc(st3, new DateTime(2026, 12, 2));
        DateTime eve = new DateTime(2026, 12, 2, 22, 30, 0);
        st3.AddUsage("2026-12-01", 9, "a.exe", "", 300); st3.AddUsage("2026-12-01", 23, "a.exe", "", 3000);
        st3.AddUsage("2026-12-02", 9, "a.exe", "", 600);
        svc3.SetLimit("a.exe", "5m");
        Eq("10m today (+5m vs yesterday at this time). Top: A 10m. 1 limit reached.", svc3.DaySummaryText(eve.Date, eve), "the summary's text");
        svc3.SetLimit("a.exe", "11m");
        Check(svc3.DaySummaryText(eve.Date, eve).EndsWith(" All limits kept."), "limits kept");
        svc3.SetLimit("a.exe", ""); svc3.SetLimit("a.exe", "5m", LimitScope.Weekends);
        Check(svc3.DaySummaryText(eve.Date, eve).EndsWith("Top: A 10m."), "a weekend limit says nothing on a Wednesday");
        Check(!Report.Period(svc3, "2026-12-02", "2026-12-02", "x").Contains("Today's limits"), "nor does the report");
    }

    /// <summary>Reports over New Year, on a Sunday and in a leap February.</summary>
    static void TestRecapAcrossYears()
    {
        var st = new UsageStore(NewDir());
        var today = new DateTime(2027, 1, 1);   // a Friday
        var svc = Svc(st, today);
        st.AddUsage("2026-12-21", 9, "a.exe", "", 1200);   // last week's Monday
        st.AddUsage("2026-12-26", 9, "a.exe", "", 5000);   // its Saturday: past the same point
        st.AddUsage("2026-12-28", 9, "a.exe", "", 3600);
        st.AddUsage("2027-01-01", 9, "a.exe", "", 600);
        Recap w = svc.GetRecap("week", today);
        Check(w.Start == "2026-12-28" && w.End == "2027-01-03" && w.DaysCounted == 5, "a week over New Year");
        Near(4200, w.Total, "both years' days");
        Near(1200, w.PrevTotal, "last week up to its Friday");
        Eq(Fmt.ShortDay(new DateTime(2026, 12, 28)) + " \u2013 " + Fmt.ShortDay(new DateTime(2027, 1, 3)) + ", 2027", Service.RecapTitle(w), "its title has the year it ends in");
        Recap dec = svc.GetRecap("month", Service.RecapStep("month", today, -1));
        Check(dec.Start == "2026-12-01" && dec.End == "2026-12-31" && dec.Total == 9800, "a month back from January");
        Recap y = svc.GetRecap("year", Service.RecapStep("year", today, -1));
        Check(!y.Running && y.DaysCounted == 365 && y.Total == 9800 && y.BusiestDay.Day == "2026-12-26", "last year, whole");
        DateTime a, b;
        Service.RecapRange("week", new DateTime(2026, 12, 6), out a, out b);
        Eq(new DateTime(2026, 11, 30), a, "a Sunday is the end of its week, not the start");
        Service.RecapRange("month", new DateTime(2028, 2, 10), out a, out b);
        Eq(new DateTime(2028, 2, 29), b, "February in a leap year");
    }

    /// <summary>Up to 92 days a bar is a day, after that a week, Monday to Sunday.</summary>
    static void TestSummaryBuckets()
    {
        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 12, 2));
        st.AddUsage("2026-09-06", 9, "a.exe", "", 100);   // a Sunday
        st.AddUsage("2026-09-07", 9, "a.exe", "", 50);    // a Monday
        Summary d = svc.GetSummary("2026-09-02", "2026-12-02");
        Check(d.Kind == "day" && d.Buckets.Count == 92, "92 days: a bar per day");
        Summary w = svc.GetSummary("2026-09-01", "2026-12-02");
        Check(w.Kind == "week" && w.Buckets.Count == 14, "93 days: a bar per week");
        Near(100, B(w, "2026-08-31").Total, "a Sunday goes with the Monday before it");
        Near(50, B(w, "2026-09-07").Total, "the next day starts a new bar");
    }

    /// <summary>Which changes Trends calls news, and in what words.</summary>
    static void TestTrendNotes()
    {
        var st = new UsageStore(NewDir());
        DateTime today = new DateTime(2026, 11, 18);
        for (int i = 0; i < 182; i++)
        {
            string d = Fmt.Iso(today.AddDays(-i)); bool late = i <= 90;
            st.AddUsage(d, 9, "code.exe", "", late ? 4800 : 3600);
            st.AddUsage(d, 11, "chrome.exe", "", late ? 4200 : 3600);     // 10 minutes, but only 17%
            st.AddUsage(d, 13, "discord.exe", "", late ? 1740 : 1200);    // 45%, but only 9 minutes
            if (!late) st.AddUsage(d, 20, "eldenring.exe", "", 1800);
        }
        Trends t = Svc(st, today).GetTrends(12);
        Eq(3, t.Notes.Count, "trend notes: small changes aren't news, and no year to compare with");
        if (t.Notes.Count != 3) return;
        Eq("Games: hardly used lately, down from 30m a day", t.Notes[0].Text, "trend notes: dropped");
        Eq("Work: 1h 20m a day lately, up 33% from 1h 00m", t.Notes[1].Text, "trend notes: up");
        Check(t.Notes[1].Direction * t.Notes[1].Tone > 0, "trend notes: more Work is good news");
        Eq("eldenring.exe", t.Notes[2].Key, "trend notes: one app after two categories");
    }

    /// <summary>A focus session stopped early, distracted twice, by a title rule.</summary>
    static void TestFocusStops()
    {
        var st = new UsageStore(NewDir());
        Tracker tr = MakeTracker(st);
        DateTime t0 = new DateTime(2026, 12, 2, 10, 0, 0);
        var svc = new Service(st, tr, () => t0.Date);
        svc.AddRule("YouTube", "", "Entertainment");
        Sample video = S("chrome.exe", "Cats - YouTube - Google Chrome"), work = S("code.exe", "a.cs");
        svc.StartFocus(25, Service.DefaultDistractions, t0);
        tr.Tick(0, t0, video);
        FocusEvent e = svc.FocusTick(t0.AddSeconds(1));
        Check(e != null && e.Kind == "distracted" && e.Category == "Entertainment" && e.AppName == "Chrome", "a title rule's category distracts");
        tr.Tick(1, t0.AddSeconds(1), work);
        Check(svc.FocusTick(t0.AddSeconds(2)) == null, "back to work");
        tr.Tick(2, t0.AddSeconds(2), video);
        Check(svc.FocusTick(t0.AddSeconds(3)) != null, "going back is a second distraction");
        svc.FocusTick(t0.AddSeconds(4));
        Eq("1s focused (33% focused), 2 distractions (mostly Chrome)", svc.StopFocus(t0.AddSeconds(59)), "the line when stopped");
        Check(svc.Focus == null && st.GetFocus().Count == 0, "under a minute: not kept");
        svc.StartFocus(25, null, t0);
        svc.StopFocus(t0.AddSeconds(60));
        Check(st.GetFocus().Count == 1 && !st.GetFocus()[0].Completed, "a minute: kept, as not finished");
        Eq(0, svc.GetRecords(t0.Date).FocusSessions, "and not counted as a finished session");
        Eq(null, svc.StopFocus(t0), "nothing running");
    }

    /// <summary>Play sessions: over the 4 AM day start, and the breaks that do and don't split one.</summary>
    static void TestPlaySessionEdges()
    {
        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 12, 2));
        const string g = "eldenring.exe";
        st.AddUsage("2026-12-01", 3, g, "", 600);
        st.AddSegment("2026-12-01", g, 27 * 3600 + 3000, 28 * 3600);        // 3:50-4:00 AM on Dec 2
        st.AddSegment("2026-12-02", g, 4 * 3600, 4.5 * 3600);
        Eq(1, svc.GetPlaySessions(g).Count, "playing through 4 AM is one session");
        Near(2400, svc.GetPlaySessions(g)[0].Length, "3:50 to 4:30");
        st.AddSegment("2026-12-02", g, 4.75 * 3600, 5 * 3600);              // a 15-minute break
        st.AddSegment("2026-12-02", g, 5 * 3600 + 901, 5 * 3600 + 961);     // a second more
        st.AddSegment("2026-12-02", g, 7 * 3600, 7 * 3600 + 59);            // under a minute
        List<PlaySession> s = svc.GetPlaySessions(g);
        Eq(2, s.Count, "15 minutes joins, 15:01 doesn't, 59 seconds is no session");
        Near(4200, s[1].Length, "3:50 to 5:00");
    }

    /// <summary>Rhythm: the hours after midnight, the first day counted, the sentence below.</summary>
    static void TestRhythmEdges()
    {
        var st = new UsageStore(NewDir());
        st.AddUsage("2026-11-04", 10, "a.exe", "", 6000);   // a day before the 4 weeks
        st.AddUsage("2026-11-05", 10, "a.exe", "", 2800);   // their first day, a Thursday
        st.AddUsage("2026-12-02", 1, "a.exe", "", 600);     // Wednesday's night, 1 AM
        Rhythm r = Svc(st, new DateTime(2026, 12, 3)).GetRhythm(4);
        Eq(4, r.DaysCounted[2], "four Wednesdays");
        Eq(1, r.HourOf(21), "column 21 is 1 AM");
        Near(150, r.Of("")[2, 21], "1 AM is Wednesday's last hours");
        Near(700, r.Of("")[3, 6], "the first day counts");
        Near(0, r.Of("")[2, 6], "the day before it doesn't");
        Eq("Busiest on Thursdays (11m on average), most of all 10 AM\u201311 AM. Quietest: Monday (0s).", r.Facts(""), "facts");
    }

    /// <summary>What Year in review picks out.</summary>
    static void TestYearReview()
    {
        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 12, 2));
        st.SetCategory("steamworlddig.exe", "Games");
        st.AddUsage("2025-03-03", 9, "code.exe", "", 7200); st.AddUsage("2025-03-03", 1, "code.exe", "", 1800);   // a Monday
        st.AddUsage("2025-03-04", 21, "eldenring.exe", "", 5400); st.AddSegment("2025-03-04", "eldenring.exe", 21 * 3600, 22.5 * 3600);
        st.AddUsage("2025-03-05", 12, "epicgameslauncher.exe", "", 600); st.AddUsage("2025-03-05", 12, "steamworlddig.exe", "", 900);
        string h = Report.Year(svc, 2025);
        const string R = "</td><td class=\"r\">";
        Check(h.Contains("Busiest day" + R + Fmt.DayLabel(new DateTime(2025, 3, 3), false) + " \u00b7 2h 30m<"), "year: busiest day");
        Check(h.Contains("Longest session" + R + "Eldenring \u00b7 1h 30m on " + Fmt.ShortDay(new DateTime(2025, 3, 4)) + "<"), "year: longest session");
        Check(h.Contains("Favourite hour" + R + "9 AM<"), "year: favourite hour");
        Check(h.Contains("4 AM)" + R + "30m<"), "year: night owl time");
        Check(h.Contains("Busiest weekday" + R + System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(DayOfWeek.Monday) + "<"), "year: busiest weekday");
        string games = h.Substring(h.IndexOf("Top 5 games")); games = games.Substring(0, games.IndexOf("</table>"));
        Check(games.Contains("<td>Eldenring</td>"), "year: games");
        Check(!games.Contains("Epicgameslauncher") && games.Contains("Steamworlddig"), "year: launchers are no games, a game called Steam... is");
    }
}
