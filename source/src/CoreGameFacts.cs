using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    // DayFacts for one day (what the quests and badges see), built from the usage rows, segments, stats, focus sessions
    // and limits. App and site kinds are in CoreKinds.cs.
    public sealed partial class Service
    {
        static readonly string[] BuiltInCats = { "Work", "Games", "Browsing", "Social", "Entertainment", "System", "Other" };

        DayFacts Facts(string day, List<UsageRow> rows, Dictionary<string, AppInfo> meta, Settings s, DaySources src)
        {
            var f = new DayFacts { Day = day, DayStartHour = s.DayStartHour };
            Fmt.TryParseDay(day, out f.Date);
            f.NewQuests = !string.IsNullOrEmpty(s.QuestsFrom) && string.CompareOrdinal(day, s.QuestsFrom) >= 0;
            int swap;
            if (src.Swaps != null && src.Swaps.TryGetValue(day, out swap)) f.QuestSwap = swap;
            DayFacts inp;
            if (src.Input.TryGetValue(day, out inp))
            {
                f.Keys = inp.Keys; f.Clicks = inp.Clicks; f.RightClicks = inp.RightClicks; f.MiddleClicks = inp.MiddleClicks;
                f.Scroll = inp.Scroll; f.MouseMm = inp.MouseMm; f.Backspace = inp.Backspace; f.Tab = inp.Tab; f.Enter = inp.Enter;
                f.Shift = inp.Shift; f.Esc = inp.Esc; f.Space = inp.Space; f.F5 = inp.F5; f.Letters = inp.Letters;
                f.Ctrl = inp.Ctrl; f.Alt = inp.Alt; f.Win = inp.Win; f.Numpad = inp.Numpad; f.Arrows = inp.Arrows; f.PrintScreen = inp.PrintScreen;
                f.CapsLock = inp.CapsLock; f.OddKeys = inp.OddKeys; f.Insert = inp.Insert; f.FKeys = inp.FKeys; f.KeyKinds = inp.KeyKinds;
                f.CornerClicks = inp.CornerClicks;
            }
            Dictionary<string, double> names;
            if (src.Sites.TryGetValue(day, out names))
            {
                f.SiteTime = names;
                foreach (var kv in names)
                {
                    if (kv.Value >= 60) { f.Sites++; f.SiteNames.Add(kv.Key); }
                    if (kv.Key.IndexOf("wikipedia", StringComparison.OrdinalIgnoreCase) >= 0) f.Wiki += kv.Value;
                    string kind = SiteKind(kv.Key);
                    if (kind != null) AddTo(f.Kinds, kind, kv.Value);
                }
            }
            if (src.Docs.TryGetValue(day, out names))
            {
                f.DocTime = names;
                foreach (var kv in names) if (kv.Value >= 60) f.DocNames.Add(kv.Key);
            }
            // title flags, recorded by the tracker (Extract.TitleFlags) since they were added
            if (src.Flags.TryGetValue(day, out names))
                foreach (var kv in names) f.Flags[kv.Key] = kv.Value;
            List<FocusRecord> fl;
            if (src.Focus.TryGetValue(day, out fl))
                foreach (FocusRecord r in fl)
                {
                    if (!r.Completed) continue;
                    f.FocusDone++;
                    f.FocusMinutes += r.Focused / 60;
                    f.FocusLongest = Math.Max(f.FocusLongest, r.Focused / 60);
                    if (r.Distracted < 1) f.FocusFlawless++;
                    if (r.Start.Hour >= s.DayStartHour && r.Start.Hour < 8) f.FocusEarly = true;
                    if (r.Start.AddMinutes(Math.Max(1, r.Minutes)).Date > r.Start.Date) f.FocusMidnight = true;
                }

            foreach (UsageRow r in rows)
            {
                AppInfo a;
                if (meta.TryGetValue(r.Exe, out a) && a.Ignored) continue;
                string cat = RowCategory(meta, r);
                f.Total += r.Seconds;
                double c;
                f.Cats.TryGetValue(cat, out c); f.Cats[cat] = c + r.Seconds;
                int hr = r.Hour >= 0 && r.Hour < 24 ? r.Hour : 0;
                f.Hours[hr] += r.Seconds;
                if (IsCat(cat, "Work")) { f.Work += r.Seconds; f.WorkHours[hr] += r.Seconds; if (r.Hour >= s.DayStartHour && r.Hour < 12) f.MorningWork += r.Seconds; }
                else if (IsCat(cat, "Games"))
                {
                    f.Games += r.Seconds; f.GameHours[hr] += r.Seconds;
                    f.GameApps.TryGetValue(r.Exe, out c); f.GameApps[r.Exe] = c + r.Seconds;
                }
                if (IsCat(cat, "Entertainment")) f.EntHours[hr] += r.Seconds;
                if (VoiceApps.Contains(r.Exe)) f.VoiceHours[hr] += r.Seconds;
                if (r.Hour < 4) f.Night += r.Seconds;
                else if (r.Hour >= 5 && r.Hour < 7) f.Early += r.Seconds;
                f.Apps.TryGetValue(r.Exe, out c);
                f.Apps[r.Exe] = c + r.Seconds;
            }
            double launcher = 0, otherGames = 0;
            foreach (var kv in f.Apps)
            {
                string kind = EditorApps.Contains(kv.Key) ? "code" : TerminalApps.Contains(kv.Key) ? "terminal" : SheetApps.Contains(kv.Key) ? "sheets"
                            : WordApps.Contains(kv.Key) ? "word" : ArtApps.Contains(kv.Key) ? "art" : MusicApps.Contains(kv.Key) ? "music"
                            : ChatApps.Contains(kv.Key) ? "chat" : null;
                if (kind != null) AddTo(f.Kinds, kind, kv.Value);
                string kind2 = AppKind2(kv.Key);
                if (kind2 != null) AddTo(f.Kinds, kind2, kv.Value);
                if (Extract.IsBrowser(kv.Key)) { AddTo(f.Kinds, "browser", kv.Value); if (kv.Value >= 300) f.Browsers.Add(kv.Key); }
                if (EditorApps.Contains(kv.Key) && kv.Value >= 300) f.Editors++;
                if (kind2 == "launcher") launcher += kv.Value;
                else if (f.GameApps.ContainsKey(kv.Key)) otherGames += kv.Value;
                if (kv.Value > f.TopShare) { f.TopShare = kv.Value; f.TopApp = kv.Key; }
            }
            f.TopShare = f.Total > 0 ? f.TopShare / f.Total : 0;
            SpicyDay spicy;
            src.Spicy.TryGetValue(day, out spicy);
            if (src.SpicyOn) AddSpicy(f, meta, src.SpicyMarks, spicy);
            double[] sides;
            if (src.Sides.TryGetValue(day, out sides))   // several apps can show or play at once: a day never counts more than its own time
            {
                f.OtherScreen = Math.Min(sides[0], f.Total); f.Calls = Math.Min(sides[1], f.Total); f.BackSound = Math.Min(sides[2], f.Total);
                f.IdleOn = Math.Max(0, sides[3] - f.Total);
            }
            f.Lurk = launcher >= 1800 && otherGames < 60;
            for (int h = 0; h < 24; h++)   // games and voice chat in the same three hours
            {
                double play = 0, voice = 0;
                for (int k = 0; k < 3; k++) { play += f.GameHours[(h + k) % 24]; voice += f.VoiceHours[(h + k) % 24]; }
                if (play >= 1800 && voice >= 900) f.LanParty = true;
            }
            for (int i = 0; i < 24; i++)
            {
                int h = (s.DayStartHour + i) % 24;   // the day's order: from the day start round to the next one
                if (f.Hours[h] < 60) continue;
                if (f.FirstHour < 0) f.FirstHour = h;
                f.LastHour = h;
            }
            Dictionary<string, double> dayLimits = LimitScope.ForDay(src.Limits, Fmt.ParseDay(day));
            if (dayLimits.Count > 0 && (src.LimitsFrom == null || string.CompareOrdinal(day, src.LimitsFrom) >= 0))
            {
                f.HasLimits = true; f.WithinLimits = true; f.HalfLimits = true;
                foreach (var kv in dayLimits)
                {
                    double used;
                    if (kv.Key.StartsWith("cat:", StringComparison.Ordinal)) f.Cats.TryGetValue(kv.Key.Substring(4), out used);
                    else if (SiteKey.Is(kv.Key)) f.SiteTime.TryGetValue(SiteKey.NameOf(kv.Key), out used);
                    else f.Apps.TryGetValue(kv.Key, out used);
                    if (used > kv.Value) f.WithinLimits = false;
                    if (used > kv.Value / 2) f.HalfLimits = false;
                    if (kv.Value >= 600 && used <= kv.Value && used >= kv.Value - 120) f.CloseShave = true;
                }
                if (!f.WithinLimits) f.CloseShave = false;
            }

            var segs = _store.Segments(day);
            segs.RemoveAll(g => { AppInfo a; return meta.TryGetValue(g.Exe, out a) && a.Ignored; });
            segs.Sort((x, y) => x.Start.CompareTo(y.Start));
            double lastEnd = -1, workStart = -1, workEnd = -1, gameStart = -1, gameEnd = -1, runStart = -1;
            string lastExe = null, gameExe = null;
            bool firstRunOpen = true, sawWork = false;
            double[] marks = { 3 * 3600 + 33 * 60, 27 * 3600 + 33 * 60 }, pi = { 15 * 3600 + 14 * 60 };
            var switchesByHour = new int[24];
            var siestas = new List<double>();   // time used before each long midday break
            double active = 0;
            foreach (Segment g in segs)
            {
                if (g.Length > f.Longest) f.Longest = g.Length;
                if (f.FirstStart < 0) { f.FirstStart = g.Start; runStart = g.Start; }
                double gap = lastEnd >= 0 ? g.Start - lastEnd : 0;
                if (lastEnd >= 0 && gap >= 900) f.HadBreak = true;
                if (lastEnd >= 0 && gap >= 600) f.Breaks10++;
                if (lastEnd >= 0 && gap >= 300) f.Gaps5++;
                if (lastEnd >= 0 && gap >= 1800 && lastEnd >= 11 * 3600 && lastEnd <= 14 * 3600) f.LunchBreak = true;
                if (lastEnd >= 0 && gap >= 3600 && lastEnd >= 12 * 3600 && g.Start <= 16 * 3600) siestas.Add(active);
                if (lastEnd >= 0 && gap >= 1200 && gap <= 1800 && lastEnd >= 13 * 3600 && g.Start <= 16 * 3600) f.PowerNap = true;
                if (firstRunOpen && lastEnd >= 0 && gap > Game.WorkGap) { f.FirstStretch = lastEnd - runStart; firstRunOpen = false; }
                if (lastExe != null && !string.Equals(lastExe, g.Exe, StringComparison.Ordinal))
                {
                    f.Switches++;
                    switchesByHour[(int)(g.Start / 3600) % 24]++;
                }
                if (string.Equals(g.Exe, "taskmgr.exe", StringComparison.OrdinalIgnoreCase) && !string.Equals(lastExe, g.Exe, StringComparison.OrdinalIgnoreCase)) f.TaskMgrOpens++;
                lastExe = g.Exe;
                lastEnd = Math.Max(lastEnd, g.End);
                active += Math.Max(0, g.Length);
                int m0 = (int)(Math.Max(0, g.Start) / 60), m1 = (int)(Math.Max(0, g.End - 0.001) / 60);
                for (int m = m0; m <= m1 && m - m0 < 1440; m++) f.Minutes[m % 1440] = true;
                foreach (double t in marks) if (g.Start <= t && t <= g.End) f.At333 = true;
                foreach (double t in pi) if (g.Start <= t && t <= g.End) f.AtPi = true;
                string cat = g.Cat ?? CategoryOf(meta, g.Exe);
                if (IsCat(cat, "Work"))
                {
                    if (!sawWork && g.Start - f.FirstStart <= 300) f.QuickWork = true;
                    sawWork = true;
                    if (workStart >= 0 && g.Start - workEnd <= Game.WorkGap) workEnd = Math.Max(workEnd, g.End);
                    else
                    {
                        if (workEnd >= 0) f.WorkGapMax = Math.Max(f.WorkGapMax, g.Start - workEnd);
                        workStart = g.Start; workEnd = g.End;
                    }
                    f.WorkStretch = Math.Max(f.WorkStretch, workEnd - workStart);
                }
                if (IsCat(cat, "Games"))
                {
                    if (gameStart >= 0 && g.Exe == gameExe && g.Start - gameEnd <= Game.WorkGap) gameEnd = Math.Max(gameEnd, g.End);
                    else
                    {
                        if (gameStart >= 0 && gameEnd - gameStart >= 60 && gameEnd - gameStart < 900) f.ShortGames++;
                        gameStart = g.Start; gameEnd = g.End; gameExe = g.Exe;
                    }
                    f.LongestGame = Math.Max(f.LongestGame, gameEnd - gameStart);
                }
            }
            if (gameStart >= 0 && gameEnd - gameStart >= 60 && gameEnd - gameStart < 900) f.ShortGames++;
            if (firstRunOpen && lastEnd >= 0) f.FirstStretch = lastEnd - runStart;
            f.LastEnd = lastEnd;
            foreach (int n in switchesByHour) f.MaxSwitchHour = Math.Max(f.MaxSwitchHour, n);
            foreach (double before in siestas) if (before >= 7200 && active - before >= 7200) f.Siesta = true;
            if (segs.Count == 0 && f.Hours[15] >= 600) f.AtPi = true;   // before the timeline was recorded: the hour is enough

            // a 90-minute focus session spent in one app (a minute at each end is left out: starting and stopping it)
            if (fl != null)
                foreach (FocusRecord r in fl)
                {
                    if (!r.Completed || r.Minutes < 90) continue;
                    double a = (r.Start - f.Date).TotalSeconds + 60, b = a + r.Minutes * 60 - 120;
                    string only = null; bool one = true;
                    foreach (Segment g in segs)
                    {
                        if (g.End <= a || g.Start >= b) continue;
                        if (only == null) only = g.Exe;
                        else if (!string.Equals(only, g.Exe, StringComparison.Ordinal)) { one = false; break; }
                    }
                    if (one && only != null) f.FocusFlow = true;
                }
            return f;
        }

        static bool IsCat(string cat, string name) { return string.Equals(cat, name, StringComparison.OrdinalIgnoreCase); }

        /// <summary>Keyboard and mouse counts per day (only the input fields of each DayFacts are set).</summary>
        Dictionary<string, DayFacts> InputByDay(string start, string end)
        {
            var r = new Dictionary<string, DayFacts>(StringComparer.Ordinal);
            var letters = new Dictionary<string, int>(StringComparer.Ordinal);
            var fkeys = new Dictionary<string, int>(StringComparer.Ordinal);
            var kinds = new Dictionary<string, bool[]>(StringComparer.Ordinal);   // which keys were pressed, per day
            int gw = InputAggregator.GridW, gh = InputAggregator.GridH;
            foreach (var e in _store.StatsByDay(start, end, StatKeys.Input))
            {
                string k = e.Value.Key;
                if (k.StartsWith(StatKeys.AppKeys, StringComparison.Ordinal) || k.StartsWith(StatKeys.AppClicks, StringComparison.Ordinal)) continue;
                DayFacts f;
                if (!r.TryGetValue(e.Key, out f)) { f = new DayFacts { Day = e.Key }; r[e.Key] = f; }
                double v = e.Value.Value;
                if (k.StartsWith(StatKeys.Heat, StringComparison.Ordinal))
                {
                    // the click map: a corner cell is the very corner of the screen area (a close button, a hot corner)
                    int cell;
                    if (k.Length > 8 && int.TryParse(k.Substring(8), NumberStyles.Integer, CultureInfo.InvariantCulture, out cell)
                        && (cell == 0 || cell == gw - 1 || cell == (gh - 1) * gw || cell == gh * gw - 1)) f.CornerClicks += v;
                    continue;
                }
                switch (k)
                {
                    case StatKeys.Keys: f.Keys += v; continue;
                    case StatKeys.LeftClicks: f.Clicks += v; continue;
                    case StatKeys.RightClicks: f.Clicks += v; f.RightClicks += v; continue;
                    case StatKeys.MiddleClicks: f.Clicks += v; f.MiddleClicks += v; continue;
                    case StatKeys.Scrolls: f.Scroll += v; continue;
                    case StatKeys.MouseMm: f.MouseMm += v; continue;
                }
                if (!k.StartsWith(StatKeys.KeyCode + Sep, StringComparison.Ordinal)) continue;
                int vk;
                if (!int.TryParse(k.Substring(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out vk)) continue;
                switch (vk)
                {
                    case 8: f.Backspace += v; break;
                    case 9: f.Tab += v; break;
                    case 13: f.Enter += v; break;
                    case 16: case 160: case 161: f.Shift += v; break;
                    case 27: f.Esc += v; break;
                    case 32: f.Space += v; break;
                    case 116: f.F5 += v; break;
                    case 17: case 162: case 163: f.Ctrl += v; break;
                    case 18: case 164: case 165: f.Alt += v; break;
                    case 91: case 92: f.Win += v; break;
                    case 20: f.CapsLock += v; break;
                    case 19: case 145: f.OddKeys += v; break;   // Pause/Break, Scroll Lock
                    case 45: f.Insert += v; break;
                    case 44: f.PrintScreen += v; break;
                }
                if (vk >= 37 && vk <= 40) f.Arrows += v;
                if (vk >= 96 && vk <= 111) f.Numpad += v;
                if (v <= 0) continue;
                if (vk >= 65 && vk <= 90) { int m; letters.TryGetValue(e.Key, out m); letters[e.Key] = m | (1 << (vk - 65)); }
                if (vk >= 112 && vk <= 123) { int m; fkeys.TryGetValue(e.Key, out m); fkeys[e.Key] = m | (1 << (vk - 112)); }
                if (vk > 0 && vk < 256)
                {
                    bool[] seen;
                    if (!kinds.TryGetValue(e.Key, out seen)) { seen = new bool[256]; kinds[e.Key] = seen; }
                    if (!seen[vk]) { seen[vk] = true; f.KeyKinds++; }
                }
            }
            foreach (var kv in letters) r[kv.Key].Letters = BitCount(kv.Value);
            foreach (var kv in fkeys) r[kv.Key].FKeys = BitCount(kv.Value);
            return r;
        }

        static int BitCount(int m) { int n = 0; while (m != 0) { n += m & 1; m >>= 1; } return n; }

        /// <summary>Seconds per website or document name ("site" / "doc"), per day.</summary>
        Dictionary<string, Dictionary<string, double>> NamesByDay(string start, string end, string kind)
        {
            var r = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
            foreach (var e in _store.StatsByDay(start, end, kind + Sep))
            {
                string[] p = e.Value.Key.Split(Sep);
                if (p.Length < 3) continue;
                Dictionary<string, double> names;
                if (!r.TryGetValue(e.Key, out names)) { names = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); r[e.Key] = names; }
                double c; names.TryGetValue(p[2], out c); names[p[2]] = c + e.Value.Value;
            }
            return r;
        }

        /// <summary>Per day, summed over apps: seconds on another screen, in calls, and of sound behind another app; then the seconds the PC was on.</summary>
        Dictionary<string, double[]> SidesByDay(string start, string end)
        {
            var r = new Dictionary<string, double[]>(StringComparer.Ordinal);
            string[] kinds = { StatKeys.Screen, StatKeys.Call, StatKeys.Sound };
            for (int i = 0; i < kinds.Length; i++)
                foreach (var e in _store.StatsByDay(start, end, kinds[i] + Sep))
                {
                    double[] a;
                    if (!r.TryGetValue(e.Key, out a)) { a = new double[kinds.Length + 1]; r[e.Key] = a; }
                    a[i] += e.Value.Value;
                }
            foreach (var e in _store.StatsByDay(start, end, StatKeys.On))
            {
                if (e.Value.Key != StatKeys.On) continue;
                double[] a;
                if (!r.TryGetValue(e.Key, out a)) { a = new double[kinds.Length + 1]; r[e.Key] = a; }
                a[kinds.Length] += e.Value.Value;
            }
            return r;
        }

        Dictionary<string, List<FocusRecord>> FocusByDay(int dayStart)
        {
            var r = new Dictionary<string, List<FocusRecord>>(StringComparer.Ordinal);
            foreach (FocusRecord f in _store.GetFocus())
            {
                string k = Fmt.Iso(Tracker.LogicalDay(f.Start, dayStart));
                List<FocusRecord> list;
                if (!r.TryGetValue(k, out list)) { list = new List<FocusRecord>(); r[k] = list; }
                list.Add(f);
            }
            return r;
        }
    }
}
