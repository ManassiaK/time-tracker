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
        /// <summary>One app (an exe) or one category ("cat:Name") at a glance (see <see cref="AppOverview"/>), its
        /// calendar for <paramref name="year"/>. A category is every row counted in it, title rules included; its
        /// sessions, websites and documents are those of the apps it holds.</summary>
        public AppOverview GetAppOverview(string key, int year)
        {
            _tracker.Commit();
            DateTime today = Today;
            var o = new AppOverview { Exe = key };
            string first = _store.FirstDay();
            string cat = Categories.IsKey(key) ? Categories.NameOf(key) : null;
            var meta = _store.GetApps();
            List<DayTotal> days = cat == null ? _store.AppDays(key, first ?? Fmt.Iso(today), Fmt.Iso(today)) : CategoryDays(meta, cat, first, today);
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
                    if (InOverview(meta, key, cat, g) && (o.LongestSession == null || g.Length > o.LongestSession.Length))
                    {
                        o.LongestSession = g; o.LongestSessionDay = d.Day;
                    }
            }
            o.Year = cat == null ? GetCalendar(year, key) : CategoryCalendar(year, cat);
            int weeks = AppOverview.RhythmWeeks;
            string rs = Fmt.Iso(today.AddDays(-7 * weeks)), re = Fmt.Iso(today.AddDays(-1));
            o.Rhythm = cat == null ? CountRhythm(weeks, rs, re, today, key) : CategoryRhythm(weeks, rs, re, today, cat);
            o.Rhythm.Weeks = weeks;
            // websites and documents: the app's own, or those of every app in the category, added up by name
            var merged = new Dictionary<string, NameTime>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in DetailsByApp(null, Fmt.Iso(today)))
            {
                bool mine = cat == null ? string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)
                                        : string.Equals(CategoryOf(meta, kv.Key), cat, StringComparison.OrdinalIgnoreCase);
                if (!mine) continue;
                foreach (NameTime n in kv.Value)
                {
                    NameTime m;
                    string mk = n.Detail + Sep + n.Name;
                    if (!merged.TryGetValue(mk, out m)) { m = new NameTime { Name = n.Name, Detail = n.Detail }; merged[mk] = m; }
                    m.Seconds += n.Seconds;
                }
            }
            var names = new List<NameTime>(merged.Values);
            names.Sort((a, b) => b.Seconds.CompareTo(a.Seconds));
            foreach (NameTime n in names) (n.Detail == StatKeys.Doc ? o.Docs : o.Sites).Add(n);
            return o;
        }

        static bool InOverview(Dictionary<string, AppInfo> meta, string key, string cat, Segment g)
        {
            if (cat == null) return string.Equals(g.Exe, key, StringComparison.OrdinalIgnoreCase);
            return string.Equals(string.IsNullOrEmpty(g.Cat) ? CategoryOf(meta, g.Exe) : g.Cat, cat, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>A category's seconds per day, oldest first: every row counted in it (its apps, and the rows title rules put there).</summary>
        List<DayTotal> CategoryDays(Dictionary<string, AppInfo> meta, string cat, string first, DateTime today)
        {
            var sums = new SortedDictionary<string, double>(StringComparer.Ordinal);
            foreach (UsageRow r in _store.Rows(first, Fmt.Iso(today)))
            {
                if (!string.Equals(RowCategory(meta, r), cat, StringComparison.OrdinalIgnoreCase)) continue;
                double cur;
                sums.TryGetValue(r.Day, out cur);
                sums[r.Day] = cur + r.Seconds;
            }
            var list = new List<DayTotal>();
            foreach (var kv in sums) list.Add(new DayTotal { Day = kv.Key, Seconds = kv.Value });
            return list;
        }

        /// <summary>The year calendar with every day as the category's time (metric 0).</summary>
        CalendarYear CategoryCalendar(int year, string cat)
        {
            CalendarYear cy = GetCalendar(year, null);
            foreach (CalendarDay d in cy.Days.Values) d.Total = d.Of(cat);
            return cy;
        }

        /// <summary>The weekly rhythm with the category's cells as the "" grid, so a grid of it shows that alone.</summary>
        Rhythm CategoryRhythm(int weeks, string start, string end, DateTime today, string cat)
        {
            Rhythm all = CountRhythm(weeks, start, end, today, null);
            var r = new Rhythm { Weeks = weeks, FirstHour = all.FirstHour, Start = all.Start, End = all.End };
            Array.Copy(all.DaysCounted, r.DaysCounted, 7);
            r.Cells[""] = all.Of(cat);
            return r;
        }
    }
}
