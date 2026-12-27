using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TimeTracker
{
    /// <summary>One row of usage inside a day (titles are summed away in most queries).</summary>
    public struct RowKey : IEquatable<RowKey>
    {
        public readonly int Hour;
        public readonly string Exe;
        public readonly string Title;
        public readonly string Cat;      // category from a title rule ("" = the app's own category)

        public RowKey(int hour, string exe, string title) : this(hour, exe, title, "") { }
        public RowKey(int hour, string exe, string title, string cat) { Hour = hour; Exe = exe; Title = title ?? ""; Cat = cat ?? ""; }

        public bool Equals(RowKey o) { return Hour == o.Hour && Exe == o.Exe && Title == o.Title && Cat == o.Cat; }
        public override bool Equals(object o) { return o is RowKey && Equals((RowKey)o); }
        public override int GetHashCode()
        {
            unchecked
            {
                int h = Hour;
                h = h * 31 + (Exe ?? "").GetHashCode();
                h = h * 31 + (Title ?? "").GetHashCode();
                h = h * 31 + (Cat ?? "").GetHashCode();
                return h;
            }
        }
    }

    /// <summary>
    /// All usage data, held in memory and saved to plain text files (no database needed):
    ///   usage-YYYY-MM.tsv  day, hour, exe, title, seconds, [rule category]
    ///   sessions-YYYY-MM.tsv  day, start, end, exe, [rule category]   (the timeline)
    ///   stats-YYYY-MM.tsv  day, key, value   (websites, documents, input counts, PC-on time)
    ///   apps.tsv           exe, path, name, custom name, ignored
    ///   settings.ini
    /// Every public method is thread safe. Saves are atomic (temp file, then swap in).
    /// </summary>
    public sealed partial class UsageStore
    {
        public static readonly string[] DefaultIgnored = { "lockapp.exe", "logonui.exe" };

        readonly object _lock = new object();
        readonly object _saveLock = new object();
        readonly string _dir;
        // A day's rows. Months older than the newest 13 hold no titles here (StoreTitles.cs): call WarmDay before
        // changing a day's rows, and read titles through PerTitledDay.
        readonly SortedDictionary<string, Dictionary<RowKey, double>> _days =
            new SortedDictionary<string, Dictionary<RowKey, double>>(StringComparer.Ordinal);
        readonly Dictionary<string, AppInfo> _apps = new Dictionary<string, AppInfo>(StringComparer.Ordinal);
        // Rows() per day with titles merged away, kept until that day changes. Past days never change while tracking,
        // so "All time" doesn't re-merge years of title rows on every 2-second refresh.
        readonly Dictionary<string, List<UsageRow>> _merged = new Dictionary<string, List<UsageRow>>(StringComparer.Ordinal);
        readonly HashSet<string> _dirtyMonths = new HashSet<string>();
        readonly SortedDictionary<string, List<Segment>> _segments = new SortedDictionary<string, List<Segment>>(StringComparer.Ordinal);
        readonly HashSet<string> _dirtySegMonths = new HashSet<string>();
        readonly Dictionary<string, double> _limits = new Dictionary<string, double>(StringComparer.Ordinal);   // every day
        readonly Dictionary<string, double> _weekdayLimits = new Dictionary<string, double>(StringComparer.Ordinal),
                                            _weekendLimits = new Dictionary<string, double>(StringComparer.Ordinal);
        bool _dirtyApps, _dirtySettings, _dirtyLimits;
        Settings _settings = new Settings();
        readonly SortedDictionary<string, Dictionary<string, double>> _stats = new SortedDictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
        readonly HashSet<string> _dirtyStatMonths = new HashSet<string>();
        List<TitleRule> _rules = new List<TitleRule>();
        readonly HashSet<string> _milestones = new HashSet<string>(StringComparer.Ordinal);
        readonly List<FocusRecord> _focus = new List<FocusRecord>();
        bool _dirtyRules, _dirtyMilestones, _dirtyFocus;
        int _epoch;                 // bumped by any change that can reach past days (see Epoch)
        string _writeDay;           // the day the last usage, timeline or stat write went to
        readonly List<string> _extraSettings = new List<string>();   // settings.ini lines this build doesn't know: written back as they were
        bool _readOnly;

        /// <summary>The data format this build writes (settings.ini <c>data_version</c>). Bump it only when a file format
        /// changes in a way older builds would misread: they then open the data read-only instead of rewriting it.</summary>
        public const int DataVersion = 1;

        /// <summary>Why nothing is saved when <see cref="ReadOnly"/> is on.</summary>
        public const string ReadOnlyText = "This data was saved by a newer version of Time Tracker, so this version only reads it: " +
                                           "nothing is recorded, saved or backed up. Start the newer version instead.";

        /// <summary>True when the data says it's from a newer build (a higher data_version): nothing is ever written,
        /// so an old exe started by mistake can't damage it.</summary>
        public bool ReadOnly { get { lock (_lock) return _readOnly; } }

        public string Dir { get { return _dir; } }

        public UsageStore(string dir) : this(dir, DefaultWarmMonths) { }

        /// <summary><paramref name="warmMonths"/>: how many of the newest months are loaded with their window titles; the
        /// months before keep theirs in the file only (StoreTitles.cs). int.MaxValue loads everything, as tests that
        /// compare what is in memory want.</summary>
        public UsageStore(string dir, int warmMonths)
        {
            _dir = dir;
            _warmMonths = warmMonths;
            Directory.CreateDirectory(dir);
            Load();
        }

        // ---------------------------------------------------------------- loading
        void Reset()
        {
            _days.Clear(); _merged.Clear(); _apps.Clear(); _segments.Clear(); _limits.Clear(); _weekdayLimits.Clear(); _weekendLimits.Clear();
            _dirtyMonths.Clear(); _dirtySegMonths.Clear();
            _dirtyApps = _dirtySettings = _dirtyLimits = false;
            _settings = new Settings();
            _stats.Clear(); _dirtyStatMonths.Clear(); _rules = new List<TitleRule>(); _milestones.Clear(); _focus.Clear();
            _dirtyRules = _dirtyMilestones = _dirtyFocus = false;
            _epoch++; _writeDay = null;
            _extraSettings.Clear(); _readOnly = false;
            _titlesOnDisk.Clear(); _loads++;
        }

        /// <summary>Changes whenever data for a day other than the one being written to changes: edits, deletes,
        /// category and ignore changes, a reload, the day rolling over. Lets callers cache work on past days.</summary>
        public int Epoch { get { lock (_lock) { return _epoch; } } }

        /// <summary>The day the last usage, timeline or stat write went to: writes to it don't bump Epoch, so a cache of
        /// past days must not cover it (normally it's today; just after the day rolls over it can still be yesterday).</summary>
        public string WriteDay { get { lock (_lock) { return _writeDay; } } }

        void Touch(string day) { if (day != _writeDay) { _writeDay = day; BumpFrom(day); } }

        // epoch -> the earliest day that bump can reach, for the bumps that know it (a day written, a focus session);
        // every other bump (edits, categories, rules, a reload...) isn't logged and so means "every day"
        readonly Dictionary<int, string> _bumpDay = new Dictionary<int, string>();

        void BumpFrom(string day)
        {
            _epoch++;
            _bumpDay[_epoch] = day;
            if (_bumpDay.Count > 4000)   // keep it small: an old epoch just means a full replay
            {
                var old = new List<int>();
                foreach (int e in _bumpDay.Keys) if (e < _epoch - 2000) old.Add(e);
                foreach (int e in old) _bumpDay.Remove(e);
            }
        }

        /// <summary>The earliest day the changes made since <paramref name="epoch"/> can reach: null if nothing changed,
        /// "" (before every day) if a change can reach any day or isn't known. Lets the game replay only from there.</summary>
        public string EarliestChangeSince(int epoch)
        {
            lock (_lock)
            {
                if (epoch == _epoch) return null;
                if (epoch > _epoch || _epoch - epoch > 2000) return "";
                string first = null;
                for (int e = epoch + 1; e <= _epoch; e++)
                {
                    string d;
                    if (!_bumpDay.TryGetValue(e, out d)) return "";
                    if (first == null || string.CompareOrdinal(d, first) < 0) first = d;
                }
                return first;
            }
        }

        // ---------------------------------------------------------------- settings
        public Settings GetSettings()
        {
            lock (_lock) { return _settings.Clone(); }
        }

        public void SetIdleMinutes(int minutes)
        {
            if (minutes < 0 || minutes > 240) throw new UserException("Idle minutes must be between 0 and 240 (0 = never pause).");
            lock (_lock) { _settings.IdleMinutes = minutes; _dirtySettings = true; }
        }

        public void SetTrackTitles(bool on)
        {
            lock (_lock) { _settings.TrackTitles = on; _dirtySettings = true; }
        }

        public void SetRecapWeek(string monday)
        {
            lock (_lock) { _settings.RecapWeek = monday; _dirtySettings = true; }
        }

        /// <summary>Change any other setting: the action edits a live Settings object under the lock.</summary>
        public void EditSettings(Action<Settings> edit)
        {
            lock (_lock) { edit(_settings); _dirtySettings = true; }
        }

        // ---------------------------------------------------------------- title rules, milestones, focus log
        public List<TitleRule> GetRules()
        {
            lock (_lock)
            {
                var l = new List<TitleRule>();
                foreach (TitleRule r in _rules) l.Add(new TitleRule { Contains = r.Contains, Exe = r.Exe, Category = r.Category });
                return l;
            }
        }

        public void SetRules(List<TitleRule> rules)
        {
            lock (_lock) { _rules = new List<TitleRule>(rules); _dirtyRules = true; _epoch++; }   // rules re-score Work time and badges
        }

        public bool HasMilestone(string key) { lock (_lock) { return _milestones.Contains(key); } }
        public void AddMilestone(string key) { lock (_lock) { if (_milestones.Add(key)) _dirtyMilestones = true; } }
        public int CountMilestones(string prefix) { lock (_lock) { int n = 0; foreach (string m in _milestones) if (m.StartsWith(prefix, StringComparison.Ordinal)) n++; return n; } }
        public List<string> MilestonesWith(string prefix) { lock (_lock) { var l = new List<string>(); foreach (string m in _milestones) if (m.StartsWith(prefix, StringComparison.Ordinal)) l.Add(m); return l; } }

        // a session belongs to its logical day, which can be the calendar day before (before the day-start hour)
        public void AddFocus(FocusRecord r) { lock (_lock) { _focus.Add(r); _dirtyFocus = true; BumpFrom(Fmt.Iso(r.Start.Date.AddDays(-1))); } }
        public List<FocusRecord> GetFocus() { lock (_lock) { return new List<FocusRecord>(_focus); } }

        // ---------------------------------------------------------------- per-day stats (sites, documents, input, PC-on)
        public const char Sep = '\u001f';

        void AddStatLocked(string day, string key, double value, bool markDirty)
        {
            Touch(day);
            Dictionary<string, double> d;
            if (!_stats.TryGetValue(day, out d)) { d = new Dictionary<string, double>(StringComparer.Ordinal); _stats[day] = d; }
            double cur;
            d.TryGetValue(key, out cur);
            d[key] = cur + value;
            if (markDirty) _dirtyStatMonths.Add(day.Substring(0, 7));
        }

        public void AddStat(string day, string key, double value)
        {
            if (value <= 0 || string.IsNullOrEmpty(key)) return;
            lock (_lock) { AddStatLocked(day, Clean(key), value, true); }
        }

        public void AddStats(string day, Dictionary<string, double> values)
        {
            lock (_lock) { foreach (var kv in values) if (kv.Value > 0 && kv.Key.Length > 0) AddStatLocked(day, Clean(kv.Key), kv.Value, true); }
        }

        /// <summary>Sum of stats in a day range whose key starts with prefix, by key.</summary>
        public Dictionary<string, double> StatSums(string start, string end, string prefix)
        {
            var result = new Dictionary<string, double>(StringComparer.Ordinal);
            lock (_lock)
            {
                foreach (var day in _stats)
                {
                    if (!InRange(day.Key, start, end)) continue;
                    foreach (var kv in day.Value)
                    {
                        if (!kv.Key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                        double cur;
                        result.TryGetValue(kv.Key, out cur);
                        result[kv.Key] = cur + kv.Value;
                    }
                }
            }
            return result;
        }

        /// <summary>Stats for one key prefix, per day (for search).</summary>
        public List<KeyValuePair<string, KeyValuePair<string, double>>> StatsByDay(string start, string end, string prefix)
        {
            var result = new List<KeyValuePair<string, KeyValuePair<string, double>>>();
            lock (_lock)
            {
                foreach (var day in _stats)
                {
                    if (!InRange(day.Key, start, end)) continue;
                    foreach (var kv in day.Value)
                        if (kv.Key.StartsWith(prefix, StringComparison.Ordinal))
                            result.Add(new KeyValuePair<string, KeyValuePair<string, double>>(day.Key, kv));
                }
            }
            return result;
        }

        /// <summary>Usage rows that have a window title containing the text (titles are only stored with title tracking on).</summary>
        public List<SearchHit> SearchTitles(string text, int limit)
        {
            var hits = new List<SearchHit>();
            // months whose titles are only in their file are searched there (StoreTitles.cs)
            foreach (List<SearchHit> found in PerTitledDay(null, null, new LineFilter { TitleHas = text }, (day, rows) =>
            {
                var merged = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (var kv in rows)
                {
                    if (kv.Key.Title.Length == 0 || kv.Key.Title.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    string k = kv.Key.Exe + Sep + kv.Key.Title;
                    double cur;
                    merged.TryGetValue(k, out cur);
                    merged[k] = cur + kv.Value;
                }
                var list = new List<SearchHit>(merged.Count);
                foreach (var kv in merged)
                {
                    string[] p = kv.Key.Split(Sep);
                    list.Add(new SearchHit { Day = day, Kind = "Title", AppName = p[0], Text = p[1], Seconds = kv.Value });
                }
                return list;
            })) hits.AddRange(found);
            hits.Sort((a, b) => string.CompareOrdinal(b.Day, a.Day));
            if (hits.Count > limit) hits.RemoveRange(limit, hits.Count - limit);
            return hits;
        }

        // ---------------------------------------------------------------- categories and limits
        public void SetCategory(string exe, string category)
        {
            lock (_lock) { EnsureApp(exe).Category = string.IsNullOrEmpty(category) ? null : category; _dirtyApps = true; _epoch++; }
        }

        /// <summary>The every-day limits (key -> seconds): what every build reads. GetLimits(day) has the ones holding that day.</summary>
        public Dictionary<string, double> GetLimits()
        {
            lock (_lock) { return new Dictionary<string, double>(_limits, StringComparer.Ordinal); }
        }

        /// <summary>The limits that hold on a day: a weekday or weekend one replaces the every-day one on its days.</summary>
        public Dictionary<string, double> GetLimits(DateTime day)
        {
            lock (_lock) { return LimitScope.ForDay(Rules(), day); }
        }

        /// <summary>Every limit as written: key, scope and seconds.</summary>
        public List<LimitRule> GetLimitRules()
        {
            lock (_lock) { return Rules(); }
        }

        List<LimitRule> Rules()
        {
            var list = new List<LimitRule>();
            foreach (string scope in LimitScope.Each)
                foreach (var kv in Scoped(scope)) list.Add(new LimitRule { Key = kv.Key, Scope = scope, Seconds = kv.Value });
            return list;
        }

        Dictionary<string, double> Scoped(string scope)
        {
            return scope == LimitScope.Weekdays ? _weekdayLimits : scope == LimitScope.Weekends ? _weekendLimits : _limits;
        }

        /// <summary>Daily limit for an app (exe), a category ("cat:Name") or a website ("site:Name"), every day or only on
        /// weekdays or weekends (scope). 0 or less removes it.</summary>
        public void SetLimit(string key, double seconds, string scope = LimitScope.All)
        {
            lock (_lock)
            {
                Dictionary<string, double> d = Scoped(LimitScope.Clean(scope));
                if (seconds <= 0) d.Remove(key); else d[key] = seconds;
                _dirtyLimits = true;
                _epoch++;   // the "within limits" badge replays with the current limits
            }
        }

        // ---------------------------------------------------------------- sessions (for the timeline and records)
        /// <summary>Record continuous use of exe on day from start to end (seconds since midnight).
        /// Extends the previous segment when it is the same app and the gap is tiny.</summary>
        public void AddSegment(string day, string exe, double start, double end) { AddSegment(day, exe, null, start, end); }

        public void AddSegment(string day, string exe, string cat, double start, double end)
        {
            if (cat != null && cat.Length == 0) cat = null;
            if (end <= start) return;
            lock (_lock)
            {
                Touch(day);
                List<Segment> list;
                if (!_segments.TryGetValue(day, out list)) { list = new List<Segment>(); _segments[day] = list; }
                Segment last = list.Count > 0 ? list[list.Count - 1] : null;
                if (last != null && last.Exe == exe && last.Cat == cat && start - last.End <= 3 && start >= last.Start)
                    last.End = Math.Max(last.End, end);
                else
                    list.Add(new Segment { Exe = exe, Cat = cat, Start = start, End = end });
                _dirtySegMonths.Add(day.Substring(0, 7));
            }
        }

        public List<Segment> Segments(string day)
        {
            var result = new List<Segment>();
            lock (_lock)
            {
                List<Segment> list;
                if (_segments.TryGetValue(day, out list))
                    foreach (Segment g in list) result.Add(new Segment { Exe = g.Exe, Cat = g.Cat, Start = g.Start, End = g.End });
            }
            return result;
        }

        /// <summary>Longest single segment in a day range (inclusive; null = open), with its day.</summary>
        public Segment LongestSegment(string start, string end, out string day)
        {
            Segment best = null; day = null;
            lock (_lock)
            {
                foreach (var kv in _segments)
                {
                    if (!InRange(kv.Key, start, end)) continue;
                    foreach (Segment g in kv.Value)
                        if (best == null || g.Length > best.Length) { best = g; day = kv.Key; }
                }
            }
            return best == null ? null : new Segment { Exe = best.Exe, Start = best.Start, End = best.End };
        }

        // ---------------------------------------------------------------- apps
        public Dictionary<string, AppInfo> GetApps()
        {
            lock (_lock)
            {
                var copy = new Dictionary<string, AppInfo>(_apps.Count, StringComparer.Ordinal);
                foreach (var kv in _apps) copy[kv.Key] = kv.Value.Clone();
                return copy;
            }
        }

        public HashSet<string> IgnoredSet()
        {
            lock (_lock)
            {
                var s = new HashSet<string>(StringComparer.Ordinal);
                foreach (var kv in _apps) if (kv.Value.Ignored) s.Add(kv.Key);
                return s;
            }
        }

        AppInfo EnsureApp(string exe)
        {
            AppInfo a;
            if (!_apps.TryGetValue(exe, out a)) { a = new AppInfo { Exe = exe }; _apps[exe] = a; _dirtyApps = true; }
            return a;
        }

        public void UpsertApp(string exe, string path, string name)
        {
            lock (_lock)
            {
                var a = EnsureApp(exe);
                // a player that shares the game's key (AppNames.KeyFor) doesn't replace the game's own path: the icon comes from it
                bool own = string.IsNullOrEmpty(a.Path) || string.Equals(AppNames.FileOf(path), AppNames.FileOf(exe), StringComparison.OrdinalIgnoreCase);
                if (path != null && path != a.Path && own) { a.Path = path; _dirtyApps = true; _epoch++; }
                // a generic name stored by an older build ("Game") gives way to a better one found now
                bool better = !string.IsNullOrEmpty(name) && name != a.Name && AppNames.IsGeneric(a.Name) && !AppNames.IsGeneric(name);
                if ((string.IsNullOrEmpty(a.Name) && !string.IsNullOrEmpty(name)) || better) { a.Name = name; _dirtyApps = true; }
            }
        }

        public void SetCustomName(string exe, string name)
        {
            lock (_lock)
            {
                EnsureApp(exe).CustomName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
                _dirtyApps = true;
            }
        }

        public void SetIgnored(string exe, bool ignored)
        {
            lock (_lock) { EnsureApp(exe).Ignored = ignored; _dirtyApps = true; _epoch++; }
        }

        // ---------------------------------------------------------------- usage
        void AddLocked(string day, int hour, string exe, string title, string cat, double seconds, bool markDirty)
        {
            WarmDay(day);   // a clock set back into a month whose titles are only on disk
            Touch(day);
            Dictionary<RowKey, double> d;
            if (!_days.TryGetValue(day, out d)) { d = new Dictionary<RowKey, double>(); _days[day] = d; }
            var key = new RowKey(hour, exe, title, cat);
            double cur;
            d.TryGetValue(key, out cur);
            d[key] = cur + seconds;
            _merged.Remove(day);
            if (markDirty) _dirtyMonths.Add(day.Substring(0, 7));
        }

        public void AddUsage(string day, int hour, string exe, string title, double seconds)
        {
            lock (_lock) { AddLocked(day, hour, exe, title, "", seconds, true); }
        }

        public void AddUsage(string day, int hour, string exe, string title, string cat, double seconds)
        {
            lock (_lock) { AddLocked(day, hour, exe, title, cat, seconds, true); }
        }

        static bool InRange(string day, string start, string end)
        {
            return (start == null || string.CompareOrdinal(day, start) >= 0)
                && (end == null || string.CompareOrdinal(day, end) <= 0);
        }

        /// <summary>Every app's seconds over all days, added up where they are kept: no row copies and nothing cached, so
        /// the milestone check, which runs every five minutes in the background, doesn't pull the history back in.</summary>
        public Dictionary<string, double> SecondsByApp()
        {
            var totals = new Dictionary<string, double>(StringComparer.Ordinal);
            lock (_lock)
                foreach (var day in _days)
                    foreach (var kv in day.Value)
                    {
                        double c;
                        totals.TryGetValue(kv.Key.Exe, out c);
                        totals[kv.Key.Exe] = c + kv.Value;
                    }
            return totals;
        }

        /// <summary>Forget the per-day rows <see cref="Rows"/> kept (merged again when asked): what the closed window had
        /// read, handed back when Program frees it.</summary>
        public void DropMergedDays()
        {
            lock (_lock) { _merged.Clear(); }
        }

        /// <summary>(day, hour, exe) totals with titles summed together. <paramref name="keep"/> false: days not merged
        /// yet are merged for this call only, for background readers of the whole history (the game's replay, the share
        /// file), so the cache holds only what the window reads and is dropped with it.</summary>
        public List<UsageRow> Rows(string start, string end, bool keep = true)
        {
            var result = new List<UsageRow>();
            lock (_lock)
            {
                foreach (var day in _days)
                {
                    if (!InRange(day.Key, start, end)) continue;
                    List<UsageRow> rows;
                    if (!_merged.TryGetValue(day.Key, out rows))
                    {
                        var merged = new Dictionary<RowKey, double>();
                        foreach (var kv in day.Value)
                        {
                            var k = new RowKey(kv.Key.Hour, kv.Key.Exe, "", kv.Key.Cat);
                            double cur;
                            merged.TryGetValue(k, out cur);
                            merged[k] = cur + kv.Value;
                        }
                        rows = new List<UsageRow>(merged.Count);
                        foreach (var kv in merged)
                            rows.Add(new UsageRow { Day = day.Key, Hour = kv.Key.Hour, Exe = kv.Key.Exe, Cat = kv.Key.Cat.Length > 0 ? kv.Key.Cat : null, Seconds = kv.Value });
                        if (keep) _merged[day.Key] = rows;
                    }
                    // copies: callers may change what they get back
                    foreach (UsageRow r in rows) result.Add(new UsageRow { Day = r.Day, Hour = r.Hour, Exe = r.Exe, Cat = r.Cat, Seconds = r.Seconds });
                }
            }
            return result;
        }

        /// <summary>A number of seconds as the usage and stats files hold it: three decimals.</summary>
        public static double AsStored(double seconds) { return double.Parse(seconds.ToString("0.###", Fmt.Inv), Fmt.Inv); }

        /// <summary>The same in whole milliseconds, whose sums don't depend on the order they are added in.</summary>
        public static long StoredMs(double seconds) { return (long)Math.Round(AsStored(seconds) * 1000); }

        /// <summary>As <see cref="Rows"/>, but each stored value is taken as its file holds it before the titles are added up, so
        /// a day gives the same numbers before and after a restart. For the phone's copy (CorePhoneFeed.cs), which reads the
        /// whole history in the background: it asks for a month at most, only copies inside the lock (the tracker and the
        /// window wait for it) and leaves nothing in the cache.</summary>
        public List<UsageRow> StoredRows(string start, string end)
        {
            var copy = new List<KeyValuePair<string, KeyValuePair<RowKey, double>[]>>();
            lock (_lock)
            {
                foreach (var day in _days)
                {
                    if (!InRange(day.Key, start, end)) continue;
                    var rows = new KeyValuePair<RowKey, double>[day.Value.Count];
                    ((ICollection<KeyValuePair<RowKey, double>>)day.Value).CopyTo(rows, 0);
                    copy.Add(new KeyValuePair<string, KeyValuePair<RowKey, double>[]>(day.Key, rows));
                }
            }
            var result = new List<UsageRow>();
            foreach (var day in copy)
            {
                var sums = new Dictionary<RowKey, long>();
                foreach (var kv in day.Value)
                {
                    long ms = StoredMs(kv.Value), cur;
                    if (ms <= 0) continue;   // the file would say 0, and loading drops that line
                    var k = new RowKey(kv.Key.Hour, kv.Key.Exe, "", kv.Key.Cat);
                    sums.TryGetValue(k, out cur);
                    sums[k] = cur + ms;
                }
                foreach (var kv in sums)
                    result.Add(new UsageRow { Day = day.Key, Hour = kv.Key.Hour, Exe = kv.Key.Exe, Cat = kv.Key.Cat.Length > 0 ? kv.Key.Cat : null, Seconds = kv.Value / 1000.0 });
            }
            return result;
        }

        public List<TitleTotal> Titles(string exe, string start, string end, int limit)
        {
            var sums = new Dictionary<string, double>();
            // a day's titles of this app, days in order (months whose titles are only in their file are read there: StoreTitles.cs)
            foreach (List<KeyValuePair<string, double>> found in PerTitledDay(start, end, new LineFilter { Exe = exe }, (day, rows) =>
            {
                List<KeyValuePair<string, double>> l = null;
                foreach (var kv in rows)
                {
                    if (kv.Key.Exe != exe || kv.Key.Title.Length == 0) continue;
                    if (l == null) l = new List<KeyValuePair<string, double>>();
                    l.Add(new KeyValuePair<string, double>(kv.Key.Title, kv.Value));
                }
                return l;
            }))
            {
                if (found == null) continue;
                foreach (var kv in found)
                {
                    double cur;
                    sums.TryGetValue(kv.Key, out cur);
                    sums[kv.Key] = cur + kv.Value;
                }
            }
            var list = new List<TitleTotal>();
            foreach (var kv in sums) list.Add(new TitleTotal { Title = kv.Key, Seconds = kv.Value });
            list.Sort((a, b) => b.Seconds.CompareTo(a.Seconds));
            if (list.Count > limit) list.RemoveRange(limit, list.Count - limit);
            return list;
        }

        /// <summary>Drops the window titles of every day before a day (yyyy-MM-dd): a day's rows fold into one per hour,
        /// app and rule category, so its time stays. Returns the days changed; their months are rewritten by the next save.</summary>
        public int ForgetTitles(string beforeDay)
        {
            int changed = 0;
            string first = null;
            lock (_lock)
            {
                if (_readOnly) return 0;
                // Months whose titles are only in their file. One that goes whole needs no reading: memory already is
                // what the file should become. One that goes in part gets its titles back first, for the days that stay.
                string beforeMonth = beforeDay.Length >= 7 ? beforeDay.Substring(0, 7) : beforeDay;
                foreach (string m in new List<string>(_titlesOnDisk.Keys))
                {
                    int c = string.CompareOrdinal(m, beforeMonth);
                    if (c == 0 && string.CompareOrdinal(m + "-01", beforeDay) < 0) Warm(m);
                    if (c >= 0) continue;
                    changed += _titlesOnDisk[m];
                    _titlesOnDisk.Remove(m);
                    _dirtyMonths.Add(m);
                    if (first == null || string.CompareOrdinal(m, 0, first, 0, 7) < 0) first = m + "-01";
                }
                foreach (var day in _days)
                {
                    if (string.CompareOrdinal(day.Key, beforeDay) >= 0) break;
                    bool any = false;
                    foreach (RowKey k in day.Value.Keys) if (k.Title.Length > 0) { any = true; break; }
                    if (!any) continue;
                    var folded = new Dictionary<RowKey, double>();
                    foreach (var kv in day.Value)
                    {
                        var k = new RowKey(kv.Key.Hour, kv.Key.Exe, "", kv.Key.Cat);
                        double cur;
                        folded.TryGetValue(k, out cur);
                        folded[k] = cur + kv.Value;
                    }
                    day.Value.Clear();
                    foreach (var kv in folded) day.Value[kv.Key] = kv.Value;
                    _merged.Remove(day.Key);
                    _dirtyMonths.Add(day.Key.Substring(0, 7));
                    if (first == null || string.CompareOrdinal(day.Key, first) < 0) first = day.Key;
                    changed++;
                }
                if (first != null) BumpFrom(first);   // past days changed (the totals are the same, but that is the rule)
            }
            return changed;
        }

        /// <summary>Per-day totals for one app, newest day first.</summary>
        public List<DayTotal> AppDays(string exe, string start, string end)
        {
            var list = new List<DayTotal>();
            lock (_lock)
            {
                foreach (var day in _days)
                {
                    if (!InRange(day.Key, start, end)) continue;
                    double sum = 0; bool any = false;
                    foreach (var kv in day.Value) if (kv.Key.Exe == exe) { sum += kv.Value; any = true; }
                    if (any) list.Add(new DayTotal { Day = day.Key, Seconds = sum });
                }
            }
            list.Reverse();
            return list;
        }

        public string FirstDay()
        {
            lock (_lock) { foreach (string k in _days.Keys) return k; }
            return null;
        }

        static List<RowKey> KeysFor(Dictionary<RowKey, double> d, string exe)
        {
            var keys = new List<RowKey>();
            foreach (var k in d.Keys) if (k.Exe == exe) keys.Add(k);
            return keys;
        }

        /// <summary>Make the app's total for the day exactly `seconds` (0 or less deletes it).</summary>
        public void SetDayTotal(string exe, string day, double seconds, UndoRecord rec = null)
        {
            lock (_lock)
            {
                Dictionary<RowKey, double> d;
                double cur = 0;
                WarmDay(day);
                _merged.Remove(day);
                _epoch++;
                if (_days.TryGetValue(day, out d))
                    foreach (var kv in d) if (kv.Key.Exe == exe) cur += kv.Value;

                if (seconds <= 0)
                {
                    if (d != null)
                    {
                        foreach (var k in KeysFor(d, exe)) { if (rec != null) rec.Usage(day, k, d[k]); d.Remove(k); }
                        if (d.Count == 0) _days.Remove(day);
                    }
                }
                else if (seconds < cur)
                {
                    double f = seconds / cur;
                    foreach (var k in KeysFor(d, exe)) { if (rec != null) rec.Usage(day, k, d[k] * (1 - f)); d[k] = d[k] * f; }
                }
                else if (seconds > cur)
                {
                    AddLocked(day, 12, exe, "", "", seconds - cur, false);
                    if (rec != null) rec.Usage(day, new RowKey(12, exe, "", ""), -(seconds - cur));
                }
                EnsureApp(exe);
                _dirtyMonths.Add(day.Substring(0, 7));
                _dirtyApps = true;
            }
        }

        /// <summary>Delete an app's usage for one day, or for all days when day is null.</summary>
        public void DeleteUsage(string exe, string day, UndoRecord rec = null)
        {
            lock (_lock)
            {
                var emptied = new List<string>();
                // the titles of every month this reaches come back first (all of the app's months when day is null)
                WarmWhere((d, rows) =>
                {
                    if (day != null && d != day) return false;
                    foreach (RowKey k in rows.Keys) if (k.Exe == exe) return true;
                    return false;
                });
                _epoch++;
                foreach (var kv in _days)
                {
                    if (day != null && kv.Key != day) continue;
                    var keys = KeysFor(kv.Value, exe);
                    if (keys.Count == 0) continue;
                    foreach (var k in keys) { if (rec != null) rec.Usage(kv.Key, k, kv.Value[k]); kv.Value.Remove(k); }
                    _merged.Remove(kv.Key);
                    _dirtyMonths.Add(kv.Key.Substring(0, 7));
                    if (kv.Value.Count == 0) emptied.Add(kv.Key);
                }
                foreach (string d in emptied) _days.Remove(d);

                foreach (var kv in _segments)
                {
                    if (day != null && kv.Key != day) continue;
                    if (rec != null) foreach (Segment g in kv.Value) if (g.Exe == exe) rec.Piece(kv.Key, g);
                    if (kv.Value.RemoveAll(g => g.Exe == exe) > 0) _dirtySegMonths.Add(kv.Key.Substring(0, 7));
                }
                string mark = Sep + exe + Sep, tail = Sep + exe;
                foreach (var kv in _stats)
                {
                    if (day != null && kv.Key != day) continue;
                    var gone = new List<string>();
                    foreach (string k in kv.Value.Keys) if (k.Contains(mark) || k.EndsWith(tail, StringComparison.Ordinal)) gone.Add(k);
                    foreach (string k in gone) { if (rec != null) rec.StatAmount(kv.Key, k, kv.Value[k]); kv.Value.Remove(k); }
                    if (gone.Count > 0) _dirtyStatMonths.Add(kv.Key.Substring(0, 7));
                }
            }
        }

        public void ClearUsage()
        {
            lock (_lock)
            {
                foreach (string day in _days.Keys) _dirtyMonths.Add(day.Substring(0, 7));
                foreach (string day in _segments.Keys) _dirtySegMonths.Add(day.Substring(0, 7));
                foreach (string day in _stats.Keys) _dirtyStatMonths.Add(day.Substring(0, 7));
                _days.Clear();
                _merged.Clear();
                _titlesOnDisk.Clear();   // nothing left to keep: the files go
                _epoch++;
                _segments.Clear();
                _stats.Clear();
                _focus.Clear(); _dirtyFocus = true;
                _milestones.Clear(); _dirtyMilestones = true;
            }
        }

        /// <summary>(day, exe) totals, oldest day first, biggest app first.</summary>
        public List<UsageRow> ExportRows()
        {
            var rows = Rows(null, null);
            var merged = new Dictionary<string, UsageRow>();
            foreach (var r in rows)
            {
                string key = r.Day + "\t" + r.Exe;
                UsageRow m;
                if (!merged.TryGetValue(key, out m)) { m = new UsageRow { Day = r.Day, Exe = r.Exe }; merged[key] = m; }
                m.Seconds += r.Seconds;
            }
            var list = new List<UsageRow>(merged.Values);
            list.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(a.Day, b.Day);
                return c != 0 ? c : b.Seconds.CompareTo(a.Seconds);
            });
            return list;
        }
    }
}
