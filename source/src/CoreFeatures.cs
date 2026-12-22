using System;
using System.Collections.Generic;
using System.Text;

namespace TimeTracker
{
    /// <summary>Focus sessions, summaries, search, websites/documents, input stats, games, day length, milestones.</summary>
    public sealed partial class Service
    {
        static readonly char Sep = UsageStore.Sep;

        string AppName(Dictionary<string, AppInfo> meta, string exe)
        {
            AppInfo a;
            return (meta.TryGetValue(exe, out a) ? a : new AppInfo { Exe = exe }).DisplayName;
        }

        // ================================================================ settings for the new features
        public void UpdateSettings2(int? dayStartHour, bool? mediaActive, bool? trackSites, bool? trackDocs, bool? inputStats, int? summaryHour)
        {
            if (dayStartHour.HasValue && (dayStartHour < 0 || dayStartHour > 6)) throw new UserException("The day can start between midnight and 6 AM.");
            if (summaryHour.HasValue && (summaryHour < -1 || summaryHour > 23)) throw new UserException("Pick a time for the summary.");
            _store.EditSettings(s =>
            {
                if (dayStartHour.HasValue) s.DayStartHour = dayStartHour.Value;
                if (mediaActive.HasValue) s.MediaActive = mediaActive.Value;
                if (trackSites.HasValue) s.TrackSites = trackSites.Value;
                if (trackDocs.HasValue) s.TrackDocs = trackDocs.Value;
                if (inputStats.HasValue) s.InputStats = inputStats.Value;
                if (summaryHour.HasValue) s.SummaryHour = summaryHour.Value;
            });
            _store.Save();
            _tracker.Reload();
            var h = SettingsChanged;
            if (h != null) h();
        }

        /// <summary>Raised after settings change (the app uses it to start/stop the input hooks and to resize the window).</summary>
        public event Action SettingsChanged;

        /// <summary>A restored backup brought its own settings: the input hooks, the shortcut key and the window size follow them.</summary>
        public void SettingsRestored() { var h = SettingsChanged; if (h != null) h(); }

        // ================================================================ apps inside a category
        /// <summary>The apps whose time makes up a category in a day range, biggest first. RuleSeconds is the part
        /// counted here by a title rule: moving the app to another category doesn't move that part.</summary>
        public List<CategoryApp> AppsInCategory(string category, string start, string end)
        {
            _tracker.Commit();
            category = Categories.NameOf(category);
            var meta = _store.GetApps();
            var byExe = new Dictionary<string, CategoryApp>(StringComparer.Ordinal);
            foreach (UsageRow r in _store.Rows(start, end))
            {
                if (!string.Equals(RowCategory(meta, r), category, StringComparison.OrdinalIgnoreCase)) continue;
                CategoryApp a;
                if (!byExe.TryGetValue(r.Exe, out a)) { a = new CategoryApp { Exe = r.Exe, Name = AppName(meta, r.Exe), Category = CategoryOf(meta, r.Exe) }; byExe[r.Exe] = a; }
                a.Seconds += r.Seconds;
                if (!string.IsNullOrEmpty(r.Cat)) a.RuleSeconds += r.Seconds;
            }
            var list = new List<CategoryApp>(byExe.Values);
            list.Sort((x, y) => y.Seconds.CompareTo(x.Seconds));
            return list;
        }

        // ================================================================ the hours on the day's chart
        /// <summary>The day's chart and timeline follow the hours used (on), or keep every hour in its place (off).</summary>
        public void SetFitHours(bool on)
        {
            _store.EditSettings(s => s.FitHours = on);
            _store.Save();
        }

        /// <summary>Hours drawn narrower on the hourly chart and timeline. start -1 turns it off.</summary>
        public void SetNightHours(int start, int end)
        {
            if (start < -1 || start > 23 || end < 0 || end > 23) throw new UserException("Pick an hour between 12 AM and 11 PM.");
            if (start >= 0 && start == end) throw new UserException("Night hours need a different start and end time.");
            _store.EditSettings(s => { s.NightStart = start; s.NightEnd = end; });
            _store.Save();
        }

