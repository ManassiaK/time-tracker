using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>A Pomodoro-style focus session: counts focused vs. distracted time and notices distractions.</summary>
    public sealed class FocusSession
    {
        public readonly DateTime Started;
        public readonly int Minutes;
        public readonly HashSet<string> Distracting;
        public double Focused, Distracted;
        public int Distractions;
        public readonly Dictionary<string, double> DistractedBy = new Dictionary<string, double>();
        DateTime? _last;
        bool _inDistraction;

        public FocusSession(DateTime start, int minutes, IEnumerable<string> distractingCategories)
        {
            Started = start; Minutes = minutes;
            Distracting = new HashSet<string>(distractingCategories ?? new string[0], StringComparer.OrdinalIgnoreCase);
        }

        public DateTime Ends { get { return Started.AddMinutes(Minutes); } }
        public double Remaining(DateTime now) { return Math.Max(0, (Ends - now).TotalSeconds); }
        public bool IsOver(DateTime now) { return now >= Ends; }

        /// <summary>The state line the header and the quick glance show while the session runs: "Focus · 18:32 left".</summary>
        public string LeftText(DateTime now)
        {
            int left = (int)Math.Ceiling(Remaining(now));
            return "Focus · " + (left / 60) + ":" + (left % 60).ToString("00", Fmt.Inv) + " left";
        }

        /// <summary>Call about once a second. category = what the app in front counts as, or null when nothing is
        /// being tracked (away, paused). Returns true at the moment you switch into a distracting app.</summary>
        public bool Tick(DateTime now, string appName, string category)
        {
            DateTime t = now > Ends ? Ends : now;
            double dt = _last == null ? 0 : (t - _last.Value).TotalSeconds;
            _last = t;
            if (dt < 0 || dt > 5) dt = 0;      // clock jump / sleep
            bool distracting = category != null && Distracting.Contains(category);
            if (category != null)
            {
                if (distracting)
                {
                    Distracted += dt;
                    double cur;
                    DistractedBy.TryGetValue(appName ?? "?", out cur);
                    DistractedBy[appName ?? "?"] = cur + dt;
                }
                else Focused += dt;
            }
            bool entered = distracting && !_inDistraction;
            if (entered) Distractions++;
            _inDistraction = distracting;
            return entered;
        }

        public FocusRecord ToRecord(bool completed)
        {
            return new FocusRecord { Start = Started, Minutes = Minutes, Focused = Focused, Distracted = Distracted, Completed = completed };
        }

        public string Summary()
        {
            double total = Focused + Distracted;
            string pct = total > 0 ? Math.Round(100 * Focused / total).ToString(Fmt.Inv) + "% focused" : "nothing tracked";
            string s = Fmt.Dur(Focused) + " focused (" + pct + ")";
            if (Distractions > 0)
            {
                string worst = null; double w = 0;
                foreach (var kv in DistractedBy) if (kv.Value > w) { w = kv.Value; worst = kv.Key; }
                s += ", " + Distractions + (Distractions == 1 ? " distraction" : " distractions") + (worst != null ? " (mostly " + worst + ")" : "");
            }
            else s += ", no distractions";
            return s;
        }
    }

    public sealed class FocusEvent
    {
        public string Kind;              // "distracted" | "finished"
        public string AppName, Category, Text;
    }

    /// <summary>
    /// Collects keyboard and mouse counts from the input hooks. Hook callbacks must return quickly, so this only
    /// bumps counters; Drain() turns them into per-day stats. Never stores which keys were pressed in what order.
    /// </summary>
    public sealed class InputAggregator
    {
        public const int GridW = 64, GridH = 36;        // click heatmap resolution over the whole (virtual) screen
        public const double MaxJumpPx = 1000;           // ignore cursor warps (games re-centring, remote desktop)

        readonly object _lock = new object();
        readonly bool[] _down = new bool[256];
        double _keys, _lc, _rc, _mc, _scroll, _px;
        double[] _vk = new double[256];
        Dictionary<string, double> _appKeys = new Dictionary<string, double>(StringComparer.Ordinal);
        Dictionary<string, double> _appClicks = new Dictionary<string, double>(StringComparer.Ordinal);
        Dictionary<int, double> _heat = new Dictionary<int, double>();
        int _lastX = int.MinValue, _lastY;

        /// <summary>The app in front (set by the owner, read on each event).</summary>
        public Func<string> CurrentExe = () => null;
        /// <summary>True while nothing is to be counted: tracking is paused (set by the owner, read on each event).</summary>
        public Func<bool> Off = () => false;

        static void Bump(Dictionary<string, double> d, string k)
        {
            if (k == null) return;
            double cur;
            d.TryGetValue(k, out cur);
            d[k] = cur + 1;
        }

        public void KeyDown(int vk)
        {
            if (vk <= 0 || vk > 255 || _down[vk]) return;     // held keys auto-repeat: count the press once
            _down[vk] = true;
            if (Off()) return;
            string exe = CurrentExe();
            lock (_lock) { _keys++; _vk[vk]++; Bump(_appKeys, exe); }
        }

        public void KeyUp(int vk) { if (vk > 0 && vk <= 255) _down[vk] = false; }

        /// <summary>button 0 = left, 1 = right, 2 = middle; fx/fy = position across the whole screen area (0..1).</summary>
        public void Click(int button, double fx, double fy)
        {
            if (Off()) return;
            string exe = CurrentExe();
            int cx = Math.Max(0, Math.Min(GridW - 1, (int)(fx * GridW))), cy = Math.Max(0, Math.Min(GridH - 1, (int)(fy * GridH)));
            lock (_lock)
            {
                if (button == 1) _rc++; else if (button == 2) _mc++; else _lc++;
                Bump(_appClicks, exe);
                double cur;
                int cell = cy * GridW + cx;
                _heat.TryGetValue(cell, out cur);
                _heat[cell] = cur + 1;
            }
        }

        public void Scroll(double ticks) { if (!Off()) lock (_lock) { _scroll += Math.Abs(ticks); } }

        public void Move(int x, int y)
        {
            if (_lastX != int.MinValue && !Off())
            {
                double d = Math.Sqrt((double)(x - _lastX) * (x - _lastX) + (double)(y - _lastY) * (y - _lastY));
                if (d <= MaxJumpPx) lock (_lock) { _px += d; }
            }
            _lastX = x; _lastY = y;
        }

        /// <summary>Everything counted since the last drain, as stat keys, and reset.</summary>
        public Dictionary<string, double> Drain(double mmPerPx)
        {
            var r = new Dictionary<string, double>(StringComparer.Ordinal);
            lock (_lock)
            {
                Action<string, double> put = (k, v) => { if (v > 0) r[k] = v; };
                put(StatKeys.Keys, _keys); put(StatKeys.LeftClicks, _lc); put(StatKeys.RightClicks, _rc); put(StatKeys.MiddleClicks, _mc);
                put(StatKeys.Scrolls, _scroll); put(StatKeys.MouseMm, _px * mmPerPx);
                for (int i = 1; i < 256; i++) put(StatKeys.KeyCode + UsageStore.Sep + i.ToString(Fmt.Inv), _vk[i]);
                foreach (var kv in _appKeys) put(StatKeys.AppKeys + UsageStore.Sep + kv.Key, kv.Value);
                foreach (var kv in _appClicks) put(StatKeys.AppClicks + UsageStore.Sep + kv.Key, kv.Value);
                foreach (var kv in _heat) put(StatKeys.Heat + UsageStore.Sep + kv.Key.ToString(Fmt.Inv), kv.Value);
                _keys = _lc = _rc = _mc = _scroll = _px = 0;
                _vk = new double[256];
                _appKeys = new Dictionary<string, double>(StringComparer.Ordinal);
                _appClicks = new Dictionary<string, double>(StringComparer.Ordinal);
                _heat = new Dictionary<int, double>();
            }
            return r;
        }
    }
}
