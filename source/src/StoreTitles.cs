using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace TimeTracker
{
    /// <summary>
    /// Old window titles stay on disk. A usage file of a month older than the newest month and the 12 before it is
    /// loaded without its title text: its days keep one row per hour, app and rule category (the shape ForgetTitles
    /// leaves), so every total is what it was (to the last digit for files this app wrote), and the file keeps
    /// everything. Such a month is "on disk"
    /// (<c>_titlesOnDisk</c>). The rules that keep its titles safe:
    ///   - Readers of titles (Titles, SearchTitles) go through PerTitledDay, which reads those files outside the lock.
    ///   - A writer brings the month back first (WarmDay / Warm, under the lock), before it changes anything: Save
    ///     writes a month from memory.
    ///   - Save refuses to write a month that is still on disk.
    /// Months only go to disk when the data is loaded; one brought back stays in memory until the next start.
    /// </summary>
    public sealed partial class UsageStore
    {
        /// <summary>The newest month with usage and the 12 before it are loaded whole: Today, 7 and 30 days and every
        /// "Keep window titles" choice stay inside them, so everyday use never reads an old file.</summary>
        public const int DefaultWarmMonths = 13;

        readonly int _warmMonths;
        // month -> the number of its days that have titles in the file which memory doesn't hold
        readonly Dictionary<string, int> _titlesOnDisk = new Dictionary<string, int>(StringComparer.Ordinal);
        int _loads;            // counts Load(): a reader that read files meanwhile starts over
        int _titleFilesRead;

        /// <summary>How many months have their titles only in their file.</summary>
        public int MonthsOnDisk { get { lock (_lock) return _titlesOnDisk.Count; } }

        /// <summary>For tests: usage files read after the start, to answer a question about titles or before an edit.</summary>
        public int TitleFilesRead { get { return Thread.VolatileRead(ref _titleFilesRead); } }

        string UsagePath(string month) { return Path.Combine(_dir, "usage-" + month + ".tsv"); }

        /// <summary>"2024-05" for a path ending in usage-2024-05.tsv, null for any other name.</summary>
        static string MonthOfFile(string path)
        {
            string n = Path.GetFileName(path);
            if (n.Length != 17 || !n.StartsWith("usage-", StringComparison.Ordinal) || !n.EndsWith(".tsv", StringComparison.Ordinal) || n[10] != '-') return null;
            for (int i = 6; i < 13; i++) if (i != 10 && (n[i] < '0' || n[i] > '9')) return null;
            int m = (n[11] - '0') * 10 + (n[12] - '0');
            return m >= 1 && m <= 12 ? n.Substring(6, 7) : null;
        }

        /// <summary>The month n months before one ("2026-12", 12 gives "2025-12").</summary>
        static string MonthBack(string month, int n)
        {
            long at = int.Parse(month.Substring(0, 4), Fmt.Inv) * 12L + int.Parse(month.Substring(5, 2), Fmt.Inv) - 1 - n;
            if (at < 0) return "0000-01";
            return (at / 12).ToString("0000", Fmt.Inv) + "-" + (at % 12 + 1).ToString("00", Fmt.Inv);
        }

        /// <summary>Which of the usage files load without titles: for each file its month, or null to load it whole.
        /// Only when every usage file is named as Save names them; a file that then turns out to hold another month's
        /// day makes LoadHistory read them all whole, as every earlier build did.</summary>
        string[] ColdMonths(List<KeyValuePair<int, string>> files)
        {
            var cold = new string[files.Count];
            if (_warmMonths <= 0 || _warmMonths >= 120000) return cold;
            string newest = null;
            for (int i = 0; i < files.Count; i++)
            {
                if (files[i].Key != 1) continue;
                string m = MonthOfFile(files[i].Value);
                if (m == null) return new string[files.Count];
                cold[i] = m;
                if (newest == null || string.CompareOrdinal(m, newest) > 0) newest = m;
            }
            if (newest == null) return cold;
            string firstWarm = MonthBack(newest, _warmMonths - 1);
            for (int i = 0; i < cold.Length; i++)
                if (cold[i] != null && string.CompareOrdinal(cold[i], firstWarm) >= 0) cold[i] = null;
            return cold;
        }

        // ---------------------------------------------------------------- writers
        /// <summary>Before anything changes a day's usage: if its month's titles are only on disk, bring them back.
        /// Call under the lock, before the first change (it throws when the file can't be read).</summary>
        void WarmDay(string day)
        {
            if (_titlesOnDisk.Count > 0 && day != null && day.Length >= 7) Warm(day.Substring(0, 7));
        }

        /// <summary>Bring back every month on disk that has a day the test says yes to. Under the lock.</summary>
        void WarmWhere(Func<string, Dictionary<RowKey, double>, bool> touched)
        {
            if (_titlesOnDisk.Count == 0) return;
            var months = new List<string>();
            string skip = null;
            foreach (var day in _days)
            {
                if (skip != null && string.CompareOrdinal(day.Key, 0, skip, 0, 7) == 0) continue;
                string m = day.Key.Substring(0, 7);
                if (!_titlesOnDisk.ContainsKey(m)) { skip = m; continue; }
                if (touched(day.Key, day.Value)) { months.Add(m); skip = m; }
            }
            foreach (string m in months) Warm(m);
        }

        /// <summary>Read a month's file and put its days, titles and all, in place of the rows without them. Under the
        /// lock: about 3 ms a month. The totals don't change, so no cache is stale; the caller is about to change them.</summary>
        void Warm(string month)
        {
            if (!_titlesOnDisk.ContainsKey(month)) return;
            string path = UsagePath(month);
            if (File.Exists(path))   // (gone: then memory is all there is)
            {
                FileData d;
                try { d = ReadUsage(path, s => s, null, month, false, null); }
                catch (Exception ex)
                {
                    Log.Error("couldn't read back " + path, ex);
                    throw new UserException("Couldn't read the saved window titles of " + month + " (" + Path.GetFileName(path) + "): " + ex.Message + " Nothing was changed.");
                }
                Interlocked.Increment(ref _titleFilesRead);
                foreach (var day in d.Usage)
                {
                    if (string.CompareOrdinal(day.Key, 0, month, 0, 7) != 0) continue;
                    _days[day.Key] = day.Value;
                    _merged.Remove(day.Key);
                }
            }
            _titlesOnDisk.Remove(month);
        }

        // ---------------------------------------------------------------- readers
        /// <summary>What a reader of titles wants from a line of a file: an app, a text in the title, or any title.</summary>
        sealed class LineFilter
        {
            public string Exe, TitleHas;

            /// <summary>t2, t3 and t4 are the tabs before the app, before the title and after it.</summary>
            public bool Wants(string line, int t2, int t3, int t4)
            {
                if (t4 == t3 + 1) return false;   // no title
                if (Exe != null && (t3 - t2 - 1 != Exe.Length || string.CompareOrdinal(line, t2 + 1, Exe, 0, Exe.Length) != 0)) return false;
                return TitleHas == null || line.IndexOf(TitleHas, t3 + 1, t4 - t3 - 1, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        /// <summary>For each day in a range, in order, what <paramref name="perDay"/> makes of its rows with their titles.
        /// A day of a month on disk gets its rows from the file (only the lines <paramref name="only"/> wants, which
        /// perDay must skip the others of anyway); the files are read with the lock released, so the tracker never
        /// waits for the disk, and perDay runs for those days on worker threads. A day with nothing wanted in its file
        /// gives no entry.</summary>
        List<T> PerTitledDay<T>(string start, string end, LineFilter only, Func<string, Dictionary<RowKey, double>, T> perDay)
        {
            for (int attempt = 0; ; attempt++)
            {
                int loads;
                var months = new List<string>();
                lock (_lock)
                {
                    loads = _loads;
                    foreach (string m in _titlesOnDisk.Keys)
                        if ((start == null || start.Length < 7 || string.CompareOrdinal(m, 0, start, 0, 7) >= 0)
                            && (end == null || end.Length < 7 || string.CompareOrdinal(m, 0, end, 0, 7) <= 0)) months.Add(m);
                }

                var fromDisk = new Dictionary<string, Dictionary<string, T>>(StringComparer.Ordinal);
                if (months.Count > 0)
                {
                    var read = new Dictionary<string, T>[months.Count];
                    Parallel.For(0, months.Count, i =>
                    {
                        try
                        {
                            string path = UsagePath(months[i]);
                            if (!File.Exists(path)) return;
                            FileData d = ReadUsage(path, s => s, null, months[i], false, only);
                            Interlocked.Increment(ref _titleFilesRead);
                            var days = new Dictionary<string, T>(StringComparer.Ordinal);
                            foreach (var day in d.Usage)
                                if (InRange(day.Key, start, end)) days[day.Key] = perDay(day.Key, day.Value);
                            read[i] = days;
                        }
                        catch (Exception ex) { Log.Error("couldn't read the titles of " + months[i], ex); }   // its days then answer without titles
                    });
                    for (int i = 0; i < months.Count; i++) fromDisk[months[i]] = read[i];
                }

                var result = new List<T>();
                lock (_lock)
                {
                    if (loads != _loads && attempt < 3) continue;   // the data was loaded again meanwhile (a backup restored)
                    string month = null;
                    bool onDisk = false;
                    Dictionary<string, T> disk = null;
                    foreach (var day in _days)
                    {
                        if (!InRange(day.Key, start, end)) continue;
                        if (_titlesOnDisk.Count > 0 && (month == null || string.CompareOrdinal(day.Key, 0, month, 0, 7) != 0))
                        {
                            month = day.Key.Substring(0, 7);
                            onDisk = _titlesOnDisk.ContainsKey(month);   // not any more if an edit brought it back meanwhile
                            disk = null;
                            if (onDisk) fromDisk.TryGetValue(month, out disk);
                        }
                        T t;
                        if (!onDisk || _titlesOnDisk.Count == 0) result.Add(perDay(day.Key, day.Value));
                        else if (disk != null && disk.TryGetValue(day.Key, out t)) result.Add(t);
                    }
                }
                return result;
            }
        }
    }
}