        /// <summary>The axis for the hourly chart and timeline of a day: fitted to the hours used in it (its whole summary, not
        /// one narrowed to a category, or the hours would move with the filter), else from the night-hours setting.</summary>
        public HourAxis GetHourAxis(Summary day)
        {
            Settings s = _store.GetSettings();
            HourAxis fit = null;
            if (s.FitHours && day != null && day.Kind == "hour" && day.Buckets.Count == 24)
            {
                var used = new double[24];
                foreach (Bucket b in day.Buckets) used[((int.Parse(b.Key, Fmt.Inv) - s.DayStartHour) % 24 + 24) % 24] += b.Total;
                double until = -1;
                if (day.Start == Fmt.Iso(Today)) foreach (Segment g in _store.Segments(day.Start)) until = Math.Max(until, g.End - s.DayStartHour * 3600.0);
                fit = HourAxis.Fit(s.DayStartHour, used, until);
            }
            return fit ?? new HourAxis(s.DayStartHour, s.NightStart, s.NightEnd);
        }

        // ================================================================ chart folding
        /// <summary>Fold the hourly chart away on the main window (the timeline stays), giving the app list its room.</summary>
        public void SetChartFolded(bool folded)
        {
            _store.EditSettings(s => { s.ChartFolded = folded; });
            _store.Save();
        }

        // ================================================================ window placement and last view
        /// <summary>Where the main window was ("x,y,w,h,scale,maximized"). Not written at once: the tracker's
        /// next background flush saves it, so dragging the window never waits on the disk.</summary>
        public void SetWindowPlacement(string placement)
        {
            _store.EditSettings(s => { s.WindowPlacement = string.IsNullOrEmpty(placement) ? null : placement; });
        }

        /// <summary>The main window's range and grouping ("7,categories"), restored at the next start.</summary>
        public void SetLastView(string view)
        {
            _store.EditSettings(s => { s.LastView = string.IsNullOrEmpty(view) ? null : view; });
        }

        /// <summary>The Progress window's size ("w,h" in 96-DPI px), saved by the next background flush like the placement.</summary>
        public void SetProgressSize(string size)
        {
            _store.EditSettings(s => { s.ProgressSize = string.IsNullOrEmpty(size) ? null : size; });
        }

        public string WindowPlacement { get { return _store.GetSettings().WindowPlacement; } }
        public string ProgressSize { get { return _store.GetSettings().ProgressSize; } }
        public string LastView { get { return _store.GetSettings().LastView; } }

        // ================================================================ window size
        /// <summary>The sizes offered in Settings, in percent of normal (on top of Windows' own display scaling).</summary>
        public static readonly int[] UiScales = { 90, 100, 110, 120, 130, 150, 175, 200 };

        public void SetUiScale(int percent)
        {
            if (Array.IndexOf(UiScales, percent) < 0) throw new UserException("Pick one of the listed sizes.");
            _store.EditSettings(s => s.UiScale = percent);
            _store.Save();
            var h = SettingsChanged;
            if (h != null) h();
        }

        // ================================================================ shortcut key for the quick glance
        /// <summary>Whether Ctrl+Alt+T opens the tray's quick glance from any app. Off by default; the app registers
        /// the key when it is on (never in tests: this only stores the choice).</summary>
        public bool GlanceHotkey { get { return _store.GetSettings().GlanceHotkey; } }

        public void SetGlanceHotkey(bool on)
        {
            _store.EditSettings(s => s.GlanceHotkey = on);
            _store.Save();
            var h = SettingsChanged;
            if (h != null) h();
        }

        // ---------------------------------------------------------------- tidy history
        /// <summary>How long window titles are kept, in whole months (Settings > Data); 0 = for ever.</summary>
        public static readonly int[] TitleMonthsChoices = { 0, 1, 3, 6, 12 };
        string _tidiedDay;

        public int TitleMonths { get { return _store.GetSettings().TitleMonths; } }

        /// <summary>Whether keeping titles for this long forgets some that are kept now.</summary>
        public bool ForgetsTitles(int months) { return months > 0 && (TitleMonths == 0 || months < TitleMonths); }

        public void SetTitleMonths(int months)
        {
            if (Array.IndexOf(TitleMonthsChoices, months) < 0) throw new UserException("Pick one of the choices.");
            if (ForgetsTitles(months)) { _tracker.Commit(); _store.CreateBackup(UsageStore.BeforeDelete, true); }
            _store.EditSettings(s => s.TitleMonths = months);
            _store.Save();
            _tidiedDay = null;   // the next chore tidies right away
        }

