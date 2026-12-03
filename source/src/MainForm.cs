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
    public sealed class MainForm : Form
    {
        const int PollMs = 2000;

        readonly Service _svc;
        readonly Tracker _tracker;
        readonly Dictionary<string, Form> _dialogs = new Dictionary<string, Form>();
        readonly Dictionary<string, Bitmap> _icons = new Dictionary<string, Bitmap>();
        readonly Stopwatch _clock = Stopwatch.StartNew();

        // view state
        string _mode = "today";        // today | day | 7 | 30 | all
        DateTime _day = DateTime.Today;   // replaced with the service's "today" in the constructor
        bool _followToday = true;
        Summary _data;                 // the whole period (hero)
        Summary _view;                 // what the chart, legend and list show: _data, or only one category
        string _filterBucket;          // the list shows only this chart bucket (an hour or a week), or null
        string _filterCat;             // only this category ("cat:Name"), or null
        Dictionary<string, int> _slots = new Dictionary<string, int>();
        double _slotsAt = -999;
        double _lastHiddenPoll;
        string _lastRefreshError;
        double _lastErrorBox = -999;

        // controls
        Label _dot, _status, _period;
        GameStrip _game;
        Label _titleLabel;
        Control _pauseBox;
        GameState _gameState;
        public GameState LastGame { get { return _gameState; } }
        public GameStrip GameStrip { get { return _game; } }   // for tests
        Segmented _range;
        static readonly string[] RangeKeys = { "today", "7", "30", "all" };
        Button _prev, _next;
        HeroPanel _hero;
        public HeroPanel Hero { get { return _hero; } }   // for tests
        Comparison _cmp;                                   // this period vs the one before (null for All time)
        Label _listHint;
        TimelineControl _timeline;
        TableLayoutPanel _root;
        int _timelineRow, _chartRow;
        bool _fittingChart;
        const int ChartMax = 172, ChartMin = 90, ListMin = 170;   // 96-DPI px: the chart gives up height (down to ChartMin) so the list keeps ListMin

        /// <summary>On a short screen or a large size setting, shrink the chart before the app list disappears.</summary>
        void FitChart()
        {
            if (_fittingChart || _root == null) return;
            _fittingChart = true;
            try
            {
                RowStyle rs = _root.RowStyles[_chartRow];
                if (_chartFolded) { if (rs.Height != 0) rs.Height = 0; return; }
                float want = rs.Height - (Theme.Px(ListMin) - _list.Height);
                want = Math.Max(Theme.Px(ChartMin), Math.Min(Theme.Px(ChartMax), want));
                if (Math.Abs(want - rs.Height) > 1) rs.Height = want;
            }
            finally { _fittingChart = false; }
        }
        bool _chartFolded;
        Label _fold;
        readonly ToolTip _foldTip = new ToolTip();
        public bool ChartFolded { get { return _chartFolded; } }   // for tests

        /// <summary>Fold the hourly chart away (or back). Remembered in settings; the timeline always stays.</summary>
        public void SetChartFolded(bool folded)
        {
            _chartFolded = folded;
            ApplyFold();
            try { _svc.SetChartFolded(folded); } catch (Exception ex) { Log.Error("saving chart fold failed", ex); }
        }

        void ApplyFold()
        {
            if (_root == null) return;
            _root.SuspendLayout();
            _fold.Text = _chartFolded ? "▸  Show hourly chart" : "▾";
            _foldTip.SetToolTip(_fold, _chartFolded ? "Show the hourly chart" : "Hide the hourly chart to see more apps");
            if (_info.Text.StartsWith("Hover over", StringComparison.Ordinal)) _info.Text = HoverHint;
            _legend.Visible = !_chartFolded;   // inside its own panel with fixed cells, so hiding it is safe
            // Never hide _chart itself: a hidden control gives up its cell in _root and every row below shifts up one.
            _chart.Margin = new Padding(0, _chartFolded ? 0 : Theme.Px(4), 0, 0);
            if (_chartFolded) _root.RowStyles[_chartRow].Height = 0;
            else _root.RowStyles[_chartRow].Height = Theme.Px(ChartMax);
            _root.ResumeLayout(true);
            FitChart();
        }

        bool _byCategory;
        Segmented _group;
        Dictionary<string, AppInfo> _meta = new Dictionary<string, AppInfo>();
        Dictionary<string, double> _limits = new Dictionary<string, double>();
        LegendControl _legend;
        ChartControl _chart;
        Label _info;
        AppList _list;
        public AppList ListControl { get { return _list; } }   // for tests
        Toggle _pause;
        ContextMenuStrip _menu, _insights, _tools;
        public ContextMenuStrip InsightsMenu { get { return _insights; } }   // for tests
        public ContextMenuStrip ToolsMenu { get { return _tools; } }
        ToolStripMenuItem _menuIgnore;
        Timer _timer;

        public bool AllowClose;
        /// <summary>Called after every status read (the tray uses it for its tooltip).</summary>
        public Action<Status> StatusChanged;
        /// <summary>Called when the window is closed to the tray.</summary>
        public Action HiddenToTray;
        public Action QuitRequested;

        public MainForm(Service svc, Tracker tracker)
        {
            _svc = svc; _tracker = tracker;
            _day = svc.Today;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Time Tracker";
            Font = Theme.Base;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            DoubleBuffered = true;
            Icon = AppIcon.Make(32);
            StartPosition = FormStartPosition.Manual;

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(Theme.Px(840), (int)(wa.Width * 0.95)), h = Math.Min(Theme.Px(880), (int)(wa.Height * 0.95));
            ClientSize = new Size(w, h);
            MinimumSize = new Size(Math.Min(Theme.Px(720), w), Math.Min(Theme.Px(640), h));
            Location = new Point(wa.Left + (wa.Width - Width) / 2, Math.Max(wa.Top, wa.Top + (wa.Height - Height) / 2 - Theme.Px(20)));

            Build();
            _chartFolded = svc.ChartFolded;
            ApplyFold();
            RestorePlacement(svc.WindowPlacement);
            RestoreView(svc.LastView);

            _timer = new Timer { Interval = PollMs };
            _timer.Tick += delegate { Poll(); };
            RefreshAll(true, false);
            _timer.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitleBar(Handle);
        }

        // ------------------------------------------------------------ remembered size, position and view
        string _lastPlacement;
        FormWindowState _lastState = FormWindowState.Normal;

        /// <summary>Put the window back where it was. The saved size is scaled by how much Theme.S changed since
        /// (a new "Window size" or display scaling), and a spot on a monitor that is gone falls back to the default.</summary>
        void RestorePlacement(string saved)
        {
            if (string.IsNullOrEmpty(saved)) return;
            string[] p = saved.Split(',');
            int x, y, w, h; float s;
            if (p.Length < 6 || !int.TryParse(p[0], System.Globalization.NumberStyles.Integer, Fmt.Inv, out x)
                || !int.TryParse(p[1], System.Globalization.NumberStyles.Integer, Fmt.Inv, out y)
                || !int.TryParse(p[2], System.Globalization.NumberStyles.Integer, Fmt.Inv, out w)
                || !int.TryParse(p[3], System.Globalization.NumberStyles.Integer, Fmt.Inv, out h)
                || !float.TryParse(p[4], System.Globalization.NumberStyles.Float, Fmt.Inv, out s) || s <= 0.1f || s > 10f) return;
            var areas = new List<Rectangle>();
            foreach (Screen sc in Screen.AllScreens) areas.Add(sc.WorkingArea);
            Rectangle r;
            if (!FitPlacement(new Rectangle(x, y, w, h), Theme.S / s, areas, MinimumSize, out r)) return;
            Bounds = r;
            _lastPlacement = saved;
            if (p[5] == "1") { WindowState = FormWindowState.Maximized; _lastState = FormWindowState.Maximized; }
        }

        /// <summary>Scale a saved window rectangle and fit it on the monitor it overlaps most.
        /// False when it overlaps none of them (that monitor was unplugged) or is too small to trust.</summary>
        public static bool FitPlacement(Rectangle saved, float ratio, List<Rectangle> workAreas, Size min, out Rectangle fitted)
        {
            fitted = Rectangle.Empty;
            if (saved.Width < 200 || saved.Height < 200 || ratio <= 0) return false;
            var r = new Rectangle(saved.X, saved.Y, (int)Math.Round(saved.Width * ratio), (int)Math.Round(saved.Height * ratio));
            Rectangle best = Rectangle.Empty; long bestArea = 0;
            foreach (Rectangle wa in workAreas)
            {
                Rectangle i = Rectangle.Intersect(wa, new Rectangle(saved.X, saved.Y, saved.Width, saved.Height));
                long area = (long)Math.Max(0, i.Width) * Math.Max(0, i.Height);
                if (area > bestArea) { bestArea = area; best = wa; }
            }
            if (bestArea < 100L * 100L) return false;
            int w = Math.Min(Math.Max(r.Width, min.Width), best.Width), h = Math.Min(Math.Max(r.Height, min.Height), best.Height);
            int x = Math.Max(best.Left, Math.Min(r.X, best.Right - w)), y = Math.Max(best.Top, Math.Min(r.Y, best.Bottom - h));
            fitted = new Rectangle(x, y, w, h);
            return true;
        }

        /// <summary>Remember the window's normal (not maximized) bounds and whether it is maximized.</summary>
        public void SavePlacement()
        {
            if (IsDisposed || WindowState == FormWindowState.Minimized) return;
            Rectangle b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (b.Left <= -20000 || b.Top <= -20000 || b.Width < 200) return;   // off-screen (tests) or not laid out
            string s = string.Format(Fmt.Inv, "{0},{1},{2},{3},{4:0.####},{5}", b.X, b.Y, b.Width, b.Height, Theme.S,
                                     WindowState == FormWindowState.Maximized ? 1 : 0);
            if (s == _lastPlacement) return;
            _lastPlacement = s;
            try { _svc.SetWindowPlacement(s); } catch (Exception ex) { Log.Error("saving window placement failed", ex); }
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            SavePlacement();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            FitHeader();
            if (WindowState != _lastState && WindowState != FormWindowState.Minimized)
            {
                _lastState = WindowState;
                if (Visible) SavePlacement();   // maximize / restore don't raise ResizeEnd
            }
        }

        void RestoreView(string saved)
        {
            if (string.IsNullOrEmpty(saved)) return;
            string[] p = saved.Split(',');
            if (p.Length > 0 && Array.IndexOf(RangeKeys, p[0]) >= 0 && p[0] != "today") { _mode = p[0]; PaintRange(); }
            if (p.Length > 1 && p[1] == "categories") { _byCategory = true; _group.Selected = 1; _listHint.Text = CategoriesHint; }
        }

        void SaveView()
        {
            string v = (DayMode ? "today" : _mode) + "," + (_byCategory ? "categories" : "apps");
            try { _svc.SetLastView(v); } catch (Exception ex) { Log.Error("saving view failed", ex); }
        }

        // ------------------------------------------------------------ layout
        void Build()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                Padding = new Padding(Theme.Px(16), Theme.Px(12), Theme.Px(16), Theme.Px(16)),
                BackColor = Theme.Bg
            };
            _root = root;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Action<SizeType, float> row = (t, v) => root.RowStyles.Add(new RowStyle(t, v));

            // header
            // header: title and status on the left, the pause switch on the right
            var hdr = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = new Padding(0) };
            hdr.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            hdr.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            hdr.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var hl = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Left };
            var title = UI.MakeLabel("Time Tracker", Theme.Title, Theme.Fg);
            _dot = UI.MakeLabel("●", Theme.Base, Theme.Muted);
            _dot.Margin = new Padding(Theme.Px(14), Theme.Px(7), Theme.Px(4), 0);
            _status = UI.MakeLabel("Starting…", Theme.Base, Theme.Muted);
            _status.Margin = new Padding(0, Theme.Px(7), 0, 0);
            _status.AutoEllipsis = true;
            _titleLabel = title;
            hl.Controls.Add(title); hl.Controls.Add(_dot); hl.Controls.Add(_status);
            _game = new GameStrip { Margin = new Padding(Theme.Px(12), Theme.Px(2), Theme.Px(18), 0), Anchor = AnchorStyles.Right };
            _game.Clicked += OpenProgress;
            var pauseBox = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Right };
            _pause = new Toggle { Margin = new Padding(0, 0, Theme.Px(8), 0), BackColor = Theme.Bg };
            _pause.CheckedChanged += delegate { _tracker.Paused = _pause.Checked; RefreshAll(false, false); };
            var pl = UI.MakeLabel("Pause tracking", Theme.Base, Theme.Fg);
            pl.Margin = new Padding(0, Theme.Px(2), 0, 0);
            pl.Click += delegate { _pause.Checked = !_pause.Checked; };
            pauseBox.Controls.Add(_pause); pauseBox.Controls.Add(pl);
            _pauseBox = pauseBox;
            hdr.Controls.Add(hl, 0, 0); hdr.Controls.Add(_game, 1, 0); hdr.Controls.Add(pauseBox, 2, 0);
            root.Controls.Add(hdr); row(SizeType.AutoSize, 0);

            // range row
            var rng = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, Theme.Px(12), 0, 0) };
            rng.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            rng.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _range = new Segmented("Today", "7 days", "30 days", "All time") { Margin = new Padding(0), Anchor = AnchorStyles.Left };
            _range.Picked += i => PickRange(RangeKeys[i]);
            var right = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Right };
            _prev = UI.MakeButton("‹", delegate { Step(-1); }, false);
            _next = UI.MakeButton("›", delegate { Step(1); }, false);
            _prev.AutoSize = _next.AutoSize = false;
            _prev.Font = _next.Font = new Font(Theme.Base.FontFamily, Theme.Pt(13f), FontStyle.Bold);
            _prev.Padding = _next.Padding = new Padding(0);
            _prev.Size = _next.Size = new Size(Theme.Px(36), Theme.Px(30));
            foreach (Button nb in new[] { _prev, _next })
            {
                nb.BackColor = Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.09 : 0.06);
                nb.FlatAppearance.BorderSize = 0;
                nb.FlatAppearance.MouseOverBackColor = Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.16 : 0.11);
                nb.FlatAppearance.MouseDownBackColor = Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.22 : 0.16);
            }
            _prev.Margin = new Padding(0); _next.Margin = new Padding(0);
            _period = new Label
            {
                AutoSize = false, Size = new Size(Theme.Px(190), Theme.Px(30)), TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Theme.Fg, Font = Theme.Base, Margin = new Padding(Theme.Px(4), 0, Theme.Px(4), 0)
            };
            right.Controls.Add(_prev); right.Controls.Add(_period); right.Controls.Add(_next);
            rng.Controls.Add(_range, 0, 0); rng.Controls.Add(right, 1, 0);
            root.Controls.Add(rng); row(SizeType.AutoSize, 0);

            // hero: the total in large type, "vs before" chip, facts on the right, the day split by category
            _hero = new HeroPanel { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(12), 0, Theme.Px(2)) };
            _hero.HoverChanged += OnHeroHover;
            _hero.PartClicked += i => ClickCategory(i);
            root.Controls.Add(_hero); row(SizeType.Absolute, HeroPanel.PreferredHeightNow() + Theme.Px(14));

            root.Controls.Add(Line()); row(SizeType.Absolute, Theme.Px(21));

            // chart
            // chart header: a fold switch, then the legend. Folding hides the chart (the timeline stays) so the list gets the room.
            var ch = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0), Padding = new Padding(0) };
            ch.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            ch.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ch.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _fold = UI.MakeLabel("", Theme.Small, Theme.Muted);
            _fold.Cursor = Cursors.Hand;
            _fold.Anchor = AnchorStyles.Left;
            _fold.Margin = new Padding(0, 0, Theme.Px(10), 0);
            _fold.Click += delegate { SetChartFolded(!_chartFolded); };
            _fold.MouseEnter += delegate { _fold.ForeColor = Theme.Fg; };
            _fold.MouseLeave += delegate { _fold.ForeColor = Theme.Muted; };
            _legend = new LegendControl { Dock = DockStyle.Fill, Margin = new Padding(0) };
            ch.Controls.Add(_fold, 0, 0); ch.Controls.Add(_legend, 1, 0);
            root.Controls.Add(ch); row(SizeType.Absolute, Theme.Px(22));
            _chart = new ChartControl { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(4), 0, 0) };
            _chart.HoverChanged += OnChartHover;
            _chart.BarClicked += i => ClickBar(i);
            _chartRow = root.RowStyles.Count;
            root.Controls.Add(_chart); row(SizeType.Absolute, Theme.Px(ChartMax));
            _timeline = new TimelineControl { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(2), 0, 0), ColorFor = SegmentColor };
            _timeline.HoverChanged += OnTimelineHover;
            _timelineRow = root.RowStyles.Count;
            root.Controls.Add(_timeline); row(SizeType.Absolute, Theme.Px(22));
            _info = new Label
            {
                Text = HoverHint, AutoSize = false, Dock = DockStyle.Fill, Font = Theme.Small, ForeColor = Theme.Muted,
                AutoEllipsis = true, Margin = new Padding(0, Theme.Px(2), 0, 0), TextAlign = ContentAlignment.MiddleLeft
            };
            root.Controls.Add(_info); row(SizeType.Absolute, Theme.Px(22));

            root.Controls.Add(Line()); row(SizeType.Absolute, Theme.Px(21));

            // list header
            var lh = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0) };
            lh.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            lh.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _group = new Segmented("Apps", "Categories") { Margin = new Padding(0) };
            _group.Picked += i => SetGrouping(i == 1);
            lh.Controls.Add(_group, 0, 0);
            _listHint = UI.MakeLabel(AppsHint, Theme.Small, Theme.Muted);
            _listHint.Anchor = AnchorStyles.Right;
            _listHint.Click += delegate { if (Filtering) ClearFilters(); };
            lh.Controls.Add(_listHint, 1, 0);
            root.Controls.Add(lh); row(SizeType.AutoSize, 0);

            // list
            _list = new AppList { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(6), 0, 0), ColorFor = ColorOf, IconFor = IconOf };
            _list.ItemActivate += delegate { OpenSelected(); };
            _list.MouseUp += OnListMouseUp;
            _list.MouseClick += OnListMouseClick;
            _list.KeyDown += OnListKeyDown;
            root.Controls.Add(_list); row(SizeType.Percent, 100);
            _list.SizeChanged += delegate { FitChart(); };

            // footer
            // footer: two menus on the left (things to look at, things to do), the app's own buttons on the right
            var foot = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var menus = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Left };
            _insights = MakeMenu();
            AddItem(_insights, "Progress && badges", OpenProgress);
            AddItem(_insights, "Games", OpenGames);
            AddItem(_insights, "Sites && docs", OpenSites);
            AddItem(_insights, "Records && streaks", OpenRecords);
            AddItem(_insights, "Calendar", OpenCalendar);
            AddItem(_insights, "Keyboard && mouse", OpenInput);
            AddItem(_insights, "Search titles…", OpenSearch);
            _insights.Items.Add(new ToolStripSeparator());
            AddItem(_insights, "Year in review", () => OpenYearInReview(_svc.Today.Year));
            AddItem(_insights, "Printable report…", OpenReports);
            _tools = MakeMenu();
            AddItem(_tools, "Focus session…", OpenFocus);
            AddItem(_tools, "Daily limits…", OpenLimits);
            AddItem(_tools, "Title rules…", OpenRules);
            _tools.Items.Add(new ToolStripSeparator());
            AddItem(_tools, "Export CSV…", () => ExportCsv(this));
            AddItem(_tools, "Backups…", OpenBackups);
            Button insights = MenuButton("Insights", _insights), tools = MenuButton("Tools", _tools);
            insights.Margin = new Padding(0, 0, Theme.Px(8), 0);
            tools.Margin = new Padding(0);
            menus.Controls.Add(insights); menus.Controls.Add(tools);
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0), Anchor = AnchorStyles.Right };
            var quit = UI.MakeButton("Quit", delegate { var q = QuitRequested; if (q != null) q(); }, false);
            quit.Margin = new Padding(0);
            var settings = UI.MakeButton("Settings", delegate { OpenSettings(); }, false);
            buttons.Controls.Add(quit); buttons.Controls.Add(settings);
            foot.Controls.Add(menus, 0, 0);
            foot.Controls.Add(buttons, 1, 0);
            root.Controls.Add(foot); row(SizeType.AutoSize, 0);

            Controls.Add(root);
            root.RowCount = root.RowStyles.Count;

            // right-click menu for the list
            _menu = new ContextMenuStrip { Font = Theme.Base };
            var open = new ToolStripMenuItem("Edit time / details…");
            open.Click += delegate { OpenSelected(); };
            _menuIgnore = new ToolStripMenuItem("Stop tracking");
            _menuIgnore.Click += delegate { ToggleIgnoreSelected(); };
            var del = new ToolStripMenuItem("Delete all its data…");
            del.Click += delegate { DeleteSelected(); };
            _menu.Items.Add(open); _menu.Items.Add(_menuIgnore); _menu.Items.Add(new ToolStripSeparator()); _menu.Items.Add(del);
        }

        static ContextMenuStrip MakeMenu() { return new ContextMenuStrip { Font = Theme.Base, ShowImageMargin = false }; }

        static void AddItem(ContextMenuStrip menu, string text, Action a)
        {
            var mi = new ToolStripMenuItem(text) { Padding = new Padding(0, Theme.Px(2), 0, Theme.Px(2)) };
            mi.Click += delegate { a(); };
            menu.Items.Add(mi);
        }

        /// <summary>A footer button that opens its menu just above itself.</summary>
        static Button MenuButton(string text, ContextMenuStrip menu)
        {
            Button b = null;
            // a click on the button while the menu is open first closes the menu (mouse down outside it); don't reopen it
            DateTime closedAt = DateTime.MinValue;
            menu.Closed += delegate { closedAt = DateTime.Now; };
            b = UI.MakeButton(text + "  ▾", delegate
            {
                if ((DateTime.Now - closedAt).TotalMilliseconds < 250) return;
                menu.Show(b, new Point(0, -menu.PreferredSize.Height));
            }, false);
            return b;
        }

        Panel Line()
        {
            var p = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, Theme.Px(10)), BackColor = Theme.Grid, Height = 1 };
            return p;
        }


        string HoverHint
        {
            get
            {
                if (_chartFolded) return "Hover over the timeline for details";
                string kind = _view != null ? _view.Kind : "hour";
                return kind == "day" ? "Hover over a bar for details  ·  click a day to open it"
                     : kind == "week" ? "Hover over a bar for details  ·  click a week to see just its apps"
                     : "Hover over a bar or the timeline for details  ·  click an hour to see just its apps";
            }
        }

        // ------------------------------------------------------------ drill down: click a bar or a category
        public bool Filtering { get { return _filterBucket != null || _filterCat != null; } }
        public string FilterBucket { get { return _filterBucket; } }     // for tests
        public string FilterCategory { get { return _filterCat; } }      // for tests

        /// <summary>A chart bar was clicked: a day opens that day; an hour or a week narrows the list to it (click again to undo).</summary>
        public void ClickBar(int i)
        {
            Summary d = _view;
            if (d == null || i < 0 || i >= d.Buckets.Count) return;
            Bucket b = d.Buckets[i];
            if (d.Kind == "day")
            {
                if (b.Total <= 0) return;
                _filterBucket = null;
                ShowDay(Fmt.ParseDay(b.Key));
                return;
            }
            if (_filterBucket == b.Key) _filterBucket = null;
            else if (b.Total > 0) _filterBucket = b.Key;
            else return;
            RefreshAll(false, false);
        }

        /// <summary>A category in the hero's split bar was clicked: show only that category's apps (click again to undo).</summary>
        public void ClickCategory(int i)
        {
            List<SplitPart> parts = _hero.Parts;
            if (i < 0 || i >= parts.Count) return;
            string key = Categories.KeyOf(parts[i].Name);
            bool same = string.Equals(_filterCat, key, StringComparison.OrdinalIgnoreCase);
            if (_byCategory) { _byCategory = false; _group.Selected = 0; _listHint.Text = AppsHint; SaveView(); _filterBucket = null; same = false; }
            _filterCat = same ? null : key;
            RefreshAll(true, false);
        }

        public void ClearFilters()
        {
            if (!Filtering) return;
            _filterBucket = null; _filterCat = null;
            RefreshAll(false, false);
        }

        /// <summary>The list header's right side: the usual hint, or what the list is narrowed to and how to undo it.</summary>
        void RenderFilterHint()
        {
            if (!Filtering)
            {
                _listHint.Text = _byCategory ? CategoriesHint : AppsHint;
                _listHint.ForeColor = Theme.Muted;
                _listHint.Cursor = Cursors.Default;
                return;
            }
            var what = new List<string>();
            if (_filterCat != null) what.Add(Categories.NameOf(_filterCat));
            if (_filterBucket != null && _view != null) what.Add(ChartControl.BucketLabel(_view.Kind, _filterBucket, false));
            _listHint.Text = "Only " + string.Join(" at ", what.ToArray()) + "     ✕ Show all";
            _listHint.ForeColor = Theme.Accent;
            _listHint.Cursor = Cursors.Hand;
        }
        const string AppsHint = "Click a browser to see its sites · double-click an app to edit it";
        const string CategoriesHint = "Right-click a category to see its apps and move them";

        public void SetGrouping(bool byCategory)
        {
            if (_byCategory == byCategory) return;
            _byCategory = byCategory;
            _group.Selected = byCategory ? 1 : 0;
            _filterBucket = null; _filterCat = null;   // bucket keys and categories mean something else in the other view
            _listHint.Text = byCategory ? CategoriesHint : AppsHint;
            SaveView();
            RefreshAll(true, false);
        }

        /// <summary>Timeline colour: per app, or per category (title rules included) when grouping.</summary>
        Color SegmentColor(Segment seg)
        {
            if (!_byCategory) return ColorOf(seg.Exe);
            return ColorOf(SegmentKey(seg));
        }

        string NameOf(string exe)
        {
            AppInfo a;
            return (_meta.TryGetValue(exe, out a) ? a : new AppInfo { Exe = exe }).DisplayName;
        }

        void OnTimelineHover(Segment seg)
        {
            if (seg == null) { _info.Text = HoverHint; return; }
            DateTime d = _day.Date;   // timeline seconds count from midnight
            string who = NameOf(seg.Exe);
            if (_byCategory || seg.Cat != null) who += " (" + Categories.NameOf(SegmentKey(seg)) + ")";
            _info.Text = d.AddSeconds(seg.Start).ToString("h:mm tt", System.Globalization.CultureInfo.CurrentCulture) + " – "
                       + d.AddSeconds(seg.End).ToString("h:mm tt", System.Globalization.CultureInfo.CurrentCulture)
                       + "  ·  " + who + "  ·  " + Fmt.Dur(seg.Length);
        }

        string SegmentKey(Segment seg)
        {
            if (seg.Cat != null) return Categories.KeyOf(seg.Cat);
            AppInfo a;
            return Categories.KeyOf(_meta.TryGetValue(seg.Exe, out a) ? a.CategoryName : Categories.Guess(seg.Exe, null));
        }

        // ------------------------------------------------------------ state
        Color ColorOf(string exe)
        {
            int slot;
            return _slots.TryGetValue(exe, out slot) && slot < Theme.Slots ? Theme.Series[slot] : Theme.Other;
        }

        Bitmap IconOf(string exe, string name)
        {
            Bitmap bmp;
            if (_icons.TryGetValue(exe, out bmp)) return bmp;
            string path = null;
            AppInfo a;
            if (!Categories.IsKey(exe) && _svc.Store.GetApps().TryGetValue(exe, out a)) path = a.Path;
            bmp = WinPlatform.LoadIcon(path) ?? LetterBadge(name ?? exe);
            _icons[exe] = bmp;
            return bmp;
        }

        static Bitmap LetterBadge(string name)
        {
            int sz = 36;
            var bmp = new Bitmap(sz, sz, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var path = RoundRect(new RectangleF(0, 0, sz - 1, sz - 1), 8))
                using (var br = new SolidBrush(Theme.Blend(Theme.Fg, Theme.Bg, 0.12)))
                    g.FillPath(br, path);
                string letter = (name ?? "?").Trim();
                letter = letter.Length > 0 ? letter.Substring(0, 1).ToUpperInvariant() : "?";
                using (var f = new Font(Theme.Base.FontFamily, 21f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var br = new SolidBrush(Theme.Fg))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(letter, f, br, new RectangleF(0, 0, sz, sz), sf);
                }
            }
            return bmp;
        }

        static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = radius * 2;
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        bool DayMode { get { return _mode == "today" || _mode == "day"; } }

        /// <summary>Show one day (e.g. from a search result).</summary>
        public void ShowDay(DateTime day)
        {
            DateTime today = _svc.Today;
            if (day > today) day = today;
            _filterBucket = null;
            _day = day.Date;
            _followToday = _day == today;
            _mode = _followToday ? "today" : "day";
            PaintRange();
            ShowWindow();
        }

        public void PickRange(string key)
        {
            _filterBucket = null;
            _mode = key;
            if (key == "today") { _day = _svc.Today; _followToday = true; }
            SaveView();
            PaintRange();
            RefreshAll(false, false);
        }

        void PaintRange()
        {
            _range.Selected = Array.IndexOf(RangeKeys, _mode);   // a past day ("day") selects none
        }

        void Step(int delta)
        {
            if (!DayMode) return;
            DateTime today = _svc.Today;
            DateTime nd = _day.AddDays(delta);
            if (nd > today) nd = today;
            _filterBucket = null;
            _day = nd;
            _followToday = nd == today;
            _mode = _followToday ? "today" : "day";
            PaintRange();
            RefreshAll(false, false);
        }

        void GetRange(out string start, out string end)
        {
            DateTime today = _svc.Today;
            if (DayMode)
            {
                if (_followToday) _day = today;
                start = end = Fmt.Iso(_day);
            }
            else if (_mode == "all") { start = null; end = Fmt.Iso(today); }
            else { start = Fmt.Iso(today.AddDays(-(int.Parse(_mode, Fmt.Inv) - 1))); end = Fmt.Iso(today); }
        }

        bool ViewingLive { get { return !DayMode || _day >= _svc.Today; } }

        void Poll()
        {
            bool visible = Visible && WindowState != FormWindowState.Minimized;
            double now = _clock.Elapsed.TotalSeconds;
            if (visible || now - _lastHiddenPoll > 30)
            {
                _lastHiddenPoll = now;
                RefreshAll(false, !(visible && ViewingLive));
            }
            CheckPendingNews(false);
        }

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
                if (light) return;

                string start, end;
                GetRange(out start, out end);
                Summary data = _svc.GetSummary(start, end, _byCategory);
                _meta = _svc.Store.GetApps();
                _limits = _svc.Store.GetLimits();
                double now = _clock.Elapsed.TotalSeconds;
                if (forceSlots || _slots.Count == 0 || now - _slotsAt > 30)
                {
                    Summary ranked = _mode == "all" ? data : _svc.GetSummary(null, end, _byCategory);
                    var slots = new Dictionary<string, int>();
                    if (_byCategory)
                        foreach (AppTotal a in ranked.Apps) slots[a.Exe] = CategorySlot(Categories.NameOf(a.Exe));   // fixed colour per category
                    else
                        for (int i = 0; i < ranked.Apps.Count && i < Theme.Slots; i++) slots[ranked.Apps[i].Exe] = i;
                    _slots = slots;
                    _slotsAt = now;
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
                HourAxis axis = _svc.GetHourAxis();   // the chart and the timeline must share one axis
                _chart.Axis = axis;
                _timeline.Axis = axis;
                _chart.SetData(view, _slots);
                _chart.Selected = sel;
                RenderFilterHint();
                if (_info.Text.StartsWith("Hover over", StringComparison.Ordinal)) _info.Text = HoverHint;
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

        // ------------------------------------------------------------ game: XP, quests, streak
        void RenderGame()
        {
            _gameState = _svc.GetGame();
            GamePaint.ColorKey = _svc.GetLook(_gameState).Color;   // the level-reward colour of the pill and XP bars
            FitHeader();
        }

        /// <summary>Keep the header on one line: the game strip drops its XP bar when space is tight, and the status
        /// text gets an ellipsis rather than running under the strip.</summary>
        void FitHeader()
        {
            if (_game == null || _status == null || _pauseBox == null || _root == null) return;
            int inner = _root.ClientSize.Width - _root.Padding.Horizontal;
            int right = _pauseBox.Width + _game.Margin.Horizontal;
            int leftFixed = _titleLabel.PreferredWidth + _dot.PreferredWidth + _dot.Margin.Horizontal + _status.Margin.Horizontal;
            int statusWant = TextRenderer.MeasureText(_status.Text, _status.Font).Width + Theme.Px(4);
            bool compact = _gameState != null && leftFixed + Math.Min(statusWant, Theme.Px(170)) + _game.WidthFor(_gameState, false) + right > inner;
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
            if (!_hasPending || next == null) return;
            var news = new List<GameEvent>(_pendingNews);
            _pendingNews.Clear();
            _hasPending = false;
            next.Celebrate(news);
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
            var c = new ConfettiForm(RectangleToScreen(ClientRectangle), Environment.TickCount, _svc.GetLook(_gameState ?? _svc.GetGame()).Confetti, GamePaint.Xp);
            c.SetNews(news);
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
                case "paused": text = "Paused"; break;
                case "ignored": text = "Not tracking · ignored app"; break;
                default: text = "Waiting for a window"; break;
            }
            FocusSession f = _svc.Focus;
            if (f != null)
            {
                int left = (int)Math.Ceiling(f.Remaining(DateTime.Now));
                text += "  ·  Focus " + (left / 60) + ":" + (left % 60).ToString("00") + " left";
            }
            _status.Text = text;
            _dot.ForeColor = st.State == "active" ? Theme.Good : (st.State == "idle" || st.State == "paused") ? Theme.Warn : Theme.Muted;
        }

        void RenderPeriod()
        {
            Summary d = _data;
            DateTime today = _svc.Today;
            if (DayMode)
                _period.Text = _day == today ? "Today" : Fmt.DayLabel(_day, _day.Year != today.Year);
            else
                _period.Text = Fmt.ShortDay(Fmt.ParseDay(d.Start)) + " – " + Fmt.ShortDay(Fmt.ParseDay(d.End));
            _prev.Enabled = DayMode;
            _next.Enabled = DayMode && _day < today;
        }

        // categories keep one colour everywhere (hero bar, Categories chart and list): Work blue, Games orange, ...
        readonly Dictionary<string, int> _customCats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Colour slot of a category (Theme.Slots = the grey "other" colour).</summary>
        int CategorySlot(string name)
        {
            switch ((name ?? "").ToLowerInvariant())
            {
                case "work": return 0;
                case "games": return 1;
                case "browsing": return 2;
                case "entertainment": return 3;
                case "social": return 4;
                case "system": case "other": return Theme.Slots;
            }
            int s;
            if (_customCats.TryGetValue(name, out s)) return s;
            s = _customCats.Count == 0 ? 5 : _customCats.Count == 1 ? 6 : Theme.Slots;   // first two custom categories get green / purple
            _customCats[name] = s;
            return s;
        }

        Color CategoryColor(string name)
        {
            int s = CategorySlot(name);
            return s < Theme.Slots ? Theme.Series[s] : Theme.Other;
        }

        void RenderHero(string start, string end)
        {
            Summary d = _data;
            DateTime today = _svc.Today;
            _hero.Caption = DayMode ? (_day == today ? "Today" : Fmt.DayLabel(_day, _day.Year != today.Year))
                          : _mode == "7" ? "Last 7 days" : _mode == "30" ? "Last 30 days" : "All time";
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

            // facts on the right
            var facts = new List<KeyValuePair<string, string>>();
            string top = d.Apps.Count > 0 ? Fmt.Clip(d.Apps[0].Name, 24) : "\u2014";
            Bucket busiest = null;
            if (d.Total > 0) foreach (Bucket b in d.Buckets) if (busiest == null || b.Total > busiest.Total) busiest = b;
            if (DayMode)
            {
                if (busiest != null) facts.Add(new KeyValuePair<string, string>("Busiest hour", Fmt.HourLabel(int.Parse(busiest.Key, Fmt.Inv), false) + " \u00b7 " + Fmt.Dur(busiest.Total)));
                facts.Add(new KeyValuePair<string, string>("Most used", top));
                DayLength dl = _svc.GetDayLength(Fmt.Iso(_day));
                var cul = System.Globalization.CultureInfo.CurrentCulture;
                if (dl.First.HasValue) facts.Add(new KeyValuePair<string, string>("First \u2013 last", dl.First.Value.ToString("h:mm tt", cul) + " \u2013 " + dl.Last.Value.ToString("h:mm tt", cul)));
                if (dl.OnSeconds >= 60) facts.Add(new KeyValuePair<string, string>("PC on", Fmt.Dur(dl.OnSeconds)));
                else facts.Add(new KeyValuePair<string, string>(_byCategory ? "Categories" : "Apps", d.Apps.Count.ToString(Fmt.Inv)));
            }
            else
            {
                facts.Add(new KeyValuePair<string, string>("Daily average", Fmt.Dur(d.DailyAvg)));
                if (busiest != null) facts.Add(new KeyValuePair<string, string>(d.Kind == "week" ? "Busiest week" : "Busiest day", ChartControl.BucketLabel(d.Kind, busiest.Key, true) + " \u00b7 " + Fmt.Dur(busiest.Total)));
                facts.Add(new KeyValuePair<string, string>("Most used", top));
                facts.Add(new KeyValuePair<string, string>(_byCategory ? "Categories" : "Apps", d.Apps.Count.ToString(Fmt.Inv)));
            }
            _hero.Facts = facts;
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

        void OnHeroHover(int i)
        {
            List<SplitPart> parts = _hero.Parts;
            if (i < 0 || i >= parts.Count) { _info.Text = HoverHint; return; }
            double total = 0;
            foreach (SplitPart p in parts) total += p.Seconds;
            _info.Text = parts[i].Name + " \u00b7 " + Fmt.Dur(parts[i].Seconds) + " \u00b7 " + Math.Round(parts[i].Seconds / Math.Max(1, total) * 100).ToString(Fmt.Inv) + "% of the time";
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
                    rows.Add(new AppRow { Exe = a.Exe + UsageStore.Sep + n.Detail + UsageStore.Sep + n.Name, Parent = a.Exe,
                                          Name = n.Name, Seconds = n.Seconds, Share = Math.Min(1, n.Seconds / appSecs) });
                }
                if (kids.Count > DetailRows)
                    rows.Add(new AppRow { Exe = a.Exe + UsageStore.Sep + "+more", Parent = a.Exe, MoreRow = true,
                                          Name = "+" + (kids.Count - DetailRows) + " more  ·  open Sites & docs" });
            }
            AddMilestones(rows);
            _list.SetRows(rows);
        }

        /// <summary>Each app row gets its all-time total and the milestones around it (not category rows or details).</summary>
        void AddMilestones(List<AppRow> rows)
        {
            if (_byCategory || _gameState == null) return;
            foreach (AppRow r in rows)
            {
                double t;
                if (r.IsDetail || r.Ignored || !_gameState.AppTotals.TryGetValue(r.Exe, out t)) continue;
                r.Lifetime = t;
                Service.MilestoneAround(t, out r.MsPrev, out r.MsNext);
            }
        }

        /// <summary>"12 sites", "3 documents" or "5 sites, 2 documents".</summary>
        public static string DetailHint(List<NameTime> kids)
        {
            int s = 0, d = 0;
            foreach (NameTime n in kids) { if (n.Detail == "doc") d++; else s++; }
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
            AppRow r = _list.RowAt(e.X, e.Y);
            if (r == null) return;
            if (r.Expandable) ToggleExpand(r.Exe);
            else if (r.MoreRow) OpenSites();
        }

        void OnListKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape && Filtering) { ClearFilters(); e.Handled = true; return; }
            AppRow r = _list.SelectedRow;
            if (r == null) return;
            if (e.KeyCode == Keys.Right && r.Expandable && !r.Expanded) { ToggleExpand(r.Exe); e.Handled = true; }
            else if (e.KeyCode == Keys.Left && (r.Expanded || r.IsDetail))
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
            _timeline.Visible = show;
            if (show) { _timeline.Origin = _svc.DayStartHour * 3600.0; _timeline.SetSegments(_svc.GetTimeline(Fmt.Iso(_day))); }
        }

        void OnChartHover(int i)
        {
            Summary d = _view;
            if (i < 0 || d == null || i >= d.Buckets.Count) { _info.Text = HoverHint; return; }
            Bucket b = d.Buckets[i];
            string label = ChartControl.BucketLabel(d.Kind, b.Key, false);
            if (b.Total <= 0) { _info.Text = label + " · no usage"; return; }
            var names = new Dictionary<string, string>();
            foreach (AppTotal a in d.Apps) names[a.Exe] = a.Name;
            var parts = new List<KeyValuePair<string, double>>(b.Apps);
            parts.Sort((x, y) => y.Value.CompareTo(x.Value));
            var sb = new StringBuilder(label + " · " + Fmt.Dur(b.Total) + "  —  ");
            for (int k = 0; k < parts.Count && k < 4; k++)
            {
                string nm;
                if (!names.TryGetValue(parts[k].Key, out nm)) nm = parts[k].Key;
                if (k > 0) sb.Append("  ·  ");
                sb.Append(Fmt.Clip(nm, 20)).Append(' ').Append(Fmt.Dur(parts[k].Value));
            }
            _info.Text = sb.ToString();
        }

        // ------------------------------------------------------------ list actions
        void OnListMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            ListViewItem it = _list.GetItemAt(e.X, e.Y);
            if (it == null) return;
            it.Selected = true;
            var row = (AppRow)it.Tag;
            if (row.IsDetail) return;   // a website / document row has no app menu
            if (Categories.IsKey(row.Exe)) { ShowCategoryMenu(row.Exe, e.Location); return; }
            _menuIgnore.Text = row.Ignored ? "Track again" : "Stop tracking";
            _menu.Show(_list, e.Location);
        }

        void OpenSelected()
        {
            AppRow r = _list.SelectedRow;
            if (r == null) return;
            if (r.IsDetail) { if (!r.MoreRow) OpenSites(); return; }   // (the "+N more" row opened it on the first click)
            string exe = r.Exe;
            // a double-click on an expandable app: undo the expand/collapse its first click did, then open the details
            if (r.Expandable && _lastToggle == exe && (DateTime.Now - _lastToggleAt).TotalMilliseconds <= SystemInformation.DoubleClickTime + 100)
            {
                _lastToggle = null;
                if (!_expanded.Remove(exe)) _expanded.Add(exe);
                RenderList();
            }
            if (Categories.IsKey(exe)) ShowCategoryMenu(exe, _list.PointToClient(Cursor.Position));
            else OpenApp(exe);
        }

        ContextMenuStrip _catMenu;

        /// <summary>The apps in a category (for the range on screen), each with "Move to" another category.</summary>
        public ContextMenuStrip BuildCategoryMenu(string catKey)
        {
            string cat = Categories.NameOf(catKey);
            string start, end;
            GetRange(out start, out end);
            List<CategoryApp> apps = _svc.AppsInCategory(cat, start, end);
            List<string> all = _svc.AllCategories();

            var menu = new ContextMenuStrip { ShowImageMargin = false, Font = Theme.Base };
            var head = new ToolStripMenuItem("Apps in " + cat + (DayMode ? "" : " (" + _period.Text + ")")) { Enabled = false, Font = new Font(Theme.Base, FontStyle.Bold) };
            menu.Items.Add(head);
            menu.Items.Add(new ToolStripSeparator());
            if (apps.Count == 0) menu.Items.Add(new ToolStripMenuItem("No apps in this period") { Enabled = false });
            foreach (CategoryApp a in apps)
            {
                CategoryApp app = a;
                // (Windows hides shortcut-style right-aligned text on items with a submenu, so the time goes in the text)
                var mi = new ToolStripMenuItem(Fmt.Clip(app.Name, 32) + "  ·  " + Fmt.Dur(app.Seconds));
                var sub = (ToolStripDropDownMenu)mi.DropDown;
                sub.ShowImageMargin = false;
                sub.Font = Theme.Base;
                if (app.OnlyByRule)
                {
                    mi.Text += "  (title rule)";
                    mi.DropDownItems.Add(new ToolStripMenuItem("Counted here by a title rule (" + app.Category + " otherwise)") { Enabled = false });
                    var rules = new ToolStripMenuItem("Title rules…");
                    rules.Click += delegate { OpenRules(); };
                    mi.DropDownItems.Add(rules);
                }
                else
                {
                    var head2 = new ToolStripMenuItem("Move to") { Enabled = false };
                    mi.DropDownItems.Add(head2);
                    foreach (string c in all)
                    {
                        if (string.Equals(c, app.Category, StringComparison.OrdinalIgnoreCase)) continue;
                        string target = c;
                        var mv = new ToolStripMenuItem(c);
                        mv.Click += delegate { Guard(delegate { _svc.SetCategory(app.Exe, target); RefreshAll(true, false); }); };
                        mi.DropDownItems.Add(mv);
                    }
                    mi.DropDownItems.Add(new ToolStripSeparator());
                    AppInfo info;
                    string guess = Categories.Guess(app.Exe, _meta.TryGetValue(app.Exe, out info) ? info.Path : null);
                    var auto = new ToolStripMenuItem("Automatic (" + guess + ")");
                    auto.Click += delegate { Guard(delegate { _svc.SetCategory(app.Exe, ""); RefreshAll(true, false); }); };
                    mi.DropDownItems.Add(auto);
                    var other = new ToolStripMenuItem("New category…");
                    other.Click += delegate { OpenApp(app.Exe); };   // its details window has a category box you can type into
                    mi.DropDownItems.Add(other);
                    if (app.RuleSeconds > 0.5)
                        mi.DropDownItems.Add(new ToolStripMenuItem(Fmt.Dur(app.RuleSeconds) + " of this is from a title rule and stays") { Enabled = false });
                }
                var details = new ToolStripMenuItem("Details…");
                details.Click += delegate { OpenApp(app.Exe); };
                mi.DropDownItems.Add(new ToolStripSeparator());
                mi.DropDownItems.Add(details);
                menu.Items.Add(mi);
            }
            return menu;
        }

        void ShowCategoryMenu(string catKey, Point at)
        {
            if (_catMenu != null) _catMenu.Dispose();
            _catMenu = BuildCategoryMenu(catKey);
            _catMenu.Show(_list, at);
        }

        void ToggleIgnoreSelected()
        {
            AppRow r = _list.SelectedRow;
            if (r == null || r.IsDetail) return;
            Guard(delegate { _svc.SetIgnored(r.Exe, !r.Ignored); RefreshAll(false, false); });
        }

        void DeleteSelected()
        {
            AppRow r = _list.SelectedRow;
            if (r == null || r.IsDetail) return;
            if (MessageBox.Show(this, "Permanently delete ALL recorded time for " + r.Name + "?", "Delete data",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Guard(delegate { _svc.DeleteUsage(r.Exe, null); RefreshAll(true, false); });
        }

        public void Guard(Action a)
        {
            try { a(); }
            catch (UserException ex) { MessageBox.Show(this, ex.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information); }
            catch (Exception ex)
            {
                Log.Error("action failed", ex);
                MessageBox.Show(this, "Something went wrong:\n" + ex.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public Service Svc { get { return _svc; } }

        public void OpenApp(string exe)
        {
            Form d;
            if (_dialogs.TryGetValue(exe, out d) && !d.IsDisposed) { d.Activate(); return; }
            var dlg = new AppDialog(this, exe);
            RegisterDialog(exe, dlg);
            dlg.Show(this);
        }

        public void OpenFocus() { OpenSingle("__focus__", () => new FocusDialog(this)); }
        public void OpenGames() { OpenSingle("__games__", () => new GamesDialog(this)); }
        public void OpenSites() { OpenSingle("__sites__", () => new SitesDialog(this)); }
        public void OpenInput() { OpenSingle("__input__", () => new InputDialog(this)); }
        public void OpenSearch() { OpenSingle("__search__", () => new SearchDialog(this)); }
        public void OpenRules() { OpenSingle("__rules__", () => new RulesDialog(this)); }
        public void OpenReports() { OpenSingle("__reports__", () => new ReportDialog(this)); }

        /// <summary>Write an HTML page to the data folder's reports subfolder and open it in the default browser.</summary>
        public void OpenHtml(string fileName, string html)
        {
            try
            {
                string dir = System.IO.Path.Combine(_svc.Store.Dir, "reports");
                System.IO.Directory.CreateDirectory(dir);
                string path = System.IO.Path.Combine(dir, fileName);
                System.IO.File.WriteAllText(path, html, new UTF8Encoding(false));
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log.Error("open report failed", ex);
                MessageBox.Show(this, "Couldn't open the report:\n" + ex.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public void OpenYearInReview(int year)
        {
            Guard(delegate { OpenHtml("year-in-review-" + year + ".html", Report.Year(_svc, year)); });
        }

        public void OpenLimits() { OpenSingle("__limits__", () => new LimitsDialog(this)); }
        public void OpenRecords() { OpenSingle("__records__", () => new RecordsDialog(this)); }
        public void OpenCalendar() { OpenSingle("__calendar__", () => new CalendarDialog(this)); }
        public void OpenProgress() { OpenSingle("__progress__", () => new ProgressDialog(this)); }
        public void OpenRewards() { OpenSingle("__rewards__", () => new RewardsDialog(this)); }
        /// <summary>Redraw the game strip after a look changed (the colour), without a full refresh.</summary>
        public void RefreshGame() { try { RenderGame(); } catch (Exception ex) { Log.Error("game refresh failed", ex); } }
        public void OpenRecap(Recap r) { OpenSingle("__recap__", () => new RecapDialog(this, r)); }
        public void OpenBackups() { OpenSingle("__backups__", () => new BackupsDialog(this)); }

        void OpenSingle(string key, Func<Form> make)
        {
            Form d;
            if (_dialogs.TryGetValue(key, out d) && !d.IsDisposed) { d.Activate(); return; }
            Form f = make();
            RegisterDialog(key, f);
            f.Show(this);
        }

        public void OpenSettings()
        {
            Form d;
            if (_dialogs.TryGetValue("__settings__", out d) && !d.IsDisposed) { d.Activate(); return; }
            var dlg = new SettingsDialog(this);
            RegisterDialog("__settings__", dlg);
            dlg.Show(this);
        }

        void RegisterDialog(string key, Form f)
        {
            _dialogs[key] = f;
            f.FormClosed += delegate { Form cur; if (_dialogs.TryGetValue(key, out cur) && cur == f) _dialogs.Remove(key); };
        }

        public void CloseOtherDialogs(Form keep)
        {
            foreach (Form f in new List<Form>(_dialogs.Values)) if (f != keep) { try { f.Close(); } catch { } }
        }

        public void CloseDialogs()
        {
            foreach (Form f in new List<Form>(_dialogs.Values)) { try { f.Close(); } catch { } }
            _dialogs.Clear();
        }

        public void ExportCsv(IWin32Window owner)
        {
            using (var dlg = new SaveFileDialog
            {
                Title = "Export usage", DefaultExt = "csv", FileName = "time-usage.csv", AddExtension = true,
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*", OverwritePrompt = true
            })
            {
                if (dlg.ShowDialog(owner) != DialogResult.OK) return;
                try { File.WriteAllText(dlg.FileName, _svc.ExportCsv(), new UTF8Encoding(true)); }
                catch (Exception ex)
                {
                    MessageBox.Show(owner, ex.Message, "Export failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        // ------------------------------------------------------------ window state
        public void ShowWindow()
        {
            if (IsDisposed) return;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            RefreshAll(false, false);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!AllowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                SavePlacement();
                Hide();
                var h = HiddenToTray;
                if (h != null) h();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_timer != null) { _timer.Stop(); _timer.Dispose(); }
                if (_newsDelay != null) { _newsDelay.Stop(); _newsDelay.Dispose(); }
                foreach (Bitmap b in _icons.Values) if (b != null) b.Dispose();
                _icons.Clear();
            }
            base.Dispose(disposing);
        }

        public bool ShouldShowErrorBox()
        {
            double now = _clock.Elapsed.TotalSeconds;
            if (now - _lastErrorBox < 60) return false;
            _lastErrorBox = now;
            return true;
        }
    }

    /// <summary>The clock-face icon, drawn at any size.</summary>
    public static class AppIcon
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        public static Icon Make(int size)
        {
            using (var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    float u = size / 64f;
                    using (var blue = new SolidBrush(Color.FromArgb(37, 125, 224)))
                        g.FillEllipse(blue, 4 * u, 4 * u, 56 * u, 56 * u);
                    g.FillEllipse(Brushes.White, 10 * u, 10 * u, 44 * u, 44 * u);
                    using (var pen = new Pen(Color.FromArgb(25, 25, 25), Math.Max(1.5f, 5 * u)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawLine(pen, 32 * u, 32 * u, 32 * u, 16 * u);
                        g.DrawLine(pen, 32 * u, 32 * u, 44 * u, 38 * u);
                    }
                }
                IntPtr h = bmp.GetHicon();
                try
                {
                    using (Icon tmp = Icon.FromHandle(h)) return (Icon)tmp.Clone();
                }
                finally { try { DestroyIcon(h); } catch { } }
            }
        }
    }
}
