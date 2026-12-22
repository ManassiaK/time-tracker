using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    /// <summary>One line of Insights > Trends: an app or a category over the months, as an average a day.</summary>
    public sealed class TrendSeries
    {
        public string Key, Name, Category;   // Key: an exe, or "cat:Name" for a category
        public double[] PerDay;               // the average a day in each of Trends.Months (seconds)
        public double Recent, Before;         // the average a day over the last 91 days and the 91 before (NaN: too little recorded)
        public double Month, YearAgo;         // the last 30 days, and the same 30 days a year earlier (NaN: too little recorded)
        public int Tone;                      // Categories.Tone of its category: +1 more time is good news, -1 less is
        public double Total;                  // seconds in the months shown (to sort by)

        /// <summary>Recent against Before as a fraction (0.3 = 30% more), NaN when there's nothing to compare with.</summary>
        public double Change { get { return Ratio(Recent, Before); } }
        /// <summary>The last 30 days against the same days a year earlier, NaN when there's nothing to compare with.</summary>
        public double YearChange { get { return Ratio(Month, YearAgo); } }

        internal static double Ratio(double now, double then)
        {
            if (double.IsNaN(now) || double.IsNaN(then) || then < 60) return double.NaN;
            return (now - then) / then;
        }
    }

    /// <summary>A sentence for the top of Trends, e.g. "Excel: 49m a day lately, down 30% from 1h 10m".</summary>
    public sealed class TrendNote
    {
        public string Key, Text;
        public int Direction;   // +1 more time, -1 less
        public int Tone;        // the series' tone: Direction * Tone > 0 is good news, < 0 bad, 0 neutral
    }

    public sealed class Trends
    {
        public const int Window = 91, MonthWindow = 30, MinDays = 28;
        public List<string> Months = new List<string>();   // "yyyy-MM", oldest first; the current month last
        public double[] Days;                               // days that could be recorded in each month (first day to today)
        public TrendSeries All;                             // every app together (Key "")
        public List<TrendSeries> Categories = new List<TrendSeries>();
        public List<TrendSeries> Apps = new List<TrendSeries>();
        public List<TrendNote> Notes = new List<TrendNote>();
        public bool HasYear;                                // a year ago was recorded: the year column means something
    }

    public sealed partial class Service
    {
        /// <summary>Seconds per key ("" = all, an exe, or "cat:Name"): by month, and in the comparison windows.</summary>
        sealed class TrendPart
        {
            public readonly Dictionary<string, Dictionary<string, double>> ByMonth = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
            public readonly Dictionary<string, double> Recent = new Dictionary<string, double>(StringComparer.Ordinal);
            public readonly Dictionary<string, double> Before = new Dictionary<string, double>(StringComparer.Ordinal);
            public readonly Dictionary<string, double> Month = new Dictionary<string, double>(StringComparer.Ordinal);
            public readonly Dictionary<string, double> YearAgo = new Dictionary<string, double>(StringComparer.Ordinal);
            public readonly Dictionary<string, string> AppCategory = new Dictionary<string, string>(StringComparer.Ordinal);   // exe -> category with most of its time
            public readonly Dictionary<string, Dictionary<string, double>> AppCatSecs = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
        }

        readonly object _trendLock = new object();
        TrendPart _trendPast;
        int _trendEpoch = int.MinValue;
        string _trendToday, _trendStart;

        /// <summary>How many GetTrends calls reused the counted past (for tests).</summary>
        public int TrendCacheHits { get; private set; }

        /// <summary>The last <paramref name="months"/> months (0 = since the first day), as averages a day, for categories
        /// and apps, with the last 91 days against the 91 before, the last 30 days against a year earlier, and a few
        /// sentences on what changed most. Days before today are counted once and kept until the store's Epoch moves.</summary>
        public Trends GetTrends(int months)
        {
            _tracker.Commit();
            DateTime today = _today().Date;
            string first = _store.FirstDay();
            var t = new Trends();
            DateTime firstD;
            if (first == null || !Fmt.TryParseDay(first, out firstD) || firstD > today) firstD = today;
            if (firstD < today.AddYears(-30)) firstD = today.AddYears(-30);
            var meta = _store.GetApps();

            // windows: the last 91 days against the 91 before; the last 30 against the same 30 a year earlier
            DateTime rFrom = today.AddDays(-(Trends.Window - 1)), bTo = rFrom.AddDays(-1), bFrom = bTo.AddDays(-(Trends.Window - 1));
            DateTime mFrom = today.AddDays(-(Trends.MonthWindow - 1)), yTo = today.AddYears(-1), yFrom = yTo.AddDays(-(Trends.MonthWindow - 1));
            var win = new[] { Fmt.Iso(rFrom), Fmt.Iso(bFrom), Fmt.Iso(bTo), Fmt.Iso(mFrom), Fmt.Iso(yFrom), Fmt.Iso(yTo) };

            TrendPart past = TrendPast(Fmt.Iso(firstD), today, win, meta);
            var now = new TrendPart();
            if (firstD <= today) AddTrendRows(now, _store.Rows(Fmt.Iso(today), Fmt.Iso(today)), win, meta);

            // the months shown
            DateTime m0 = new DateTime(firstD.Year, firstD.Month, 1), mEnd = new DateTime(today.Year, today.Month, 1);
            if (months > 0 && m0 < mEnd.AddMonths(-(months - 1))) m0 = mEnd.AddMonths(-(months - 1));
            for (DateTime m = m0; m <= mEnd; m = m.AddMonths(1)) t.Months.Add(m.ToString("yyyy-MM", CultureInfo.InvariantCulture));
            t.Days = new double[t.Months.Count];
            for (int i = 0; i < t.Months.Count; i++)
            {
                DateTime ms = m0.AddMonths(i), me = ms.AddMonths(1).AddDays(-1);
                t.Days[i] = Overlap(ms, me, firstD, today);
            }
            double rDays = Overlap(rFrom, today, firstD, today), bDays = Overlap(bFrom, bTo, firstD, today);
            double mDays = Overlap(mFrom, today, firstD, today), yDays = Overlap(yFrom, yTo, firstD, today);
            t.HasYear = yDays >= Trends.MinDays;

            Func<string, string, string, int, TrendSeries> series = (key, name, cat, tone) =>
            {
                var s = new TrendSeries { Key = key, Name = name, Category = cat, Tone = tone, PerDay = new double[t.Months.Count] };
                for (int i = 0; i < t.Months.Count; i++)
                {
                    double secs = Sum(past.ByMonth, now.ByMonth, t.Months[i], key);
                    s.Total += secs;
                    s.PerDay[i] = t.Days[i] > 0 ? secs / t.Days[i] : 0;
                }
                s.Recent = rDays >= Trends.MinDays ? Sum(past.Recent, now.Recent, key) / rDays : double.NaN;
                s.Before = bDays >= Trends.MinDays ? Sum(past.Before, now.Before, key) / bDays : double.NaN;
                s.Month = mDays >= Trends.MinDays ? Sum(past.Month, now.Month, key) / mDays : double.NaN;
                s.YearAgo = yDays >= Trends.MinDays ? Sum(past.YearAgo, now.YearAgo, key) / yDays : double.NaN;
                return s;
            };

            t.All = series("", "All apps", null, 0);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (string m in t.Months)
            {
                Dictionary<string, double> d;
                if (past.ByMonth.TryGetValue(m, out d)) keys.UnionWith(d.Keys);
                if (now.ByMonth.TryGetValue(m, out d)) keys.UnionWith(d.Keys);
            }
            foreach (string key in keys)
            {
                if (key.Length == 0) continue;
                if (Categories.IsKey(key))
                {
                    string name = Categories.NameOf(key);
                    t.Categories.Add(series(key, name, name, Categories.Tone(name)));
                }
                else
                {
                    string cat = MainCategory(past, now, key) ?? CategoryOf(meta, key);
                    t.Apps.Add(series(key, AppName(meta, key), cat, Categories.Tone(cat)));
                }
            }
            t.Categories.RemoveAll(s => s.Total < 1);
            t.Apps.RemoveAll(s => s.Total < 1);
            Comparison<TrendSeries> big = (a, b) => b.Total != a.Total ? b.Total.CompareTo(a.Total) : string.CompareOrdinal(a.Key, b.Key);
            t.Categories.Sort(big);
            t.Apps.Sort(big);
            TrendNotes(t);
            return t;
        }

        TrendPart TrendPast(string first, DateTime today, string[] win, Dictionary<string, AppInfo> meta)
        {
            lock (_trendLock)
            {
                int epoch = _store.Epoch;   // read before the rows: a change made while counting moves it, so the next call recounts
                string todayS = Fmt.Iso(today), yesterday = Fmt.Iso(today.AddDays(-1));
                string writing = _store.WriteDay;   // still being written without Epoch bumps: keep no part that covers it
                bool keep = writing == null || string.CompareOrdinal(writing, first) < 0 || string.CompareOrdinal(writing, yesterday) > 0;
                if (_trendPast != null && epoch == _trendEpoch && todayS == _trendToday && first == _trendStart && keep) { TrendCacheHits++; return _trendPast; }
                var part = new TrendPart();
                if (string.CompareOrdinal(first, yesterday) <= 0) AddTrendRows(part, _store.Rows(first, yesterday), win, meta);
                if (keep) { _trendPast = part; _trendEpoch = epoch; _trendToday = todayS; _trendStart = first; }
                return part;
            }
        }

        /// <summary>Counts rows into a part. win: recent from, before from, before to, month from, year-ago from, year-ago to.</summary>
        static void AddTrendRows(TrendPart p, List<UsageRow> rows, string[] win, Dictionary<string, AppInfo> meta)
        {
            var catIds = new Dictionary<string, string>(StringComparer.Ordinal);   // exe + Sep + rule category -> "cat:Name"
            string month = null, monthOf = null;
            Dictionary<string, double> byMonth = null;
            foreach (UsageRow r in rows)
            {
                string ck = r.Cat == null ? r.Exe : r.Exe + UsageStore.Sep + r.Cat, cat;
                if (!catIds.TryGetValue(ck, out cat)) { cat = Categories.KeyOf(RowCategory(meta, r)); catIds[ck] = cat; }
                if (r.Day.Length < 7) continue;
                if (monthOf == null || string.CompareOrdinal(r.Day, 0, monthOf, 0, 7) != 0)
                {
                    monthOf = r.Day; month = r.Day.Substring(0, 7);
                    if (!p.ByMonth.TryGetValue(month, out byMonth)) { byMonth = new Dictionary<string, double>(StringComparer.Ordinal); p.ByMonth[month] = byMonth; }
                }
                double s = r.Seconds;
                Add3(byMonth, r.Exe, cat, s);
                string d = r.Day;
                if (string.CompareOrdinal(d, win[0]) >= 0) Add3(p.Recent, r.Exe, cat, s);
                else if (string.CompareOrdinal(d, win[1]) >= 0 && string.CompareOrdinal(d, win[2]) <= 0) Add3(p.Before, r.Exe, cat, s);
                if (string.CompareOrdinal(d, win[3]) >= 0) Add3(p.Month, r.Exe, cat, s);
                else if (string.CompareOrdinal(d, win[4]) >= 0 && string.CompareOrdinal(d, win[5]) <= 0) Add3(p.YearAgo, r.Exe, cat, s);
                Dictionary<string, double> cs;
                if (!p.AppCatSecs.TryGetValue(r.Exe, out cs)) { cs = new Dictionary<string, double>(StringComparer.Ordinal); p.AppCatSecs[r.Exe] = cs; }
                AddTo(cs, cat, s);
            }
        }

        static void Add3(Dictionary<string, double> d, string exe, string cat, double s) { AddTo(d, "", s); AddTo(d, exe, s); AddTo(d, cat, s); }   // AddTo: CoreKinds.cs

        static double Sum(Dictionary<string, double> a, Dictionary<string, double> b, string key)
        {
            double x, y;
            a.TryGetValue(key, out x); b.TryGetValue(key, out y);
            return x + y;
        }

        static double Sum(Dictionary<string, Dictionary<string, double>> a, Dictionary<string, Dictionary<string, double>> b, string month, string key)
        {
            Dictionary<string, double> d;
            double x = 0, y = 0;
            if (a.TryGetValue(month, out d)) d.TryGetValue(key, out x);
            if (b.TryGetValue(month, out d)) d.TryGetValue(key, out y);
            return x + y;
        }

        /// <summary>The category most of an app's time was in (title rules can split an app across categories).</summary>
        static string MainCategory(TrendPart a, TrendPart b, string exe)
        {
            var total = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (TrendPart p in new[] { a, b })
            {
                Dictionary<string, double> cs;
                if (p.AppCatSecs.TryGetValue(exe, out cs)) foreach (var kv in cs) AddTo(total, kv.Key, kv.Value);
            }
            string best = null;
            double most = -1;
            foreach (var kv in total) if (kv.Value > most || (kv.Value == most && string.CompareOrdinal(kv.Key, best) < 0)) { best = kv.Key; most = kv.Value; }
            return best == null ? null : Categories.NameOf(best);
        }

        /// <summary>Days of [from, to] inside [first, last].</summary>
        static double Overlap(DateTime from, DateTime to, DateTime first, DateTime last)
        {
            DateTime a = from > first ? from : first, b = to < last ? to : last;
            return b < a ? 0 : (b - a).TotalDays + 1;
        }

        /// <summary>Up to 4 sentences on the biggest changes (time that matters only: 15 min a day, 10 min and 20% of change),
        /// categories first, then apps, then the year-on-year change of all apps.</summary>
        static void TrendNotes(Trends t)
        {
            Func<TrendSeries, double> score = s =>
            {
                if (double.IsNaN(s.Recent) || double.IsNaN(s.Before) || Math.Max(s.Recent, s.Before) < 15 * 60) return 0;
                double diff = Math.Abs(s.Recent - s.Before);
                if (diff < 10 * 60) return 0;
                if (s.Before >= 60 && diff / s.Before < 0.2) return 0;
                return diff;
            };
            Action<TrendSeries> note = s =>
            {
                int dir = s.Recent > s.Before ? 1 : -1;
                string text;
                if (s.Before < 60) text = s.Name + ": new lately, " + Fmt.Dur(s.Recent) + " a day";
                else if (s.Recent < 60) text = s.Name + ": hardly used lately, down from " + Fmt.Dur(s.Before) + " a day";
                else text = s.Name + ": " + Fmt.Dur(s.Recent) + " a day lately, " + (dir > 0 ? "up " : "down ") + Pct(s.Change) + " from " + Fmt.Dur(s.Before);
                t.Notes.Add(new TrendNote { Key = s.Key, Text = text, Direction = dir, Tone = s.Tone });
            };
            Func<List<TrendSeries>, int, int> pick = (list, max) =>
            {
                var c = list.FindAll(s => score(s) > 0);
                c.Sort((a, b) => score(b) != score(a) ? score(b).CompareTo(score(a)) : string.CompareOrdinal(a.Key, b.Key));
                int n = 0;
                foreach (TrendSeries s in c) { if (n >= max) break; note(s); n++; }
                return n;
            };
            int cats = pick(t.Categories, 2);
            pick(t.Apps, 3 - cats);   // three at most, leaving room for the year
            TrendSeries all = t.All;
            if (t.Notes.Count < 4 && !double.IsNaN(all.YearChange) && Math.Abs(all.YearChange) >= 0.1 && Math.Abs(all.Month - all.YearAgo) >= 10 * 60)
            {
                int dir = all.Month > all.YearAgo ? 1 : -1;
                t.Notes.Add(new TrendNote
                {
                    Key = "", Direction = dir, Tone = 0,
                    Text = "Everything: " + Fmt.Dur(all.Month) + " a day this past month, " + Pct(all.YearChange) + (dir > 0 ? " more" : " less") +
                           " than a year ago (" + Fmt.Dur(all.YearAgo) + ")"
                });
            }
            while (t.Notes.Count > 4) t.Notes.RemoveAt(t.Notes.Count - 1);
        }

        static string Pct(double fraction)
        {
            return Math.Round(Math.Abs(fraction) * 100).ToString("N0", CultureInfo.CurrentCulture) + "%";
        }
    }
}
