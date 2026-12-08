using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>
    /// One app at a glance, for the Overview of its details page: the same views the Insights pages show for
    /// everything (the year calendar, the weekly rhythm, websites and documents, records), for this app only.
    /// </summary>
    public sealed class AppOverview
    {
        public string Exe;
        public double Total;                 // all time
        public int DaysUsed;                 // days with a minute or more
        public string FirstDay, LastDay;     // null when never used
        public DayTotal BestDay;             // null when never used
        public Segment LongestSession; public string LongestSessionDay;
        public CalendarYear Year;            // this year, every day as the app's total (metric 0)
        public Rhythm Rhythm;                // the last RhythmWeeks weeks, this app only (the "" cells)
        public readonly List<NameTime> Sites = new List<NameTime>(), Docs = new List<NameTime>();   // all time, biggest first

        public const int RhythmWeeks = 12;
    }

    public sealed partial class Service
    {
        /// <summary>One app at a glance (see <see cref="AppOverview"/>), its calendar for <paramref name="year"/>.</summary>
        public AppOverview GetAppOverview(string exe, int year)
        {
            _tracker.Commit();
            DateTime today = Today;
            var o = new AppOverview { Exe = exe };
            string first = _store.FirstDay();
            List<DayTotal> days = _store.AppDays(exe, first ?? Fmt.Iso(today), Fmt.Iso(today));
            foreach (DayTotal d in days)
            {
                o.Total += d.Seconds;
                if (d.Seconds >= CalendarYear.MinSeconds) o.DaysUsed++;
                if (d.Seconds <= 0) continue;
                if (o.FirstDay == null || string.CompareOrdinal(d.Day, o.FirstDay) < 0) o.FirstDay = d.Day;
                if (o.LastDay == null || string.CompareOrdinal(d.Day, o.LastDay) > 0) o.LastDay = d.Day;
                if (o.BestDay == null || d.Seconds > o.BestDay.Seconds || (d.Seconds == o.BestDay.Seconds && string.CompareOrdinal(d.Day, o.BestDay.Day) < 0))
                    o.BestDay = d;
                // its longest unbroken stretch: only the days it was used have any
                foreach (Segment g in _store.Segments(d.Day))
                    if (string.Equals(g.Exe, exe, StringComparison.OrdinalIgnoreCase) && (o.LongestSession == null || g.Length > o.LongestSession.Length))
                    {
                        o.LongestSession = g; o.LongestSessionDay = d.Day;
                    }
            }
            o.Year = GetCalendar(year, exe);
            int weeks = AppOverview.RhythmWeeks;
            o.Rhythm = CountRhythm(weeks, Fmt.Iso(today.AddDays(-7 * weeks)), Fmt.Iso(today.AddDays(-1)), today, exe);
            o.Rhythm.Weeks = weeks;
            List<NameTime> details;
            if (DetailsByApp(null, Fmt.Iso(today)).TryGetValue(exe, out details))
                foreach (NameTime n in details) (n.Detail == StatKeys.Doc ? o.Docs : o.Sites).Add(n);
            return o;
        }
    }
}