        /// <summary>Once a day, when titles are kept for a limited time: forgets the titles of every day before the last
        /// TitleMonths whole months (3 months on December 12 keeps September on). The time stays. Returns the days changed.</summary>
        public int TidyHistory(DateTime now)
        {
            int months = TitleMonths;
            string day = Fmt.Iso(Tracker.LogicalDay(now, DayStartHour));
            if (months <= 0 || day == _tidiedDay) return 0;
            _tidiedDay = day;
            _tracker.Commit();
            DateTime first = new DateTime(now.Year, now.Month, 1).AddMonths(-months);
            int n = _store.ForgetTitles(Fmt.Iso(first));
            if (n > 0) _store.Save();
            return n;
        }

        /// <summary>What the data folder takes on disk, and apart from it the backups.</summary>
        public long DataBytes(out long backups) { return _store.DataBytes(out backups); }

        // ================================================================ year in review notice
        /// <summary>The year whose review should be announced now (Dec 31 evening or the first week of January), or 0.</summary>
        public int DueYearReview(DateTime now)
        {
            int year = now.Month == 12 && now.Day == 31 && now.Hour >= 18 ? now.Year : now.Month == 1 && now.Day <= 7 ? now.Year - 1 : 0;
            if (year == 0 || _store.GetSettings().YearReviewShown >= year) return 0;
            double total = 0;
            foreach (UsageRow r in _store.Rows(year.ToString("0000", Fmt.Inv) + "-01-01", year.ToString("0000", Fmt.Inv) + "-12-31")) total += r.Seconds;
            if (total < 3600) { MarkYearReviewShown(year); return 0; }
            return year;
        }

        public void MarkYearReviewShown(int year) { _store.EditSettings(s => s.YearReviewShown = year); _store.Save(); }

        // ================================================================ title rules
        public List<TitleRule> GetRules() { return _store.GetRules(); }

        public void AddRule(string contains, string exe, string category)
        {
            contains = (contains ?? "").Trim();
            string cat = Categories.Clean(category);
            if (contains.Length == 0) throw new UserException("Type the text the window title should contain.");
            if (contains.Length > 100) throw new UserException("That text is too long (100 characters max).");
            if (cat.Length == 0) throw new UserException("Pick a category.");
            foreach (string d in AllCategories()) if (string.Equals(d, cat, StringComparison.OrdinalIgnoreCase)) { cat = d; break; }
            var rules = _store.GetRules();
            rules.RemoveAll(r => string.Equals(r.Contains, contains, StringComparison.OrdinalIgnoreCase)
                              && string.Equals(r.Exe ?? "", exe ?? "", StringComparison.OrdinalIgnoreCase));
            rules.Add(new TitleRule { Contains = contains, Exe = string.IsNullOrWhiteSpace(exe) ? "" : exe.Trim().ToLowerInvariant(), Category = cat });
            _store.SetRules(rules);
            _store.Save();
            _tracker.Reload();
        }

        public void RemoveRule(int index)
        {
            var rules = _store.GetRules();
            if (index < 0 || index >= rules.Count) return;
            rules.RemoveAt(index);
            _store.SetRules(rules);
            _store.Save();
            _tracker.Reload();
        }

        /// <summary>What the app in front counts as right now (title rules first), or null when nothing is tracked.</summary>
        public string CurrentCategory(out string appName)
        {
            appName = null;
            string[] cur = _tracker.Current;
            if (cur == null || _tracker.State != "active") return null;
            var meta = _store.GetApps();
            appName = AppName(meta, cur[0]);
            foreach (TitleRule r in _store.GetRules()) if (r.Matches(cur[0], cur[1])) return r.Category;
            return CategoryOf(meta, cur[0]);
        }

        // ================================================================ focus sessions
        FocusSession _focus;
        public FocusSession Focus { get { return _focus; } }

        /// <summary>The session one click starts (the tray's quick glance): the Focus page's defaults.</summary>
        public const int QuickFocusMinutes = 25;
        public static readonly string[] DefaultDistractions = { "Social", "Entertainment", "Games" };

        public void StartFocus(int minutes, IEnumerable<string> distracting, DateTime now)
        {
            if (minutes < 1 || minutes > 240) throw new UserException("A focus session can be 1 to 240 minutes.");
            _focus = new FocusSession(now, minutes, distracting);
        }

