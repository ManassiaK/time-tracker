using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>The main window, part 2: refreshing and painting the header, hero, list and timeline (MainForm.cs has the layout).</summary>
    public sealed partial class MainForm
    {
        // ------------------------------------------------------------ refresh
        public void RefreshAll(bool forceSlots, bool light)
        {
            if (IsDisposed) return;
            try
            {
                Status st = _svc.GetStatus();
                var cb = StatusChanged;
                if (cb != null) cb(st);
                RenderStatus(st);
                if (_pause.Checked != _tracker.Paused) _pause.SetSilently(_tracker.Paused);
                if (light) { if (_undoUntil != DateTime.MinValue && !Filtering && !UndoShowing) RenderFilterHint(); return; }

                string start, end;
                GetRange(out start, out end);
                Summary data = _svc.GetSummary(start, end, _byCategory);
                _meta = _svc.Store.GetApps();
                _limits = _svc.Store.GetLimits(_day);   // the limits that hold on the day shown
                double now = _clock.Elapsed.TotalSeconds;
                if (forceSlots || _slots.Count == 0 || now - _slotsAt > 30 || _slotsCat != _filterCat)
                {
                    Summary ranked = _mode == "all" ? data : _svc.GetSummary(null, end, _byCategory);
                    var slots = new Dictionary<string, int>();
                    if (_byCategory)
                        foreach (AppTotal a in ranked.Apps) slots[a.Exe] = CategorySlot(Categories.NameOf(a.Exe));   // fixed colour per category
                    else
                    {
                        // the top apps take their category's colour (as the bar above and the tray pop-up show it); a
                        // category's 2nd and 3rd app are each a shade fainter, so they still differ in the chart
                        var perCat = new Dictionary<int, int>();
                        AddSlots(slots, perCat, ranked.Apps);
                        // narrowed to a category: its own top apps too, or they'd be a grey "Other" in their own view
                        if (_filterCat != null) AddSlots(slots, perCat, _svc.GetSummary(start, end, false, _filterCat).Apps);
                    }
                    _slots = slots;
                    _slotsAt = now;
                    _slotsCat = _filterCat;
                }
                _data = data;
                // a category picked in the hero narrows the chart, legend and list; the hero keeps the whole period
                Summary view = _filterCat != null && !_byCategory ? _svc.GetSummary(start, end, false, _filterCat) : data;
                int sel = -1;
                if (_filterBucket != null)
                {
                    for (int i = 0; i < view.Buckets.Count; i++) if (view.Buckets[i].Key == _filterBucket) { sel = i; break; }
                    if (sel < 0 || view.Kind == "day") { _filterBucket = null; sel = -1; }   // e.g. the day rolled over
                }
                _view = view;
                RenderPeriod();
                _cmp = _svc.GetComparison(start, end, DateTime.Now);
                RenderHero(start, end);
                RenderLegend();
                HourAxis axis = _svc.GetHourAxis(data);   // the chart and the timeline must share one axis
                _chart.Axis = axis;
                _timeline.Axis = axis;
                if (_chart.SetData(view, _slots)) { _hero.Slide(); _timeline.Grow(); _list.GrowBars(); }
                _chart.Selected = sel;
                RenderFilterHint();
                ShowHint();
                RenderGame();   // before the list: its rows show each app's milestone from the game's all-time totals
                RenderList();
                RenderTimeline();
                _lastRefreshError = null;
            }
            catch (Exception ex)
            {
                if (ex.ToString() != _lastRefreshError) Log.Error("refresh failed", ex);
                _lastRefreshError = ex.ToString();
                try { _status.Text = "Error: " + Fmt.Clip(ex.Message, 60); } catch { }
            }
        }

        /// <summary>Colour slots for the first of these apps that have none yet.</summary>
        void AddSlots(Dictionary<string, int> slots, Dictionary<int, int> perCat, List<AppTotal> apps)
        {
            for (int i = 0; i < apps.Count && i < Theme.Slots; i++)
            {
                AppInfo info;
                string exe = apps[i].Exe;
                if (slots.ContainsKey(exe)) continue;
                int cat = CategorySlot(_meta.TryGetValue(exe, out info) ? info.CategoryName : Categories.Guess(exe, null)), n;
                perCat.TryGetValue(cat, out n);
                perCat[cat] = n + 1;
                slots[exe] = cat + Theme.ShadeStep * Math.Min(2, n);
            }
        }

        // ------------------------------------------------------------ game: XP, quests, streak
        void RenderGame()
        {
            // null only right after start, while a long history is still being counted on its worker: the strip stays
            // as it is (empty) and GameArrived fills it in. The window doesn't wait for the game.
            GameState g = _svc.GetGameIfCounted();
            if (g != null)
            {
                _gameState = g;
                GamePaint.ColorKey = _svc.GetLook(g).Color;   // the level-reward colour of the pill and XP bars
            }
            FitHeader();
        }

        /// <summary>The game's replay on its worker is done (Service.GameReplayed, passed on by Program): show it now
        /// instead of at the next poll. A hidden window refreshes when it is shown.</summary>
        public void GameArrived()
        {
            if (IsDisposed || !Visible || WindowState == FormWindowState.Minimized) return;
            RefreshAll(false, false);
        }

        /// <summary>Keep the header on one line: the game strip drops its XP bar when the window is narrow, and the status
        /// text gets an ellipsis rather than running under the strip. What the text says doesn't count: when it did, the bar came
        /// and went with every other app and every pause, and pushed the flame and the level about.</summary>
        void FitHeader()
        {
            if (_game == null || _status == null || _pauseBox == null || _root == null) return;
            int inner = _root.ClientSize.Width - _root.Padding.Horizontal;
            int right = _pauseBox.Width + _game.Margin.Horizontal;
            int leftFixed = _titleLabel.PreferredWidth + _dot.PreferredWidth + _dot.Margin.Horizontal + _status.Margin.Horizontal;
            bool compact = _gameState != null && leftFixed + Theme.Px(170) + _game.WidthFor(_gameState, false) + right > inner;
            int strip = _gameState == null ? 0 : _game.WidthFor(_gameState, compact);
            var max = new Size(Math.Max(Theme.Px(60), inner - right - strip - leftFixed), _status.Font.Height + Theme.Px(4));
            if (_status.MaximumSize != max) _status.MaximumSize = max;
            if (_gameState != null) _game.SetState(_gameState, compact);
        }

        // news waiting for you to look: the burst fires when the window is next in front, not while you're elsewhere
        readonly List<GameEvent> _pendingNews = new List<GameEvent>();
        Timer _newsDelay;

        /// <summary>Events waiting for the window to come to the front (for tests).</summary>
        public int PendingNews { get { return _pendingNews.Count; } }

        /// <summary>A confetti burst for a level-up or new badges, naming them. If celebrations are on, it waits until the
        /// window is in front (it never pulls the window up), so you see it when you switch to the app.</summary>
        public void Celebrate(List<GameEvent> news = null)
        {
            try
            {
                if (!_svc.Celebrate) { _pendingNews.Clear(); return; }
                if (news != null) _pendingNews.AddRange(news);
                if (InFront()) ShowNews(); else _hasPending = true;
            }
            catch (Exception ex) { Log.Error("confetti failed", ex); }
        }
        bool _hasPending;

        /// <summary>Hand waiting news to the window that replaces this one (a size change rebuilds the window).</summary>
        public void HandOverNews(MainForm next)
        {
            if (next == null) return;
            List<GameEvent> news = TakeNews();
            if (news != null) next.Celebrate(news);
        }

        /// <summary>Waiting news, taken out of a window that is going away (null when none): Program keeps it for the
        /// next window when it frees this one.</summary>
        public List<GameEvent> TakeNews()
        {
            if (!_hasPending) return null;
            var news = new List<GameEvent>(_pendingNews);
            _pendingNews.Clear();
            _hasPending = false;
            return news;
        }

        /// <summary>True when the window is up and you're using it (it or one of its dialogs is the active window).</summary>
        bool InFront()
        {
            if (!Visible || WindowState == FormWindowState.Minimized) return false;
            Form a = Form.ActiveForm;
            while (a != null && a != this) a = a.Owner;
            return a == this;
        }

        void ShowNews()
        {
            _hasPending = false;
            List<GameEvent> news = new List<GameEvent>(_pendingNews);
            _pendingNews.Clear();
            if (!_svc.Celebrate || !Visible || WindowState == FormWindowState.Minimized) return;
            if (!Theme.Animate && news.Count == 0) return;
            var c = new ConfettiForm(RectangleToScreen(ClientRectangle), Environment.TickCount, _svc.GetLook(_gameState ?? _svc.GetGame()).Confetti, GamePaint.Xp);
            c.SetNews(news);
            if (!Theme.Animate) c.Still();   // the card says what you earned, nothing flies
            c.FormClosed += delegate { c.Dispose(); };
            c.Show(this);
            _game.Pop(false, true);
        }

        /// <summary>Fire waiting news if the window is now in front (on activation, after a short beat so a restored
        /// window has painted, and from the poll as a fallback).</summary>
        void CheckPendingNews(bool soon)
        {
            if (!_hasPending || IsDisposed) return;
            if (!soon) { if (InFront()) { try { ShowNews(); } catch (Exception ex) { Log.Error("confetti failed", ex); } } return; }
            if (_newsDelay == null)
            {
                _newsDelay = new Timer { Interval = 400 };
                _newsDelay.Tick += delegate { _newsDelay.Stop(); CheckPendingNews(false); };
            }
            _newsDelay.Stop();
            _newsDelay.Start();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            CheckPendingNews(true);
        }

        void RenderStatus(Status st)
        {
            string text;
            switch (st.State)
            {
                case "active": text = "Tracking · " + Fmt.Clip(st.Name ?? "", 40); break;
                case "idle": text = "Paused · you're away"; break;
                case "paused": text = _tracker.PausedText(DateTime.Now); break;
                case "ignored": text = "Not tracking · ignored app"; break;
                default: text = "Waiting for a window"; break;
            }
            FocusSession f = _svc.Focus;
            if (f != null) text = f.LeftText(DateTime.Now) + "  ·  " + text;   // focusing is the state; what is tracked comes after
            bool readOnly = _svc.Store.ReadOnly;   // data from a newer build: nothing is saved
            if (readOnly) text = "Read-only · nothing is saved";
            _status.Text = text;
            bool update = _svc.AvailableUpdate != null;
            if (update != _updateShown) { _updateShown = update; _updateBtn.Visible = update; }
            _dot.ForeColor = readOnly ? Theme.Bad : st.State == "active" ? Theme.Good : (st.State == "idle" || st.State == "paused") ? Theme.Warn : Theme.Muted;
        }

        void RenderPeriod()
        {
            Summary d = _data;
            DateTime today = _svc.Today;
            if (DayMode)
                _period.Text = _day == today ? "Today" : Fmt.DayLabel(_day, _day.Year != today.Year);
            else
                _period.Text = Fmt.ShortDay(Fmt.ParseDay(d.Start), today) + " – " + Fmt.ShortDay(Fmt.ParseDay(d.End), today);
            // the arrows step through days: without a day there is nothing to step through
            _prev.Visible = _next.Visible = DayMode;
            _next.Enabled = _day < today;
            _prev.Enabled = CanStepBack;
        }

        /// <summary>Whether there is an earlier day with something on it.</summary>
        bool CanStepBack
        {
            get { string first = _svc.Store.FirstDay(); return first != null && string.CompareOrdinal(first, Fmt.Iso(_day)) < 0; }
        }

        /// <summary>What an empty list says.</summary>
        string NothingText()
        {
            if (_svc.Store.FirstDay() == null) return "Nothing yet. Use your PC and apps will show up here.";
            if (Filtering) return "Nothing here. Esc shows everything again.";
            return !DayMode ? "Nothing recorded in this period." : _day == _svc.Today ? "Nothing recorded yet today." : "Nothing recorded on this day.";
        }

        // categories keep one colour everywhere (hero bar, Categories chart and list): Work blue, Games orange, ...
        readonly Dictionary<string, int> _customCats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Colour slot of a category (Theme.Slots = the grey "other" colour).</summary>
        public int CategorySlot(string name) { return Theme.CategorySlot(name, _customCats); }

        public Color CategoryColor(string name)
        {
            return Theme.SlotColor(CategorySlot(name));
        }

        void RenderHero(string start, string end)
        {
            Summary d = _data;
            DateTime today = _svc.Today;
            // the day switch above already says "Today": here the date itself
            _hero.Caption = DayMode ? _day.ToString(_day.Year != today.Year ? "dddd, MMMM d, yyyy" : "dddd, MMMM d", System.Globalization.CultureInfo.CurrentCulture)
                          : Period.Find(_mode).Caption;
            _hero.Total = Fmt.Dur(d.Total);

            // the split bar is always by category
            Summary cats = _byCategory ? d : _svc.GetSummary(start, end, true);
            var parts = new List<SplitPart>();
            foreach (AppTotal a in cats.Apps)
                if (a.Seconds >= 1) parts.Add(new SplitPart { Name = Categories.NameOf(a.Exe), Seconds = a.Seconds, Color = CategoryColor(Categories.NameOf(a.Exe)) });
            _hero.Parts = parts;
            _hero.Selected = -1;
            if (_filterCat != null) for (int i = 0; i < parts.Count; i++) if (string.Equals(Categories.KeyOf(parts[i].Name), _filterCat, StringComparison.OrdinalIgnoreCase)) _hero.Selected = i;

            // "vs before" chip; its colour says whether the change is good news (Categories.Tone)
            int tone;
            _hero.Chip = ChipFor(_cmp, cats, out tone);
            _hero.ChipTone = tone;

            // facts on the right; the busiest hour / day / week and the most used app take you there with a click
            var facts = new List<KeyValuePair<string, string>>();
            var clicks = new List<Action>();
            var tips = new List<string>();
            Action<string, string, Action, string> fact = (k, v, click, tip) =>
            {
                facts.Add(new KeyValuePair<string, string>(k, v)); clicks.Add(click); tips.Add(tip);
            };
            string top = d.Apps.Count > 0 ? Fmt.Clip(d.Apps[0].Name, 24) : "\u2014";
            Action topClick = null;
            string topTip = null;
            if (d.Apps.Count > 0)
            {
                string topExe = d.Apps[0].Exe, topName = d.Apps[0].Name;
                if (Categories.IsKey(topExe)) { topClick = () => ShowCategory(topExe); topTip = "Click to see the apps in " + topName; }
                else { topClick = () => OpenApp(topExe); topTip = "Click for " + topName + "'s details"; }
            }
            Bucket busiest = null;
            if (d.Total > 0) foreach (Bucket b in d.Buckets) if (busiest == null || b.Total > busiest.Total) busiest = b;
            if (DayMode)
            {
                if (busiest != null)
                {
                    string key = busiest.Key, label = Fmt.HourLabel(int.Parse(key, Fmt.Inv), false);
                    fact("Busiest hour", label + " \u00b7 " + Fmt.Dur(busiest.Total), () => ToggleBucket(key), "Click to see only " + label);
                }
                fact("Most used", top, topClick, topTip);
                DayLength dl = _svc.GetDayLength(Fmt.Iso(_day));
                var cul = System.Globalization.CultureInfo.CurrentCulture;
                if (dl.First.HasValue) fact("First \u2013 last", dl.First.Value.ToString("h:mm tt", cul) + " \u2013 " + dl.Last.Value.ToString("h:mm tt", cul), null, null);
                if (dl.OnSeconds >= 60) fact("PC on", Fmt.Dur(dl.OnSeconds), null, null);
                else fact(_byCategory ? "Categories" : "Apps", d.Apps.Count.ToString(Fmt.Inv), null, null);
            }
            else
            {
                fact("Daily average", Fmt.Dur(d.DailyAvg), null, null);
                if (busiest != null)
                {
                    string key = busiest.Key, kind = d.Kind;
                    bool day = kind == "day";
                    fact(kind == "week" ? "Busiest week" : "Busiest day", Fmt.ShortDay(Fmt.ParseDay(key), today) + " \u00b7 " + Fmt.Dur(busiest.Total),
                         day ? (Action)(() => ShowDay(Fmt.ParseDay(key))) : () => ToggleBucket(key),
                         day ? "Click to open that day" : "Click to see only that week");
                }
                fact("Most used", top, topClick, topTip);
                fact(_byCategory ? "Categories" : "Apps", d.Apps.Count.ToString(Fmt.Inv), null, null);
            }
            _hero.Facts = facts;
            _hero.FactClicks = clicks;
            _hero.FactTips = tips;
            _hero.Changed();
        }

        /// <summary>The "vs before" chip ("▲ 1h 05m more than yesterday at this time") and whether that is good news
        /// (+1), bad (-1) or neither (0), weighed by category (Categories.Tone). Null when there is too little to compare.
        /// cats is the period's summary by category.</summary>
        public static string ChipFor(Comparison c, Summary cats, out int tone)
        {
            tone = 0;
            if (c == null || (c.Previous < 60 && c.Current < 60)) return null;
            string rest = c.Label.StartsWith("vs ") ? c.Label.Substring(3) : c.Label;
            double delta = c.Delta;
            string chip = Math.Abs(delta) < 60 ? "About the same as " + rest
                        : (delta > 0 ? "▲ " : "▼ ") + Fmt.Dur(Math.Abs(delta)) + (delta > 0 ? " more than " : " less than ") + rest;
            double toned = 0;
            var seen = new HashSet<string>();
            foreach (AppTotal a in cats.Apps) { toned += Categories.Tone(a.Exe) * (a.Seconds - c.PreviousOf(a.Exe)); seen.Add(a.Exe); }
            foreach (var kv in c.PrevCats) if (!seen.Contains(kv.Key)) toned -= Categories.Tone(kv.Key) * kv.Value;
            tone = Math.Abs(toned) < 5 * 60 ? 0 : Math.Sign(toned);
            return chip;
        }

        /// <summary>A category's fixed colour (Work blue, Games orange, ...), for the tray's quick glance.</summary>
        public Color ColorOfCategory(string name) { return CategoryColor(name); }

        /// <summary>An app's icon (cached by this window; don't dispose it).</summary>
        public Bitmap IconFor(string exe, string name) { return IconOf(exe, name); }

        /// <summary>The hover card of a part of the category bar.</summary>
        HoverText PartCard(int i)
        {
            List<SplitPart> parts = _hero.Parts;
            if (i < 0 || i >= parts.Count) return null;
            double total = 0;
            foreach (SplitPart p in parts) total += p.Seconds;
            return new HoverText(parts[i].Name, Fmt.Dur(parts[i].Seconds), CategoryColor(parts[i].Name))
                .Add(Math.Round(parts[i].Seconds / Math.Max(1, total) * 100).ToString(Fmt.Inv) + "% of the time");
        }
        void RenderLegend()
        {
            var entries = new List<KeyValuePair<Color, string>>();
            Summary d = _view;
            if (d != null && d.Total > 0)
            {
                bool other = false;
                foreach (AppTotal a in d.Apps)
                {
                    if (_slots.ContainsKey(a.Exe)) entries.Add(new KeyValuePair<Color, string>(ColorOf(a.Exe), Fmt.Clip(a.Name, 22)));
                    else other = true;
                }
                if (other) entries.Add(new KeyValuePair<Color, string>(Theme.Other, "Other"));
            }
            _legend.SetEntries(entries);
        }

        // apps whose websites / documents are shown under them (kept while the window is open)
        readonly HashSet<string> _expanded = new HashSet<string>(StringComparer.Ordinal);
        public const int DetailRows = 8;   // children shown under an expanded app before "+N more"
        string _lastToggle; DateTime _lastToggleAt;

        void RenderList()
        {
            var rows = new List<AppRow>();
            Summary view = _view ?? _data;
            _list.NameHeader = _byCategory ? "Category" : "App";
            _list.EmptyText = NothingText();

            // narrowed to one bar (an hour or a week): that bucket's apps, shares of the bucket, nothing to compare with
            Bucket only = null;
            if (_filterBucket != null) foreach (Bucket b in view.Buckets) if (b.Key == _filterBucket) only = b;
            if (only != null)
            {
                var names = new Dictionary<string, AppTotal>(StringComparer.Ordinal);
                foreach (AppTotal a in view.Apps) names[a.Exe] = a;
                var items = new List<KeyValuePair<string, double>>(only.Apps);
                items.Sort((x, y) => y.Value.CompareTo(x.Value));
                double bt = only.Total > 0 ? only.Total : 1;
                foreach (var kv in items)
                {
                    if (kv.Value < 1) continue;
                    AppTotal a;
                    bool known = names.TryGetValue(kv.Key, out a);
                    rows.Add(new AppRow { Exe = kv.Key, Name = known ? a.Name : Categories.IsKey(kv.Key) ? Categories.NameOf(kv.Key) : NameOf(kv.Key),
                                          Seconds = kv.Value, Share = kv.Value / bt, Ignored = known && a.Ignored });
                }
                AddMilestones(rows);
                AddPeppers(rows);
                _list.ChangeHeader = false;
                _list.SetRows(rows);
                return;
            }

            // narrowed to a category: an app split by title rules has only part of its time here, so its change vs
            // before (which is for the whole app) would mislead; show change only for apps wholly in the category
            Dictionary<string, double> whole = null;
            if (view != _data)
            {
                whole = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (AppTotal a in _data.Apps) whole[a.Exe] = a.Seconds;
            }
            double total = view.Total > 0 ? view.Total : 1;
            Dictionary<string, List<NameTime>> details = null;
            if (!_byCategory)
            {
                string start, end;
                GetRange(out start, out end);
                details = _svc.DetailsByApp(start, end);
            }
            foreach (AppTotal a in view.Apps)
            {
                double lim = 0;
                if (DayMode) _limits.TryGetValue(a.Exe, out lim);   // limits are per day
                var row = new AppRow { Exe = a.Exe, Name = a.Name, Seconds = a.Seconds, Share = a.Seconds / total, Ignored = a.Ignored, Limit = lim };
                double w;
                bool partial = whole != null && whole.TryGetValue(a.Exe, out w) && Math.Abs(w - a.Seconds) > 1;
                if (_cmp != null && !partial)
                {
                    double prev = _cmp.PreviousOf(a.Exe);
                    row.HasChange = true;
                    row.Change = a.Seconds - prev;
                    row.IsNew = prev < 1 && a.Seconds >= 60;
                    row.Tone = Categories.Tone(_byCategory ? a.Exe : Service.CategoryOf(_meta, a.Exe));
                }
                rows.Add(row);
                List<NameTime> kids;
                if (details == null || !details.TryGetValue(a.Exe, out kids) || kids.Count == 0) continue;
                row.Expandable = true;
                row.Expanded = _expanded.Contains(a.Exe);
                row.DetailHint = DetailHint(kids);
                if (!row.Expanded) continue;
                double appSecs = a.Seconds > 0 ? a.Seconds : 1;
                for (int k = 0; k < kids.Count && k < DetailRows; k++)
                {
                    NameTime n = kids[k];
                    rows.Add(new AppRow { Exe = a.Exe + UsageStore.Sep + n.Detail + UsageStore.Sep + n.Name, Parent = a.Exe, DetailKind = n.Detail,
                                          Name = n.Name, Seconds = n.Seconds, Share = Math.Min(1, n.Seconds / appSecs) });
                }
                if (kids.Count > DetailRows)
                    rows.Add(new AppRow { Exe = a.Exe + UsageStore.Sep + "+more", Parent = a.Exe, MoreRow = true,
                                          Name = "+" + (kids.Count - DetailRows) + " more  ·  open Sites & docs" });
            }
            AddMilestones(rows);
            AddPeppers(rows);
            _list.ChangeHeader = _cmp != null;
            _list.SetRows(rows);
        }

        /// <summary>Each app row gets its all-time total and the milestones around it (not category rows or details).</summary>
        /// <summary>The pepper on spicy apps, websites and documents (CoreSpicy.cs: your marks over the guess), unless it is
        /// switched off in Settings.</summary>
        void AddPeppers(List<AppRow> rows)
        {
            if (_byCategory || !_svc.SpicyOn) return;
            Dictionary<string, bool> marks = _svc.SpicyMarksNow();
            foreach (AppRow r in rows)
            {
                if (r.MoreRow) continue;
                if (!r.IsDetail)
                {
                    AppInfo a;
                    _meta.TryGetValue(r.Exe, out a);
                    r.Spicy = Service.IsSpicyApp(marks, r.Exe, a);
                    continue;
                }
                string[] p = r.Exe.Split(UsageStore.Sep);   // parent, kind, name
                if (p.Length >= 3) r.Spicy = Service.IsSpicyName(marks, p[1], p[2]);
            }
        }

        void AddMilestones(List<AppRow> rows)
        {
            if (_byCategory || _gameState == null) return;
            foreach (AppRow r in rows)
            {
                double t; int prev;
                if (r.IsDetail || r.Ignored || !_gameState.AppTotals.TryGetValue(r.Exe, out t)) continue;
                r.Lifetime = t;
                Service.MilestoneAround(t, out prev, out r.MsNext);
            }
        }

        /// <summary>"12 sites", "3 documents" or "5 sites, 2 documents".</summary>
        public static string DetailHint(List<NameTime> kids)
        {
            int s = 0, d = 0;
            foreach (NameTime n in kids) { if (n.Detail == StatKeys.Doc) d++; else s++; }
            var parts = new List<string>();
            if (s > 0) parts.Add(s + (s == 1 ? " site" : " sites"));
            if (d > 0) parts.Add(d + (d == 1 ? " document" : " documents"));
            return string.Join(", ", parts.ToArray());
        }

        /// <summary>Shows or hides an app's websites / documents in the list.</summary>
        public void ToggleExpand(string exe)
        {
            if (!_expanded.Remove(exe)) _expanded.Add(exe);
            _lastToggle = exe; _lastToggleAt = DateTime.Now;
            if (_data != null) RenderList();
        }

        void OnListMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if ((ModifierKeys & (Keys.Control | Keys.Shift)) != 0) return;   // selecting several apps: no expand or collapse
            AppRow r = _list.RowAt(e.X, e.Y);
            if (r == null) return;
            if (r.Expandable) ToggleExpand(r.Exe);
            else if (r.MoreRow) OpenSites();
        }

        /// <summary>Whether Left or Right does something to the list's selected row: opens it, or closes it.</summary>
        bool ListTakes(Keys k)
        {
            AppRow r = _list.SelectedRow;
            if (r == null) return false;
            return k == Keys.Right ? r.Expandable && !r.Expanded : k == Keys.Left && (r.Expanded || r.IsDetail);
        }

        void OnListKeyDown(object sender, KeyEventArgs e)
        {
            if (!ListTakes(e.KeyCode)) return;   // (Esc and the other arrows: Shortcut)
            AppRow r = _list.SelectedRow;
            if (e.KeyCode == Keys.Right) { ToggleExpand(r.Exe); e.Handled = true; }
            else
            {
                string exe = r.IsDetail ? r.Parent : r.Exe;
                if (_expanded.Contains(exe)) ToggleExpand(exe);
                e.Handled = true;
            }
        }

        void RenderTimeline()
        {
            bool show = DayMode;
            float want = show ? Theme.Px(22) : 0;
            if (Math.Abs(_root.RowStyles[_timelineRow].Height - want) > 0.5f) _root.RowStyles[_timelineRow].Height = want;
            // no Visible = false: _timeline sits directly in _root, which would give its cell away and shift the rows below up
            if (show) { _timeline.Origin = _svc.DayStartHour * 3600.0; _timeline.SetSegments(_svc.GetTimeline(Fmt.Iso(_day))); }
        }

        /// <summary>The hover card of a chart bar: when, how long, and the apps in it, in the bar's colours.</summary>
        HoverText BarCard(int i)
        {
            const int most = 5;
            Summary d = _view;
            List<Bucket> bars = d != null ? ChartControl.Bars(d) : null;   // a day's quarter hours, or the buckets
            if (i < 0 || d == null || i >= bars.Count) return null;
            Bucket b = bars[i];
            string label = ChartControl.BucketLabel(ChartControl.BarKind(d), b.Key, false, _svc.Today);
            if (b.Total <= 0) return new HoverText(label).Add("Nothing tracked");
            var names = new Dictionary<string, string>();
            foreach (AppTotal a in d.Apps) names[a.Exe] = a.Name;
            var parts = new List<KeyValuePair<string, double>>(b.Apps);
            parts.Sort((x, y) => y.Value.CompareTo(x.Value));
            var t = new HoverText(label, Fmt.Dur(b.Total));
            double rest = 0;
            int shown = parts.Count > most + 1 ? most : parts.Count;   // "+1 more" would take the line that one needs
            for (int k = 0; k < parts.Count; k++)
            {
                string nm;
                if (k >= shown) { rest += parts[k].Value; continue; }
                if (!names.TryGetValue(parts[k].Key, out nm)) nm = parts[k].Key;
                t.Add(Fmt.Clip(nm, 30), Fmt.Dur(parts[k].Value), ColorOf(parts[k].Key));
            }
            if (shown < parts.Count) t.Add("+" + (parts.Count - shown) + " more", Fmt.Dur(rest), Color.Empty);
            return t;
        }
    }
}
