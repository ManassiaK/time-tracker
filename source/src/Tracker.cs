using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace TimeTracker
{
    /// <summary>One game-controller reading.</summary>
    public sealed class PadState
    {
        public int Buttons, LeftTrigger, RightTrigger, LX, LY, RX, RY;
    }

    /// <summary>
    /// Game-controller activity detection. Windows' idle timer only sees keyboard and mouse, so playing
    /// with a controller for a few minutes would look like "away". The XInput read is injected so this
    /// is plain logic that can be tested anywhere.
    /// </summary>
    public sealed class PadMonitor
    {
        public const int TriggerMin = 30;        // ignore light trigger noise (0-255)
        public const int StickDeadzone = 7849;   // XINPUT_GAMEPAD_LEFT_THUMB_DEADZONE; ignores stick drift

        readonly Func<PadState[]> _read;
        readonly Dictionary<int, PadState> _prev = new Dictionary<int, PadState>();
        double? _lastActive;

        public PadMonitor(Func<PadState[]> read) { _read = read; }

        public static bool Engaged(PadState s)
        {
            int stick = Math.Max(Math.Max(Math.Abs(s.LX), Math.Abs(s.LY)), Math.Max(Math.Abs(s.RX), Math.Abs(s.RY)));
            return s.Buttons != 0 || s.LeftTrigger > TriggerMin || s.RightTrigger > TriggerMin || stick > StickDeadzone;
        }

        /// <summary>Seconds since a controller was last used; +Infinity if never seen in use.</summary>
        public double IdleSeconds(double now)
        {
            PadState[] states;
            try { states = _read() ?? new PadState[0]; }
            catch { states = new PadState[0]; }

            for (int i = 0; i < states.Length; i++)
            {
                PadState s = states[i];
                if (s == null) { _prev.Remove(i); continue; }   // empty slot / unplugged
                PadState prev;
                bool had = _prev.TryGetValue(i, out prev);
                if (Engaged(s) || (had && s.Buttons != prev.Buttons)) _lastActive = now;
                _prev[i] = s;
            }
            if (_lastActive == null) return double.PositiveInfinity;
            return Math.Max(0.0, now - _lastActive.Value);
        }
    }

    /// <summary>
    /// Samples the foreground window once a second and accumulates time per app.
    /// Platform independent: it only needs a sampler returning a Sample (or null).
    /// </summary>
    public sealed class Tracker
    {
        public const double MaxGap = 5.0;        // a longer gap between ticks (sleep, stall) is not counted
        public const double FlushEvery = 60.0;   // seconds between disk writes (each rewrites the month's files)
        public const double AwayFlushEvery = 600.0;   // ... while nobody is at the PC: only PC-on time is adding up
        public const int MaxTitles = 200;        // distinct titles kept per app per day; the rest fold together
        public const string OtherTitles = "(other titles)";
        public const string PrivateTitle = "(private window)";   // stored instead of the page titles of a private browser window

        struct BufKey : IEquatable<BufKey>
        {
            public string Day; public int Hour; public string Exe, Title, Cat;
            public bool Equals(BufKey o) { return Hour == o.Hour && Day == o.Day && Exe == o.Exe && Title == o.Title && Cat == o.Cat; }
            public override bool Equals(object o) { return o is BufKey && Equals((BufKey)o); }
            public override int GetHashCode()
            {
                unchecked
                {
                    int h = Hour;
                    h = h * 31 + (Day ?? "").GetHashCode();
                    h = h * 31 + (Exe ?? "").GetHashCode();
                    h = h * 31 + (Title ?? "").GetHashCode();
                    h = h * 31 + (Cat ?? "").GetHashCode();
                    return h;
                }
            }
        }

        readonly UsageStore _store;
        readonly Func<Sample> _sampler;
        readonly Func<string, string> _describe;
        readonly double _interval;
        readonly object _lock = new object();
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly ManualResetEvent _stop = new ManualResetEvent(false);
        readonly HashSet<string> _known = new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string, HashSet<string>> _titles = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        Dictionary<BufKey, double> _buf = new Dictionary<BufKey, double>();
        double? _lastT;
        string _prevExe, _prevTitle;     // what was active during the interval now ending (null exe = nothing)
        string _prevCat;
        List<string> _prevKeys = new List<string>();   // stats keys the collectors gave for the interval now ending
        List<string> _nextKeys = new List<string>();
        string _titlesDay;
        double _lastFlush;
        Thread _thread;
        string _lastTickError;

        // Read by the UI thread, written by the tracker thread.
        volatile string _state = "none";
        volatile string[] _current;
        volatile bool _paused;
        volatile bool _trackTitles;
        volatile HashSet<string> _ignored = new HashSet<string>();
        volatile int _idleLimit;
        volatile int _dayStart;
        volatile bool _trackSites, _trackDocs, _spicy;
        volatile List<TitleRule> _rules = new List<TitleRule>();

        /// <summary>What is counted besides usage and the timeline (CoreCollectors.cs). Add to it before Start.</summary>
        public readonly List<Collector> Collectors = Collector.Standard();

        /// <summary>The "day" a moment belongs to: before DayStartHour it still counts as the previous day.</summary>
        public static DateTime LogicalDay(DateTime when, int dayStartHour) { return when.AddHours(-dayStartHour).Date; }

        public Tracker(UsageStore store, Func<Sample> sampler, Func<string, string> describe, double interval)
        {
            _store = store; _sampler = sampler; _describe = describe; _interval = interval;
            Reload();
            RestorePause(DateTime.Now);
        }

        public bool Paused
        {
            get { return _paused; }
            set
            {
                _paused = value;
                if (value) _store.AddMilestone("flag|paused");   // for the "Off the Record" badge
                Interlocked.Exchange(ref _pauseEnd, 0);
                string keep = value ? UntilResumed : "";
                if (_store.GetSettings().PauseUntil != keep) _store.EditSettings(s => s.PauseUntil = keep);
            }
        }

        // ------------------------------------------------------------ pause for a while
        long _pauseEnd;   // DateTime ticks when a timed pause ends, 0 = none (or paused until you resume)
        /// <summary>Settings.PauseUntil of a pause with no end. Builds before it drop a text that isn't a time and start tracking.</summary>
        public const string UntilResumed = "resume";

        /// <summary>The choices offered wherever you can pause: minutes, -1 = until the next day starts, 0 = until you resume.</summary>
        public static readonly KeyValuePair<string, int>[] PauseChoices =
        {
            new KeyValuePair<string, int>("For 15 minutes", 15),
            new KeyValuePair<string, int>("For 1 hour", 60),
            new KeyValuePair<string, int>("Until tomorrow", -1),
            new KeyValuePair<string, int>("Until I resume", 0),
        };

        /// <summary>When a pause chosen at <paramref name="now"/> ends (see <see cref="PauseChoices"/>), or null for never.
        /// "Tomorrow" is when the next day starts (the day-start hour, 4 AM by default).</summary>
        public static DateTime? PauseEnd(int minutes, DateTime now, int dayStartHour)
        {
            if (minutes > 0) return now.AddMinutes(minutes);
            if (minutes < 0) return LogicalDay(now, dayStartHour).AddDays(1).AddHours(dayStartHour);
            return null;
        }

        /// <summary>Pause now; tracking resumes by itself at the end (kept in settings.ini, so a restart honours it).</summary>
        public void PauseFor(int minutes, DateTime now)
        {
            DateTime? end = PauseEnd(minutes, now, _dayStart);
            Paused = true;
            if (end == null) return;
            Interlocked.Exchange(ref _pauseEnd, end.Value.Ticks);
            string text = end.Value.ToString("yyyy-MM-ddTHH:mm:ss", Fmt.Inv);
            _store.EditSettings(s => s.PauseUntil = text);
        }

        /// <summary>When the current pause ends by itself, or null.</summary>
        public DateTime? PausedUntil
        {
            get { long t = Interlocked.Read(ref _pauseEnd); return _paused && t != 0 ? new DateTime(t) : (DateTime?)null; }
        }

        /// <summary>"Paused", "Paused until 3:40 PM" or "Paused until tomorrow, 4:00 AM" (for the header and the tray).</summary>
        public string PausedText(DateTime now)
        {
            DateTime? end = PausedUntil;
            if (end == null) return "Paused";
            string at = end.Value.ToString("h:mm tt", System.Globalization.CultureInfo.CurrentCulture);
            return end.Value.Date == now.Date ? "Paused until " + at : end.Value.Date == now.Date.AddDays(1) ? "Paused until tomorrow, " + at
                 : "Paused until " + end.Value.ToString("ddd", System.Globalization.CultureInfo.CurrentCulture) + " " + at;
        }

        /// <summary>A pause saved by an earlier run: one until you resume goes on, a timed one if it is still running at
        /// <paramref name="now"/>.</summary>
        void RestorePause(DateTime now)
        {
            DateTime end;
            string saved = _store.GetSettings().PauseUntil;
            if (string.IsNullOrEmpty(saved)) return;
            if (saved == UntilResumed) { _paused = true; return; }
            if (DateTime.TryParseExact(saved, "yyyy-MM-ddTHH:mm:ss", Fmt.Inv, System.Globalization.DateTimeStyles.None, out end) && end > now)
            {
                _paused = true;
                Interlocked.Exchange(ref _pauseEnd, end.Ticks);
            }
            else _store.EditSettings(s => s.PauseUntil = "");
        }

        /// <summary>active | idle | paused | ignored | none</summary>
        public string State { get { return _paused ? "paused" : _state; } }

        /// <summary>(exe, title) while active, otherwise null.</summary>
        public string[] Current { get { return _current; } }

        public void Reload()
        {
            Settings s = _store.GetSettings();
            _idleLimit = Math.Max(0, s.IdleMinutes) * 60;
            _trackTitles = s.TrackTitles;
            _ignored = _store.IgnoredSet();
            _dayStart = s.DayStartHour;
            _trackSites = s.TrackSites;
            _trackDocs = s.TrackDocs;
            _spicy = s.SpicyOn;
            _rules = _store.GetRules();
            var limited = new List<string>();
            foreach (LimitRule l in _store.GetLimitRules()) if (SiteKey.Is(l.Key)) limited.Add(SiteKey.NameOf(l.Key));
            _limitedSites = limited;
        }

        volatile List<string> _limitedSites = new List<string>();
        List<string> _limitedUsed;   // the list _siteNames has (tracker thread)
        SiteNames _siteNames;

        /// <summary>The site names in the data, read once, when the first address comes in.</summary>
        SiteNames NamesOfSites()
        {
            if (_siteNames == null)
            {
                var sums = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (var e in _store.StatSums(null, null, StatKeys.Prefix(StatKeys.Site)))
                {
                    string name = e.Key.Substring(e.Key.LastIndexOf(UsageStore.Sep) + 1);
                    double cur;
                    sums.TryGetValue(name, out cur);
                    sums[name] = cur + e.Value;
                }
                _siteNames = new SiteNames(sums);
            }
            List<string> limited = _limitedSites;
            if (limited != _limitedUsed) { _siteNames.SetLimited(limited); _limitedUsed = limited; }
            return _siteNames;
        }

        public void Tick(double now, DateTime when, Sample sample)
        {
            long pauseEnd = Interlocked.Read(ref _pauseEnd);
            if (_paused && pauseEnd != 0 && when.Ticks >= pauseEnd) Paused = false;   // a timed pause is over
            double dt = _lastT == null ? 0.0 : now - _lastT.Value;
            _lastT = now;
            int shift = _dayStart;
            DateTime logical = LogicalDay(when, shift);
            string day = Fmt.Iso(logical);
            // Timeline position: seconds since midnight at the start of the (logical) day. Past midnight this goes
            // beyond 24h (1 AM = 25h), so changing the day-start hour never shifts older timelines.
            double sinceStart = (when - logical).TotalSeconds;

            // How long the PC was on with the tracker running, whatever you were doing.
            if (dt > 0 && dt <= MaxGap)
            {
                try { _store.AddStat(day, StatKeys.On, dt); } catch (Exception ex) { Log.Error("stat failed", ex); }
            }

            // Credit the interval that just ended to whatever was active during it.
            if (_prevExe != null && dt > 0 && dt <= MaxGap)
            {
                var key = new BufKey { Day = day, Hour = when.Hour, Exe = _prevExe, Title = _prevTitle, Cat = _prevCat ?? "" };
                lock (_lock)
                {
                    double cur;
                    _buf.TryGetValue(key, out cur);
                    _buf[key] = cur + dt;
                }
                // the timeline: continuous stretches of one app
                try
                {
                    _store.AddSegment(day, _prevExe, _prevCat, Math.Max(0, sinceStart - dt), sinceStart);
                    foreach (string k in _prevKeys) _store.AddStat(day, k, dt);
                }
                catch (Exception ex) { Log.Error("segment failed", ex); }
            }

            if (_forget) { _forget = false; _known.Clear(); _siteNames = null; _limitedUsed = null; }

            // Decide what is active now.
            string exe = null, title = null, cat = null;
            List<string> keys = _nextKeys;   // the two lists swap each second: no garbage on the hot path
            keys.Clear();
            string state;
            int idleLimit = _idleLimit;
            if (_paused) state = "paused";
            else if (sample == null || string.IsNullOrEmpty(sample.Exe)) state = "none";   // no window, or one Windows won't name
            else if (idleLimit > 0 && sample.IdleSeconds >= idleLimit) state = "idle";
            else if (_ignored.Contains(sample.Exe)) state = "ignored";
            else
            {
                state = "active";
                exe = sample.Exe;
                // a private / incognito browser window: its time counts for the browser, but its pages are never written down
                bool hidden = sample.Hidden;
                title = !_trackTitles ? "" : hidden ? CapTitle(day, sample.Exe, PrivateTitle)
                      : CapTitle(day, sample.Exe, (sample.Title.Length > 200 ? sample.Title.Substring(0, 200) : sample.Title));
                // (a rule reads the page's title too: the category it gives would say what the private page was)
                if (!hidden) foreach (TitleRule r in _rules) if (r.Matches(sample.Exe, sample.Title)) { cat = r.Category; break; }
                Collect(sample, hidden, keys);
                Remember(sample);
            }
            _prevExe = exe;
            _prevTitle = title;
            _prevCat = cat;
            _nextKeys = _prevKeys;
            _prevKeys = keys;
            _state = state;
            if (state != "idle" && state != "none") _presentSinceFlush = true;
            _current = state == "active" ? new[] { sample.Exe, sample.Hidden ? PrivateTitle : sample.Title } : null;
        }

        /// <summary>Titles that change every second (FPS counters, clocks) must not flood the files.</summary>
        string CapTitle(string day, string exe, string title)
        {
            if (day != _titlesDay) { _titles.Clear(); _titlesDay = day; }
            HashSet<string> seen;
            if (!_titles.TryGetValue(exe, out seen)) { seen = new HashSet<string>(StringComparer.Ordinal); _titles[exe] = seen; }
            if (seen.Contains(title)) return title;
            if (seen.Count >= MaxTitles) return OtherTitles;
            seen.Add(title);
            return title;
        }

        readonly CollectInfo _info = new CollectInfo();

        /// <summary>Ask every collector for the keys of the coming interval; one that throws is logged (once) and skipped.</summary>
        void Collect(Sample sample, bool hidden, List<string> keys)
        {
            if (!hidden && _trackSites && !string.IsNullOrEmpty(sample.Host)) _info.Names = NamesOfSites();
            _info.Private = hidden; _info.TrackSites = _trackSites; _info.TrackDocs = _trackDocs; _info.Spicy = _spicy; _info.Ignored = _ignored;
            foreach (Collector c in Collectors)
            {
                try { c.Capture(sample, _info, keys); }
                catch (Exception ex)
                {
                    string what = c.Name + ex.GetType().Name + ex.Message;
                    if (what != _lastCollectError) Log.Error("collector " + c.Name + " failed", ex);
                    _lastCollectError = what;
                }
            }
        }
        string _lastCollectError;

        volatile bool _forget;

        /// <summary>All the data was replaced (a restored backup): the apps and website names already seen are learned again,
        /// on the tracker's own thread.</summary>
        public void DataReplaced() { _forget = true; }

        void Remember(Sample sample)
        {
            if (!_known.Add(sample.Exe)) return;
            string name = null;
            if (_describe != null && sample.Path != null)
            {
                try { name = _describe(sample.Path); }
                catch (Exception ex) { Log.Error("describe failed for " + sample.Path, ex); }
            }
            // a generic exe nothing on disk names ("Game" in a cryptic folder): the window's title is the last resort
            if (AppNames.IsGeneric(name) && AppNames.IsGeneric(Fmt.Stem(AppNames.FileOf(sample.Exe))) && !sample.Hidden)
                name = AppNames.FromTitle(sample.Title) ?? name;
            _store.UpsertApp(sample.Exe, sample.Path, name);
        }

        /// <summary>Move buffered seconds into the store's memory (cheap; used before every read).</summary>
        public void Commit()
        {
            Dictionary<BufKey, double> items;
            lock (_lock)
            {
                if (_buf.Count == 0) return;
                items = _buf;
                _buf = new Dictionary<BufKey, double>();
            }
            try
            {
                foreach (var kv in items) _store.AddUsage(kv.Key.Day, kv.Key.Hour, kv.Key.Exe, kv.Key.Title, kv.Key.Cat, kv.Value);
            }
            catch (Exception ex) { Log.Error("commit failed", ex); }
        }

        /// <summary>Commit, then write everything that changed to disk.</summary>
        public void Flush()
        {
            Commit();
            _store.Save();
            _lastFlush = _clock.Elapsed.TotalSeconds;
        }

        int _saving;
        volatile bool _presentSinceFlush;   // someone was at the PC (active, paused or in an ignored app) since the last write

        /// <summary>Is it time to write to disk, <paramref name="sinceFlush"/> seconds after the last write? Every
        /// FlushEvery while you're here; with nobody at the PC since then, only every AwayFlushEvery, so an idle PC
        /// isn't rewriting files all night. Sleep, shutdown and quitting save by themselves.</summary>
        public bool FlushDue(double sinceFlush)
        {
            return sinceFlush >= (_presentSinceFlush ? FlushEvery : AwayFlushEvery);
        }

        /// <summary>Commit now, then write to disk on a worker thread, so a slow disk (antivirus, a drive waking up)
        /// never stalls ticking. A stall over MaxGap would otherwise be dropped as if the PC had slept.
        /// Skips the write if the previous one is still running; the next flush picks up the changes.</summary>
        public void FlushInBackground()
        {
            Commit();
            _lastFlush = _clock.Elapsed.TotalSeconds;
            _presentSinceFlush = false;
            if (Interlocked.CompareExchange(ref _saving, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { _store.Save(); }
                catch (Exception ex) { Log.Error("background save failed", ex); }
                finally { Interlocked.Exchange(ref _saving, 0); }
            });
        }

        /// <summary>True while a background save is running (for tests).</summary>
        public bool Saving { get { return Interlocked.CompareExchange(ref _saving, 0, 0) != 0; } }

        void Run()
        {
            _lastFlush = _clock.Elapsed.TotalSeconds;
            while (!_stop.WaitOne((int)(_interval * 1000)))
            {
                try { Tick(_clock.Elapsed.TotalSeconds, DateTime.Now, _sampler()); _lastTickError = null; }
                catch (Exception ex)
                {
                    // log a repeating fault once, not every second
                    if (ex.GetType().Name + ex.Message != _lastTickError) Log.Error("tick failed", ex);
                    _lastTickError = ex.GetType().Name + ex.Message;
                }
                if (FlushDue(_clock.Elapsed.TotalSeconds - _lastFlush))
                {
                    try { FlushInBackground(); } catch (Exception ex) { Log.Error("flush failed", ex); }
                }
            }
            try { Flush(); } catch (Exception ex) { Log.Error("final flush failed", ex); }
        }

        public void Start()
        {
            _thread = new Thread(Run) { Name = "tracker", IsBackground = true };
            _thread.Start();
        }

        public void Stop()
        {
            _stop.Set();
            Thread t = _thread;
            if (t != null) t.Join(3000);
            Flush();
        }
    }
}
