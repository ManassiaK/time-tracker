using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>Today / 7 days / 30 days / All time buttons for the stats windows.</summary>
    sealed class RangePicker : FlowLayoutPanel
    {
        readonly Service _svc;
        readonly Dictionary<string, Button> _btns = new Dictionary<string, Button>();
        public string Mode = "7";
        public event Action Changed;

        public RangePicker(Service svc, string initial)
        {
            _svc = svc; Mode = initial;
            AutoSize = true; WrapContents = false; Margin = new Padding(0, 0, 0, Theme.Px(10));
            foreach (var kv in new[] { new[] { "today", "Today" }, new[] { "7", "7 days" }, new[] { "30", "30 days" }, new[] { "all", "All time" } })
            {
                string key = kv[0];
                Button b = UI.MakeButton(kv[1], delegate { Mode = key; StyleButtons(); var h = Changed; if (h != null) h(); }, key == Mode);
                _btns[key] = b;
                Controls.Add(b);
            }
        }

        void StyleButtons() { foreach (var kv in _btns) UI.Style(kv.Value, kv.Key == Mode); }

        public string Start
        {
            get
            {
                if (Mode == "all") return null;
                if (Mode == "today") return Fmt.Iso(_svc.Today);
                return Fmt.Iso(_svc.Today.AddDays(-(int.Parse(Mode, Fmt.Inv) - 1)));
            }
        }

        public string End { get { return Fmt.Iso(_svc.Today); } }
    }

    static class Ui3
    {
        public static Label Head(string text)
        {
            var l = UI.MakeLabel(text, Theme.Head, Theme.Fg);
            l.Margin = new Padding(0, Theme.Px(10), 0, Theme.Px(4));
            return l;
        }

        public static ComboBox Combo(bool editable, int widthPx)
        {
            return new ComboBox
            {
                DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Input, ForeColor = Theme.Fg, Font = Theme.Base, Width = widthPx, MaxDropDownItems = 16,
                Margin = new Padding(0, Theme.Px(1), Theme.Px(8), 0)
            };
        }

        public static string Count(double v) { return Math.Round(v).ToString("#,0", CultureInfo.CurrentCulture); }

        public static string Distance(double mm)
        {
            if (RegionInfo.CurrentRegion.IsMetric) return mm >= 1e6 ? (mm / 1e6).ToString("0.00", CultureInfo.CurrentCulture) + " km" : Count(mm / 1000) + " m";
            double ft = mm / 304.8;
            return ft >= 5280 ? (ft / 5280).ToString("0.00", CultureInfo.CurrentCulture) + " miles" : Count(ft) + " ft";
        }

        /// <summary>Sequential colour (one hue, light to dark) for heatmaps.</summary>
        public static Color Heat(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Theme.Blend(Theme.Accent, Theme.Bg, 0.10 + 0.90 * t);
        }
    }

    // ===================================================================== focus sessions
    public sealed class FocusDialog : DialogBase
    {
        readonly Panel _setup, _running;
        readonly ComboBox _length;
        readonly CheckedListBox _cats;
        readonly Label _clock, _detail;
        readonly Timer _timer = new Timer { Interval = 500 };

        public FocusDialog(MainForm app) : base(app, "Focus session")
        {
            // ---- setup
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Note("Work in a focused block. If you switch to an app in a category you tick below, " +
                                         "you'll get a gentle nudge. At the end you get a short summary.", Theme.Px(380)), 0, 0);
            var lenRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(12), 0, 0) };
            var ll = UI.MakeLabel("Length", Theme.Base, Theme.Fg); ll.Margin = new Padding(0, Theme.Px(4), Theme.Px(10), 0);
            _length = Ui3.Combo(false, Theme.Px(130));
            foreach (int m in new[] { 15, 25, 45, 50, 60, 90 }) _length.Items.Add(m + " minutes");
            _length.SelectedIndex = 1;
            lenRow.Controls.Add(ll); lenRow.Controls.Add(_length);
            g.Controls.Add(lenRow, 0, 1);
            g.Controls.Add(Ui3.Head("Count as distractions"), 0, 2);
            _cats = new CheckedListBox
            {
                BorderStyle = BorderStyle.None, BackColor = Theme.Bg, ForeColor = Theme.Fg, Font = Theme.Base, CheckOnClick = true,
                Dock = DockStyle.Fill, IntegralHeight = false
            };
            foreach (string c in app.Svc.AllCategories())
                _cats.Items.Add(c, c == "Social" || c == "Entertainment" || c == "Games");
            g.Controls.Add(_cats, 0, 3);
            var start = UI.MakeButton("Start focus", delegate { Start(); }, true);
            g.Controls.Add(DialogUi.Buttons(start, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 4);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _setup = new Panel { Dock = DockStyle.Fill };
            _setup.Controls.Add(g);

            // ---- running
            var r = Grid(1);
            r.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            r.Controls.Add(UI.MakeLabel("Focusing", Theme.Head, Theme.Fg), 0, 0);
            _clock = UI.MakeLabel("25:00", new Font(Theme.Base.FontFamily, Theme.Pt(34f), FontStyle.Bold), Theme.Fg);
            _clock.Margin = new Padding(0, Theme.Px(8), 0, Theme.Px(4));
            r.Controls.Add(_clock, 0, 1);
            _detail = UI.MakeLabel("", Theme.Base, Theme.Muted);
            _detail.MaximumSize = new Size(Theme.Px(380), 0);
            r.Controls.Add(_detail, 0, 2);
            var stop = UI.MakeButton("Stop early", delegate { Stop(); }, false);
            r.Controls.Add(DialogUi.Buttons(stop, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 3);
            r.RowStyles.Add(new RowStyle(SizeType.AutoSize)); r.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            r.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); r.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _running = new Panel { Dock = DockStyle.Fill };
            _running.Controls.Add(r);

            Controls.Add(_running); Controls.Add(_setup);
            _timer.Tick += delegate { Refresh2(); };
            _timer.Start();
            FormClosed += delegate { _timer.Stop(); _timer.Dispose(); };
            Refresh2();
            Place(430, 420);
        }

        void Refresh2()
        {
            FocusSession f = App.Svc.Focus;
            _setup.Visible = f == null;
            _running.Visible = f != null;
            if (f == null) return;
            int left = (int)Math.Ceiling(f.Remaining(DateTime.Now));
            _clock.Text = (left / 60) + ":" + (left % 60).ToString("00");
            _detail.Text = "Focused " + Fmt.Dur(f.Focused) + "  ·  distracted " + Fmt.Dur(f.Distracted) + "  ·  " + f.Distractions +
                           (f.Distractions == 1 ? " distraction" : " distractions") + "\nEnds at " + f.Ends.ToString("h:mm tt", CultureInfo.CurrentCulture);
        }

        void Start()
        {
            var cats = new List<string>();
            foreach (object o in _cats.CheckedItems) cats.Add((string)o);
            int minutes = new[] { 15, 25, 45, 50, 60, 90 }[Math.Max(0, _length.SelectedIndex)];
            try { App.Svc.StartFocus(minutes, cats, DateTime.Now); Refresh2(); App.RefreshAll(false, true); }
            catch (Exception ex) { Fail(ex); }
        }

        void Stop()
        {
            string s = App.Svc.StopFocus(DateTime.Now);
            Refresh2();
            App.RefreshAll(false, true);
            if (s != null) MessageBox.Show(this, "Focus session stopped.\n" + s, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    // ===================================================================== games
    public sealed class GamesDialog : DialogBase
    {
        readonly SimpleList _games, _sessions;
        readonly Label _facts;
        List<GameInfo> _data = new List<GameInfo>();

        public GamesDialog(MainForm app) : base(app, "Games")
        {
            var g = Grid(2);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            var note = DialogUi.Note("Apps in the Games category. A play session ends after 15 minutes away from the game; " +
                                     "sessions are counted from this version on. Not seeing a game? Set its category to Games in its details window.", Theme.Px(680));
            g.Controls.Add(note, 0, 0); g.SetColumnSpan(note, 2);
            _games = new SimpleList(new[] { "Game", "Played", "Sessions" }, new[] { 80, 70 }) { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), Theme.Px(12), 0) };
            _games.SelectedIndexChanged += delegate { Pick(); };
            g.Controls.Add(_games, 0, 1);
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _facts = UI.MakeLabel("Pick a game to see its sessions.", Theme.Base, Theme.Fg);
            _facts.MaximumSize = new Size(Theme.Px(300), 0);
            right.Controls.Add(_facts, 0, 0);
            _sessions = new SimpleList(new[] { "Session", "Length" }, new[] { 70 }) { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            right.Controls.Add(_sessions, 0, 1);
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.Controls.Add(right, 1, 1);
            var bt = DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false));
            g.Controls.Add(bt, 0, 2); g.SetColumnSpan(bt, 2);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);

            _data = app.Svc.GetGames();
            var rows = new List<string[]>(); var keys = new List<string>();
            foreach (GameInfo gi in _data) { rows.Add(new[] { gi.Name, Fmt.Dur(gi.Total), gi.Sessions.ToString(CultureInfo.CurrentCulture) }); keys.Add(gi.Exe); }
            _games.SetRows(rows, keys);
            if (_games.Items.Count > 0) _games.Items[0].Selected = true;
            Place(760, 500);
        }

        void Pick()
        {
            if (_games.SelectedItems.Count == 0) return;
            string exe = (string)_games.SelectedItems[0].Tag;
            GameInfo gi = _data.Find(x => x.Exe == exe);
            List<PlaySession> s = App.Svc.GetPlaySessions(exe);
            double avg = 0;
            foreach (PlaySession p in s) avg += p.Length;
            avg = s.Count > 0 ? avg / s.Count : 0;
            _facts.Text = gi.Name + "\nPlayed " + Fmt.Dur(gi.Total) + " in total\nFirst played " + Fmt.DayLabel(Fmt.ParseDay(gi.FirstDay), true) +
                          "\nLast played " + Fmt.DayLabel(Fmt.ParseDay(gi.LastDay), true) +
                          (s.Count > 0 ? "\nAverage session " + Fmt.Dur(avg) + ", longest " + Fmt.Dur(gi.Longest) : "");
            var cul = CultureInfo.CurrentCulture;
            var rows = new List<string[]>();
            foreach (PlaySession p in s)
                rows.Add(new[] { p.Start.ToString("ddd MMM d", cul) + "  " + p.Start.ToString("h:mm tt", cul) + " – " + p.End.ToString("h:mm tt", cul), Fmt.Dur(p.Length) });
            _sessions.SetRows(rows, null);
        }
    }

    // ===================================================================== websites and documents
    public sealed class SitesDialog : DialogBase
    {
        readonly RangePicker _range;
        readonly SimpleList _sites, _docs;
        readonly Label _note;

        public SitesDialog(MainForm app) : base(app, "Websites & documents")
        {
            var g = Grid(2);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            _range = new RangePicker(app.Svc, "7");
            _range.Changed += Reload;
            g.Controls.Add(_range, 0, 0); g.SetColumnSpan(_range, 2);
            g.Controls.Add(Ui3.Head("Websites"), 0, 1);
            g.Controls.Add(Ui3.Head("Documents"), 1, 1);
            _sites = new SimpleList(new[] { "Website", "Time" }, new[] { 80 }) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, Theme.Px(12), 0) };
            _docs = new SimpleList(new[] { "Document", "App", "Time" }, new[] { 110, 80 }) { Dock = DockStyle.Fill, Margin = new Padding(0) };
            g.Controls.Add(_sites, 0, 2); g.Controls.Add(_docs, 1, 2);
            _note = DialogUi.Note("", Theme.Px(680));
            g.Controls.Add(_note, 0, 3); g.SetColumnSpan(_note, 2);
            var bt = DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false));
            g.Controls.Add(bt, 0, 4); g.SetColumnSpan(bt, 2);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
            Reload();
            Place(760, 520);
        }

        void Reload()
        {
            var rows = new List<string[]>();
            foreach (NameTime n in App.Svc.GetSites(_range.Start, _range.End)) rows.Add(new[] { n.Name, Fmt.Dur(n.Seconds) });
            _sites.SetRows(rows, null);
            rows = new List<string[]>();
            foreach (NameTime n in App.Svc.GetDocuments(_range.Start, _range.End)) rows.Add(new[] { n.Name, n.Detail, Fmt.Dur(n.Seconds) });
            _docs.SetRows(rows, null);
            Settings s = App.Svc.Store.GetSettings();
            _note.Text = "Read from window titles, so it's a best guess (no browser extension needed). Recorded from this version on." +
                         (!s.TrackSites ? " Website tracking is off in Settings." : "") + (!s.TrackDocs ? " Document tracking is off in Settings." : "");
        }
    }

    // ===================================================================== keyboard & mouse
    /// <summary>Which keys you press most, on a standard keyboard layout.</summary>
    public sealed class KeyboardHeatmap : Control
    {
        sealed class Key { public string Label; public int Vk; public float X, Y, W; }
        static readonly List<Key> KeyLayout = BuildLayout();
        public Dictionary<int, double> Counts = new Dictionary<int, double>();
        public event Action<string> HoverChanged;
        int _hover = -1;

        public KeyboardHeatmap()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        static List<Key> BuildLayout()
        {
            var keys = new List<Key>();
            float y = 0;
            Action<object[], float> row = (items, startX) =>
            {
                float x = startX;
                for (int i = 0; i < items.Length; i += 3)
                {
                    float w = Convert.ToSingle(items[i + 2], CultureInfo.InvariantCulture);
                    if ((string)items[i] != "") keys.Add(new Key { Label = (string)items[i], Vk = (int)items[i + 1], X = x, Y = y, W = w });
                    x += w;
                }
                y += 1;
            };
            row(new object[] { "Esc", 0x1B, 1, "", 0, 1, "F1", 0x70, 1, "F2", 0x71, 1, "F3", 0x72, 1, "F4", 0x73, 1, "", 0, 0.5,
                               "F5", 0x74, 1, "F6", 0x75, 1, "F7", 0x76, 1, "F8", 0x77, 1, "", 0, 0.5, "F9", 0x78, 1, "F10", 0x79, 1, "F11", 0x7A, 1, "F12", 0x7B, 1 }, 0);
            row(new object[] { "`", 0xC0, 1, "1", 0x31, 1, "2", 0x32, 1, "3", 0x33, 1, "4", 0x34, 1, "5", 0x35, 1, "6", 0x36, 1, "7", 0x37, 1,
                               "8", 0x38, 1, "9", 0x39, 1, "0", 0x30, 1, "-", 0xBD, 1, "=", 0xBB, 1, "Back", 0x08, 2 }, 0);
            row(new object[] { "Tab", 0x09, 1.5, "Q", 0x51, 1, "W", 0x57, 1, "E", 0x45, 1, "R", 0x52, 1, "T", 0x54, 1, "Y", 0x59, 1, "U", 0x55, 1,
                               "I", 0x49, 1, "O", 0x4F, 1, "P", 0x50, 1, "[", 0xDB, 1, "]", 0xDD, 1, "\\", 0xDC, 1.5 }, 0);
            row(new object[] { "Caps", 0x14, 1.75, "A", 0x41, 1, "S", 0x53, 1, "D", 0x44, 1, "F", 0x46, 1, "G", 0x47, 1, "H", 0x48, 1, "J", 0x4A, 1,
                               "K", 0x4B, 1, "L", 0x4C, 1, ";", 0xBA, 1, "'", 0xDE, 1, "Enter", 0x0D, 2.25 }, 0);
            row(new object[] { "Shift", 0xA0, 2.25, "Z", 0x5A, 1, "X", 0x58, 1, "C", 0x43, 1, "V", 0x56, 1, "B", 0x42, 1, "N", 0x4E, 1, "M", 0x4D, 1,
                               ",", 0xBC, 1, ".", 0xBE, 1, "/", 0xBF, 1, "Shift", 0xA1, 2.75, "", 0, 0.5, "", 0, 1, "↑", 0x26, 1 }, 0);
            row(new object[] { "Ctrl", 0xA2, 1.25, "Win", 0x5B, 1.25, "Alt", 0xA4, 1.25, "Space", 0x20, 6.25, "Alt", 0xA5, 1.25, "Win", 0x5C, 1.25,
                               "Menu", 0x5D, 1.25, "Ctrl", 0xA3, 1.25, "", 0, 0.5, "←", 0x25, 1, "↓", 0x28, 1, "→", 0x27, 1 }, 0);
            return keys;
        }

        float Unit { get { return Math.Min((Width - 2) / 18.5f, (Height - 2) / 6.2f); } }

        RectangleF RectOf(Key k)
        {
            float u = Unit, gap = Math.Max(2, u * 0.08f);
            return new RectangleF(1 + k.X * u + gap / 2, 1 + k.Y * u * 1.0f + (k.Y > 0 ? u * 0.2f : 0) + gap / 2, k.W * u - gap, u - gap);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            double max = 0;
            foreach (Key k in KeyLayout) { double c; if (Counts.TryGetValue(k.Vk, out c)) max = Math.Max(max, c); }
            float u = Unit;
            using (var f = new Font(Theme.Base.FontFamily, Math.Max(6f, u * 0.24f), FontStyle.Regular, GraphicsUnit.Pixel))
                for (int i = 0; i < KeyLayout.Count; i++)
                {
                    Key k = KeyLayout[i];
                    double c; Counts.TryGetValue(k.Vk, out c);
                    double t = max > 0 ? Math.Sqrt(c / max) : 0;
                    Color fill = c > 0 ? Ui3.Heat(t) : Theme.Hover;
                    RectangleF r = RectOf(k);
                    using (var path = RoundRect(r, u * 0.12f))
                    {
                        using (var br = new SolidBrush(fill)) g.FillPath(br, path);
                        if (i == _hover) using (var pen = new Pen(Theme.Fg, 1.5f)) g.DrawPath(pen, path);
                    }
                    Color ink = t > 0.55 ? Theme.AccentText : Theme.Fg;
                    TextRenderer.DrawText(g, k.Label, f, Rectangle.Round(r), ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
        }

        static System.Drawing.Drawing2D.GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new System.Drawing.Drawing2D.GraphicsPath();
            float d = Math.Max(1, rad * 2);
            p.AddArc(r.Left, r.Top, d, d, 180, 90); p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int found = -1;
            for (int i = 0; i < KeyLayout.Count; i++) if (RectOf(KeyLayout[i]).Contains(e.Location)) { found = i; break; }
            if (found == _hover) return;
            _hover = found;
            Invalidate();
            var h = HoverChanged;
            if (h != null)
            {
                if (found < 0) h(null);
                else { double c; Counts.TryGetValue(KeyLayout[found].Vk, out c); h(KeyLayout[found].Label + ": " + Ui3.Count(c) + (c == 1 ? " press" : " presses")); }
            }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; Invalidate(); var h = HoverChanged; if (h != null) h(null); }
    }

    /// <summary>Where on screen you click, over all monitors.</summary>
    public sealed class ClickHeatmap : Control
    {
        public Dictionary<int, double> Heat = new Dictionary<int, double>();

        public ClickHeatmap()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Rectangle vs;
            try { vs = SystemInformation.VirtualScreen; } catch { vs = new Rectangle(0, 0, 1920, 1080); }
            if (vs.Width <= 0 || vs.Height <= 0) vs = new Rectangle(0, 0, 1920, 1080);
            float scale = Math.Min((Width - 2f) / vs.Width, (Height - 2f) / vs.Height);
            float w = vs.Width * scale, h = vs.Height * scale, ox = (Width - w) / 2, oy = (Height - h) / 2;
            using (var br = new SolidBrush(Theme.Hover)) g.FillRectangle(br, ox, oy, w, h);
            double max = 0;
            foreach (var kv in Heat) max = Math.Max(max, kv.Value);
            float cw = w / InputAggregator.GridW, ch = h / InputAggregator.GridH;
            foreach (var kv in Heat)
            {
                int cx = kv.Key % InputAggregator.GridW, cy = kv.Key / InputAggregator.GridW;
                using (var br = new SolidBrush(Ui3.Heat(Math.Sqrt(kv.Value / max)))) g.FillRectangle(br, ox + cx * cw, oy + cy * ch, cw + 0.5f, ch + 0.5f);
            }
            try
            {
                using (var pen = new Pen(Theme.Border))
                    foreach (Screen s in Screen.AllScreens)
                    {
                        Rectangle b = s.Bounds;
                        g.DrawRectangle(pen, ox + (b.Left - vs.Left) * scale, oy + (b.Top - vs.Top) * scale, b.Width * scale - 1, b.Height * scale - 1);
                    }
            }
            catch { }
            if (Heat.Count == 0)
                TextRenderer.DrawText(g, "No clicks recorded yet", Theme.Small, ClientRectangle, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    public sealed class InputDialog : DialogBase
    {
        readonly RangePicker _range;
        readonly Label[] _vals = new Label[4];
        readonly KeyboardHeatmap _kb;
        readonly ClickHeatmap _clicks;
        readonly SimpleList _apps;
        readonly Label _hover, _note;

        public InputDialog(MainForm app) : base(app, "Keyboard & mouse")
        {
            var g = Grid(2);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            int row = 0;
            _range = new RangePicker(app.Svc, "today");
            _range.Changed += Reload;
            g.Controls.Add(_range, 0, row); g.SetColumnSpan(_range, 2); row++;

            var stats = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = new Padding(0) };
            string[] names = { "Keys pressed", "Clicks", "Scrolls", "Mouse travelled" };
            for (int i = 0; i < 4; i++)
            {
                stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
                var cell = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
                cell.Controls.Add(UI.MakeLabel(names[i], Theme.Base, Theme.Muted));
                _vals[i] = UI.MakeLabel("0", Theme.Mid, Theme.Fg);
                cell.Controls.Add(_vals[i]);
                stats.Controls.Add(cell, i, 0);
            }
            g.Controls.Add(stats, 0, row); g.SetColumnSpan(stats, 2); row++;

            var kh = Ui3.Head("Keyboard");
            g.Controls.Add(kh, 0, row); g.SetColumnSpan(kh, 2); row++;
            _kb = new KeyboardHeatmap { Dock = DockStyle.Fill, Margin = new Padding(0) };
            _hover = UI.MakeLabel(" ", Theme.Small, Theme.Muted);
            _kb.HoverChanged += t => _hover.Text = t ?? "Hover over a key to see its count";
            g.Controls.Add(_kb, 0, row); g.SetColumnSpan(_kb, 2); row++;
            g.Controls.Add(_hover, 0, row); g.SetColumnSpan(_hover, 2); row++;

            g.Controls.Add(Ui3.Head("Where you click"), 0, row);
            g.Controls.Add(Ui3.Head("By app"), 1, row); row++;
            _clicks = new ClickHeatmap { Dock = DockStyle.Fill, Margin = new Padding(0, 0, Theme.Px(12), 0) };
            _apps = new SimpleList(new[] { "App", "Keys", "Clicks" }, new[] { 80, 70 }) { Dock = DockStyle.Fill, Margin = new Padding(0) };
            g.Controls.Add(_clicks, 0, row); g.Controls.Add(_apps, 1, row); row++;
            _note = DialogUi.Note("Only counts are kept: never what you type or the order of keys. Can be turned off in Settings.", Theme.Px(700));
            g.Controls.Add(_note, 0, row); g.SetColumnSpan(_note, 2); row++;
            var bt = DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false));
            g.Controls.Add(bt, 0, row); g.SetColumnSpan(bt, 2);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(200))); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
            _hover.Text = "Hover over a key to see its count";
            Reload();
            Place(780, 720);
        }

        void Reload()
        {
            InputSummary s = App.Svc.GetInput(_range.Start, _range.End);
            _vals[0].Text = Ui3.Count(s.Keys);
            _vals[1].Text = Ui3.Count(s.Clicks);
            _vals[2].Text = Ui3.Count(s.Scrolls);
            _vals[3].Text = Ui3.Distance(s.DistanceMm);
            _kb.Counts = s.KeyCounts; _kb.Invalidate();
            _clicks.Heat = s.Heat; _clicks.Invalidate();
            var clicks = new Dictionary<string, double>();
            foreach (NameTime n in s.PerAppClicks) clicks[n.Name] = n.Seconds;
            var names = new List<string>();
            var keys = new Dictionary<string, double>();
            foreach (NameTime n in s.PerAppKeys) { keys[n.Name] = n.Seconds; names.Add(n.Name); }
            foreach (NameTime n in s.PerAppClicks) if (!keys.ContainsKey(n.Name)) names.Add(n.Name);
            names.Sort((a, b) =>
            {
                double ka, kb2, ca, cb;
                keys.TryGetValue(a, out ka); keys.TryGetValue(b, out kb2); clicks.TryGetValue(a, out ca); clicks.TryGetValue(b, out cb);
                return (kb2 + cb).CompareTo(ka + ca);
            });
            var rows = new List<string[]>();
            foreach (string n in names)
            {
                double k, c; keys.TryGetValue(n, out k); clicks.TryGetValue(n, out c);
                rows.Add(new[] { n, Ui3.Count(k), Ui3.Count(c) });
            }
            _apps.SetRows(rows, null);
            if (!App.Svc.Store.GetSettings().InputStats) _note.Text = "Keyboard & mouse stats are turned off in Settings.";
        }
    }

    // ===================================================================== search
    public sealed class SearchDialog : DialogBase
    {
        readonly TextBox _query;
        readonly SimpleList _list;
        readonly Label _note;

        public SearchDialog(MainForm app) : base(app, "Search titles")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            _query = UI.MakeTextBox(Theme.Px(360));
            _query.Margin = new Padding(0, Theme.Px(2), Theme.Px(8), 0);
            _query.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Run(); } };
            bar.Controls.Add(_query);
            bar.Controls.Add(UI.MakeButton("Search", delegate { Run(); }, true));
            g.Controls.Add(bar, 0, 0);
            _list = new SimpleList(new[] { "Found", "App", "Type", "Day", "Time" }, new[] { 120, 80, 90, 70 }) { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            _list.ItemActivate += delegate
            {
                if (_list.SelectedItems.Count > 0) { App.ShowDay(Fmt.ParseDay((string)_list.SelectedItems[0].Tag)); }
            };
            g.Controls.Add(_list, 0, 1);
            _note = DialogUi.Note("", Theme.Px(680));
            g.Controls.Add(_note, 0, 2);
            g.Controls.Add(DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 3);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
            bool titles = app.Svc.Store.GetSettings().TrackTitles;
            _note.Text = "Searches websites, documents" + (titles ? " and window titles" : "") + ". Double-click a result to see that day." +
                         (titles ? "" : " Window titles are only saved while \"Track window titles\" is on in Settings.");
            Shown += delegate { _query.Focus(); };
            Place(760, 500);
        }

        /// <summary>Fill in the box and search (also used by the preview tool).</summary>
        public void SearchFor(string q) { _query.Text = q; Run(); }

        void Run()
        {
            try
            {
                List<SearchHit> hits = App.Svc.Search(_query.Text, 500);
                var rows = new List<string[]>(); var keys = new List<string>();
                foreach (SearchHit h in hits)
                {
                    rows.Add(new[] { h.Text, h.AppName, h.Kind, Fmt.ShortDay(Fmt.ParseDay(h.Day)), Fmt.Dur(h.Seconds) });
                    keys.Add(h.Day);
                }
                _list.SetRows(rows, keys);
                if (hits.Count == 0) MessageBox.Show(this, "Nothing found for \"" + _query.Text.Trim() + "\".", "Time Tracker");
            }
            catch (Exception ex) { Fail(ex); }
        }
    }

    // ===================================================================== title rules
    public sealed class RulesDialog : DialogBase
    {
        readonly SimpleList _list;
        readonly TextBox _contains;
        readonly ComboBox _app, _cat;

        public RulesDialog(MainForm app) : base(app, "Title rules")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Note("Sort time by window title. Example: title contains \"YouTube\" in Google Chrome → Entertainment. " +
                                         "Rules apply from now on and change the Categories view, category limits and the timeline; " +
                                         "app totals stay the same.", Theme.Px(560)), 0, 0);
            _list = new SimpleList(new[] { "Title contains", "App", "Category" }, new[] { 140, 120 }) { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            g.Controls.Add(_list, 0, 1);
            var add = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            _contains = UI.MakeTextBox(Theme.Px(150));
            _contains.Margin = new Padding(0, Theme.Px(1), Theme.Px(8), 0);
            _app = Ui3.Combo(false, Theme.Px(150));
            _cat = Ui3.Combo(true, Theme.Px(120));
            add.Controls.Add(_contains); add.Controls.Add(_app); add.Controls.Add(_cat);
            add.Controls.Add(UI.MakeButton("Add rule", delegate { Add(); }, false));
            g.Controls.Add(add, 0, 2);
            g.Controls.Add(DialogUi.Note("Text the title contains  ·  in which app (or any)  ·  counts as which category", Theme.Px(560)), 0, 3);
            var remove = UI.MakeButton("Remove selected", delegate { Remove(); }, false);
            g.Controls.Add(DialogUi.Buttons(remove, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 4);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);

            _app.Items.Add(new Choice { Key = "", Text = "Any app" });
            foreach (AppTotal a in app.Svc.GetSummary(null, null).Apps) _app.Items.Add(new Choice { Key = a.Exe, Text = a.Name });
            _app.SelectedIndex = 0;
            foreach (string c in app.Svc.AllCategories()) _cat.Items.Add(c);
            _cat.Text = "Entertainment";
            Reload();
            Place(620, 440);
        }

        void Reload()
        {
            var meta = App.Svc.Store.GetApps();
            var rows = new List<string[]>();
            foreach (TitleRule r in App.Svc.GetRules())
            {
                AppInfo a;
                string appName = string.IsNullOrEmpty(r.Exe) ? "Any app" : (meta.TryGetValue(r.Exe, out a) ? a : new AppInfo { Exe = r.Exe }).DisplayName;
                rows.Add(new[] { r.Contains, appName, r.Category });
            }
            _list.SetRows(rows, null);
        }

        void Add()
        {
            var c = _app.SelectedItem as Choice;
            try { App.Svc.AddRule(_contains.Text, c == null ? "" : c.Key, _cat.Text); _contains.Text = ""; Reload(); App.RefreshAll(true, false); }
            catch (Exception ex) { Fail(ex); }
        }

        void Remove()
        {
            if (_list.SelectedIndices.Count == 0) return;
            App.Svc.RemoveRule(_list.SelectedIndices[0]);
            Reload();
            App.RefreshAll(true, false);
        }
    }

    // ===================================================================== reports
    public sealed class ReportDialog : DialogBase
    {
        readonly ComboBox _period, _year;

        public ReportDialog(MainForm app) : base(app, "Reports")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(UI.MakeLabel("Printable report", Theme.Head, Theme.Fg), 0, 0);
            var r1 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(6), 0, 0) };
            _period = Ui3.Combo(false, Theme.Px(170));
            foreach (string p in new[] { "This week", "Last week", "Last 7 days", "This month", "Last month", "Last 30 days" }) _period.Items.Add(p);
            _period.SelectedIndex = 1;
            r1.Controls.Add(_period);
            r1.Controls.Add(UI.MakeButton("Open report", delegate { OpenPeriod(); }, true));
            g.Controls.Add(r1, 0, 1);

            var yh = UI.MakeLabel("Year in review", Theme.Head, Theme.Fg);
            yh.Margin = new Padding(0, Theme.Px(18), 0, 0);
            g.Controls.Add(yh, 0, 2);
            var r2 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(6), 0, 0) };
            _year = Ui3.Combo(false, Theme.Px(170));
            string first = app.Svc.Store.FirstDay();
            int y0 = first != null ? Fmt.ParseDay(first).Year : app.Svc.Today.Year;
            for (int y = app.Svc.Today.Year; y >= y0; y--) _year.Items.Add(y.ToString(CultureInfo.InvariantCulture));
            _year.SelectedIndex = 0;
            r2.Controls.Add(_year);
            r2.Controls.Add(UI.MakeButton("Open", delegate { App.OpenYearInReview(int.Parse((string)_year.SelectedItem, CultureInfo.InvariantCulture)); }, false));
            g.Controls.Add(r2, 0, 3);
            var note = DialogUi.Note("Reports open in your web browser. Use its Print button to save a PDF.", Theme.Px(380));
            note.Margin = new Padding(0, Theme.Px(16), 0, 0);
            g.Controls.Add(note, 0, 4);
            g.Controls.Add(DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 5);
            for (int i = 0; i < 5; i++) g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(g);
            Place(430, 330);
        }

        void OpenPeriod()
        {
            DateTime t = App.Svc.Today;
            DateTime mon = t.AddDays(-(((int)t.DayOfWeek + 6) % 7));
            DateTime s, e;
            switch (_period.SelectedIndex)
            {
                case 0: s = mon; e = t; break;
                case 1: s = mon.AddDays(-7); e = mon.AddDays(-1); break;
                case 2: s = t.AddDays(-6); e = t; break;
                case 3: s = new DateTime(t.Year, t.Month, 1); e = t; break;
                case 4: e = new DateTime(t.Year, t.Month, 1).AddDays(-1); s = new DateTime(e.Year, e.Month, 1); break;
                default: s = t.AddDays(-29); e = t; break;
            }
            string title = (string)_period.SelectedItem;
            App.Guard(delegate { App.OpenHtml("report-" + Fmt.Iso(s) + "-to-" + Fmt.Iso(e) + ".html", Report.Period(App.Svc, Fmt.Iso(s), Fmt.Iso(e), "Time report · " + title)); });
        }
    }
}
