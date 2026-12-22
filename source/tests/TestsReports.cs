using System;
using System.Collections.Generic;
using TimeTracker;

static partial class T
{
    /// <summary>Insights > Reports: a day, week, month or year at a glance, with a fair comparison for the one running.</summary>
    static void TestRecapPeriods()
    {
        var st = new UsageStore(NewDir());
        var today = new DateTime(2026, 12, 9);   // a Wednesday
        var svc = Svc(st, today);
        st.AddUsage("2026-12-07", 9, "code.exe", "", 3600);    // this week: Mon, Tue, today
        st.AddUsage("2026-12-08", 9, "game.exe", "", 1800);
        st.AddUsage("2026-12-09", 9, "chrome.exe", "", 600);
        st.AddUsage("2026-11-30", 9, "code.exe", "", 1200);    // last week: Mon, Tue, Thu
        st.AddUsage("2026-12-01", 9, "code.exe", "", 600);
        st.AddUsage("2026-12-03", 9, "code.exe", "", 5000);
        st.AddSegment("2026-12-03", "code.exe", 9 * 3600, 9 * 3600 + 5000);
        st.AddUsage("2026-11-15", 9, "code.exe", "", 900);
        st.AddUsage("2025-01-20", 9, "code.exe", "", 400);     // last year

        Recap w = svc.GetRecap("week", today);
        Check(w.Start == "2026-12-07" && w.End == "2026-12-13" && w.Running && w.DaysCounted == 3, "this week: Monday to Sunday, 3 days so far");
        Near(6000, w.Total, "this week's total");
        Near(2000, w.DailyAvg, "a day on average, over the days so far");
        Near(1800, w.PrevTotal, "compared with the same days of last week (Mon-Wed), not all of it");
        Eq("vs the same point last week", w.PrevLabel, "and it says so");
        Eq("2026-12-07", w.BusiestDay.Day, "busiest day this week");

        Recap lw = svc.GetRecap("week", Service.RecapStep("week", today, -1));
        Check(lw.Start == "2026-11-30" && !lw.Running && lw.DaysCounted == 7, "last week, whole");
        Near(6800, lw.Total, "last week's total");
        Eq("vs the week before", lw.PrevLabel, "a whole week against the whole week before");
        Eq("2026-12-03", lw.BusiestDay.Day, "last week's busiest day");
        Near(5000, lw.LongestSession.Length, "its longest session");
        Recap old = svc.GetRecap(new DateTime(2026, 11, 30));
        Check(old.Kind == "week" && old.Total == lw.Total, "the Monday recap is the week kind");

        Recap m = svc.GetRecap("month", today);
        Check(m.Start == "2026-12-01" && m.End == "2026-12-31" && m.DaysCounted == 9, "December so far");
        Near(11600, m.Total, "December's total");
        Near(0, m.PrevTotal, "November 1-9 had nothing");
        Recap nov = svc.GetRecap("month", Service.RecapStep("month", today, -1));
        Check(nov.Start == "2026-11-01" && nov.End == "2026-11-30", "November");
        Near(2100, nov.Total, "November's total");
        Eq("vs the month before", nov.PrevLabel, "a whole month");

        Recap y = svc.GetRecap("year", today);
        Check(y.Start == "2026-01-01" && y.DaysCounted == today.DayOfYear, "this year so far");
        Near(13700, y.Total, "the year's total");
        Near(400, y.PrevTotal, "last year up to the same day");
        Eq("vs the same point last year", y.PrevLabel, "the year label");
        Eq("2026-12-03", y.BusiestDay.Day, "a year's busiest day is a day, not a week");
        Eq("2026", Service.RecapTitle(y), "the year's title");

        Recap d = svc.GetRecap("day", today.AddDays(-1));
        Check(d.Total == 1800 && d.PrevTotal == 3600 && d.PrevLabel == "vs the day before" && d.BusiestDay == null, "a past day against the day before");
        Recap t = svc.GetRecap("day", today);
        Check(t.Running && t.Total == 600 && t.PrevLabel == "vs yesterday at this time", "today: compared with yesterday at this time");
        // at 9:30 AM the days being compared are cut off at 9:30 too, a part of the hour it falls in
        svc.Clock = () => today.AddHours(9.5);
        st.AddUsage("2026-12-02", 9, "code.exe", "", 1000);    // last Wednesday: half of this hour counts
        st.AddUsage("2026-12-02", 15, "code.exe", "", 3000);   // and none of this one
        Near(1800 + 500, svc.GetRecap("week", today).PrevTotal, "last week up to this time on Wednesday");
        svc.Clock = () => today.AddHours(20);
        Recap late = svc.GetRecap("week", today);
        Near(1800 + 4000, late.PrevTotal, "in the evening: that whole day");
        string page = Report.Period(svc, late.Start, late.End, "Report", late);
        Check(page.Contains(Fmt.Delta(late.Total, late.PrevTotal, late.PrevLabel)) && page.Contains(Fmt.Dur(late.DailyAvg)), "the printed report compares with what the page does");
        // March 31 has no match in February: the whole month before, not cut short at this hour
        var mst = new UsageStore(NewDir());
        mst.AddUsage("2026-02-28", 20, "code.exe", "", 700);
        mst.AddUsage("2026-03-30", 9, "code.exe", "", 100);
        var msvc = Svc(mst, new DateTime(2026, 3, 31));
        msvc.Clock = () => new DateTime(2026, 3, 31, 10, 0, 0);
        Near(700, msvc.GetRecap("month", new DateTime(2026, 3, 31)).PrevTotal, "a longer month's last days: all of the shorter one");

        Recap future = svc.GetRecap("week", today.AddDays(7));
        Check(future.Total == 0 && future.DaysCounted == 0 && future.TopApps.Count == 0, "a period still to come is empty");

        Eq(new DateTime(2026, 2, 1), Service.RecapStep("month", new DateTime(2026, 1, 31), 1), "a month on from Jan 31 is February");
        Eq(new DateTime(2025, 1, 1), Service.RecapStep("year", today, -1), "a year back");
        Eq(new DateTime(2026, 11, 30), Service.RecapStep("week", today, -1), "a week back is that week's Monday");
        bool threw = false;
        try { DateTime a, b; Service.RecapRange("decade", today, out a, out b); } catch (ArgumentException) { threw = true; }
        Check(threw, "an unknown kind is refused");
    }

