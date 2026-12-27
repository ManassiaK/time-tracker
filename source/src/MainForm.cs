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
    public sealed partial class MainForm : Form
    {
        const int PollMs = 2000;

        readonly Service _svc;
        readonly Tracker _tracker;
        readonly Dictionary<string, Form> _dialogs = new Dictionary<string, Form>();
        readonly Dictionary<string, Bitmap> _icons = new Dictionary<string, Bitmap>();
        readonly Dictionary<string, Bitmap> _siteIcons = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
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
        string _slotsCat;   // the category filter _slots was made for
        double _lastHiddenPoll;
        string _lastRefreshError;

        // controls
        Label _dot, _status, _period;
        Action _fitPeriod;         // the date's width, beside the period switch
        GameStrip _game;
        Label _titleLabel;
        Control _pauseBox;
        Label _pauseWords;
        const string PauseWords = "Pause tracking";
        GameState _gameState;
        public GameState LastGame { get { return _gameState; } }
        public GameStrip GameStrip { get { return _game; } }   // for tests
        Segmented _range;
        Button _prev, _next;
        HeroPanel _hero;
        public HeroPanel Hero { get { return _hero; } }   // for tests
        public ChartControl Chart { get { return _chart; } }   // for tests
        Comparison _cmp;                                   // this period vs the one before (null for All time)
        ListNote _listHint;
        TimelineControl _timeline;
        TableLayoutPanel _root;
        int _timelineRow, _chartRow, _infoRow;
        bool _fittingChart;
        const int ChartMax = 172, ChartMin = 90, ListMin = 170;   // 96-DPI px: the chart gives up height (down to ChartMin) so the list keeps ListMin
        const int ChartMore = 68, ChartTall = 980;                      // in a window taller than ChartTall it gets a quarter of what is more, up to ChartMore

        int ChartMost { get { return Theme.Px(ChartMax) + Math.Min(Theme.Px(ChartMore), Math.Max(0, (_root.Height - Theme.Px(ChartTall)) / 4)); } }
        int _chartMost;   // for the height the window had last

        /// <summary>A new height of the window: a chart that had all it may get has it again, before anything is laid out.</summary>
        void FitChartMost()
        {
            int most = ChartMost;
            RowStyle rs = _root.RowStyles[_chartRow];
            if (!_chartFolded && _foldTo < 0 && rs.Height >= _chartMost && rs.Height != most) rs.Height = most;
            _chartMost = most;
        }

        /// <summary>On a short screen or a large size setting, shrink the chart before the app list disappears.</summary>
        void FitChart()
        {
            if (_fittingChart || _root == null || _foldTo >= 0) return;
            _fittingChart = true;
            try
            {
                RowStyle rs = _root.RowStyles[_chartRow];
                if (_chartFolded) { if (rs.Height != 0) rs.Height = 0; return; }
                float want = rs.Height - (Theme.Px(ListMin) - _list.Height);
                want = Math.Max(Theme.Px(ChartMin), Math.Min(ChartMost, want));
                if (Math.Abs(want - rs.Height) > 1) rs.Height = want;
            }
            finally { _fittingChart = false; }
        }
        bool _chartFolded;
        FoldSwitch _fold;

        public bool ChartFolded { get { return _chartFolded; } }   // for tests

        /// <summary>Fold the hourly chart away (or back). Remembered in settings; the timeline always stays.</summary>
        public void SetChartFolded(bool folded)
        {
            _chartFolded = folded;
            float from = _root != null ? _root.RowStyles[_chartRow].Height : 0;
            EndFold();
            ApplyFold();
            MoveFold(from);
            try { _svc.SetChartFolded(folded); } catch (Exception ex) { Log.Error("saving chart fold failed", ex); }
        }

        // the chart folds and opens in steps: its row goes to the height ApplyFold gave it, the chart in it is cut off rather
        // than squashed, and what lies below moves along
        Motion _foldWay;
        float _foldTo = -1;   // where the row is going, -1 when it isn't

        public float ChartRowHeight { get { return _root.RowStyles[_chartRow].Height; } }   // for tests

        void MoveFold(float from)
        {
            if (!Motion.Possible(_root) || PageShowing) return;
            float to = _root.RowStyles[_chartRow].Height;
            if (Math.Abs(from - to) < 1) return;
            if (_foldWay == null) _foldWay = new Motion(_root, Spring.DefaultSpatial, 0, FoldStep);
            _foldTo = to;
            int pad = Theme.Px(4);
            _chart.Margin = new Padding(Theme.Px(CardPad), pad, Theme.Px(CardPad), 0);
            _chart.Full = (int)Math.Max(from, to) - pad;
            _foldWay.Run(from, to);
        }

        void FoldStep()
        {
            if (_foldTo < 0) return;
            if (!_foldWay.Moving) { EndFold(); ApplyFold(); return; }
            _root.RowStyles[_chartRow].Height = Math.Max(0, _foldWay.F);
        }

        void EndFold()
        {
            if (_foldTo < 0) return;
            _root.RowStyles[_chartRow].Height = _foldTo;
            _foldTo = -1;
            _chart.Full = 0;
            _foldWay.Jump(_foldWay.Target);
        }

        void ApplyFold()
        {
            if (_root == null) return;
            _root.SuspendLayout();
            _fold.Set(!_chartFolded, "Show hourly chart");
            ShowHint();
            _legend.Visible = !_chartFolded;   // inside its own panel with fixed cells, so hiding it is safe
            // Never hide _chart itself: a hidden control gives up its cell in _root and every row below shifts up one.
            _chart.Margin = new Padding(Theme.Px(CardPad), _chartFolded ? 0 : Theme.Px(4), Theme.Px(CardPad), 0);
            if (_chartFolded) _root.RowStyles[_chartRow].Height = 0;
            else _root.RowStyles[_chartRow].Height = ChartMost;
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
        public ContextMenuStrip RowMenu { get { return _menu; } }   // for tests
        public string StatusText { get { return _status.Text; } }   // for tests
        public void FlipPause() { _pause.Checked = !_pause.Checked; }   // for pictures: without asking for how long
        public string PeriodText { get { return _period.Text; } }        // for tests
        public string ListHintText { get { return _listHint.Said; } }   // for tests
        public ListNote ListHint { get { return _listHint; } }
        public TimelineControl TimelineStrip { get { return _timeline; } }   // for tests

        /// <summary>For tests: null when every row of _root holds its own visible control, else what's wrong. A hidden
        /// control gives up its cell in _root and every row below shifts up one (size its row to 0 instead).</summary>
        public string RootLayoutProblem()
        {
            // the page host, once a page has been opened, is one more control: hidden, it takes no room (PushPage)
            int count = _root.Controls.Count - (_pageHost != null ? 1 : 0);
            if (PageShowing) return "a page is up";
            if (count != _root.RowStyles.Count) return count + " controls in " + _root.RowStyles.Count + " rows";
            for (int i = 0; i < count; i++)
            {
                Control c = _root.Controls[i];
                string name = c.GetType().Name + (c.Text.Length > 0 && c.Text.Length < 30 ? " '" + c.Text + "'" : "");
                if (!c.Visible) return name + " in row " + i + " is hidden: size its row to 0 instead";
                int row = _root.GetPositionFromControl(c).Row;
                if (row != i) return name + " sits in row " + row + ", not " + i;
            }
            return null;
        }
        Toggle _pause;
        ContextMenuStrip _menu, _insights, _tools;
        public ContextMenuStrip InsightsMenu { get { return _insights; } }   // for tests
        public ContextMenuStrip ToolsMenu { get { return _tools; } }
        ToolStripMenuItem _menuIgnore, _menuSpicy, _detailSpicy;
        ContextMenuStrip _detailMenu;   // a website or document row: only the spicy tick
        ContextMenuStrip _pauseMenu;    // how long to pause, when the header's switch is turned on
        public ContextMenuStrip DetailMenu { get { return _detailMenu; } }   // for tests
        Timer _timer;
        Control _hdr;              // the header row: a page takes every row under it
        Button _updateBtn;         // the rail's "Update", shown while a newer version waits
        bool _updateShown;
        public Button UpdateButton { get { return _updateBtn; } }   // for tests
        public bool UpdateShown { get { return _updateShown; } }

        public bool AllowClose;
        /// <summary>Set around Show: the window comes up without taking the keyboard (Program: a new look while you do something else).</summary>
        public bool ShowQuietly;
        protected override bool ShowWithoutActivation { get { return ShowQuietly; } }
        /// <summary>Called after every status read (the tray uses it for its tooltip).</summary>
        public Action<Status> StatusChanged;
        public Action QuitRequested;
        public Action ClosedToTray;   // the X hid it: Program frees it a while later (no VisibleChanged is raised while closing)
        public const string QuitText = "Quit Time Tracker";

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
            Theme.DarkTitleBar(Handle, Theme.Window);
        }

        // ------------------------------------------------------------ remembered size, position and view
        string _lastPlacement;
        FormWindowState _lastState = FormWindowState.Normal;   // never Minimized: what the window goes back to
        bool _wasMinimized;
        /// <summary>Called once when the window comes back from the taskbar (Program: a new look that waited for it).</summary>
        public Action Unminimized;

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

        /// <summary>It comes with everything in it. Windows shows a window at once, and each part white until it is painted: in dark
        /// mode a white flash. (An error meanwhile: Program.OnUiError uncloaks it, or its box would be invisible with it.)</summary>
        protected override void SetVisibleCore(bool value)
        {
            if (!value || Visible || IsDisposed) { base.SetVisibleCore(value); return; }
            IntPtr h = Handle;
            bool cloaked = Theme.Cloak(h, true);
            try
            {
                base.SetVisibleCore(true);
                if (cloaked && !IsDisposed) PageFade.PaintNow(this);
            }
            finally { if (cloaked) Theme.Cloak(h, false); }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            bool back = _wasMinimized && WindowState != FormWindowState.Minimized;
            _wasMinimized = WindowState == FormWindowState.Minimized;
            if (back && Unminimized != null) { Action a = Unminimized; Unminimized = null; a(); }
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
            if (p.Length > 0 && Period.IndexOf(p[0]) >= 0 && p[0] != "today") { _mode = p[0]; PaintRange(); }
            if (p.Length > 1 && p[1] == "categories") { _byCategory = true; _group.Selected = 1; }
        }

        void SaveView()
        {
            string v = (DayMode ? "today" : _mode) + "," + (_byCategory ? "categories" : "apps");
            try { _svc.SetLastView(v); } catch (Exception ex) { Log.Error("saving view failed", ex); }
        }

        // ------------------------------------------------------------ layout
        // Google's layout (Material 3): a navigation rail on the left, the header and the period switch on the window's
        // tinted ground, then three cards: the summary (HeroPanel paints its own), the hours (chart, timeline and the
        // hint under them) and the list. CardTable paints the last two behind their rows.
        const int CardPad = 20;   // a card's inside margin, left and right, in 96-DPI pixels

        /// <summary>How wide the header, the cards and the pages get, in 96-DPI pixels. In a wider window they are a column in the
        /// middle: across a whole 4K screen a value is a hand's width from its name, and a bar is a thin line.</summary>
        public const int MostWide = 1240;

        /// <summary>The room beside that column. All of it is the table's padding, so what lies on it needs to know nothing.</summary>
        void FitSides(Padding edge)
        {
            int spare = Math.Max(0, (_root.Width - edge.Horizontal - Theme.Px(MostWide)) / 2);
            var p = new Padding(edge.Left + spare, edge.Top, edge.Right + spare, edge.Bottom);
            if (_root.Padding != p) _root.Padding = p;
        }

        bool _besides;

        /// <summary>The mouse wheel beside the column scrolls what is in it at that height, as if the mouse were there. (Windows
        /// hands the wheel up from whatever has no use for it, so everything beside the column ends up here.)</summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            var h = e as HandledMouseEventArgs;
            if (h == null || h.Handled || _besides) return;
            Rectangle column = RectangleToClient(_root.RectangleToScreen(new Rectangle(_root.Padding.Left, 0, _root.Width - _root.Padding.Horizontal, _root.Height)));
            var page = TopPage as DialogPage;
            if (page != null) column = RectangleToClient(page.Dialog.Parent.RectangleToScreen(page.Dialog.Bounds));   // a form's is narrower
            if (e.X < _root.Left || e.Y < _hdr.Bottom || e.X >= column.Left && e.X < column.Right) return;
            Point at = PointToScreen(new Point(column.Left + column.Width / 2, e.Y));
            Control c = this, k;
            while ((k = c.GetChildAtPoint(c.PointToClient(at), GetChildAtPointSkip.Invisible | GetChildAtPointSkip.Disabled)) != null) c = k;
            if (c == this || !c.IsHandleCreated) return;
            _besides = true;   // it comes back here when nothing there scrolls either
            try { SendMessage(c.Handle, 0x020A, (IntPtr)(e.Delta << 16), (IntPtr)((at.Y & 0xFFFF) << 16 | at.X & 0xFFFF)); }   // WM_MOUSEWHEEL
            finally { _besides = false; }
            h.Handled = true;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

        void Build()
        {
            BackColor = Theme.Window;
            var root = new CardTable
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                Padding = new Padding(Theme.Px(4), Theme.Px(8), Theme.Px(20), Theme.Px(16)),
                BackColor = Theme.Window
            };
            _root = root;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Action<SizeType, float> row = (t, v) => root.RowStyles.Add(new RowStyle(t, v));
            int pad = Theme.Px(CardPad);
            Padding edge = root.Padding;
            root.Fitting = delegate { FitSides(edge); FitHeader(); FitChartMost(); };

            // header: title and status on the left, the pause switch on the right
            var hdr = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = new Padding(Theme.Px(4), 0, 0, 0) };
            hdr.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            hdr.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            hdr.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var hl = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Left };
            var title = UI.MakeLabel("Time Tracker", Theme.Title, Theme.Fg);
            _dot = UI.MakeLabel("●", Theme.Small, Theme.Muted);
            _dot.Margin = new Padding(Theme.Px(16), Theme.Px(7), Theme.Px(4), 0);   // as far down as the status: they stand on one line
            _status = UI.MakeClipLabel("Starting…", Theme.Base, Theme.Muted);
            _status.Margin = new Padding(0, Theme.Px(7), 0, 0);
            _titleLabel = title;
            hl.Controls.Add(title); hl.Controls.Add(_dot); hl.Controls.Add(_status);
            _game = new GameStrip { Margin = new Padding(Theme.Px(12), Theme.Px(2), Theme.Px(18), 0), Anchor = AnchorStyles.Right };
            _game.Clicked += ToggleProgress;   // the level pill opens the Progress page, and closes it again
            var pauseBox = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Right };
            _pause = new Toggle { Margin = new Padding(0, 0, Theme.Px(10), 0) };
            _pause.CheckedChanged += delegate { _tracker.Paused = _pause.Checked; RefreshAll(false, false); };
            _pauseMenu = UI.PauseMenu(_tracker, () => RefreshAll(false, false));   // turning it on asks for how long
            _pause.AskOn = UI.Opener(_pauseMenu, _pause);
            var pl = _pauseWords = UI.MakeLabel(PauseWords, Theme.Base, Theme.Fg);
            pl.Cursor = Cursors.Hand;
            _pause.AccessibleName = PauseWords;
            pl.MinimumSize = new Size(0, _pause.Height); pl.TextAlign = ContentAlignment.MiddleLeft;   // level with the switch
            pl.Click += (o, e) => { if (UI.LeftClick(e)) _pause.Flip(); };
            pauseBox.Controls.Add(_pause); pauseBox.Controls.Add(pl);
            _pauseBox = pauseBox;
            hdr.Controls.Add(hl, 0, 0); hdr.Controls.Add(_game, 1, 0); hdr.Controls.Add(pauseBox, 2, 0);
            root.Controls.Add(hdr); row(SizeType.AutoSize, 0);
            _hdr = hdr;

            // range row
            var rng = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, Theme.Px(8), 0, 0) };
            rng.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            rng.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _range = new Segmented(Period.Labels()) { Margin = new Padding(0), Anchor = AnchorStyles.Left };
            _range.Picked += i => PickRange(Period.All[i].Key);
            // the day stepper: previous, the date, next, on a tinted pill
            var right = new PillRow { AutoSize = true, WrapContents = false, Margin = new Padding(0), Padding = new Padding(Theme.Px(1)), Anchor = AnchorStyles.Right, BackColor = Theme.Surface2 };
            _prev = UI.MakeNavButton(false, delegate { Step(-1); });
            _next = UI.MakeNavButton(true, delegate { Step(1); });
            _period = new Label
            {
                AutoSize = false, Size = new Size(Theme.Px(170), Theme.Px(32)), TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Theme.Fg, Font = Theme.BaseBold, Margin = new Padding(Theme.Px(2), 0, Theme.Px(2), 0), BackColor = Color.Transparent   // the pill's round ends show at the corners
            };
            int rangeW = _range.Width;   // the whole switch: squeezed by the date it would report less
            // a narrow window: the date gets what the period switch and the arrows (a day has them) leave, or it would lie over "All time"
            _fitPeriod = delegate
            {
                int arrows = DayMode ? _prev.Width + _prev.Margin.Horizontal + _next.Width + _next.Margin.Horizontal : 0;
                int room = rng.ClientSize.Width - rangeW - arrows - _period.Margin.Horizontal - right.Padding.Horizontal - Theme.Px(6);
                _period.Width = Math.Max(Theme.Px(110), Math.Min(Theme.Px(170), room));
            };
            rng.Resize += delegate { _fitPeriod(); };
            right.Controls.Add(_prev); right.Controls.Add(_period); right.Controls.Add(_next);
            rng.Controls.Add(_range, 0, 0); rng.Controls.Add(right, 1, 0);
            root.Controls.Add(rng); row(SizeType.AutoSize, 0);

            // hero: the total in large type, "vs before" chip, facts on the right, the day split by category; a card of its own
            _hero = new HeroPanel { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, Theme.Px(10)) };
            _hero.HoverChanged += delegate { HoverTip.Set(_hero, _hero.Card); };
            _hero.PartClicked += i => ClickCategory(i);

            root.Controls.Add(_hero); row(SizeType.Absolute, HeroPanel.PreferredHeightNow() + Theme.Px(20));   // plus its margins

            // the hours card
            // chart header: a fold switch, then the legend. Folding hides the chart (the timeline stays) so the list gets the room.
            int cardTop = root.RowStyles.Count;
            var ch = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(pad - Theme.Px(1), Theme.Px(10), pad, 0), Padding = new Padding(0), BackColor = Theme.Bg };
            ch.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            ch.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ch.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _fold = new FoldSwitch { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, Theme.Px(8), 0) };
            _fold.Click += delegate { SetChartFolded(!_chartFolded); };
            HoverTip.Attach(_fold, () => _chartFolded ? "Show the hourly chart" : "Hide the hourly chart to see more apps");
            _legend = new LegendControl { Dock = DockStyle.Fill, Margin = new Padding(0) };
            ch.Controls.Add(_fold, 0, 0); ch.Controls.Add(_legend, 1, 0);
            root.Controls.Add(ch); row(SizeType.Absolute, Theme.Px(22) + Theme.Px(10));
            _chart = new ChartControl { Today = () => _svc.Today, Dock = DockStyle.Fill, Margin = new Padding(pad, Theme.Px(4), pad, 0) };
            _chart.HoverChanged += i => HoverTip.Set(_chart, BarCard(i));
            _chart.BarClicked += i => ClickBar(i);
            _chartRow = root.RowStyles.Count;
            root.Controls.Add(_chart); row(SizeType.Absolute, Theme.Px(ChartMax));
            _timeline = new TimelineControl { Dock = DockStyle.Fill, Margin = new Padding(pad, Theme.Px(2), pad, 0), ColorFor = SegmentColor };
            _timeline.HoverChanged += delegate { TimelineHover(); };
            _timeline.GapHoverChanged += delegate { TimelineHover(); };
            _timeline.Dragging += (a, b) => HoverTip.Now(_timeline, new HoverText(SpanText(a, b), Fmt.Dur(b - a)));
            _timeline.RangeSelected += (a, b) => ShowRangeMenu(RangeMenu(a, b));
            _timelineRow = root.RowStyles.Count;
            root.Controls.Add(_timeline); row(SizeType.Absolute, Theme.Px(22));
            _info = new ClipLabel
            {
                Text = HoverHint, AutoSize = false, Dock = DockStyle.Fill, Font = Theme.Small, ForeColor = Theme.Muted, BackColor = Theme.Bg,
                Margin = new Padding(pad, 0, pad, Theme.Px(6)), TextAlign = ContentAlignment.MiddleLeft
            };
            _infoRow = root.RowStyles.Count;
            root.Controls.Add(_info); row(SizeType.Absolute, InfoHeight);
            root.AddCard(cardTop, root.RowStyles.Count - 1);

            root.Controls.Add(Line()); row(SizeType.Absolute, Theme.Px(10));   // the gap between the cards

            // the list card
            // list header
            cardTop = root.RowStyles.Count;
            var lh = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(pad, Theme.Px(12), pad, 0), BackColor = Theme.Bg };
            lh.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            lh.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _group = new Segmented("Apps", "Categories") { Margin = new Padding(0) };
            _group.Picked += i => SetGrouping(i == 1);
            lh.Controls.Add(_group, 0, 0);
            _listHint = new ListNote { Dock = DockStyle.Fill, Margin = new Padding(Theme.Px(12), 0, 0, 0) };
            _listHint.Hint(AppsHint);
            _listHint.Chip.Click += delegate { if (Filtering) ClearFilters(); else if (UndoShowing) Undo(); _list.Select(); };   // the chip goes: the keys go on in the list
            lh.Controls.Add(_listHint, 1, 0);
            root.Controls.Add(lh); row(SizeType.AutoSize, 0);

            // list
            _list = new AppList { Dock = DockStyle.Fill, Margin = new Padding(pad - AppList.CellPad, Theme.Px(6), pad - AppList.CellPad, Theme.Px(10)), ColorFor = ColorOf, IconFor = IconOf, SiteIconFor = SiteIconFor };
            _list.ItemActivate += delegate { OpenSelected(); };
            _list.MouseUp += OnListMouseUp;
            _list.MouseClick += OnListMouseClick;
            _list.KeyDown += OnListKeyDown;
            root.Controls.Add(_list); row(SizeType.Percent, 100);
            _list.SizeChanged += delegate { FitChart(); };
            root.AddCard(cardTop, root.RowStyles.Count - 1);

            // the side rail: Home, the two menus (things to look at, things to do), Progress; Update and Settings at the bottom
            // the menus' items come from DialogCatalog, in its order
            _insights = UI.MakeMenu();
            _tools = UI.MakeMenu();
            foreach (CatalogEntry e in DialogCatalog.All)
            {
                ContextMenuStrip m = e.Menu == "Insights" ? _insights : e.Menu == "Tools" ? _tools : null;
                if (m == null || (e.Hidden != null && e.Hidden())) continue;
                CatalogEntry ce = e;
                if (e.Group != null)
                {
                    // a group of pages is one item, made when its first page comes by; the pages switch between themselves
                    CatalogGroup grp = DialogCatalog.FindGroup(e.Group);
                    bool made = false;
                    foreach (ToolStripItem it in m.Items) if (it.Tag as string == grp.Id) made = true;
                    if (made) continue;
                    if (grp.Separator) m.Items.Add(UI.MenuLine());
                    string gid = grp.Id;
                    ToolStripMenuItem pages = UI.MenuItem(grp.Text, () => Open(DialogCatalog.LastOf(gid)));
                    pages.Tag = gid;
                    m.Items.Add(pages);
                    continue;
                }
                if (e.Separator) m.Items.Add(UI.MenuLine());
                m.Items.Add(UI.MenuItem(e.Text, () => Open(ce)));
            }
            // Quit is the last item of Tools (and in the tray menu): as a button of its own it was one stray click from stopping the tracker
            _tools.Items.Add(UI.MenuLine());
            _tools.Items.Add(UI.MenuItem(QuitText, delegate { var q = QuitRequested; if (q != null) q(); }));
            var rail = new NavRail();
            _rail = rail;
            _railHome = rail.Add("home", "Home", delegate { ClosePages(); });
            _railInsights = MenuButton(rail, "bar_chart", "Insights", _insights);
            _railTools = MenuButton(rail, "build", "Tools", _tools);
            _railProgress = rail.Add("trophy", "Progress", delegate { ToggleProgress(); });
            // only there while the daily check has a newer version waiting (RenderStatus): Settings has "Update now"
            RailButton update = rail.Add("upgrade", "Update", delegate { OpenUpdate(); }, true);
            update.Tonal = true;
            update.Visible = false;
            _updateBtn = update;
            _railSettings = rail.Add("settings", "Settings", delegate { OpenSettings(); }, true);
            rail.SetActive(_railHome);

            Controls.Add(root);
            Controls.Add(rail);   // docked left; the cards fill the rest
            root.RowCount = root.RowStyles.Count;
            // every control gets its row by number, so the rows under the header can be hidden while a page is up
            // (PushPage) without anything moving into their place
            for (int i = 0; i < root.Controls.Count; i++) root.SetCellPosition(root.Controls[i], new TableLayoutPanelCellPosition(0, i));

            // right-click menu for the list
            _menu = UI.MakeMenu();
            _menuIgnore = UI.MenuItem("Stop tracking", ToggleIgnoreSelected);
            _menuSpicy = UI.MenuItem("Spicy", ToggleSpicySelected, true);   // ticked while it is (CoreSpicy.cs): a click marks it the other way
            _menu.Items.AddRange(new ToolStripItem[] { UI.MenuItem("Edit time / details", OpenSelected), UI.MenuItem("Set daily limit…", SetLimitSelected), _menuIgnore, _menuSpicy,
                                                       UI.MenuLine(), UI.MenuItem("Delete all its data…", DeleteSelected) });
            _detailMenu = UI.MakeMenu();
            _detailSpicy = UI.MenuItem("Spicy", ToggleSpicySelected, true);
            _detailMenu.Items.Add(_detailSpicy);
        }

        /// <summary>A rail item that opens its menu beside itself, its top level with the item's.</summary>
        static RailButton MenuButton(NavRail rail, string icon, string text, ContextMenuStrip menu)
        {
            RailButton b = null;
            // a click on the item while the menu is open first closes the menu (mouse down outside it); don't reopen it
            DateTime closedAt = DateTime.MinValue;
            menu.Closed += delegate { closedAt = DateTime.Now; if (b != null && !b.IsDisposed) b.Invalidate(); };
            b = rail.Add(icon, text, delegate
            {
                if ((DateTime.Now - closedAt).TotalMilliseconds < 250) return;
                menu.Show(b, new Point(b.Width - Theme.Px(8), 0));
            });
            return b;
        }

        // the side rail and the item lit for what is showing (UpdateRail)
        NavRail _rail;
        RailButton _railHome, _railInsights, _railTools, _railProgress, _railSettings;
        public NavRail Rail { get { return _rail; } }   // for tests

        /// <summary>Light the rail's item for what is up: Home without a page, else the menu the top page comes from.</summary>
        /// <summary>Lights the rail's item for the page on top: its menu, Progress or Settings. A page that is in no menu
        /// (an app's details, Customize, Backups) keeps the item of the page it was opened over, or Home.</summary>
        void UpdateRail()
        {
            if (_rail == null) return;
            RailButton active = null;
            for (int i = _pages.Count - 1; i >= 0 && active == null; i--) active = RailItemOf(_pages[i]);
            _rail.SetActive(active ?? _railHome);
        }

        RailButton RailItemOf(Control page)
        {
            if (page == _progress) return _railProgress;
            DialogPage p = page as DialogPage;
            Form d = p != null ? p.Dialog : null;
            if (d is SettingsDialog || d is BackupsDialog) return _railSettings;   // Backups: from Settings > Data
            if (d is RewardsDialog) return _railProgress;                          // Customize: from Progress
            CatalogEntry e = d != null ? DialogCatalog.ForType(d.GetType()) : null;
            return e == null ? null : e.Menu == "Insights" ? _railInsights : e.Menu == "Tools" ? _railTools : null;
        }

        Panel Line()
        {
            // the gap between two cards: the window's own ground
            var p = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = Theme.Window };
            return p;
        }


        /// <summary>The line under the timeline: how-to's in the first week, afterwards only the card's bottom margin.</summary>
        void ShowHint()
        {
            _info.Text = HoverHint;
            RowStyle row = _root.RowStyles[_infoRow];
            if (row.Height != InfoHeight) row.Height = InfoHeight;
        }
        int InfoHeight { get { return Theme.Px(_svc.HintsWanted ? 28 : 14); } }

        string HoverHint
        {
            get
            {
                if (!_svc.HintsWanted) return "";
                // all time on the first day has hours too, but only a day has the timeline
                if (_chartFolded) return DayMode ? "Hover over the timeline for details  ·  drag across it to remove time" : "";
                string kind = _view != null ? _view.Kind : "hour";
                return kind == "day" ? "Hover over a bar for details  ·  click a day to open it"
                     : kind == "week" ? "Hover over a bar for details  ·  click a week to see just its apps"
                     : "Hover for details  ·  click an hour to see just its apps" + (DayMode ? "  ·  drag across the timeline to remove time" : "");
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
            if (_byCategory) { _byCategory = false; _group.Selected = 0; SaveView(); _filterBucket = null; same = false; }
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
                if (_svc.UndoSerial != _undoSeen) { _undoSeen = _svc.UndoSerial; _undoUntil = DateTime.Now.AddSeconds(60); }
                if (UndoShowing)
                {
                    _listHint.Say(_svc.UndoText, "Undo", false, "Undo\tCtrl+Z");
                    return;
                }
                _undoUntil = DateTime.MinValue;
                _listHint.Hint(_byCategory ? CategoriesHint : AppsHint);
                return;
            }
            var what = new List<string>();
            if (_filterCat != null) what.Add(Categories.NameOf(_filterCat));
            if (_filterBucket != null && _view != null) what.Add(ChartControl.BucketLabel(_view.Kind, _filterBucket, false, _svc.Today));
            string only = "Only " + string.Join(" at ", what.ToArray());
            _listHint.Say("", only, true, only + "\nShow all\tEsc");
        }
        // ---- undo: the list hint offers it for a minute after an edit (here or in a dialog); Ctrl+Z works all session
        int _undoSeen;
        DateTime _undoUntil = DateTime.MinValue;
        bool UndoShowing { get { return _svc.UndoText != null && DateTime.Now < _undoUntil; } }

        /// <summary>Undo the last edit (Ctrl+Z, the list hint). False when there's nothing to undo.</summary>
        public bool Undo()
        {
            if (_svc.UndoText == null) return false;
            Guard(_svc.Undo);
            RefreshAll(true, false);
            return true;
        }

        string RangeText(double a, double b) { return SpanText(a, b) + "  (" + Fmt.Dur(b - a) + ")"; }

        /// <summary>"1:05 PM – 1:17 PM", from timeline seconds.</summary>
        string SpanText(double a, double b)
        {
            DateTime d = _day.Date;   // timeline seconds count from midnight
            var cul = System.Globalization.CultureInfo.CurrentCulture;
            return d.AddSeconds(a).ToString("h:mm tt", cul) + " – " + d.AddSeconds(b).ToString("h:mm tt", cul);
        }

        /// <summary>What a stretch chosen on the timeline offers: removing it (with undo), or nothing.</summary>
        public ContextMenuStrip RangeMenu(double a, double b)
        {
            string day = Fmt.Iso(_day);
            ContextMenuStrip menu = UI.MakeMenu();
            menu.Items.Add(UI.MenuItem("Remove " + RangeText(a, b), delegate
            {
                Guard(delegate { _svc.RemoveTime(day, a, b); });
                _timeline.ClearSelection();
                RefreshAll(true, false);
            }));
            menu.Items.Add(UI.MenuLine());
            menu.Items.Add(UI.MenuItem("Cancel", _timeline.ClearSelection));
            menu.Closed += delegate
            {
                BeginInvoke((Action)delegate { _timeline.ClearSelection(); menu.Dispose(); });
            };
            return menu;
        }

        void ShowRangeMenu(ContextMenuStrip menu) { HoverTip.Off(_timeline); menu.Show(Cursor.Position); }

        // the how-to lines show during the first week of use only (Service.HintsWanted)
        string AppsHint { get { return _svc.HintsWanted ? "Double-click an app to edit it" : ""; } }
        string CategoriesHint { get { return _svc.HintsWanted ? "Right-click a category to see its apps and move them" : ""; } }

        public void SetGrouping(bool byCategory)
        {
            if (_byCategory == byCategory) return;
            _byCategory = byCategory;
            _group.Selected = byCategory ? 1 : 0;
            _filterBucket = null; _filterCat = null;   // bucket keys and categories mean something else in the other view
            SaveView();
            RefreshAll(true, false);
        }

        /// <summary>Timeline colour: per app, or per category (title rules included) when grouping.</summary>
        Color SegmentColor(Segment seg)
        {
            Color c = ColorOf(_byCategory ? SegmentKey(seg) : seg.Exe);
            // narrowed to a category, as the chart and the list are: the rest of the day only shows faintly
            bool faint = _filterCat != null && !_byCategory && !string.Equals(SegmentKey(seg), _filterCat, StringComparison.OrdinalIgnoreCase);
            return faint ? Theme.Blend(c, Theme.Surface1, 0.18) : c;
        }

        string NameOf(string exe)
        {
            AppInfo a;
            return (_meta.TryGetValue(exe, out a) ? a : new AppInfo { Exe = exe }).DisplayName;
        }

        /// <summary>The hover card of the timeline: the stretch under the mouse ("Code · 47m", then when), or the gap between
        /// two ("Break · 12m").</summary>
        void TimelineHover()
        {
            if (_timeline.IsDragging || _timeline.HasSelection) return;   // the card shows the stretch being chosen
            Segment seg = _timeline.HoverSegment;
            Break gap = _timeline.HoverGap;
            HoverText t = null;
            if (seg != null)
            {
                string who = NameOf(seg.Exe);
                if (_byCategory || seg.Cat != null) who += " (" + Categories.NameOf(SegmentKey(seg)) + ")";
                t = new HoverText(who, Fmt.Dur(seg.Length), SegmentColor(seg)).Add(SpanText(seg.Start, seg.End));
            }
            else if (gap != null) t = new HoverText(Service.GapName(gap), Fmt.Dur(gap.Length)).Add(SpanText(gap.Start, gap.End));
            HoverTip.Set(_timeline, t);
        }
        /// <summary>The line under the timeline (for tests).</summary>
        public string InfoText { get { return _info.Text; } }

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
            return _slots.TryGetValue(exe, out slot) ? Theme.SlotColor(slot) : Theme.Other;
        }

        /// <summary>A website's icon (<see cref="SiteIcons"/>), or its first letter on a tile (Tag = the letter) for one not on the
        /// list. Kept until the window goes.</summary>
        public Bitmap SiteIconFor(string site)
        {
            if (string.IsNullOrEmpty(site)) return null;
            Bitmap bmp;
            if (!_siteIcons.TryGetValue(site, out bmp)) { bmp = SiteIcons.Load(site) ?? LetterBadge(site); _siteIcons[site] = bmp; }
            return bmp;
        }

        Bitmap IconOf(string exe, string name)
        {
            Bitmap bmp;
            if (_icons.TryGetValue(exe, out bmp)) return bmp;
            bmp = LoadAppIcon(_svc, exe, name);
            _icons[exe] = bmp;
            return bmp;
        }

        /// <summary>An app's icon from its exe; once the exe is gone (uninstalled, moved), the copy kept in the data folder's
        /// <c>icons</c>; else its first letter on a tile (Tag = the letter). The caller owns it: the window keeps one per app,
        /// the quick glance its own while there is no window.</summary>
        public static Bitmap LoadAppIcon(Service svc, string exe, string name)
        {
            string path = null;
            AppInfo a;
            if (!Categories.IsKey(exe) && svc.Store.GetApps().TryGetValue(exe, out a)) path = a.Path;
            Bitmap bmp = WinPlatform.LoadIcon(path);
            if (path != null) bmp = KeptIcon(svc.Store.Dir, exe, bmp);   // only apps: a category or a website has no file
            return bmp ?? LetterBadge(name ?? exe);
        }

        /// <summary>The data folder's copy of an app's icon: written from the exe's (again once a month, for an app that
        /// changed its icon), read back when the exe gives none. A cache: not in the backups, safe to delete.</summary>
        public static Bitmap KeptIcon(string dir, string exe, Bitmap fromExe)
        {
            if (string.IsNullOrEmpty(dir)) return fromExe;
            string file = Path.Combine(Path.Combine(dir, "icons"), IconFileName(exe));
            try
            {
                if (fromExe != null)
                {
                    if (!File.Exists(file) || File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-30))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(file));
                        string tmp = file + ".tmp";
                        fromExe.Save(tmp, System.Drawing.Imaging.ImageFormat.Png);
                        if (File.Exists(file)) File.Delete(file);
                        File.Move(tmp, file);
                    }
                    return fromExe;
                }
                if (!File.Exists(file)) return null;
                using (var ms = new MemoryStream(File.ReadAllBytes(file)))
                using (var img = Image.FromStream(ms))
                    return new Bitmap(img);
            }
            catch (Exception ex) { Log.Error("kept icon " + exe, ex); return fromExe; }
        }

        /// <summary>An app key as a file name: lower case, anything but letters, digits, '.', '-' and '_' made '_', and a
        /// short hash of the key when that changed something (a game's <c>folder\game.exe</c>), so two keys never share one.</summary>
        public static string IconFileName(string exe)
        {
            string k = exe.ToLowerInvariant();
            var sb = new StringBuilder(k.Length);
            foreach (char ch in k) sb.Append((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '.' || ch == '-' || ch == '_' ? ch : '_');
            string s = sb.ToString();
            if (s.Length > 80) s = s.Substring(0, 80);
            if (s != k)
            {
                uint h = 2166136261;
                foreach (char ch in k) { h ^= ch; h *= 16777619; }
                s += "-" + h.ToString("x8");
            }
            return s + ".png";
        }

        static Bitmap LetterBadge(string name)
        {
            int sz = 36;
            var bmp = new Bitmap(sz, sz, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var br = new SolidBrush(Theme.Blend(Theme.Fg, Theme.Bg, 0.12)))
                    g.FillEllipse(br, 0, 0, sz - 1, sz - 1);   // a round avatar, as in Google's lists
                string letter = (name ?? "?").Trim();
                letter = letter.Length > 0 ? letter.Substring(0, 1).ToUpperInvariant() : "?";
                bmp.Tag = letter;   // the app list writes it on the app's coloured tile instead
                // the letter as an outline, not DrawString: GDI+'s glyph cache drew the app's font (loaded from memory) a
                // pixel differently now and then, and the pictures compare pixel for pixel
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var path = new GraphicsPath())
                using (var br = new SolidBrush(Theme.Fg))
                {
                    path.AddString(letter, Theme.Base.FontFamily, (int)FontStyle.Bold, 21f, new RectangleF(0, 0, sz, sz), sf);
                    g.FillPath(br, path);
                }
            }
            return bmp;
        }

        bool DayMode { get { return _mode == "today" || _mode == "day"; } }

        /// <summary>Show one day (from a day bar, a search result, the calendar, records). The pages that are up close, so
        /// the day is what you see; from a page's own click they close once that click is over.</summary>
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
            if (PageShowing)
            {
                if (IsHandleCreated) BeginInvoke((Action)delegate { ClosePages(); });
                else ClosePages();
            }
        }

        /// <summary>Show only this hour or week of the chart (a click on the busiest one in the hero); again: everything.</summary>
        public void ToggleBucket(string key)
        {
            _filterBucket = _filterBucket == key ? null : key;
            RefreshAll(false, false);
        }

        /// <summary>Show only this category's apps (a category key), as a click on it in the hero's bar does.</summary>
        public void ShowCategory(string catKey)
        {
            List<SplitPart> parts = _hero.Parts;
            for (int i = 0; i < parts.Count; i++)
                if (string.Equals(Categories.KeyOf(parts[i].Name), catKey, StringComparison.OrdinalIgnoreCase)) { ClickCategory(i); return; }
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
            _range.Selected = Period.IndexOf(_mode);   // a past day ("day") selects none
        }

        void Step(int delta)
        {
            if (!DayMode || (delta < 0 && !CanStepBack)) return;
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
            else { Period p = Period.Find(_mode); start = p.Start(today); end = p.End(today); }
        }

        bool ViewingLive { get { return !DayMode || _day >= _svc.Today; } }

        void Poll()
        {
            if (PageFade.Current != null) return;   // the next one will do: counting and painting would make the fade stumble
            bool visible = Visible && WindowState != FormWindowState.Minimized;
            double now = _clock.Elapsed.TotalSeconds;
            if (visible || now - _lastHiddenPoll > 30)
            {
                _lastHiddenPoll = now;
                RefreshAll(false, !(visible && ViewingLive));
            }
            CheckPendingNews(false);
        }

        // ------------------------------------------------------------ window state
        public void ShowWindow()
        {
            if (IsDisposed) return;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = _lastState;   // maximized before: maximized again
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
                HideProgress();   // opened again from the tray, the window shows the tracked time
                Hide();
                if (PageFade.Current != null) PageFade.Current.Dispose();   // Windows hides no window with its owner, and closing raises no VisibleChanged
                Action closed = ClosedToTray;
                if (closed != null) closed();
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
                foreach (Bitmap b in _siteIcons.Values) if (b != null) b.Dispose();
                _siteIcons.Clear();
                // menus aren't children of the window: one that was shown stays hooked to Windows' settings events, and
                // through its click handlers it would keep the whole freed window in memory (Program.FreeWindow)
                foreach (ContextMenuStrip m in new[] { _menu, _detailMenu, _insights, _tools, _manyMenu, _catMenu, _pauseMenu })
                    if (m != null) m.Dispose();
            }
            base.Dispose(disposing);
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