        /// <summary>Stop early. Returns the summary line, or null if no session was running.</summary>
        public string StopFocus(DateTime now)
        {
            FocusSession f = _focus;
            if (f == null) return null;
            _focus = null;
            if ((now - f.Started).TotalSeconds >= 60) { _store.AddFocus(f.ToRecord(false)); _store.Save(); }
            return f.Summary();
        }

        /// <summary>Call about once a second while a session runs. Returns an event to show, or null.</summary>
        public FocusEvent FocusTick(DateTime now)
        {
            FocusSession f = _focus;
            if (f == null) return null;
            string app;
            string cat = CurrentCategory(out app);
            bool entered = f.Tick(now, app, cat);
            if (f.IsOver(now))
            {
                _focus = null;
                _store.AddFocus(f.ToRecord(true));
                _store.Save();
                return new FocusEvent { Kind = "finished", Text = f.Summary() };
            }
            if (entered) return new FocusEvent { Kind = "distracted", AppName = app, Category = cat };
            return null;
        }

        // ================================================================ end-of-day summary
        /// <summary>Today's summary text if it's due (past the chosen time, not shown yet today), else null.</summary>
        public string DueDaySummary(DateTime now)
        {
            Settings s = _store.GetSettings();
            if (s.SummaryHour < 0) return null;
            DateTime day = Tracker.LogicalDay(now, s.DayStartHour);
            if (s.LastSummaryDay == Fmt.Iso(day)) return null;
            double hoursInto = (now - day.AddHours(s.DayStartHour)).TotalHours;
            double point = (s.SummaryHour - s.DayStartHour + 24) % 24;
            if (hoursInto < point) return null;
            return DaySummaryText(day, now);
        }

        public void MarkDaySummaryShown(DateTime now)
        {
            int shift = DayStartHour;
            _store.EditSettings(s => s.LastSummaryDay = Fmt.Iso(Tracker.LogicalDay(now, shift)));
            _store.Save();
        }

        public string DaySummaryText(DateTime day, DateTime now)
        {
            Summary sum = GetSummary(Fmt.Iso(day), Fmt.Iso(day));
            if (sum.Total < 60) return null;
            var sb = new StringBuilder(Fmt.Dur(sum.Total) + " today");
            Comparison c = GetComparison(Fmt.Iso(day), Fmt.Iso(day), now);
            if (c != null && Math.Abs(c.Delta) >= 60) sb.Append(" (" + (c.Delta > 0 ? "+" : "−") + Fmt.Dur(Math.Abs(c.Delta)) + " vs yesterday at this time)");
            sb.Append(". Top: ");
            for (int i = 0; i < sum.Apps.Count && i < 3; i++)
                sb.Append(i > 0 ? ", " : "").Append(Fmt.Clip(sum.Apps[i].Name, 22)).Append(' ').Append(Fmt.Dur(sum.Apps[i].Seconds));
            sb.Append('.');
            int over = 0, limits = 0;
            foreach (LimitStatus st in GetLimitStatuses(day)) if (st.Today) { limits++; if (st.Over) over++; }
            if (limits > 0) sb.Append(over == 0 ? " All limits kept." : " " + over + (over == 1 ? " limit" : " limits") + " reached.");
            return sb.ToString();
        }

        // ================================================================ websites and documents
        List<NameTime> Details(string kind, string start, string end)
        {
            var meta = _store.GetApps();
            var byName = new Dictionary<string, NameTime>(StringComparer.OrdinalIgnoreCase);
            var apps = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in _store.StatSums(start, end, kind + Sep))
            {
                string[] p = kv.Key.Split(Sep);
                if (p.Length < 3) continue;
                NameTime nt;
                if (!byName.TryGetValue(p[2], out nt)) { nt = new NameTime { Name = p[2] }; byName[p[2]] = nt; apps[p[2]] = new HashSet<string>(); }
                nt.Seconds += kv.Value;
                apps[p[2]].Add(AppName(meta, p[1]));
            }
            var list = new List<NameTime>(byName.Values);
            foreach (NameTime nt in list) { var a = new List<string>(apps[nt.Name]); a.Sort(); nt.Detail = string.Join(", ", a.ToArray()); }
            list.Sort((x, y) => y.Seconds.CompareTo(x.Seconds));
            return list;
        }

