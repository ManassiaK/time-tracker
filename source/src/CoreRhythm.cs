using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    /// <summary>
    /// Insights > Rhythm: when in the week you usually use the PC, as the average time in each weekday × hour, over the
    /// last 4, 12 or 52 weeks, for everything or one category. Read from the hourly usage (no data of its own).
    /// </summary>
    public sealed class Rhythm
    {
        public static readonly int[] WeekChoices = { 4, 12, 52 };

        public int Weeks;
        public int FirstHour;                 // the clock hour of column 0: the day-start hour, so a late night stays on its day
        public string Start, End;             // the days counted (End is yesterday: today isn't over)
        public readonly int[] DaysCounted = new int[7];   // how many of each weekday (Monday first) were counted
        public readonly List<string> Categories = new List<string>();   // categories with time, most first
        /// <summary>"" = everything, else a category name: [weekday (Monday = 0), column] = the average seconds on that weekday.</summary>
        public readonly Dictionary<string, double[,]> Cells = new Dictionary<string, double[,]>(StringComparer.OrdinalIgnoreCase);

        public static readonly string[] DayNames = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };

        /// <summary>The clock hour a column shows.</summary>
        public int HourOf(int col) { return (FirstHour + col) % 24; }

        /// <summary>The grid for "" (everything) or a category; all zeros when it has no time.</summary>
        public double[,] Of(string category)
        {
            double[,] c;
            return Cells.TryGetValue(category ?? "", out c) ? c : new double[7, 24];
        }

        /// <summary>A line on the grid: "Busiest on Tuesdays, most of all 10–11 AM. Quietest: Sunday." or why there's nothing.</summary>
        public string Facts(string category)
        {
            double[,] c = Of(category);
            double total = 0;
            var perDay = new double[7];
            for (int d = 0; d < 7; d++)
                for (int h = 0; h < 24; h++)
                {
                    perDay[d] += c[d, h];
                    total += c[d, h];
                }
            if (total < 60) return "Nothing recorded " + (string.IsNullOrEmpty(category) ? "" : "for " + category + " ") + "in these weeks yet.";
            int busy = 0;
            for (int d = 1; d < 7; d++) if (perDay[d] > perDay[busy]) busy = d;
            int quiet = busy;   // a weekday that hasn't come round yet isn't a quiet one
            for (int d = 0; d < 7; d++) if (DaysCounted[d] > 0 && perDay[d] < perDay[quiet]) quiet = d;
            int best = 0;   // that day's own busiest hour, not another day's
            for (int h = 1; h < 24; h++) if (c[busy, h] > c[busy, best]) best = h;
            string s = "Busiest on " + DayNames[busy] + "s (" + Fmt.Dur(perDay[busy]) + " on average), most of all " + HourRange(HourOf(best)) + ".";
            if (quiet != busy) s += " Quietest: " + DayNames[quiet] + " (" + Fmt.Dur(perDay[quiet]) + ").";
            return s;
        }

        static string HourRange(int h)
        {
            return Fmt.HourLabel(h, false) + "–" + Fmt.HourLabel((h + 1) % 24, false);
        }
    }

    public sealed partial class Service
    {
        readonly object _rhythmLock = new object();
        Rhythm _rhythm;
        int _rhythmEpoch = int.MinValue;
        string _rhythmToday;
        public int RhythmCacheHits;   // for tests

        /// <summary>Insights > Rhythm over the last <paramref name="weeks"/> weeks before today. Counted once and kept until
        /// the store's Epoch or the day moves (it never includes today, so live tracking doesn't move it).</summary>
        public Rhythm GetRhythm(int weeks)
        {
            weeks = Math.Max(1, Math.Min(weeks, 520));
            DateTime today = Today;
            string end = Fmt.Iso(today.AddDays(-1)), start = Fmt.Iso(today.AddDays(-7 * weeks));
            lock (_rhythmLock)
            {
                int epoch = _store.Epoch;   // read before the rows: a change made while counting moves it
                string todayS = Fmt.Iso(today);
                string writing = _store.WriteDay;   // a day still written without Epoch bumps: don't keep a grid that covers it
                bool keep = writing == null || string.CompareOrdinal(writing, start) < 0 || string.CompareOrdinal(writing, end) > 0;
                Rhythm c = _rhythm;
                if (c != null && c.Weeks == weeks && epoch == _rhythmEpoch && todayS == _rhythmToday && keep) { RhythmCacheHits++; return c; }
                Rhythm r = CountRhythm(weeks, start, end, today);
                if (keep) { _rhythm = r; _rhythmEpoch = epoch; _rhythmToday = todayS; }
                return r;
            }
        }

        Rhythm CountRhythm(int weeks, string start, string end, DateTime today) { return CountRhythm(weeks, start, end, today, null); }

        /// <summary>The rhythm of one app (an exe; null: everything). Not cached: it is asked for once per app details page.</summary>
        internal Rhythm CountRhythm(int weeks, string start, string end, DateTime today, string exe)
        {
            var r = new Rhythm { Weeks = weeks, FirstHour = DayStartHour, Start = start, End = end };
            var meta = _store.GetApps();
            List<UsageRow> rows = _store.Rows(start, end);
            string first = _store.FirstDay();   // days before the first one recorded don't count as empty days; an app's days without it do
            if (first == null || string.CompareOrdinal(first, start) < 0) first = start;
            bool any = false;
            var totals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var weekdayOf = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (UsageRow u in rows)
            {
                if (exe != null && !string.Equals(u.Exe, exe, StringComparison.OrdinalIgnoreCase)) continue;
                any = true;
                int wd;
                if (!weekdayOf.TryGetValue(u.Day, out wd))
                {
                    DateTime d;
                    if (!Fmt.TryParseDay(u.Day, out d)) continue;
                    wd = ((int)d.DayOfWeek + 6) % 7;   // Monday = 0
                    weekdayOf[u.Day] = wd;
                }
                int col = ((u.Hour - r.FirstHour) % 24 + 24) % 24;
                string cat = RowCategory(meta, u);
                foreach (string k in new[] { "", cat })
                {
                    double[,] g;
                    if (!r.Cells.TryGetValue(k, out g)) { g = new double[7, 24]; r.Cells[k] = g; }
                    g[wd, col] += u.Seconds;
                }
                double t;
                totals.TryGetValue(cat, out t);
                totals[cat] = t + u.Seconds;
            }
            if (!any) return r;
            for (DateTime d = Fmt.ParseDay(first); d <= today.AddDays(-1); d = d.AddDays(1)) r.DaysCounted[((int)d.DayOfWeek + 6) % 7]++;
            foreach (double[,] g in r.Cells.Values)
                for (int d = 0; d < 7; d++)
                    for (int h = 0; h < 24; h++) g[d, h] = r.DaysCounted[d] > 0 ? g[d, h] / r.DaysCounted[d] : 0;
            var cats = new List<KeyValuePair<string, double>>(totals);
            cats.Sort((a, b) => b.Value.CompareTo(a.Value));
            foreach (var kv in cats) if (kv.Value >= 60) r.Categories.Add(kv.Key);
            return r;
        }
    }
}