    /// <summary>An app's Overview: its records, calendar, rhythm, websites and documents, from its own time only.</summary>
    static void TestAppOverview()
    {
        var st = new UsageStore(NewDir());
        var today = new DateTime(2026, 12, 9);
        var svc = Svc(st, today);
        st.AddUsage("2026-12-07", 9, "code.exe", "", 3600);
        st.AddSegment("2026-12-07", "code.exe", 9 * 3600, 10 * 3600);
        st.AddUsage("2026-12-08", 10, "code.exe", "", 1800);
        st.AddSegment("2026-12-08", "code.exe", 10 * 3600, 10 * 3600 + 1200);
        st.AddSegment("2026-12-08", "code.exe", 10.5 * 3600, 10.5 * 3600 + 600);
        st.AddUsage("2026-12-07", 11, "chrome.exe", "", 600);
        st.AddStat("2026-12-07", StatKeys.Of(StatKeys.Site, "chrome.exe", "GitHub"), 600);
        st.AddStat("2026-12-08", StatKeys.Of(StatKeys.Doc, "code.exe", "Program.cs"), 900);

        AppOverview o = svc.GetAppOverview("code.exe", 2026);
        Near(5400, o.Total, "its total");
        Eq(2, o.DaysUsed, "days used");
        Check(o.FirstDay == "2026-12-07" && o.LastDay == "2026-12-08", "first and last day");
        Check(o.BestDay.Day == "2026-12-07" && o.BestDay.Seconds == 3600, "its best day");
        Check(o.LongestSession.Length == 3600 && o.LongestSessionDay == "2026-12-07", "its longest unbroken stretch");
        Near(3600, o.Year.At(new DateTime(2026, 12, 7), 0), "its calendar has its own time only (not Chrome's)");
        Near(3600, o.Rhythm.Of("")[0, (9 - o.Rhythm.FirstHour + 24) % 24], "its rhythm: Mondays at 9 (one Monday counted)");
        Near(0, o.Rhythm.Of("")[0, (11 - o.Rhythm.FirstHour + 24) % 24], "Chrome at 11 isn't in it");
        Check(o.Docs.Count == 1 && o.Docs[0].Name == "Program.cs" && o.Sites.Count == 0, "its documents");
        AppOverview c = svc.GetAppOverview("chrome.exe", 2026);
        Check(c.Sites.Count == 1 && c.Sites[0].Name == "GitHub", "a browser's websites");
        // a category: every row counted in it, its apps' sessions, websites and documents
        AppOverview w = svc.GetAppOverview("cat:Work", 2026);
        Near(5400, w.Total, "a category's total is its apps' (Code is Work)");
        Check(w.DaysUsed == 2 && w.BestDay != null && w.BestDay.Day == "2026-12-07" && w.LongestSession != null && w.LongestSession.Length == 3600, "its days, best day and longest session");
        Near(3600, w.Year.At(new DateTime(2026, 12, 7), 0), "its calendar shows the category's time");
        Near(3600, w.Rhythm.Of("")[0, (9 - w.Rhythm.FirstHour + 24) % 24], "its rhythm is the category's");
        Check(w.Docs.Count == 1 && w.Sites.Count == 0, "its documents are its apps'");
        Check(svc.GetAppOverview("cat:Browsing", 2026).Sites.Count == 1, "Browsing has Chrome's website");
        Check(svc.GetAppOverview("cat:Nothing", 2026).Total == 0, "an empty category has nothing");
        AppOverview none = svc.GetAppOverview("never.exe", 2026);
        Check(none.Total == 0 && none.BestDay == null && none.LongestSession == null && none.FirstDay == null, "an app never used has nothing");
        svc.SetIgnored("code.exe", true);
        Near(3600, svc.GetAppOverview("code.exe", 2026).Year.At(new DateTime(2026, 12, 7), 0), "an app no longer tracked still shows its history");
    }