        /// <summary>Websites and documents per app (exe), biggest first, for the expandable rows in the app list.
        /// Detail is "site" or "doc". Only apps that have any appear.</summary>
        public Dictionary<string, List<NameTime>> DetailsByApp(string start, string end)
        {
            _tracker.Commit();
            var byApp = new Dictionary<string, Dictionary<string, NameTime>>(StringComparer.Ordinal);
            foreach (string kind in new[] { StatKeys.Site, StatKeys.Doc })
                foreach (var kv in _store.StatSums(start, end, kind + Sep))
                {
                    string[] p = kv.Key.Split(Sep);
                    if (p.Length < 3) continue;
                    Dictionary<string, NameTime> names;
                    if (!byApp.TryGetValue(p[1], out names)) { names = new Dictionary<string, NameTime>(StringComparer.OrdinalIgnoreCase); byApp[p[1]] = names; }
                    NameTime nt;
                    string key = kind + Sep + p[2];
                    if (!names.TryGetValue(key, out nt)) { nt = new NameTime { Name = p[2], Detail = kind }; names[key] = nt; }
                    nt.Seconds += kv.Value;
                }
            var result = new Dictionary<string, List<NameTime>>(StringComparer.Ordinal);
            foreach (var kv in byApp)
            {
                var list = new List<NameTime>(kv.Value.Values);
                list.Sort((x, y) => y.Seconds.CompareTo(x.Seconds));
                result[kv.Key] = list;
            }
            return result;
        }

        public List<NameTime> GetSites(string start, string end) { _tracker.Commit(); return Details(StatKeys.Site, start, end); }
        public List<NameTime> GetDocuments(string start, string end) { _tracker.Commit(); return Details(StatKeys.Doc, start, end); }

        // ================================================================ search
        public List<SearchHit> Search(string text, int limit)
        {
            text = (text ?? "").Trim();
            if (text.Length < 2) throw new UserException("Type at least 2 letters to search.");
            _tracker.Commit();
            var meta = _store.GetApps();
            var hits = _store.SearchTitles(text, limit);
            foreach (SearchHit h in hits) h.AppName = AppName(meta, h.AppName);
            foreach (string kind in new[] { StatKeys.Site, StatKeys.Doc })
                foreach (var e in _store.StatsByDay(null, null, kind + Sep))
                {
                    string[] p = e.Value.Key.Split(Sep);
                    if (p.Length < 3 || p[2].IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    hits.Add(new SearchHit { Day = e.Key, Kind = kind == StatKeys.Site ? "Website" : "Document", AppName = AppName(meta, p[1]), Text = p[2], Seconds = e.Value.Value });
                }
            hits.Sort((a, b) => { int c = string.CompareOrdinal(b.Day, a.Day); return c != 0 ? c : b.Seconds.CompareTo(a.Seconds); });
            if (hits.Count > limit) hits.RemoveRange(limit, hits.Count - limit);
            return hits;
        }

        // ================================================================ input stats
        public InputSummary GetInput(string start, string end)
        {
            var meta = _store.GetApps();
            var r = new InputSummary();
            var ak = new Dictionary<string, double>(); var ac = new Dictionary<string, double>();
            foreach (var kv in _store.StatSums(start, end, StatKeys.Input))
            {
                string[] p = kv.Key.Split(Sep);
                int n;
                switch (p[0])
                {
                    case StatKeys.Keys: r.Keys += kv.Value; break;
                    case StatKeys.LeftClicks: r.LeftClicks += kv.Value; break;
                    case StatKeys.RightClicks: r.RightClicks += kv.Value; break;
                    case StatKeys.MiddleClicks: r.MiddleClicks += kv.Value; break;
                    case StatKeys.Scrolls: r.Scrolls += kv.Value; break;
                    case StatKeys.MouseMm: r.DistanceMm += kv.Value; break;
                    case StatKeys.KeyCode: if (p.Length > 1 && int.TryParse(p[1], out n)) r.KeyCounts[n] = kv.Value; break;
                    case StatKeys.Heat: if (p.Length > 1 && int.TryParse(p[1], out n)) r.Heat[n] = kv.Value; break;
                    case StatKeys.AppKeys: if (p.Length > 1) ak[p[1]] = kv.Value; break;
                    case StatKeys.AppClicks: if (p.Length > 1) ac[p[1]] = kv.Value; break;
                }
            }
            foreach (var kv in ak) r.PerAppKeys.Add(new NameTime { Name = AppName(meta, kv.Key), Seconds = kv.Value });
            foreach (var kv in ac) r.PerAppClicks.Add(new NameTime { Name = AppName(meta, kv.Key), Seconds = kv.Value });
            r.PerAppKeys.Sort((x, y) => y.Seconds.CompareTo(x.Seconds));
            r.PerAppClicks.Sort((x, y) => y.Seconds.CompareTo(x.Seconds));
            return r;
        }

        public void AddInput(DateTime now, Dictionary<string, double> counts)
        {
            if (counts.Count == 0) return;
            _store.AddStats(Fmt.Iso(Tracker.LogicalDay(now, DayStartHour)), counts);
        }

        // ================================================================ games
        internal static readonly HashSet<string> Launchers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "steam.exe", "steamwebhelper.exe", "epicgameslauncher.exe", "galaxyclient.exe", "battle.net.exe", "riotclientservices.exe",
            "ea.exe", "origin.exe", "ubisoftconnect.exe", "upc.exe", "xboxapp.exe", "gamebar.exe", "playnite.desktopapp.exe"
        };

