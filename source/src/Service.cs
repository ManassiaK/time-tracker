using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace TimeTracker
{
    /// <summary>Settings as the UI sees them (adds the things stored outside our files).</summary>
    public sealed class SettingsView
    {
        public int IdleMinutes;
        public bool TrackTitles;
        public bool Autostart;
        public List<AppTotal> IgnoredApps = new List<AppTotal>();   // Exe + Name only
    }

    /// <summary>Everything the window needs, with no UI and no Windows calls, so it is easy to test.</summary>
    public sealed partial class Service
    {
        readonly UsageStore _store;
        readonly Tracker _tracker;
        readonly Func<DateTime> _today;

        /// <summary>Hooks for the one setting that lives in the registry. Null in tests.</summary>
        public Func<bool> GetAutostart;
        public Action<bool> SetAutostart;

        public Service(UsageStore store, Tracker tracker, Func<DateTime> today)
        {
            _store = store; _tracker = tracker; _today = today ?? (() => DateTime.Today);
        }

        public UsageStore Store { get { return _store; } }

        // ---------------------------------------------------------------- parsing
        static readonly Regex ClockForm = new Regex(@"^([0-9]+):([0-9]{1,2})(?::([0-9]{1,2}))?$", RegexOptions.CultureInvariant);
        static readonly Regex UnitForm = new Regex(
            @"^(?:([0-9]+(?:\.[0-9]+)?)\s*h)?\s*(?:([0-9]+(?:\.[0-9]+)?)\s*m)?\s*(?:([0-9]+(?:\.[0-9]+)?)\s*s)?$",
            RegexOptions.CultureInvariant);
        static readonly Regex Bare = new Regex(@"^[0-9]+(?:\.[0-9]+)?$", RegexOptions.CultureInvariant);

        static double Num(Group g)
        {
            return g.Success && g.Length > 0 ? double.Parse(g.Value, NumberStyles.Float, Fmt.Inv) : 0.0;
        }

        /// <summary>"1h 30m", "90m", "1:30", "45" (minutes), "1h30m10s", "2h" -> seconds.</summary>
        public static double ParseDuration(string text)
        {
            try { return ParseDurationCore(text); }
            catch (OverflowException) { throw new UserException("That duration is too large."); }
            catch (FormatException) { throw new UserException("Can't read \"" + text + "\" as a duration. Try 1h 30m, 90m or 1:30."); }
        }

        static double ParseDurationCore(string text)
        {
            string s = (text ?? "").Trim().ToLowerInvariant();
            if (s.Length == 0) throw new UserException("Enter a duration, for example 1h 30m.");
            double result;
            Match m = ClockForm.Match(s);
            if (m.Success)
            {
                result = Num(m.Groups[1]) * 3600 + Num(m.Groups[2]) * 60 + Num(m.Groups[3]);
            }
            else if ((m = UnitForm.Match(s)).Success && (m.Groups[1].Length > 0 || m.Groups[2].Length > 0 || m.Groups[3].Length > 0))
            {
                result = Num(m.Groups[1]) * 3600 + Num(m.Groups[2]) * 60 + Num(m.Groups[3]);
            }
            else if (Bare.IsMatch(s))
            {
                result = double.Parse(s, NumberStyles.Float, Fmt.Inv) * 60;   // a bare number means minutes
            }
            else throw new UserException("Can't read \"" + text + "\" as a duration. Try 1h 30m, 90m or 1:30.");

            if (double.IsNaN(result) || double.IsInfinity(result)) throw new UserException("That duration is too large.");
            return result;
        }

        static string CleanExe(string exe)
        {
            if (exe == null || exe.Trim().Length == 0 || exe.Length > 260) throw new UserException("Unknown app.");
            return exe.Trim().ToLowerInvariant();
        }

        // ---------------------------------------------------------------- reading
        public Status GetStatus()
        {
            _tracker.Commit();
            string[] cur = _tracker.Current;
            string today = Fmt.Iso(_today());
            double total = 0;
            foreach (var r in _store.Rows(today, today)) total += r.Seconds;
            var st = new Status { State = _tracker.State, TodaySeconds = total };
            if (cur != null)
            {
                st.Exe = cur[0];
                st.Title = cur[1];
                AppInfo a;
                st.Name = _store.GetApps().TryGetValue(cur[0], out a) ? a.DisplayName : new AppInfo { Exe = cur[0] }.DisplayName;
            }
            return st;
        }

        public Summary GetSummary(string start, string end) { return GetSummary(start, end, false); }

        /// <summary>Totals and chart buckets. With byCategory, apps are folded into "cat:Name" entries.</summary>
        public Summary GetSummary(string start, string end, bool byCategory) { return GetSummary(start, end, byCategory, null); }

        /// <summary>As above; with onlyCategory (a "cat:Name" key) only time in that category counts, title rules
        /// included, so "Entertainment" shows Chrome with just its YouTube time.</summary>
        public Summary GetSummary(string start, string end, bool byCategory, string onlyCategory)
        {
            _tracker.Commit();
            DateTime today = _today().Date;
            DateTime endD = string.IsNullOrEmpty(end) ? today : Fmt.ParseDay(end);
            string first = _store.FirstDay();
            DateTime startD = !string.IsNullOrEmpty(start) ? Fmt.ParseDay(start) : (first != null ? Fmt.ParseDay(first) : endD);
            if (startD > endD) throw new UserException("The start date is after the end date.");

            int span = (int)(endD - startD).TotalDays + 1;
            string kind = span == 1 ? "hour" : span <= 92 ? "day" : "week";

            var buckets = new Dictionary<string, Bucket>();
            var order = new List<string>();
            Func<string, Bucket> ensure = k =>
            {
                Bucket nb;
                if (!buckets.TryGetValue(k, out nb)) { nb = new Bucket { Key = k }; buckets[k] = nb; order.Add(k); }
                return nb;
            };

            // pre-fill empty buckets so the chart has a continuous axis
            int shift = DayStartHour;
            if (kind == "hour") { for (int h = 0; h < 24; h++) ensure(((h + shift) % 24).ToString(Fmt.Inv)); }
            else if (kind == "day") { for (int i = 0; i < span; i++) ensure(Fmt.Iso(startD.AddDays(i))); }
            else
            {
                for (DateTime k = MondayOf(startD); k <= endD; k = k.AddDays(7)) ensure(Fmt.Iso(k));
            }

            var meta = _store.GetApps();
            var totals = new Dictionary<string, double>();
            // per-call caches: years of rows share a few hundred apps and days, so don't redo string work per row
            var catIds = new Dictionary<string, string>(StringComparer.Ordinal);    // exe + Sep + rule category -> "cat:Name"
            var weekOf = new Dictionary<string, string>(StringComparer.Ordinal);    // day -> its week's Monday
            Action<List<UsageRow>, Func<string, Bucket>, Dictionary<string, double>> add = (rows, bucketOf, tot) =>
            {
                foreach (UsageRow r in rows)
                {
                    string id = r.Exe;
                    if (byCategory || onlyCategory != null)
                    {
                        string ck = r.Cat == null ? r.Exe : r.Exe + UsageStore.Sep + r.Cat, cat;
                        if (!catIds.TryGetValue(ck, out cat)) { cat = Categories.KeyOf(RowCategory(meta, r)); catIds[ck] = cat; }
                        if (onlyCategory != null && !string.Equals(cat, onlyCategory, StringComparison.OrdinalIgnoreCase)) continue;
                        if (byCategory) id = cat;
                    }
                    string key;
                    if (kind == "hour") key = r.Hour.ToString(Fmt.Inv);
                    else if (kind == "day") key = r.Day;
                    else if (!weekOf.TryGetValue(r.Day, out key)) { key = Fmt.Iso(MondayOf(Fmt.ParseDay(r.Day))); weekOf[r.Day] = key; }
                    Bucket b = bucketOf(key);
                    double cur;
                    b.Apps.TryGetValue(id, out cur);
                    b.Apps[id] = cur + r.Seconds;
                    b.Total += r.Seconds;
                    tot.TryGetValue(id, out cur);
                    tot[id] = cur + r.Seconds;
                }
            };

            // Days before today don't change between refreshes: their part comes from SummaryPast (cached until the
            // store's Epoch moves or the day rolls over), and only today's rows are added each time.
            DateTime pastEnd = endD < today ? endD : today.AddDays(-1);
            if (kind != "hour" && startD <= pastEnd)
            {
                SummaryPart past = SummaryPast(Fmt.Iso(startD), Fmt.Iso(pastEnd), kind, byCategory, onlyCategory, add);
                foreach (var pb in past.Buckets)
                {
                    Bucket b = ensure(pb.Key);
                    foreach (var kv in pb.Value.Apps) b.Apps[kv.Key] = kv.Value;   // a fresh bucket: past keys only
                    b.Total = pb.Value.Total;
                }
                foreach (var kv in past.Totals) totals[kv.Key] = kv.Value;
                if (endD >= today) add(_store.Rows(Fmt.Iso(today), Fmt.Iso(today)), ensure, totals);
            }
            else add(_store.Rows(Fmt.Iso(startD), Fmt.Iso(endD)), ensure, totals);

            var sum = new Summary { Start = Fmt.Iso(startD), End = Fmt.Iso(endD), Kind = kind };
            foreach (var kv in totals)
            {
                if (Categories.IsKey(kv.Key))
                {
                    sum.Apps.Add(new AppTotal { Exe = kv.Key, Name = Categories.NameOf(kv.Key), Seconds = kv.Value });
                    sum.Total += kv.Value;
                    continue;
                }
                AppInfo a;
                bool known = meta.TryGetValue(kv.Key, out a);
                sum.Apps.Add(new AppTotal
                {
                    Exe = kv.Key,
                    Name = (known ? a : new AppInfo { Exe = kv.Key }).DisplayName,
                    Seconds = kv.Value,
                    Ignored = known && a.Ignored
                });
                sum.Total += kv.Value;
            }
            sum.Apps.Sort((x, y) => y.Seconds.CompareTo(x.Seconds));

            // Average over the days we could actually have recorded, not days before first use.
            DateTime avgFrom = first != null ? Max(startD, Fmt.ParseDay(first)) : startD;
            DateTime avgTo = endD < today ? endD : today;
            sum.Days = Math.Max(1, (int)(avgTo - avgFrom).TotalDays + 1);
            sum.DailyAvg = sum.Total / sum.Days;

            // hours run from the day's start (e.g. 4 AM) to the next morning
            if (kind == "hour") order.Sort((x, y) => ((int.Parse(x, Fmt.Inv) - shift + 24) % 24).CompareTo((int.Parse(y, Fmt.Inv) - shift + 24) % 24));
            else order.Sort(string.CompareOrdinal);
            foreach (string k in order) sum.Buckets.Add(buckets[k]);
            if (kind == "hour") sum.Quarters = QuarterBuckets(sum, Fmt.Iso(startD), byCategory, onlyCategory, meta);
            return sum;
        }

        // ---------------------------------------------------------------- the past part of a summary
        // "All time" re-added every row of every past day on each 2-second refresh: ~200 ms at 10 years of data. The
        // part before today is kept per range and grouping; anything that can change a past day bumps the store's
        // Epoch (the game cache relies on the same rule), and that or a new day clears it. Never changed once built.
        sealed class SummaryPart
        {
            public readonly Dictionary<string, Bucket> Buckets = new Dictionary<string, Bucket>(StringComparer.Ordinal);
            public readonly Dictionary<string, double> Totals = new Dictionary<string, double>();
        }
        readonly object _sumLock = new object();
        readonly Dictionary<string, SummaryPart> _sumCache = new Dictionary<string, SummaryPart>(StringComparer.Ordinal);
        int _sumEpoch = int.MinValue;
        string _sumToday;

        /// <summary>How many summaries reused a cached past part (for tests).</summary>
        public int SummaryCacheHits { get; private set; }

        SummaryPart SummaryPast(string start, string end, string kind, bool byCategory, string onlyCategory,
                                Action<List<UsageRow>, Func<string, Bucket>, Dictionary<string, double>> add)
        {
            lock (_sumLock)
            {
                int epoch = _store.Epoch;   // read before the rows: a change made while building moves it, so the next call rebuilds
                string today = Fmt.Iso(_today());
                if (epoch != _sumEpoch || today != _sumToday) { _sumCache.Clear(); _sumEpoch = epoch; _sumToday = today; }
                string key = start + "|" + end + "|" + kind + "|" + (byCategory ? "c" : "a") + "|" + (onlyCategory ?? "") + "|" + DayStartHour;
                SummaryPart part;
                if (_sumCache.TryGetValue(key, out part)) { SummaryCacheHits++; return part; }
                part = new SummaryPart();
                add(_store.Rows(start, end), k =>
                {
                    Bucket b;
                    if (!part.Buckets.TryGetValue(k, out b)) { b = new Bucket { Key = k }; part.Buckets[k] = b; }
                    return b;
                }, part.Totals);
                string writing = _store.WriteDay;   // still being written without Epoch bumps: don't keep a part that covers it
                if (writing != null && string.CompareOrdinal(writing, start) >= 0 && string.CompareOrdinal(writing, end) <= 0) return part;
                if (_sumCache.Count >= 16) _sumCache.Clear();   // a handful of views at most: keep it small
                _sumCache[key] = part;
                return part;
            }
        }

        /// <summary>Forget what the window's views counted (summaries of the past, trends, rhythm, the store's merged days),
        /// when Program frees the closed window: all of it is counted again when asked. The game's cache stays: the
        /// notices in the background need it.</summary>
        public void DropViewCaches()
        {
            lock (_sumLock) { _sumCache.Clear(); _sumEpoch = int.MinValue; }
            lock (_trendLock) { _trendPast = null; _trendEpoch = int.MinValue; }
            lock (_rhythmLock) { _rhythm = null; _rhythmEpoch = int.MinValue; }
            _store.DropMergedDays();
        }

        static DateTime Max(DateTime a, DateTime b) { return a > b ? a : b; }

        static DateTime MondayOf(DateTime d)
        {
            return d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));
        }

        public AppDetail GetAppDetail(string exe, string start, string end)
        {
            _tracker.Commit();
            DateTime endD = string.IsNullOrEmpty(end) ? _today().Date : Fmt.ParseDay(end);
            string first = _store.FirstDay();
            DateTime startD = !string.IsNullOrEmpty(start) ? Fmt.ParseDay(start) : (first != null ? Fmt.ParseDay(first) : endD);
            string s = Fmt.Iso(startD), e = Fmt.Iso(endD);

            AppInfo a;
            bool known = _store.GetApps().TryGetValue(exe, out a);
            AppInfo shown = known ? a : new AppInfo { Exe = exe };
            double lim;
            return new AppDetail
            {
                Exe = exe,
                Name = shown.DisplayName,
                CustomName = shown.CustomName,
                Category = shown.CategoryName,
                CategoryIsAuto = string.IsNullOrEmpty(shown.Category),
                AutoCategory = Categories.Guess(exe, shown.Path, shown.Name),
                LimitSeconds = _store.GetLimits().TryGetValue(exe, out lim) ? (double?)lim : null,
                DayLimits = DayLimitsText(exe),
                Ignored = shown.Ignored,
                Days = _store.AppDays(exe, s, e),
                Titles = _store.Titles(exe, s, e, 200)
            };
        }

        public string ExportCsv()
        {
            _tracker.Commit();
            var apps = _store.GetApps();
            var sb = new StringBuilder();
            sb.Append("date,app,exe,seconds,hh:mm:ss\r\n");
            foreach (UsageRow r in _store.ExportRows())
            {
                long s = (long)Math.Round(r.Seconds, MidpointRounding.AwayFromZero);
                AppInfo a;
                string name = (apps.TryGetValue(r.Exe, out a) ? a : new AppInfo { Exe = r.Exe }).DisplayName;
                sb.Append(r.Day).Append(',').Append(Fmt.CsvCell(name)).Append(',').Append(Fmt.CsvCell(r.Exe)).Append(',')
                  .Append(s.ToString(Fmt.Inv)).Append(',')
                  .Append((s / 3600).ToString(Fmt.Inv)).Append(':').Append((s % 3600 / 60).ToString("00", Fmt.Inv))
                  .Append(':').Append((s % 60).ToString("00", Fmt.Inv)).Append("\r\n");
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- editing
        public void SetUsage(string exe, string day, string duration)
        {
            exe = CleanExe(exe);
            DateTime d = Fmt.ParseDay(day);
            if (d > _today().Date) throw new UserException("You can't set time in the future.");
            double secs = ParseDuration(duration);
            if (secs > 24 * 3600) throw new UserException("A day only has 24 hours.");
            _tracker.Commit();
            var rec = new UndoRecord();
            _store.SetDayTotal(exe, Fmt.Iso(d), secs, rec);
            Keep(rec, "Changed " + NameOf(exe) + " on " + Fmt.ShortDay(d));
            _store.Save();
        }

        public void DeleteUsage(string exe, string day)
        {
            exe = CleanExe(exe);
            string d = string.IsNullOrEmpty(day) ? null : Fmt.Iso(Fmt.ParseDay(day));
            _tracker.Commit();
            if (d == null) _store.CreateBackup(UsageStore.BeforeDelete, true);   // all of an app: a way back after the undo is gone
            var rec = new UndoRecord();
            _store.DeleteUsage(exe, d, rec);
            Keep(rec, "Deleted " + NameOf(exe) + (d == null ? "" : " on " + Fmt.ShortDay(Fmt.ParseDay(d))));
            _store.Save();
        }

        string NameOf(string exe)
        {
            AppInfo a;
            return _store.GetApps().TryGetValue(exe, out a) ? a.DisplayName : exe;
        }

        public void Rename(string exe, string name)
        {
            name = (name ?? "").Trim();
            if (name.Length > 80) name = name.Substring(0, 80);
            _store.SetCustomName(CleanExe(exe), name.Length == 0 ? null : name);
            _store.Save();
        }

        public void SetIgnored(string exe, bool ignored) { SetIgnored(new[] { exe }, ignored); }

        /// <summary>Stop or resume tracking several apps at once (one save).</summary>
        public void SetIgnored(IEnumerable<string> exes, bool ignored)
        {
            Dictionary<string, AppInfo> apps = _store.GetApps();
            var list = new List<string>();
            var was = new List<bool>();
            foreach (string e in exes)
            {
                string exe = CleanExe(e);
                AppInfo a;
                list.Add(exe); was.Add(apps.TryGetValue(exe, out a) && a.Ignored);
                _store.SetIgnored(exe, ignored);
            }
            _store.Save();
            _tracker.Reload();
            if (!was.Exists(w => w != ignored)) return;   // nothing changed: the last undo stays
            KeepPut(ignored ? "Stopped tracking " + AppsText(list) : "Tracking " + AppsText(list) + " again", delegate
            {
                for (int i = 0; i < list.Count; i++) _store.SetIgnored(list[i], was[i]);
                _store.Save();
                _tracker.Reload();
            });
        }

        /// <summary>Delete all data. A "before delete" copy is made first (Settings > Data > Backups lists it), so even
        /// this has a way back.</summary>
        public void ClearAll()
        {
            _tracker.Commit();
            _store.CreateBackup(UsageStore.BeforeDelete, true);
            _store.ClearUsage();
            DropUndo();
            _store.EditSettings(s => s.GameLevel = 0);   // the badges and level earned again from new data are announced quietly
            _store.Save();
        }

        // ---------------------------------------------------------------- categories
        /// <summary>A row's category: from a title rule if one matched, otherwise the app's.</summary>
        static string RowCategory(Dictionary<string, AppInfo> meta, UsageRow r)
        {
            return string.IsNullOrEmpty(r.Cat) ? CategoryOf(meta, r.Exe) : r.Cat;
        }

        public int DayStartHour { get { return _store.GetSettings().DayStartHour; } }
        public bool ChartFolded { get { return _store.GetSettings().ChartFolded; } }

        /// <summary>Today, as a day (respecting the day-start hour).</summary>
        public DateTime Today { get { return _today().Date; } }

        public static string CategoryOf(Dictionary<string, AppInfo> meta, string exe)
        {
            AppInfo a;
            return meta.TryGetValue(exe, out a) ? a.CategoryName : Categories.Guess(exe, null);
        }

        /// <summary>The built-in categories plus any custom ones in use.</summary>
        public List<string> AllCategories()
        {
            var list = new List<string>(Categories.Defaults);
            var extra = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (AppInfo a in _store.GetApps().Values)
                if (!string.IsNullOrEmpty(a.Category) && !list.Contains(a.Category)) extra.Add(a.Category);
            foreach (LimitRule l in _store.GetLimitRules())
                if (Categories.IsKey(l.Key) && !list.Contains(Categories.NameOf(l.Key))) extra.Add(Categories.NameOf(l.Key));
            foreach (TitleRule r in _store.GetRules())   // a category that only a title rule gives
                if (!string.IsNullOrEmpty(r.Category) && !list.Contains(r.Category)) extra.Add(r.Category);
            list.AddRange(extra);
            return list;
        }

        /// <summary>Set an app's category. Empty means "automatic".</summary>
        public void SetCategory(string exe, string category) { SetCategory(new[] { exe }, category); }

        /// <summary>Put several apps in one category ("" = automatic) at once (one save).</summary>
        public void SetCategory(IEnumerable<string> exes, string category)
        {
            string c = Categories.Clean(category);
            if (c.Length > 0)
                foreach (string d in AllCategories())
                    if (string.Equals(d, c, StringComparison.OrdinalIgnoreCase)) { c = d; break; }   // reuse existing spelling
            Dictionary<string, AppInfo> apps = _store.GetApps();
            var list = new List<string>();
            var was = new List<string>();
            string to = c.Length == 0 ? null : c;
            foreach (string e in exes)
            {
                string exe = CleanExe(e);
                AppInfo a;
                list.Add(exe); was.Add(apps.TryGetValue(exe, out a) ? a.Category : null);
                _store.SetCategory(exe, to);
            }
            _store.Save();
            if (!was.Exists(w => !string.Equals(w, to, StringComparison.Ordinal))) return;   // nothing changed: the last undo stays
            KeepPut(to == null ? "Sorted " + AppsText(list) + " automatically" : "Moved " + AppsText(list) + " to " + to, delegate
            {
                for (int i = 0; i < list.Count; i++) _store.SetCategory(list[i], was[i]);
                _store.Save();
            });
        }

        // ---------------------------------------------------------------- comparison
        /// <summary>The same-length period just before. For a period ending today, the previous period is cut
        /// off at the same time of day, so a half-finished day is compared fairly. Null for "all time".</summary>
        public Comparison GetComparison(string start, string end, DateTime now)
        {
            if (string.IsNullOrEmpty(start)) return null;
            _tracker.Commit();
            DateTime s = Fmt.ParseDay(start), e = string.IsNullOrEmpty(end) ? Tracker.LogicalDay(now, DayStartHour) : Fmt.ParseDay(end);
            int n = (int)(e - s).TotalDays + 1;
            if (n < 1) return null;
            DateTime ps = s.AddDays(-n), pe = e.AddDays(-n);
            if (!Recorded(ps, pe)) return null;   // nothing, or too little, recorded back then

            bool live = e == Tracker.LogicalDay(now, DayStartHour);
            string cutDay = Fmt.Iso(pe);
            int shift = DayStartHour;
            double cutoff = (now - Tracker.LogicalDay(now, shift).AddHours(shift)).TotalHours;   // hours into the day
            var c = new Comparison();
            foreach (UsageRow r in _store.Rows(Fmt.Iso(s), Fmt.Iso(e))) c.Current += r.Seconds;
            var meta = _store.GetApps();
            foreach (UsageRow r in _store.Rows(Fmt.Iso(ps), Fmt.Iso(pe)))
            {
                double secs = live && r.Day == cutDay ? UpTo(r, shift, cutoff) : r.Seconds;
                if (secs <= 0) continue;
                c.Previous += secs;
                double v;
                c.PrevApps.TryGetValue(r.Exe, out v); c.PrevApps[r.Exe] = v + secs;
                string ck = Categories.KeyOf(RowCategory(meta, r));
                c.PrevCats.TryGetValue(ck, out v); c.PrevCats[ck] = v + secs;
            }
            c.Label = n == 1 ? (live ? "vs yesterday at this time" : "vs the day before")
                    : n == 7 ? "vs the 7 days before" : "vs the " + n.ToString(Fmt.Inv) + " days before";
            return c;
        }

        /// <summary>Whether a period is worth comparing with: recording had started by then, but for a fifth of its days at most
        /// (a week installed on its last evening would make every number after it look like a leap).</summary>
        bool Recorded(DateTime start, DateTime end)
        {
            string first = _store.FirstDay();
            if (first == null) return false;
            int days = (int)(end - start).TotalDays + 1, missing = (int)(Fmt.ParseDay(first) - start).TotalDays;
            return missing <= 0 || (missing < days && missing * 5 <= days);
        }

        /// <summary>A row's seconds up to <paramref name="cutoff"/> hours into its day: an hour the cut falls in counts in part.</summary>
        static double UpTo(UsageRow r, int shift, double cutoff)
        {
            int li = (r.Hour - shift + 24) % 24;
            return li + 1 <= cutoff ? r.Seconds : li < cutoff ? r.Seconds * (cutoff - li) : 0;
        }

        // ---------------------------------------------------------------- daily limits
        readonly Dictionary<string, bool> _notified = new Dictionary<string, bool>();
        string _notifiedDay;
        const char LimitsShownSep = ';';

        static string KeyName(Dictionary<string, AppInfo> meta, string key)
        {
            if (Categories.IsKey(key)) return Categories.NameOf(key) + " (category)";
            if (SiteKey.Is(key)) return SiteKey.NameOf(key) + " (website)";
            AppInfo a;
            return (meta.TryGetValue(key, out a) ? a : new AppInfo { Exe = key }).DisplayName;
        }

        /// <summary>key = exe, "cat:Name" or "site:Name"; duration like "2h" or empty to remove; scope = every day,
        /// LimitScope.Weekdays or Weekends.</summary>
        public void SetLimit(string key, string duration, string scope = LimitScope.All)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new UserException("Pick an app, website or category.");
            key = Categories.IsKey(key) ? Categories.KeyOf(Categories.Clean(Categories.NameOf(key)))
                : SiteKey.Is(key) ? SiteKey.Of(SiteKey.NameOf(key).Trim()) : CleanExe(key);
            if (key == Categories.Prefix || key == SiteKey.Prefix) throw new UserException("Pick an app, website or category.");
            double secs = string.IsNullOrWhiteSpace(duration) ? 0 : ParseDuration(duration);
            if (secs > 24 * 3600) throw new UserException("A day only has 24 hours.");
            if (secs > 0 && secs < 60) throw new UserException("Limits must be at least 1 minute.");
            // the first limit starts the "within your limits" streak today: the days before it had none to keep
            if (secs > 0 && _store.GetLimitRules().Count == 0)
            {
                string from = Fmt.Iso(Today);
                // the badges too, from the very first limit on; whoever had limits, or earned these, before that keeps every day
                bool first = _store.GetSettings().LimitsFrom == null && !_store.HasMilestone("badge|limits|1") && !_store.HasMilestone("badge|underbudget|1")
                             && !_store.HasMilestone("badge|closeshave|1");
                _store.EditSettings(s => { s.LimitsFrom = from; if (first) s.LimitBadgesFrom = from; });
            }
            _store.SetLimit(key, secs, scope);
            _tracker.Reload();   // a website with a limit keeps its name (SiteNames)
            _store.Save();
        }

        /// <summary>The limits a key has for weekdays or weekends only, "1h 00m on weekdays, 3h 00m on weekends", or "": they
        /// replace the every-day one, which is the one the details pages show and set.</summary>
        public string DayLimitsText(string key)
        {
            var parts = new List<string>();
            foreach (LimitRule l in _store.GetLimitRules())
                if (l.Scope != LimitScope.All && string.Equals(l.Key, key, StringComparison.OrdinalIgnoreCase))
                    parts.Add(Fmt.Dur(l.Seconds) + " on " + LimitScope.Labels[LimitScope.IndexOf(l.Scope)].ToLowerInvariant());
            return string.Join(", ", parts.ToArray());
        }

        /// <summary>Every limit with today's usage, sorted by name then scope. Today says whether it is the one that
        /// holds today (a weekday or weekend limit replaces the every-day one on its days).</summary>
        public List<LimitStatus> GetLimitStatuses(DateTime today)
        {
            _tracker.Commit();
            var meta = _store.GetApps();
            var rules = _store.GetLimitRules();
            var used = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);   // a site's name is spelt as its title gave it
            string d = Fmt.Iso(today);
            foreach (UsageRow r in _store.Rows(d, d))
            {
                foreach (string k in new[] { r.Exe, Categories.KeyOf(RowCategory(meta, r)) })
                {
                    double cur;
                    used.TryGetValue(k, out cur);
                    used[k] = cur + r.Seconds;
                }
            }
            AddSiteTime(used, _store.StatSums(d, d, StatKeys.Prefix(StatKeys.Site)));
            var list = new List<LimitStatus>();
            foreach (LimitRule l in rules)
            {
                double u;
                used.TryGetValue(l.Key, out u);
                bool holds = LimitScope.Applies(l.Scope, today)
                             && (l.Scope != LimitScope.All || !rules.Exists(o => o.Key == l.Key && o.Scope != LimitScope.All && LimitScope.Applies(o.Scope, today)));
                list.Add(new LimitStatus { Key = l.Key, Scope = l.Scope, Today = holds, Name = KeyName(meta, l.Key), LimitSeconds = l.Seconds, UsedSeconds = u });
            }
            list.Sort((a, b) =>
            {
                int c = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                return c != 0 ? c : LimitScope.IndexOf(a.Scope).CompareTo(LimitScope.IndexOf(b.Scope));
            });
            return list;
        }

        /// <summary>Adds site|exe|name stats to used under "site:name": one website across every browser.</summary>
        static void AddSiteTime(Dictionary<string, double> used, Dictionary<string, double> siteStats)
        {
            foreach (var kv in siteStats)
            {
                string[] p = kv.Key.Split(Sep);
                if (p.Length < 3) continue;
                string k = SiteKey.Of(p[2]);
                double cur;
                used.TryGetValue(k, out cur);
                used[k] = cur + kv.Value;
            }
        }

        /// <summary>Limits that have just been reached today (each reported once per day and limit value, also after a restart).</summary>
        public List<LimitStatus> NewlyReachedLimits(DateTime now)
        {
            DateTime lday = Tracker.LogicalDay(now, DayStartHour);
            string day = Fmt.Iso(lday);
            if (day != _notifiedDay)
            {
                _notified.Clear(); _notifiedDay = day;
                string[] shown = _store.GetSettings().LimitsShown.Split(LimitsShownSep);
                if (shown[0] == day) for (int i = 1; i < shown.Length; i++) _notified[shown[i]] = true;
            }
            var result = new List<LimitStatus>();
            foreach (LimitStatus st in GetLimitStatuses(lday))
            {
                string k = st.Key + "|" + st.Scope + "|" + st.LimitSeconds.ToString("0", Fmt.Inv);
                if (st.Over && !_notified.ContainsKey(k)) { _notified[k] = true; result.Add(st); }
            }
            if (result.Count > 0)
            {
                string all = day + LimitsShownSep + string.Join(LimitsShownSep.ToString(), new List<string>(_notified.Keys).ToArray());
                _store.EditSettings(s => s.LimitsShown = all);
                _store.Save();
            }
            return result;
        }

        // ---------------------------------------------------------------- timeline
        public List<Segment> GetTimeline(string day)
        {
            _tracker.Commit();
            return _store.Segments(Fmt.Iso(Fmt.ParseDay(day)));
        }

        // ---------------------------------------------------------------- weekly recap
        /// <summary>The week (Monday to Sunday) of a day, as the Monday recap shows it.</summary>
        public Recap GetRecap(DateTime weekStart) { return GetRecap("week", weekStart); }

        /// <summary>The kinds of period Insights > Reports offers, in order.</summary>
        public static readonly string[] RecapKinds = { "day", "week", "month", "year" };

        /// <summary>The day, week (Monday to Sunday), month or year that has <paramref name="day"/> in it.</summary>
        public static void RecapRange(string kind, DateTime day, out DateTime start, out DateTime end)
        {
            day = day.Date;
            switch (kind)
            {
                case "day": start = end = day; break;
                case "week": start = MondayOf(day); end = start.AddDays(6); break;
                case "month": start = new DateTime(day.Year, day.Month, 1); end = start.AddMonths(1).AddDays(-1); break;
                case "year": start = new DateTime(day.Year, 1, 1); end = new DateTime(day.Year, 12, 31); break;
                default: throw new ArgumentException("no period kind " + kind);
            }
        }

        /// <summary>A day in the period <paramref name="delta"/> periods of this kind away (‹ and › in Reports).</summary>
        public static DateTime RecapStep(string kind, DateTime day, int delta)
        {
            DateTime s, e;
            RecapRange(kind, day, out s, out e);
            switch (kind)
            {
                case "day": return s.AddDays(delta);
                case "week": return s.AddDays(7 * delta);
                case "month": return s.AddMonths(delta);
                default: return s.AddYears(delta);
            }
        }

        /// <summary>
        /// A day, week, month or year at a glance (Insights > Reports; the Monday recap is last week). A period still
        /// running counts up to now and is compared with the one before up to the same point (its last day cut off at this
        /// time of day), so neither a half-finished week nor a half-finished day is set against a whole one.
        /// </summary>
        public Recap GetRecap(string kind, DateTime day)
        {
            DateTime s, e, today = Today;
            RecapRange(kind, day, out s, out e);
            DateTime last = e < today ? e : today;
            var r = new Recap { Kind = kind, Start = Fmt.Iso(s), End = Fmt.Iso(e), Running = s <= today && today <= e };
            if (last < s) { r.PrevLabel = ""; return r; }   // all in the future: nothing yet
            r.DaysCounted = (last - s).Days + 1;
            string a = Fmt.Iso(s), b = Fmt.Iso(last);
            Summary sum = GetSummary(a, b);
            Summary cats = GetSummary(a, b, true);
            r.Total = sum.Total;
            r.DailyAvg = sum.DailyAvg;   // over the days since recording began, as in the main window

            string[] before = { "the day before", "the week before", "the month before", "the year before" };
            string[] samePoint = { "", "the same point last week", "the same point last month", "the same point last year" };
            int k = Array.IndexOf(RecapKinds, kind);
            DateTime now = Clock();   // on another day only in a test or a picture with a made-up day: today as a whole day then
            if (Tracker.LogicalDay(now, DayStartHour) != today) now = today.AddHours(DayStartHour + 24).AddSeconds(-1);
            if (kind == "day" && r.Running)
            {
                Comparison c = GetComparison(a, b, now);
                r.PrevTotal = c != null ? c.Previous : 0;
                r.PrevLabel = c != null ? "vs yesterday at this time" : "";
            }
            else
            {
                DateTime ps, pe;
                RecapRange(kind, RecapStep(kind, s, -1), out ps, out pe);
                DateTime plast = r.Running ? ps.AddDays(r.DaysCounted - 1) : pe;
                bool cut = r.Running && plast <= pe;   // a longer month's last days have no match: the whole month before then
                if (plast > pe) plast = pe;
                int shift = DayStartHour;
                double cutoff = (now - today.AddHours(shift)).TotalHours;
                string cutDay = Fmt.Iso(plast);
                foreach (UsageRow row in _store.Rows(Fmt.Iso(ps), cutDay))
                    r.PrevTotal += cut && row.Day == cutDay ? UpTo(row, shift, cutoff) : row.Seconds;
                r.PrevLabel = Recorded(ps, plast) ? "vs " + (r.Running ? samePoint[k] : before[k]) : "";
            }

            for (int i = 0; i < sum.Apps.Count && i < 5; i++) r.TopApps.Add(sum.Apps[i]);
            for (int i = 0; i < cats.Apps.Count && i < 3; i++) r.TopCategories.Add(cats.Apps[i]);
            if (kind != "day")
            {
                if (sum.Kind == "day")
                {
                    foreach (Bucket bk in sum.Buckets)
                        if (bk.Total > 0 && (r.BusiestDay == null || bk.Total > r.BusiestDay.Seconds)) r.BusiestDay = new DayTotal { Day = bk.Key, Seconds = bk.Total };
                }
                else
                {
                    // a year's chart has weeks: add the days up here, the way the summary counts them (apps no longer tracked too)
                    var perDay = new Dictionary<string, double>(StringComparer.Ordinal);
                    foreach (UsageRow row in _store.Rows(a, b))
                    {
                        double t; perDay.TryGetValue(row.Day, out t); perDay[row.Day] = t + row.Seconds;
                    }
                    foreach (var kv in perDay)
                        if (kv.Value > 0 && (r.BusiestDay == null || kv.Value > r.BusiestDay.Seconds
                            || (kv.Value == r.BusiestDay.Seconds && string.CompareOrdinal(kv.Key, r.BusiestDay.Day) < 0)))
                            r.BusiestDay = new DayTotal { Day = kv.Key, Seconds = kv.Value };
                }
            }
            string ld;
            r.LongestSession = _store.LongestSegment(a, b, out ld);
            r.LongestSessionDay = ld;
            if (r.LongestSession != null) r.LongestSessionName = KeyName(_store.GetApps(), r.LongestSession.Exe);
            return r;
        }

        /// <summary>The period's name: "Monday, December 7", "Dec 7 – 13", "December 2026", "2026".</summary>
        public static string RecapTitle(Recap r)
        {
            var cul = System.Globalization.CultureInfo.CurrentCulture;
            DateTime s = Fmt.ParseDay(r.Start), e = Fmt.ParseDay(r.End);
            switch (r.Kind)
            {
                case "day": return s.ToString("dddd, MMMM d, yyyy", cul);
                case "week": return Fmt.ShortDay(s) + " \u2013 " + Fmt.ShortDay(e) + (e.Year != s.Year ? ", " + e.Year.ToString(cul) : ", " + s.Year.ToString(cul));
                case "month": return s.ToString("MMMM yyyy", cul);
                default: return s.Year.ToString(cul);
            }
        }

        public const int RecapHour = 8;   // the recap appears from Monday 8 AM

        /// <summary>Last week's recap, from Monday morning on, if it hasn't been shown yet this week
        /// (and there is something to show). If the PC was off Monday morning it shows the next time we run.</summary>
        public Recap DueRecap(DateTime now)
        {
            if (now < MondayOf(now).AddHours(RecapHour)) return null;
            string thisWeek = Fmt.Iso(MondayOf(now));
            if (_store.GetSettings().RecapWeek == thisWeek) return null;
            Recap r = GetRecap(MondayOf(now).AddDays(-7));
            if (r.Total < 60) { MarkRecapShown(now); return null; }
            return r;
        }

        public void MarkRecapShown(DateTime now)
        {
            _store.SetRecapWeek(Fmt.Iso(MondayOf(now)));
            _store.Save();
        }

        // ---------------------------------------------------------------- records and streaks
        public Records GetRecords(DateTime today)
        {
            _tracker.Commit();
            var meta = _store.GetApps();
            var rules = _store.GetLimitRules();
            var dayTotals = new SortedDictionary<string, double>(StringComparer.Ordinal);
            var dayKeys = new Dictionary<string, Dictionary<string, double>>();   // day -> exe / cat: / site: -> seconds (a site's name is spelt as its title gave it)
            var appTotals = new Dictionary<string, double>();
            var dayApps = new Dictionary<string, Dictionary<string, double>>();   // day -> exe -> seconds
            foreach (UsageRow r in _store.Rows(null, Fmt.Iso(today)))
            {
                double cur;
                Dictionary<string, double> da;
                if (!dayApps.TryGetValue(r.Day, out da)) { da = new Dictionary<string, double>(); dayApps[r.Day] = da; }
                da.TryGetValue(r.Exe, out cur); da[r.Exe] = cur + r.Seconds;
                dayTotals.TryGetValue(r.Day, out cur); dayTotals[r.Day] = cur + r.Seconds;
                appTotals.TryGetValue(r.Exe, out cur); appTotals[r.Exe] = cur + r.Seconds;
                if (rules.Count > 0)
                {
                    Dictionary<string, double> m;
                    if (!dayKeys.TryGetValue(r.Day, out m)) { m = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); dayKeys[r.Day] = m; }
                    foreach (string k in new[] { r.Exe, Categories.KeyOf(RowCategory(meta, r)) })
                    {
                        m.TryGetValue(k, out cur); m[k] = cur + r.Seconds;
                    }
                }
            }

            bool siteLimits = false;
            foreach (LimitRule l in rules) if (SiteKey.Is(l.Key)) siteLimits = true;
            if (siteLimits)
                foreach (var e in _store.StatsByDay(null, Fmt.Iso(today), StatKeys.Prefix(StatKeys.Site)))
                {
                    Dictionary<string, double> m;
                    if (!dayKeys.TryGetValue(e.Key, out m)) { m = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); dayKeys[e.Key] = m; }
                    string[] p = e.Value.Key.Split(Sep);
                    if (p.Length < 3) continue;
                    double cur;
                    m.TryGetValue(SiteKey.Of(p[2]), out cur); m[SiteKey.Of(p[2])] = cur + e.Value.Value;
                }

            var rec = new Records { HasLimits = rules.Count > 0 };
            foreach (var kv in dayTotals)
            {
                rec.AllTime += kv.Value;
                if (kv.Value >= 60) rec.DaysTracked++;
                if (rec.BusiestDay == null || kv.Value > rec.BusiestDay.Seconds) rec.BusiestDay = new DayTotal { Day = kv.Key, Seconds = kv.Value };
            }
            var days = new List<KeyValuePair<string, double>>(dayTotals);
            days.Sort((x, y) => y.Value != x.Value ? y.Value.CompareTo(x.Value) : string.CompareOrdinal(y.Key, x.Key));
            for (int i = 0; i < days.Count && i < 5; i++)
            {
                if (days[i].Value < 60) break;
                string top = null; double best = 0;
                foreach (var a in dayApps[days[i].Key]) if (a.Value > best) { best = a.Value; top = a.Key; }
                rec.TopDays.Add(new DayRecord { Day = days[i].Key, Seconds = days[i].Value, TopApp = top == null ? null : KeyName(meta, top) });
            }
            foreach (var kv in appTotals)
                if (rec.MostUsedApp == null || kv.Value > rec.MostUsedApp.Seconds)
                    rec.MostUsedApp = new AppTotal { Exe = kv.Key, Name = KeyName(meta, kv.Key), Seconds = kv.Value };
            string ld;
            rec.LongestSession = _store.LongestSegment(null, Fmt.Iso(today), out ld);
            rec.LongestSessionDay = ld;
            if (rec.LongestSession != null) rec.LongestSessionName = KeyName(meta, rec.LongestSession.Exe);

            foreach (FocusRecord f in _store.GetFocus()) if (f.Completed) { rec.FocusSessions++; rec.FocusSeconds += f.Focused; }

            string first = _store.FirstDay();
            if (first == null) return rec;
            DateTime d0 = Fmt.ParseDay(first);
            int runOk = 0, runActive = 0;
            string limitsFrom = _store.GetSettings().LimitsFrom;
            for (DateTime d = d0; d <= today; d = d.AddDays(1))
            {
                string key = Fmt.Iso(d);
                double tot;
                dayTotals.TryGetValue(key, out tot);
                bool active = tot >= 60;
                bool ok = true;
                Dictionary<string, double> m;
                if (rec.HasLimits && dayKeys.TryGetValue(key, out m))
                    foreach (var lim in LimitScope.ForDay(rules, d)) { double u; if (m.TryGetValue(lim.Key, out u) && u > lim.Value) { ok = false; break; } }   // exactly the limit is within it, as in the game
                if (limitsFrom != null && string.CompareOrdinal(key, limitsFrom) < 0) ok = false;   // no limits yet
                runOk = ok ? runOk + 1 : 0;
                // today with no use yet doesn't break the active streak
                runActive = active ? runActive + 1 : (d == today ? runActive : 0);
                rec.BestStreak = Math.Max(rec.BestStreak, runOk);
                rec.BestActiveStreak = Math.Max(rec.BestActiveStreak, runActive);
            }
            rec.CurrentStreak = rec.HasLimits ? runOk : 0;
            if (!rec.HasLimits) rec.BestStreak = 0;
            rec.ActiveStreak = runActive;
            return rec;
        }

        // ---------------------------------------------------------------- backups
        public bool AutoBackup(DateTime today) { bool made = _store.AutoBackup(today); if (made) NoteBackup(today); return made; }
        public List<string> ListBackups() { return _store.ListBackups(); }
        /// <summary>The copies made just before a delete or a restore, newest first, and when each was made.</summary>
        public List<string> ListSafetyCopies() { return _store.SafetyCopies(); }
        public DateTime SafetyCopyTime(string name) { return _store.SafetyCopyTime(name); }
        public void BackupNow(DateTime today) { string day = Fmt.Iso(today); _store.CreateBackup(day); _store.CopyBackupOut(day); NoteBackup(today); }

        /// <summary>A backup made on World Backup Day (31 March) is remembered for its badge.</summary>
        void NoteBackup(DateTime day) { if (day.Month == 3 && day.Day == 31) _store.AddMilestone("flag|backupday"); }

        /// <summary>The player card was saved as an image (the "Say Cheese" badge).</summary>
        public void NoteExported() { _store.AddMilestone("flag|export"); _store.Save(); }   // for the "Paper Trail" badge
        public void NoteCardSaved() { _store.AddMilestone("flag|card"); _store.Save(); }

        /// <summary>The folder you picked for an extra copy of each backup ("" = off).</summary>
        public string BackupCopy { get { return _store.GetSettings().BackupCopy ?? ""; } }

        /// <summary>Also copy every backup to a folder (into its "Time Tracker backups" subfolder); "" turns it off.
        /// Turning it on copies the newest backup straight away.</summary>
        public void SetBackupCopy(string folder)
        {
            folder = (folder ?? "").Trim().TrimEnd('\\', '/');
            if (folder.Length > 0)
            {
                string full;
                try { full = Path.GetFullPath(folder); }
                catch (Exception) { throw new UserException("That isn't a folder Time Tracker can use."); }
                if (!Directory.Exists(full)) throw new UserException("That folder doesn't exist.");
                char sep = Path.DirectorySeparatorChar;
                string data = Path.GetFullPath(_store.Dir).TrimEnd(sep) + sep;
                if ((full.TrimEnd(sep) + sep).StartsWith(data, StringComparison.OrdinalIgnoreCase))
                    throw new UserException("Pick a folder outside Time Tracker's own data folder: the point is a second place.");
                folder = full;
            }
            string f = folder;
            _store.EditSettings(s => s.BackupCopy = f);
            if (f.Length == 0) return;
            List<string> have = _store.ListBackups();
            if (have.Count == 0) { _store.CreateBackup(Fmt.Iso(_today())); have = _store.ListBackups(); }
            string err = have.Count > 0 ? _store.CopyBackupOut(have[0]) : null;
            if (err != null) throw new UserException("The folder is saved, but copying to it failed: " + err);
        }

        /// <summary>The copies in the extra folder, newest first.</summary>
        public List<string> ListBackupCopies() { return _store.ListCopies(); }
        public string BackupCopyRoot { get { return _store.CopyRoot; } }
        public string BackupCopyError { get { return _store.CopyError; } }

        public void RestoreBackup(string name)
        {
            _tracker.Commit();
            _store.RestoreBackup(name);
            DropUndo();
            _tracker.DataReplaced();
            _tracker.Reload();
        }

        // ---------------------------------------------------------------- settings
        public SettingsView GetSettings()
        {
            Settings s = _store.GetSettings();
            var v = new SettingsView { IdleMinutes = s.IdleMinutes, TrackTitles = s.TrackTitles };
            try { v.Autostart = GetAutostart != null && GetAutostart(); }
            catch (Exception ex) { Log.Error("read autostart failed", ex); }

            var apps = _store.GetApps();
            var ignored = new List<string>(_store.IgnoredSet());
            ignored.Sort(string.CompareOrdinal);
            foreach (string exe in ignored)
            {
                AppInfo a;
                v.IgnoredApps.Add(new AppTotal
                {
                    Exe = exe,
                    Name = (apps.TryGetValue(exe, out a) ? a : new AppInfo { Exe = exe }).DisplayName,
                    Ignored = true
                });
            }
            return v;
        }

        public void UpdateSettings(int? idleMinutes, bool? trackTitles, bool? autostart)
        {
            if (idleMinutes.HasValue) _store.SetIdleMinutes(idleMinutes.Value);
            if (trackTitles.HasValue) _store.SetTrackTitles(trackTitles.Value);
            _store.Save();
            _tracker.Reload();
            if (autostart.HasValue && SetAutostart != null) SetAutostart(autostart.Value);
        }
    }
}
