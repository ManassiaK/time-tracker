using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace TimeTracker
{
    /// <summary>Reading the usage, timeline and stats files at start. Every file is read on its own worker, each line by
    /// hand (no Split, the date parsed once per day), and equal texts are kept once: at ten years of heavy use this took
    /// the start from 2.3 s and 368 MB to about a quarter of a second and 145 MB. Which lines count is pinned by
    /// TestLoader (tests\TestsLoad.cs), which reads the same files with the plain loops this replaced.</summary>
    public sealed partial class UsageStore
    {
        /// <summary>What one file holds, by day, in the file's order.</summary>
        sealed class FileData
        {
            public IDictionary<string, Dictionary<RowKey, double>> Usage;
            public Dictionary<string, List<Segment>> Segs;
            public IDictionary<string, Dictionary<string, double>> Stats;
            public string LastDay;   // the day of the last usage or stats line that counted
            public bool Odd;         // a usage file with a day of another month than its name says
            public int TitledDays;   // read without titles: the days that have some in the file
        }

        /// <summary>How many days have usage.</summary>
        public int DayCount { get { lock (_lock) return _days.Count; } }

        void LoadHistory()
        {
            // in the order they were always read: the timeline, usage, stats
            var files = new List<KeyValuePair<int, string>>();
            string[] patterns = { "sessions-*.tsv", "usage-*.tsv", "stats-*.tsv" };
            for (int kind = 0; kind < patterns.Length; kind++)
                foreach (string f in Directory.GetFiles(_dir, patterns[kind])) files.Add(new KeyValuePair<int, string>(kind, f));

            // an app name, a stat key or a title is on thousands of lines: each is kept once (the table goes when loading ends)
            var texts = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
            Func<string, string> share = s => s.Length == 0 ? "" : texts.GetOrAdd(s, s);

            // old months load without their title text, which stays in the file (StoreTitles.cs)
            string[] cold = ColdMonths(files);
            var read = new FileData[files.Count];
            try
            {
                Parallel.For(0, files.Count, i =>
                {
                    string path = files[i].Value;
                    read[i] = files[i].Key == 0 ? ReadSessions(path, share)
                            : files[i].Key == 1 ? ReadUsage(path, share, null, MonthOfFile(path), cold[i] != null, null)
                            : ReadStats(path, share, null);
                });
                // a month's days in a file of another month: no build writes that, and "the month's file" no longer
                // says where a day's titles are. Everything stays in memory then, as it always did.
                bool odd = false;
                foreach (FileData d in read) if (d.Odd) odd = true;
                if (odd)
                    Parallel.For(0, files.Count, i =>
                    {
                        if (cold[i] == null) return;
                        cold[i] = null;
                        read[i] = ReadUsage(files[i].Value, share, null, null, false, null);
                    });
            }
            catch (AggregateException ex) { throw ex.Flatten().InnerExceptions[0]; }   // the caller gets the file's own error, as before
            for (int i = 0; i < read.Length; i++)
                if (cold[i] != null && read[i].TitledDays > 0) _titlesOnDisk[cold[i]] = read[i].TitledDays;

            for (int i = 0; i < read.Length; i++)
            {
                FileData d = read[i];
                if (d.Segs != null)
                    foreach (var day in d.Segs)
                    {
                        List<Segment> have;
                        if (_segments.TryGetValue(day.Key, out have)) have.AddRange(day.Value); else _segments[day.Key] = day.Value;
                    }
                // A day's rows go in as they were read. A day that an earlier file already gave (no build writes that) is
                // read again, line by line onto what is there, so its sums add up in the order they always did.
                if (d.Usage != null)
                {
                    bool again = false;
                    foreach (string day in d.Usage.Keys) if (_days.ContainsKey(day)) { again = true; break; }
                    if (again) d = ReadUsage(files[i].Value, share, _days, null, false, null);
                    else foreach (var day in d.Usage) _days[day.Key] = day.Value;
                }
                if (d.Stats != null)
                {
                    bool again = false;
                    foreach (string day in d.Stats.Keys) if (_stats.ContainsKey(day)) { again = true; break; }
                    if (again) d = ReadStats(files[i].Value, share, _stats);
                    else foreach (var day in d.Stats) _stats[day.Key] = day.Value;
                }
                if (d.LastDay != null) _writeDay = d.LastDay;   // as if each line had been added in turn (see Touch)
            }
            foreach (var l in _segments.Values) l.Sort((x, y) => x.Start.CompareTo(y.Start));
        }

        // ---------------------------------------------------------------- one line
        static readonly double[] Tens = { 1, 10, 100, 1000 };

        /// <summary>A number as Save writes it (digits, up to three decimals) is read digit by digit: the whole number
        /// divided by 10, 100 or 1000 is the same double as parsing the text. Anything else goes to double.TryParse.</summary>
        static bool Number(string s, int from, int to, out double v)
        {
            if (to - from <= 15)
            {
                long n = 0; int digits = 0, frac = -1, i = from;
                for (; i < to; i++)
                {
                    char c = s[i];
                    if (c >= '0' && c <= '9') { n = n * 10 + (c - '0'); digits++; if (frac >= 0) frac++; }
                    else if (c == '.' && frac < 0) frac = 0;
                    else break;
                }
                if (i == to && digits > 0 && frac <= 3) { v = frac > 0 ? n / Tens[frac] : n; return true; }
            }
            return double.TryParse(s.Substring(from, to - from), NumberStyles.Float, Fmt.Inv, out v);
        }

        static bool Hour(string s, int from, int to, out int hour)
        {
            int n = to - from;
            bool plain = n == 1 || n == 2;
            for (int i = from; plain && i < to; i++) plain = s[i] >= '0' && s[i] <= '9';
            if (plain) hour = n == 1 ? s[from] - '0' : (s[from] - '0') * 10 + (s[from + 1] - '0');
            else if (!int.TryParse(s.Substring(from, n), NumberStyles.Integer, Fmt.Inv, out hour)) return false;
            return hour >= 0 && hour <= 23;
        }

        /// <summary>The day a line starts with (its first ten characters, a tab after them), or null when it isn't one. The
        /// files are written day by day, so most lines repeat the day of the line before: <paramref name="last"/>.</summary>
        static string DayOf(string line, ref string last, Func<string, string> share)
        {
            if (last != null && string.CompareOrdinal(line, 0, last, 0, 10) == 0) return last;
            string day = line.Substring(0, 10);
            DateTime d;
            if (!Fmt.TryParseDay(day, out d)) return null;
            return last = share(day);
        }

        /// <summary>The text between two tabs (<paramref name="from"/> is the tab before it): to the next tab or the line's end.</summary>
        static string Field(string line, int from, Func<string, string> share)
        {
            int end = line.IndexOf('\t', from + 1);
            if (end < 0) end = line.Length;
            return end == from + 1 ? "" : share(line.Substring(from + 1, end - from - 1));
        }

        static StreamReader Open(string path) { return new StreamReader(path, Encoding.UTF8, true, 1 << 16); }

        // ---------------------------------------------------------------- one file
        /// <summary>day, hour, exe, title, seconds, [rule category]. The rows go into <paramref name="into"/> (by day), or
        /// into a table of the file's own when that is null. <paramref name="month"/> is the month the file's name gives
        /// (null: not checked): a day of another month sets Odd. With <paramref name="cold"/> the days of that month are
        /// read without their titles, one row per hour, app and rule category: the totals are the same, the file keeps the
        /// rest (StoreTitles.cs). <paramref name="only"/> keeps just the lines a reader of titles wants.</summary>
        static FileData ReadUsage(string path, Func<string, string> share, IDictionary<string, Dictionary<RowKey, double>> into,
                                  string month, bool cold, LineFilter only)
        {
            var data = new FileData { Usage = into ?? new Dictionary<string, Dictionary<RowKey, double>>(StringComparer.Ordinal) };
            string last = null, rowsDay = null, titledDay = null;
            bool coldDay = false;
            HashSet<string> titled = null;
            Dictionary<RowKey, double> rows = null;
            using (StreamReader r = Open(path))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    if (line.IndexOf('\t') != 10) continue;
                    int t2 = line.IndexOf('\t', 11); if (t2 < 0) continue;
                    int t3 = line.IndexOf('\t', t2 + 1); if (t3 < 0) continue;
                    int t4 = line.IndexOf('\t', t3 + 1); if (t4 < 0) continue;
                    int t5 = line.IndexOf('\t', t4 + 1);
                    string day = DayOf(line, ref last, share);
                    int hour; double secs;
                    if (day == null || !Hour(line, 11, t2, out hour)) continue;
                    if (!Number(line, t4 + 1, t5 < 0 ? line.Length : t5, out secs)
                        || double.IsNaN(secs) || double.IsInfinity(secs) || secs <= 0 || secs > 86400) continue;
                    if (only != null && !only.Wants(line, t2, t3, t4)) continue;
                    if (!ReferenceEquals(day, rowsDay))
                    {
                        if (!data.Usage.TryGetValue(day, out rows)) { rows = new Dictionary<RowKey, double>(); data.Usage[day] = rows; }
                        rowsDay = day;
                        bool own = month != null && string.CompareOrdinal(day, 0, month, 0, 7) == 0;
                        if (month != null && !own) data.Odd = true;
                        coldDay = cold && own;
                    }
                    string title = "";
                    if (!coldDay) title = Field(line, t3, share);
                    else if (t4 > t3 + 1 && !ReferenceEquals(day, titledDay))
                    {
                        if (titled == null) titled = new HashSet<string>(StringComparer.Ordinal);
                        titled.Add(day);
                        titledDay = day;
                    }
                    var key = new RowKey(hour, Field(line, t2, share), title, t5 < 0 ? "" : Field(line, t5, share));
                    double cur;
                    rows.TryGetValue(key, out cur);
                    rows[key] = cur + secs;
                    data.LastDay = day;
                }
            }
            if (titled != null) data.TitledDays = titled.Count;
            return data;
        }

        /// <summary>day, start, end, exe, [rule category]: seconds from the logical midnight.</summary>
        static FileData ReadSessions(string path, Func<string, string> share)
        {
            var data = new FileData { Segs = new Dictionary<string, List<Segment>>(StringComparer.Ordinal) };
            string last = null, listDay = null;
            List<Segment> list = null;
            using (StreamReader r = Open(path))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    if (line.IndexOf('\t') != 10) continue;
                    int t2 = line.IndexOf('\t', 11); if (t2 < 0) continue;
                    int t3 = line.IndexOf('\t', t2 + 1); if (t3 < 0) continue;
                    int t4 = line.IndexOf('\t', t3 + 1);
                    string day = DayOf(line, ref last, share);
                    double a, b;
                    if (day == null || !Number(line, 11, t2, out a) || !Number(line, t2 + 1, t3, out b)) continue;
                    string exe = Field(line, t3, share);
                    if (a < 0 || b <= a || b > 31 * 3600 || exe.Length == 0) continue;
                    string cat = t4 < 0 ? "" : Field(line, t4, share);
                    if (!ReferenceEquals(day, listDay))
                    {
                        if (!data.Segs.TryGetValue(day, out list)) { list = new List<Segment>(); data.Segs[day] = list; }
                        listDay = day;
                    }
                    list.Add(new Segment { Exe = exe, Start = a, End = b, Cat = cat.Length > 0 ? cat : null });
                }
            }
            return data;
        }

        /// <summary>day, key, value. Into <paramref name="into"/> (by day), or a table of the file's own when that is null.</summary>
        static FileData ReadStats(string path, Func<string, string> share, IDictionary<string, Dictionary<string, double>> into)
        {
            var data = new FileData { Stats = into ?? new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal) };
            string last = null, statsDay = null;
            Dictionary<string, double> stats = null;
            using (StreamReader r = Open(path))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    if (line.IndexOf('\t') != 10) continue;
                    int t2 = line.IndexOf('\t', 11); if (t2 < 0 || t2 == 11) continue;
                    int t3 = line.IndexOf('\t', t2 + 1);
                    string day = DayOf(line, ref last, share);
                    double v;
                    if (day == null || !Number(line, t2 + 1, t3 < 0 ? line.Length : t3, out v)
                        || double.IsNaN(v) || double.IsInfinity(v) || v <= 0 || v > 1e9) continue;
                    if (!ReferenceEquals(day, statsDay))
                    {
                        if (!data.Stats.TryGetValue(day, out stats)) { stats = new Dictionary<string, double>(StringComparer.Ordinal); data.Stats[day] = stats; }
                        statsDay = day;
                    }
                    string key = share(line.Substring(11, t2 - 11));
                    double cur;
                    stats.TryGetValue(key, out cur);
                    stats[key] = cur + v;
                    data.LastDay = day;
                }
            }
            return data;
        }

        // ---------------------------------------------------------------- for tests
        /// <summary>For tests: every usage row, timeline piece and stat in memory as a line with its exact numbers, days in
        /// order and a day's lines in the order they were read. Two stores holding the same data give the same lines.</summary>
        public List<string> Lines()
        {
            var lines = new List<string>();
            lock (_lock)
            {
                foreach (var day in _days)
                    foreach (var kv in day.Value)
                        lines.Add("usage\t" + day.Key + "\t" + kv.Key.Hour.ToString(Fmt.Inv) + "\t" + kv.Key.Exe + "\t" + kv.Key.Title + "\t" + kv.Key.Cat + "\t" + kv.Value.ToString("R", Fmt.Inv));
                foreach (var day in _segments)
                    foreach (Segment g in day.Value)
                        lines.Add("timeline\t" + day.Key + "\t" + g.Start.ToString("R", Fmt.Inv) + "\t" + g.End.ToString("R", Fmt.Inv) + "\t" + g.Exe + "\t" + g.Cat);
                foreach (var day in _stats)
                    foreach (var kv in day.Value)
                        lines.Add("stat\t" + day.Key + "\t" + kv.Key + "\t" + kv.Value.ToString("R", Fmt.Inv));
            }
            return lines;
        }
    }
}