        public const double SessionGap = 15 * 60;   // shorter breaks (alt-tab to Discord, a snack) don't end a play session

        /// <summary>Play sessions of one app, from the timeline (recorded from v1.3 on), newest first.</summary>
        public List<PlaySession> GetPlaySessions(string exe)
        {
            _tracker.Commit();
            // a title rule can make part of an app a game (a stream in the browser): only that part is play
            bool all = CategoryOf(_store.GetApps(), exe) == "Games";
            int shift = DayStartHour;
            var spans = new List<PlaySession>();
            string first = _store.FirstDay();
            if (first == null) return spans;
            for (DateTime d = Fmt.ParseDay(first); d <= Today; d = d.AddDays(1))
            {
                DateTime start = d;   // timeline seconds count from midnight
                foreach (Segment g in _store.Segments(Fmt.Iso(d)))
                    if (g.Exe == exe && (string.IsNullOrEmpty(g.Cat) ? all : g.Cat == "Games")) spans.Add(new PlaySession { Start = start.AddSeconds(g.Start), End = start.AddSeconds(g.End) });
            }
            spans.Sort((a, b) => a.Start.CompareTo(b.Start));
            var merged = new List<PlaySession>();
            foreach (PlaySession p in spans)
            {
                PlaySession last = merged.Count > 0 ? merged[merged.Count - 1] : null;
                if (last != null && (p.Start - last.End).TotalSeconds <= SessionGap) { if (p.End > last.End) last.End = p.End; }
                else merged.Add(new PlaySession { Start = p.Start, End = p.End });
            }
            merged.RemoveAll(p => p.Length < 60);
            merged.Reverse();
            return merged;
        }

        /// <summary>The time in games in a period, most played first: the apps of the Games page, counted the same way.</summary>
        public List<NameTime> GetGameTimes(string start, string end)
        {
            _tracker.Commit();
            var meta = _store.GetApps();
            var sums = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (UsageRow r in _store.Rows(start, end))
            {
                if (Launchers.Contains(r.Exe) || RowCategory(meta, r) != "Games") continue;
                double v;
                sums.TryGetValue(r.Exe, out v);
                sums[r.Exe] = v + r.Seconds;
            }
            var list = new List<NameTime>();
            foreach (var kv in sums) list.Add(new NameTime { Name = AppName(meta, kv.Key), Detail = kv.Key, Seconds = kv.Value });
            list.Sort((a, b) => b.Seconds.CompareTo(a.Seconds));
            return list;
        }

