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
    public sealed class UsageStore
    {
        public static readonly string[] DefaultIgnored = { "lockapp.exe", "logonui.exe" };

        readonly object _lock = new object();
        readonly object _saveLock = new object();
        readonly string _dir;
        readonly SortedDictionary<string, Dictionary<RowKey, double>> _days =
            new SortedDictionary<string, Dictionary<RowKey, double>>(StringComparer.Ordinal);
        readonly Dictionary<string, AppInfo> _apps = new Dictionary<string, AppInfo>(StringComparer.Ordinal);
        // Rows() per day with titles merged away, kept until that day changes. Past days never change while tracking,
        // so "All time" doesn't re-merge years of title rows on every 2-second refresh.
        readonly Dictionary<string, List<UsageRow>> _merged = new Dictionary<string, List<UsageRow>>(StringComparer.Ordinal);
        readonly HashSet<string> _dirtyMonths = new HashSet<string>();
        readonly SortedDictionary<string, List<Segment>> _segments = new SortedDictionary<string, List<Segment>>(StringComparer.Ordinal);
        readonly HashSet<string> _dirtySegMonths = new HashSet<string>();
        readonly Dictionary<string, double> _limits = new Dictionary<string, double>(StringComparer.Ordinal);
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

        // every key Load reads: anything else in settings.ini is kept as it is (it may come from a newer build)
        static readonly HashSet<string> KnownSettings = new HashSet<string>(StringComparer.Ordinal)
        {
            "data_version", "idle_minutes", "track_titles", "recap_week", "last_backup", "backup_copy", "day_start_hour",
            "media_active", "track_sites", "track_docs", "input_stats", "summary_hour", "last_summary", "milestones_seeded",
            "year_review_shown", "ui_scale", "night_start", "night_end", "chart_folded", "window", "view", "progress_size",
            "game_level", "celebrate", "game_color", "game_confetti", "game_frame", "game_title"
        };

        public string Dir { get { return _dir; } }
        static DateTime _ignoredDay;

        public UsageStore(string dir)
        {
            _dir = dir;
            Directory.CreateDirectory(dir);
            Load();
        }

        // ---------------------------------------------------------------- loading
        void Reset()
        {
            _days.Clear(); _merged.Clear(); _apps.Clear(); _segments.Clear(); _limits.Clear();
            _dirtyMonths.Clear(); _dirtySegMonths.Clear();
            _dirtyApps = _dirtySettings = _dirtyLimits = false;
            _settings = new Settings();
            _stats.Clear(); _dirtyStatMonths.Clear(); _rules = new List<TitleRule>(); _milestones.Clear(); _focus.Clear();
            _dirtyRules = _dirtyMilestones = _dirtyFocus = false;
            _epoch++; _writeDay = null;
            _extraSettings.Clear(); _readOnly = false;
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

        void Load()
        {
            Reset();
            foreach (string tmp in Directory.GetFiles(_dir, "*.tmp"))
            {
                try { File.Delete(tmp); } catch { }
            }

            string sp = Path.Combine(_dir, "settings.ini");
            if (File.Exists(sp))
            {
                foreach (string line in File.ReadAllLines(sp, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    int n;
                    if (k == "idle_minutes" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= 0 && n <= 240)
                        _settings.IdleMinutes = n;
                    else if (k == "track_titles")
                        _settings.TrackTitles = v == "1";
                    else if (k == "recap_week" && Fmt.TryParseDay(v, out _ignoredDay))
                        _settings.RecapWeek = v;
                    else if (k == "last_backup" && Fmt.TryParseDay(v, out _ignoredDay))
                        _settings.LastBackup = v;
                    else if (k == "backup_copy" && v.Length < 400) _settings.BackupCopy = v;
                    else if (k == "day_start_hour" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= 0 && n <= 6)
                        _settings.DayStartHour = n;
                    else if (k == "media_active") _settings.MediaActive = v == "1";
                    else if (k == "track_sites") _settings.TrackSites = v == "1";
                    else if (k == "track_docs") _settings.TrackDocs = v == "1";
                    else if (k == "input_stats") _settings.InputStats = v == "1";
                    else if (k == "summary_hour" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= -1 && n <= 23)
                        _settings.SummaryHour = n;
                    else if (k == "last_summary" && Fmt.TryParseDay(v, out _ignoredDay)) _settings.LastSummaryDay = v;
                    else if (k == "milestones_seeded") _settings.MilestonesSeeded = v == "1";
                    else if (k == "year_review_shown" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n)) _settings.YearReviewShown = n;
                    else if (k == "ui_scale" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= 50 && n <= 300) _settings.UiScale = n;
                    else if (k == "night_start" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= -1 && n <= 23) _settings.NightStart = n;
                    else if (k == "night_end" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= 0 && n <= 23) _settings.NightEnd = n;
                    else if (k == "chart_folded") _settings.ChartFolded = v == "1";
                    else if (k == "window" && v.Length < 80) _settings.WindowPlacement = v;
                    else if (k == "view" && v.Length < 40) _settings.LastView = v;
                    else if (k == "progress_size" && v.Length < 24) _settings.ProgressSize = v;
                    else if (k == "game_level" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= 0) _settings.GameLevel = n;
                    else if (k == "celebrate") _settings.Celebrate = v == "1";
                    else if (k == "game_color" && IsLookKey(v)) _settings.GameColor = v;
                    else if (k == "game_confetti" && IsLookKey(v)) _settings.GameConfetti = v;
                    else if (k == "game_frame" && IsLookKey(v)) _settings.GameFrame = v;
                    else if (k == "game_title" && IsLookKey(v)) _settings.GameTitle = v;
                    else if (k == "data_version") { if (int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n > DataVersion) _readOnly = true; }
                    else if (!KnownSettings.Contains(k) && _extraSettings.Count < 500) _extraSettings.Add(Clean(k) + "=" + Clean(v));
                }
            }

            string ap = Path.Combine(_dir, "apps.tsv");
            if (File.Exists(ap))
            {
                foreach (string line in File.ReadAllLines(ap, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 5 || p[0].Length == 0) continue;
                    _apps[p[0]] = new AppInfo
                    {
                        Exe = p[0],
                        Path = p[1].Length > 0 ? p[1] : null,
                        Name = p[2].Length > 0 ? p[2] : null,
                        CustomName = p[3].Length > 0 ? p[3] : null,
                        Ignored = p[4] == "1",
                        Category = p.Length > 5 && p[5].Length > 0 ? p[5] : null
                    };
                }
            }
            foreach (string exe in DefaultIgnored)
            {
                if (!_apps.ContainsKey(exe)) { _apps[exe] = new AppInfo { Exe = exe, Ignored = true }; _dirtyApps = true; }
            }

            string lp = Path.Combine(_dir, "limits.tsv");
            if (File.Exists(lp))
            {
                foreach (string line in File.ReadAllLines(lp, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    double secs;
                    if (p.Length < 2 || p[0].Length == 0) continue;
                    if (double.TryParse(p[1], NumberStyles.Float, Fmt.Inv, out secs) && secs > 0 && secs <= 86400) _limits[p[0]] = secs;
                }
            }

            foreach (string file in Directory.GetFiles(_dir, "sessions-*.tsv"))
            {
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    DateTime d; double a, b;
                    if (p.Length < 4 || p[0].Length != 10 || !Fmt.TryParseDay(p[0], out d)) continue;
                    if (!double.TryParse(p[1], NumberStyles.Float, Fmt.Inv, out a) || !double.TryParse(p[2], NumberStyles.Float, Fmt.Inv, out b)) continue;
                    if (a < 0 || b <= a || b > 31 * 3600 || p[3].Length == 0) continue;
                    List<Segment> list;
                    if (!_segments.TryGetValue(p[0], out list)) { list = new List<Segment>(); _segments[p[0]] = list; }
                    list.Add(new Segment { Exe = p[3], Start = a, End = b, Cat = p.Length > 4 && p[4].Length > 0 ? p[4] : null });
                }
            }
            foreach (var l in _segments.Values) l.Sort((x, y) => x.Start.CompareTo(y.Start));

            foreach (string file in Directory.GetFiles(_dir, "usage-*.tsv"))
            {
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 5) continue;
                    DateTime d; int hour; double secs;
                    if (!Fmt.TryParseDay(p[0], out d) || p[0].Length != 10) continue;
                    if (!int.TryParse(p[1], NumberStyles.Integer, Fmt.Inv, out hour) || hour < 0 || hour > 23) continue;
                    if (!double.TryParse(p[4], NumberStyles.Float, Fmt.Inv, out secs)
                        || double.IsNaN(secs) || double.IsInfinity(secs) || secs <= 0 || secs > 86400) continue;
                    AddLocked(p[0], hour, p[2], p[3], p.Length > 5 ? p[5] : "", secs, false);
                }
            }

            foreach (string file in Directory.GetFiles(_dir, "stats-*.tsv"))
            {
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    DateTime d; double v;
                    if (p.Length < 3 || p[0].Length != 10 || !Fmt.TryParseDay(p[0], out d) || p[1].Length == 0) continue;
                    if (!double.TryParse(p[2], NumberStyles.Float, Fmt.Inv, out v) || double.IsNaN(v) || double.IsInfinity(v) || v <= 0 || v > 1e9) continue;
                    AddStatLocked(p[0], p[1], v, false);
                }
            }

            string rp = Path.Combine(_dir, "rules.tsv");
            if (File.Exists(rp))
                foreach (string line in File.ReadAllLines(rp, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length >= 3 && p[0].Length > 0 && p[2].Length > 0) _rules.Add(new TitleRule { Contains = p[0], Exe = p[1], Category = p[2] });
                }

            string mp = Path.Combine(_dir, "milestones.tsv");
            if (File.Exists(mp))
                foreach (string line in File.ReadAllLines(mp, Encoding.UTF8)) if (line.Trim().Length > 0) _milestones.Add(line.Trim());

            string fp = Path.Combine(_dir, "focus.tsv");
            if (File.Exists(fp))
                foreach (string line in File.ReadAllLines(fp, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    DateTime st; int mins; double f, dd;
                    if (p.Length < 5 || !DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss", Fmt.Inv, DateTimeStyles.None, out st)) continue;
                    if (!int.TryParse(p[1], NumberStyles.Integer, Fmt.Inv, out mins) || !double.TryParse(p[2], NumberStyles.Float, Fmt.Inv, out f)
                        || !double.TryParse(p[3], NumberStyles.Float, Fmt.Inv, out dd)) continue;
                    _focus.Add(new FocusRecord { Start = st, Minutes = mins, Focused = f, Distracted = dd, Completed = p[4] == "1" });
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
            lock (_lock)
            {
                foreach (var day in _days)
                {
                    var merged = new Dictionary<string, double>(StringComparer.Ordinal);
                    foreach (var kv in day.Value)
                    {
                        if (kv.Key.Title.Length == 0 || kv.Key.Title.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string k = kv.Key.Exe + Sep + kv.Key.Title;
                        double cur;
                        merged.TryGetValue(k, out cur);
                        merged[k] = cur + kv.Value;
                    }
                    foreach (var kv in merged)
                    {
                        string[] p = kv.Key.Split(Sep);
                        hits.Add(new SearchHit { Day = day.Key, Kind = "Title", AppName = p[0], Text = p[1], Seconds = kv.Value });
                    }
                }
            }
            hits.Sort((a, b) => string.CompareOrdinal(b.Day, a.Day));
            if (hits.Count > limit) hits.RemoveRange(limit, hits.Count - limit);
            return hits;
        }

        // ---------------------------------------------------------------- categories and limits
        public void SetCategory(string exe, string category)
        {
            lock (_lock) { EnsureApp(exe).Category = string.IsNullOrEmpty(category) ? null : category; _dirtyApps = true; _epoch++; }
        }

        public Dictionary<string, double> GetLimits()
        {
            lock (_lock) { return new Dictionary<string, double>(_limits, StringComparer.Ordinal); }
        }

        /// <summary>Daily limit for an app (exe) or a category ("cat:Name"). 0 or less removes it.</summary>
        public void SetLimit(string key, double seconds)
        {
            lock (_lock)
            {
                if (seconds <= 0) _limits.Remove(key); else _limits[key] = seconds;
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
                if (path != null && path != a.Path) { a.Path = path; _dirtyApps = true; _epoch++; }
                if (string.IsNullOrEmpty(a.Name) && !string.IsNullOrEmpty(name)) { a.Name = name; _dirtyApps = true; }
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

        /// <summary>(day, hour, exe) totals with titles summed together.</summary>
        public List<UsageRow> Rows(string start, string end)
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
                        _merged[day.Key] = rows;
                    }
                    // copies: callers may change what they get back
                    foreach (UsageRow r in rows) result.Add(new UsageRow { Day = r.Day, Hour = r.Hour, Exe = r.Exe, Cat = r.Cat, Seconds = r.Seconds });
                }
            }
            return result;
        }

        public List<TitleTotal> Titles(string exe, string start, string end, int limit)
        {
            var sums = new Dictionary<string, double>();
            lock (_lock)
            {
                foreach (var day in _days)
                {
                    if (!InRange(day.Key, start, end)) continue;
                    foreach (var kv in day.Value)
                    {
                        if (kv.Key.Exe != exe || kv.Key.Title.Length == 0) continue;
                        double cur;
                        sums.TryGetValue(kv.Key.Title, out cur);
                        sums[kv.Key.Title] = cur + kv.Value;
                    }
                }
            }
            var list = new List<TitleTotal>();
            foreach (var kv in sums) list.Add(new TitleTotal { Title = kv.Key, Seconds = kv.Value });
            list.Sort((a, b) => b.Seconds.CompareTo(a.Seconds));
            if (list.Count > limit) list.RemoveRange(limit, list.Count - limit);
            return list;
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
        public void SetDayTotal(string exe, string day, double seconds)
        {
            lock (_lock)
            {
                Dictionary<RowKey, double> d;
                double cur = 0;
                _merged.Remove(day);
                _epoch++;
                if (_days.TryGetValue(day, out d))
                    foreach (var kv in d) if (kv.Key.Exe == exe) cur += kv.Value;

                if (seconds <= 0)
                {
                    if (d != null)
                    {
                        foreach (var k in KeysFor(d, exe)) d.Remove(k);
                        if (d.Count == 0) _days.Remove(day);
                    }
                }
                else if (seconds < cur)
                {
                    double f = seconds / cur;
                    foreach (var k in KeysFor(d, exe)) d[k] = d[k] * f;
                }
                else if (seconds > cur)
                {
                    AddLocked(day, 12, exe, "", "", seconds - cur, false);
                }
                EnsureApp(exe);
                _dirtyMonths.Add(day.Substring(0, 7));
                _dirtyApps = true;
            }
        }

        /// <summary>Delete an app's usage for one day, or for all days when day is null.</summary>
        public void DeleteUsage(string exe, string day)
        {
            lock (_lock)
            {
                var emptied = new List<string>();
                _epoch++;
                foreach (var kv in _days)
                {
                    if (day != null && kv.Key != day) continue;
                    var keys = KeysFor(kv.Value, exe);
                    if (keys.Count == 0) continue;
                    foreach (var k in keys) kv.Value.Remove(k);
                    _merged.Remove(kv.Key);
                    _dirtyMonths.Add(kv.Key.Substring(0, 7));
                    if (kv.Value.Count == 0) emptied.Add(kv.Key);
                }
                foreach (string d in emptied) _days.Remove(d);

                foreach (var kv in _segments)
                {
                    if (day != null && kv.Key != day) continue;
                    if (kv.Value.RemoveAll(g => g.Exe == exe) > 0) _dirtySegMonths.Add(kv.Key.Substring(0, 7));
                }
                string mark = Sep + exe + Sep, tail = Sep + exe;
                foreach (var kv in _stats)
                {
                    if (day != null && kv.Key != day) continue;
                    var gone = new List<string>();
                    foreach (string k in kv.Value.Keys) if (k.Contains(mark) || k.EndsWith(tail, StringComparison.Ordinal)) gone.Add(k);
                    foreach (string k in gone) kv.Value.Remove(k);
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

        // ---------------------------------------------------------------- saving
        sealed class Job { public string Kind, Month, Path, Content; }

        static string Clean(string s)
        {
            if (s == null) return "";
            return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        public void Save()
        {
            lock (_lock) { if (_readOnly) return; }   // newer data: never rewrite it
            lock (_saveLock)
            {
                var jobs = new List<Job>();
                lock (_lock)
                {
                    foreach (string month in _dirtyMonths)
                    {
                        var sb = new StringBuilder();
                        foreach (var day in _days)
                        {
                            if (!day.Key.StartsWith(month, StringComparison.Ordinal)) continue;
                            foreach (var kv in day.Value)
                            {
                                sb.Append(day.Key).Append('\t').Append(kv.Key.Hour.ToString(Fmt.Inv)).Append('\t')
                                  .Append(Clean(kv.Key.Exe)).Append('\t').Append(Clean(kv.Key.Title)).Append('\t')
                                  .Append(kv.Value.ToString("0.###", Fmt.Inv));
                                if (kv.Key.Cat.Length > 0) sb.Append('\t').Append(Clean(kv.Key.Cat));
                                sb.Append('\n');
                            }
                        }
                        jobs.Add(new Job
                        {
                            Kind = "month", Month = month,
                            Path = Path.Combine(_dir, "usage-" + month + ".tsv"),
                            Content = sb.Length == 0 ? null : sb.ToString()
                        });
                    }
                    foreach (string month in _dirtySegMonths)
                    {
                        var sb = new StringBuilder();
                        foreach (var day in _segments)
                        {
                            if (!day.Key.StartsWith(month, StringComparison.Ordinal)) continue;
                            foreach (Segment g in day.Value)
                                sb.Append(day.Key).Append('\t').Append(g.Start.ToString("0.#", Fmt.Inv)).Append('\t')
                                  .Append(g.End.ToString("0.#", Fmt.Inv)).Append('\t').Append(Clean(g.Exe))
                                  .Append(g.Cat != null ? "\t" + Clean(g.Cat) : "").Append('\n');
                        }
                        jobs.Add(new Job
                        {
                            Kind = "sessions", Month = month,
                            Path = Path.Combine(_dir, "sessions-" + month + ".tsv"),
                            Content = sb.Length == 0 ? null : sb.ToString()
                        });
                    }
                    foreach (string month in _dirtyStatMonths)
                    {
                        var sb = new StringBuilder();
                        foreach (var day in _stats)
                        {
                            if (!day.Key.StartsWith(month, StringComparison.Ordinal)) continue;
                            foreach (var kv in day.Value)
                                sb.Append(day.Key).Append('\t').Append(Clean(kv.Key)).Append('\t').Append(kv.Value.ToString("0.###", Fmt.Inv)).Append('\n');
                        }
                        jobs.Add(new Job { Kind = "stats", Month = month, Path = Path.Combine(_dir, "stats-" + month + ".tsv"), Content = sb.Length == 0 ? null : sb.ToString() });
                    }
                    if (_dirtyRules)
                    {
                        var sb = new StringBuilder();
                        foreach (TitleRule r in _rules) sb.Append(Clean(r.Contains)).Append('\t').Append(Clean(r.Exe)).Append('\t').Append(Clean(r.Category)).Append('\n');
                        jobs.Add(new Job { Kind = "rules", Path = Path.Combine(_dir, "rules.tsv"), Content = sb.ToString() });
                    }
                    if (_dirtyMilestones)
                    {
                        var sb = new StringBuilder();
                        foreach (string m in _milestones) sb.Append(Clean(m)).Append('\n');
                        jobs.Add(new Job { Kind = "milestones", Path = Path.Combine(_dir, "milestones.tsv"), Content = sb.ToString() });
                    }
                    if (_dirtyFocus)
                    {
                        var sb = new StringBuilder();
                        foreach (FocusRecord f in _focus)
                            sb.Append(f.Start.ToString("yyyy-MM-dd HH:mm:ss", Fmt.Inv)).Append('\t').Append(f.Minutes.ToString(Fmt.Inv)).Append('\t')
                              .Append(f.Focused.ToString("0", Fmt.Inv)).Append('\t').Append(f.Distracted.ToString("0", Fmt.Inv)).Append('\t')
                              .Append(f.Completed ? "1" : "0").Append('\n');
                        jobs.Add(new Job { Kind = "focus", Path = Path.Combine(_dir, "focus.tsv"), Content = sb.ToString() });
                    }
                    if (_dirtyLimits)
                    {
                        var sb = new StringBuilder();
                        foreach (var kv in _limits) sb.Append(Clean(kv.Key)).Append('\t').Append(kv.Value.ToString("0", Fmt.Inv)).Append('\n');
                        jobs.Add(new Job { Kind = "limits", Path = Path.Combine(_dir, "limits.tsv"), Content = sb.ToString() });
                    }
                    if (_dirtyApps)
                    {
                        var sb = new StringBuilder();
                        foreach (var a in _apps.Values)
                            sb.Append(Clean(a.Exe)).Append('\t').Append(Clean(a.Path)).Append('\t').Append(Clean(a.Name)).Append('\t')
                              .Append(Clean(a.CustomName)).Append('\t').Append(a.Ignored ? "1" : "0").Append('\t')
                              .Append(Clean(a.Category)).Append('\n');
                        jobs.Add(new Job { Kind = "apps", Path = Path.Combine(_dir, "apps.tsv"), Content = sb.ToString() });
                    }
                    if (_dirtySettings)
                    {
                        jobs.Add(new Job
                        {
                            Kind = "settings", Path = Path.Combine(_dir, "settings.ini"),
                            Content = SettingsText(_settings, _extraSettings)
                        });
                    }
                    _dirtyMonths.Clear();
                    _dirtySegMonths.Clear();
                    _dirtyStatMonths.Clear();
                    _dirtyRules = _dirtyMilestones = _dirtyFocus = false;
                    _dirtyApps = false;
                    _dirtySettings = false;
                    _dirtyLimits = false;
                }

                foreach (var job in jobs)
                {
                    try
                    {
                        if (job.Content == null) { if (File.Exists(job.Path)) File.Delete(job.Path); }
                        else WriteAtomic(job.Path, job.Content);
                    }
                    catch (Exception ex)
                    {
                        Log.Error("save failed: " + job.Path, ex);
                        lock (_lock)
                        {
                            if (job.Kind == "month") _dirtyMonths.Add(job.Month);
                            else if (job.Kind == "sessions") _dirtySegMonths.Add(job.Month);
                            else if (job.Kind == "stats") _dirtyStatMonths.Add(job.Month);
                            else if (job.Kind == "rules") _dirtyRules = true;
                            else if (job.Kind == "milestones") _dirtyMilestones = true;
                            else if (job.Kind == "focus") _dirtyFocus = true;
                            else if (job.Kind == "limits") _dirtyLimits = true;
                            else if (job.Kind == "apps") _dirtyApps = true;
                            else _dirtySettings = true;
                        }
                    }
                }
            }
        }

        // ---------------------------------------------------------------- backups
        public const int KeepBackups = 14;
        public string BackupRoot { get { return Path.Combine(_dir, "backups"); } }

        static bool IsDataFile(string name)
        {
            name = name.ToLowerInvariant();
            return (name.EndsWith(".tsv") || name.EndsWith(".ini")) && !name.EndsWith(".tmp");
        }

        /// <summary>Copy all data files into backups/name (replacing an older copy with that name).</summary>
        public void CreateBackup(string name)
        {
            lock (_lock) { if (_readOnly) throw new UserException(ReadOnlyText); }
            Save();
            lock (_saveLock)
            {
                string dest = Path.Combine(BackupRoot, name);
                string tmp = dest + ".partial";
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                Directory.CreateDirectory(tmp);
                foreach (string f in Directory.GetFiles(_dir))
                    if (IsDataFile(Path.GetFileName(f))) File.Copy(f, Path.Combine(tmp, Path.GetFileName(f)), true);
                if (Directory.Exists(dest)) Directory.Delete(dest, true);
                Directory.Move(tmp, dest);
            }
        }

        /// <summary>Daily automatic backup; keeps the newest KeepBackups. True if one was made.</summary>
        public bool AutoBackup(DateTime today)
        {
            string day = Fmt.Iso(today);
            lock (_lock) { if (_settings.LastBackup == day || _readOnly) return false; }
            CreateBackup(day);
            lock (_lock) { _settings.LastBackup = day; _dirtySettings = true; }
            Save();
            var dated = ListBackups();
            for (int i = KeepBackups; i < dated.Count; i++)
            {
                try { Directory.Delete(Path.Combine(BackupRoot, dated[i]), true); } catch (Exception ex) { Log.Error("prune backup failed", ex); }
            }
            CopyBackupOut(day);
            return true;
        }

        // ---------------------------------------------------------------- the extra copy (Settings.BackupCopy)
        /// <summary>The subfolder made inside the folder you pick. Only this subfolder is ever written to or pruned.</summary>
        public const string CopyFolderName = "Time Tracker backups";
        string _copyError;

        /// <summary>Where the extra copies go, or null when the extra copy is off.</summary>
        public string CopyRoot
        {
            get
            {
                string folder;
                lock (_lock) folder = _settings.BackupCopy;
                return string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, CopyFolderName);
            }
        }

        /// <summary>Why the last extra copy failed (e.g. the drive was unplugged), or null.</summary>
        public string CopyError { get { lock (_lock) return _copyError; } }

        /// <summary>Copy backups/name into the extra folder and keep its newest KeepBackups. Never throws: returns the
        /// error message, or null when it worked or the extra copy is off.</summary>
        public string CopyBackupOut(string name)
        {
            string root = CopyRoot;
            if (root == null) return null;
            string err = null;
            try
            {
                string src = Path.Combine(BackupRoot, name);
                if (!Directory.Exists(src)) return null;
                // the folder you picked must still be there (an unplugged USB drive): never make it up
                if (!Directory.Exists(Path.GetDirectoryName(root))) throw new DirectoryNotFoundException("The folder " + Path.GetDirectoryName(root) + " isn't there.");
                Directory.CreateDirectory(root);
                string dest = Path.Combine(root, name), tmp = dest + ".partial";
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                Directory.CreateDirectory(tmp);
                foreach (string f in Directory.GetFiles(src))
                    if (IsDataFile(Path.GetFileName(f))) File.Copy(f, Path.Combine(tmp, Path.GetFileName(f)), true);
                if (Directory.Exists(dest)) Directory.Delete(dest, true);
                Directory.Move(tmp, dest);
                List<string> copies = ListCopies();
                for (int i = KeepBackups; i < copies.Count; i++)
                {
                    try { Directory.Delete(Path.Combine(root, copies[i]), true); } catch (Exception ex) { Log.Error("prune backup copy failed", ex); }
                }
            }
            catch (Exception ex)
            {
                Log.Error("backup copy failed", ex);
                err = ex.Message;
            }
            lock (_lock) _copyError = err;
            return err;
        }

        /// <summary>The dated copies in the extra folder, newest first (empty when it's off or missing).</summary>
        public List<string> ListCopies()
        {
            var list = new List<string>();
            string root = CopyRoot;
            try
            {
                if (root == null || !Directory.Exists(root)) return list;
                foreach (string d in Directory.GetDirectories(root))
                {
                    string n = Path.GetFileName(d);
                    DateTime ignored;
                    if (n.Length == 10 && Fmt.TryParseDay(n, out ignored)) list.Add(n);
                }
            }
            catch (Exception ex) { Log.Error("list backup copies failed", ex); }
            list.Sort(string.CompareOrdinal);
            list.Reverse();
            return list;
        }

        /// <summary>Dated backups, newest first.</summary>
        public List<string> ListBackups()
        {
            var list = new List<string>();
            if (!Directory.Exists(BackupRoot)) return list;
            foreach (string d in Directory.GetDirectories(BackupRoot))
            {
                string n = Path.GetFileName(d);
                DateTime ignored;
                if (n.Length == 10 && Fmt.TryParseDay(n, out ignored)) list.Add(n);
            }
            list.Sort(string.CompareOrdinal);
            list.Reverse();
            return list;
        }

        /// <summary>Replace all current data with a backup. The current data is first saved to backups/before-restore.</summary>
        public void RestoreBackup(string name)
        {
            string src = Path.Combine(BackupRoot, name ?? "");
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || name.Contains("..") || !Directory.Exists(src))
                throw new UserException("That backup no longer exists.");
            lock (_lock) { if (_readOnly) throw new UserException(ReadOnlyText); }
            CreateBackup("before-restore");
            lock (_saveLock)
            {
                lock (_lock)
                {
                    foreach (string f in Directory.GetFiles(_dir))
                        if (IsDataFile(Path.GetFileName(f))) File.Delete(f);
                    foreach (string f in Directory.GetFiles(src))
                        if (IsDataFile(Path.GetFileName(f))) File.Copy(f, Path.Combine(_dir, Path.GetFileName(f)), true);
                    string keepBackupDay = _settings.LastBackup;
                    Load();
                    _settings.LastBackup = keepBackupDay ?? _settings.LastBackup;
                    _dirtySettings = true;
                }
            }
            Save();
        }

        static string SettingsText(Settings s, List<string> extra)
        {
            Func<bool, string> b = v => v ? "1" : "0";
            var sb = new StringBuilder();
            sb.Append("data_version=").Append(DataVersion.ToString(Fmt.Inv)).Append('\n');
            sb.Append("idle_minutes=").Append(s.IdleMinutes.ToString(Fmt.Inv)).Append('\n');
            sb.Append("track_titles=").Append(b(s.TrackTitles)).Append('\n');
            if (s.RecapWeek != null) sb.Append("recap_week=").Append(s.RecapWeek).Append('\n');
            if (s.LastBackup != null) sb.Append("last_backup=").Append(s.LastBackup).Append('\n');
            if (!string.IsNullOrEmpty(s.BackupCopy)) sb.Append("backup_copy=").Append(Clean(s.BackupCopy)).Append('\n');
            sb.Append("day_start_hour=").Append(s.DayStartHour.ToString(Fmt.Inv)).Append('\n');
            sb.Append("media_active=").Append(b(s.MediaActive)).Append('\n');
            sb.Append("track_sites=").Append(b(s.TrackSites)).Append('\n');
            sb.Append("track_docs=").Append(b(s.TrackDocs)).Append('\n');
            sb.Append("input_stats=").Append(b(s.InputStats)).Append('\n');
            sb.Append("summary_hour=").Append(s.SummaryHour.ToString(Fmt.Inv)).Append('\n');
            if (s.LastSummaryDay != null) sb.Append("last_summary=").Append(s.LastSummaryDay).Append('\n');
            sb.Append("milestones_seeded=").Append(b(s.MilestonesSeeded)).Append('\n');
            if (s.YearReviewShown > 0) sb.Append("year_review_shown=").Append(s.YearReviewShown.ToString(Fmt.Inv)).Append('\n');
            sb.Append("ui_scale=").Append(s.UiScale.ToString(Fmt.Inv)).Append('\n');
            sb.Append("night_start=").Append(s.NightStart.ToString(Fmt.Inv)).Append('\n');
            sb.Append("night_end=").Append(s.NightEnd.ToString(Fmt.Inv)).Append('\n');
            sb.Append("chart_folded=").Append(s.ChartFolded ? "1" : "0").Append('\n');
            if (!string.IsNullOrEmpty(s.WindowPlacement)) sb.Append("window=").Append(Clean(s.WindowPlacement)).Append('\n');
            if (!string.IsNullOrEmpty(s.LastView)) sb.Append("view=").Append(Clean(s.LastView)).Append('\n');
            if (!string.IsNullOrEmpty(s.ProgressSize)) sb.Append("progress_size=").Append(Clean(s.ProgressSize)).Append('\n');
            if (s.GameLevel > 0) sb.Append("game_level=").Append(s.GameLevel.ToString(Fmt.Inv)).Append('\n');
            sb.Append("celebrate=").Append(b(s.Celebrate)).Append('\n');
            if (IsLookKey(s.GameColor) && s.GameColor.Length > 0) sb.Append("game_color=").Append(s.GameColor).Append('\n');
            if (IsLookKey(s.GameConfetti) && s.GameConfetti.Length > 0) sb.Append("game_confetti=").Append(s.GameConfetti).Append('\n');
            if (IsLookKey(s.GameFrame) && s.GameFrame.Length > 0) sb.Append("game_frame=").Append(s.GameFrame).Append('\n');
            if (IsLookKey(s.GameTitle) && s.GameTitle.Length > 0) sb.Append("game_title=").Append(s.GameTitle).Append('\n');
            foreach (string line in extra) sb.Append(line).Append('\n');   // from a newer build: kept, not understood
            return sb.ToString();
        }

        /// <summary>A level-reward key as stored in settings.ini: short, lowercase letters and digits.</summary>
        static bool IsLookKey(string v)
        {
            if (v == null || v.Length > 24) return false;
            foreach (char c in v) if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9')) return false;
            return true;
        }

        static void WriteAtomic(string path, string content)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