    /// <summary>The gaps in the timeline say what they are under the mouse: a break, time away, or too short for either.</summary>
    static void TestTimelineGaps()
    {
        var segs = new List<Segment>
        {
            new Segment { Exe = "a", Start = 9 * 3600, End = 10 * 3600 },
            new Segment { Exe = "b", Start = 10 * 3600 + 300, End = 10 * 3600 + 1200 },
            new Segment { Exe = "a", Start = 12.5 * 3600, End = 13 * 3600 },
            new Segment { Exe = "a", Start = 13 * 3600 + 60, End = 14 * 3600 },
        };
        Break b = Service.GapAt(segs, 10 * 3600 + 120);
        Check(b != null && b.Start == 10 * 3600 && b.End == 10 * 3600 + 300, "the gap between two stretches");
        Eq("Break \u00b7 " + Fmt.Dur(300), Service.GapText(b), "5 minutes is a break");
        Break away = Service.GapAt(segs, 11 * 3600);
        Check(away != null && away.Long, "2h 10m is time away");
        Eq("Away \u00b7 " + Fmt.Dur(away.Length), Service.GapText(away), "and says so");
        Eq("Not tracked \u00b7 " + Fmt.Dur(60), Service.GapText(Service.GapAt(segs, 13 * 3600 + 30)), "a minute is too short for a break");
        Check(Service.GapAt(segs, 9.5 * 3600) == null, "nothing on a stretch of use");
        Check(Service.GapAt(segs, 8 * 3600) == null && Service.GapAt(segs, 15 * 3600) == null, "nothing before the first or after the last");
        Check(Service.GapAt(new List<Segment>(), 9 * 3600) == null, "nothing on an empty day");
        // the same rule as the Breaks page: what it lists is what the timeline calls a break
        BreakDay day = Service.BreaksOf("2026-12-09", segs);
        Check(day.Breaks.Exists(x => x.Start == b.Start && x.End == b.End && !x.Long) && day.Breaks.Exists(x => x.Long), "matches Insights > Breaks");
    }
}