        /// <summary>Every app in the Games category (launchers left out), most played first.</summary>
        public List<GameInfo> GetGames()
        {
            _tracker.Commit();
            var meta = _store.GetApps();
            var games = new Dictionary<string, GameInfo>(StringComparer.Ordinal);
            foreach (UsageRow r in _store.Rows(null, null))
            {
                if (Launchers.Contains(r.Exe) || RowCategory(meta, r) != "Games") continue;
                GameInfo g;
                if (!games.TryGetValue(r.Exe, out g)) { g = new GameInfo { Exe = r.Exe, Name = AppName(meta, r.Exe), FirstDay = r.Day, LastDay = r.Day }; games[r.Exe] = g; }
                g.Total += r.Seconds;
                if (string.CompareOrdinal(r.Day, g.FirstDay) < 0) g.FirstDay = r.Day;
                if (string.CompareOrdinal(r.Day, g.LastDay) > 0) g.LastDay = r.Day;
            }
            var list = new List<GameInfo>(games.Values);
            foreach (GameInfo g in list)
            {
                List<PlaySession> s = GetPlaySessions(g.Exe);
                g.Sessions = s.Count;
                foreach (PlaySession p in s) g.Longest = Math.Max(g.Longest, p.Length);
            }
            list.Sort((a, b) => b.Total.CompareTo(a.Total));
            return list;
        }

        // ================================================================ day length
        public DayLength GetDayLength(string day)
        {
            _tracker.Commit();
            DateTime d = Fmt.ParseDay(day);
            var r = new DayLength();
            double on;
            r.OnSeconds = _store.StatSums(day, day, StatKeys.On).TryGetValue(StatKeys.On, out on) ? on : 0;
            foreach (UsageRow row in _store.Rows(day, day)) r.ActiveSeconds += row.Seconds;
            List<Segment> segs = _store.Segments(day);
            if (segs.Count > 0)
            {
                double a = double.MaxValue, b = 0;
                foreach (Segment g in segs) { a = Math.Min(a, g.Start); b = Math.Max(b, g.End); }
                DateTime start = d;   // timeline seconds count from midnight
                r.First = start.AddSeconds(a);
                r.Last = start.AddSeconds(b);
            }
            return r;
        }

        // ================================================================ milestones
        public static readonly int[] MilestoneHours = { 10, 20, 50, 100, 200, 500, 1000, 2500, 5000 };
        static readonly int[] OldMilestoneHours = { 25, 250 };   // earlier versions' steps, still in milestones.tsv

        /// <summary>Apps that just passed a milestone (e.g. 100 hours). The first time this runs, milestones you
        /// had already passed are remembered quietly, so you don't get a flood of old ones.</summary>
        public List<KeyValuePair<string, int>> NewMilestones()
        {
            _tracker.Commit();
            var meta = _store.GetApps();
            Dictionary<string, double> totals = _store.SecondsByApp();   // every 5 minutes in the background: no copy of every row
            bool seeded = _store.GetSettings().MilestonesSeeded;
            var result = new List<KeyValuePair<string, int>>();
            foreach (var kv in totals)
            {
                AppInfo a;
                if (meta.TryGetValue(kv.Key, out a) && a.Ignored) continue;
                // a step below one already celebrated (e.g. 20h when the app had passed 25h before 20h existed)
                // is filled in quietly: only a new highest milestone is news
                int had = 0;
                foreach (int h in MilestoneHours) if (_store.HasMilestone(kv.Key + "|" + h)) had = Math.Max(had, h);
                foreach (int h in OldMilestoneHours) if (_store.HasMilestone(kv.Key + "|" + h)) had = Math.Max(had, h);
                int best = 0;
                foreach (int h in MilestoneHours)
                {
                    if (kv.Value < h * 3600.0) break;
                    string key = kv.Key + "|" + h;
                    if (_store.HasMilestone(key)) continue;
                    _store.AddMilestone(key);
                    best = h;
                }
                if (best > had && seeded) result.Add(new KeyValuePair<string, int>(AppName(meta, kv.Key), best));
            }
            if (!seeded) _store.EditSettings(s => s.MilestonesSeeded = true);
            _store.Save();
            result.Sort((x, y) => y.Value.CompareTo(x.Value));
            return result;
        }

        // ================================================================ the year calendar (Insights > Calendar)
        /// <summary>Every day of a year with its total, Work and games time, plus the years there is data for.</summary>
        public CalendarYear GetCalendar(int year) { return GetCalendar(year, null); }

        /// <summary>The same for one app (an exe; null: every app). For one app every day counts as its total.</summary>
        public CalendarYear GetCalendar(int year, string exe)
        {
            _tracker.Commit();
            var cy = new CalendarYear { Year = year, Today = Today };
            string first = _store.FirstDay();
            DateTime d0;
            cy.FirstYear = first != null && Fmt.TryParseDay(first, out d0) ? Math.Min(d0.Year, Today.Year) : Today.Year;
            cy.LastYear = Today.Year;
            var meta = _store.GetApps();
            cy.Categories = AllCategories();
            foreach (UsageRow r in _store.Rows(year.ToString("0000", Fmt.Inv) + "-01-01", year.ToString("0000", Fmt.Inv) + "-12-31"))
            {
                if (exe != null && !string.Equals(r.Exe, exe, StringComparison.OrdinalIgnoreCase)) continue;
                CalendarDay cd;   // apps no longer tracked too: what was recorded counts, as on every other page
                if (!cy.Days.TryGetValue(r.Day, out cd)) { cd = new CalendarDay { Day = r.Day }; cy.Days[r.Day] = cd; }
                cd.Total += r.Seconds;
                cd.Add(RowCategory(meta, r), r.Seconds);
            }
            return cy;
        }
    }

    public sealed class CalendarDay
    {
        public string Day;
        public double Total;
        /// <summary>Seconds per category name: every real category, custom ones too.</summary>
        public readonly Dictionary<string, double> ByCategory = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        public void Add(string category, double seconds)
        {
            if (string.IsNullOrEmpty(category)) return;
            double cur;
            ByCategory.TryGetValue(category, out cur);
            ByCategory[category] = cur + seconds;
        }

        /// <summary>The day's seconds in a category, or in all (null).</summary>
        public double Of(string category)
        {
            if (category == null) return Total;
            double v;
            return ByCategory.TryGetValue(category, out v) ? v : 0;
        }
    }

    public sealed class CalendarYear
    {
        public int Year, FirstYear, LastYear;
        public DateTime Today;
        public Dictionary<string, CalendarDay> Days = new Dictionary<string, CalendarDay>(StringComparer.Ordinal);
        /// <summary>A day counts as used with a minute or more.</summary>
        public const double MinSeconds = 60;
        /// <summary>The categories a metric can be (Service.AllCategories, in that order): metric 1 is Categories[0]; 0 is all time.</summary>
        public List<string> Categories = new List<string>();

        /// <summary>The category a metric stands for (null: all time, or a metric past the list).</summary>
        public string CategoryOf(int metric) { return metric >= 1 && metric <= Categories.Count ? Categories[metric - 1] : null; }

        /// <summary>The metric of a category name (0 for all time, and for a name not listed).</summary>
        public int MetricOf(string category)
        {
            int i = Categories.FindIndex(c => string.Equals(c, category, StringComparison.OrdinalIgnoreCase));
            return i < 0 ? 0 : i + 1;
        }

        public double At(DateTime day, int metric)
        {
            CalendarDay cd;
            return Days.TryGetValue(Fmt.Iso(day), out cd) ? cd.Of(CategoryOf(metric)) : 0;
        }

        /// <summary>The shade for a day, 0 (none) to 4, from fixed hour steps: all time 2/5/8 h, one category 1/3/5 h.</summary>
        public static int Level(double seconds, int metric)
        {
            if (seconds < MinSeconds) return 0;
            double h = seconds / 3600;
            double[] steps = metric == 0 ? new[] { 2.0, 5, 8 } : new[] { 1.0, 3, 5 };
            int lv = 1;
            foreach (double s in steps) if (h >= s) lv++;
            return lv;
        }

        /// <summary>Days used, total time, the best day and the longest run of days in a row, for one metric.</summary>
        public void Facts(int metric, out int daysUsed, out double total, out string bestDay, out double bestSeconds, out int longestRun)
        {
            daysUsed = 0; total = 0; bestDay = null; bestSeconds = 0; longestRun = 0;
            int run = 0;
            DateTime end = new DateTime(Year, 12, 31) < Today ? new DateTime(Year, 12, 31) : Today;
            for (DateTime d = new DateTime(Year, 1, 1); d <= end; d = d.AddDays(1))
            {
                double v = At(d, metric);
                total += v;
                if (v >= MinSeconds) { daysUsed++; run++; longestRun = Math.Max(longestRun, run); } else run = 0;
                if (v > bestSeconds) { bestSeconds = v; bestDay = Fmt.Iso(d); }
            }
        }
    }
}
