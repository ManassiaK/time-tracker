using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>For a page with lists one above the other: each is as tall as its rows, and what is left over stays under them.</summary>
    static class ListFit
    {
        /// <summary>Sets the heights of two rows of the grid (absolute ones) to those of the lists in them; the row spare, a percentage, takes the rest.
        /// When there isn't room for all, the row few gets at most 45%, or as much as the other leaves. An empty list without an
        /// EmptyText takes no room. Call it when the lists are filled and when the grid's size changes.</summary>
        public static void Rows(TableLayoutPanel g, int few, int rest, int spare)
        {
            int[] now = g.GetRowHeights();
            if (now.Length <= spare) return;   // not laid out yet: the size change is still to come
            int space = g.ClientSize.Height - g.Padding.Vertical;
            for (int i = 0; i < now.Length; i++) if (i != few && i != rest && i != spare) space -= now[i];
            space = Math.Max(0, space);
            int a = Wants(g, few), b = Wants(g, rest);
            if (a + b > space)
            {
                a = Math.Min(a, Math.Max(space * 45 / 100, space - b));
                b = Math.Max(0, space - a);
            }
            if ((int)g.RowStyles[few].Height == a && (int)g.RowStyles[rest].Height == b) return;
            g.SuspendLayout();
            g.RowStyles[few].Height = a; g.RowStyles[rest].Height = b;
            g.ResumeLayout();
        }

        static int Wants(TableLayoutPanel g, int row)
        {
            int h = 0;
            foreach (Control c in g.Controls)
            {
                var l = c as SimpleList;
                if (l == null || g.GetRow(l) != row || (l.Items.Count == 0 && l.EmptyText == null)) continue;
                h = Math.Max(h, l.Items.Count == 0 && l.EmptyIcon != null ? g.Height : l.HeightFor(l.Items.Count) + l.Margin.Vertical);   // the icon: in the middle of all the room there is
            }
            return h;
        }
    }

    // ===================================================================== games
    public sealed class GamesDialog : DialogBase
    {
        readonly SimpleList _games, _sessions;
        readonly Label _name;
        readonly Label[] _facts;
        List<GameInfo> _data = new List<GameInfo>();
        GameInfo _shown;

        public SimpleList GamesList { get { return _games; } }        // for tests
        public SimpleList SessionsList { get { return _sessions; } }
        public string FactsText { get { return string.Join(" | ", Array.ConvertAll(_facts, l => l.Text)); } }

        public GamesDialog(MainForm app) : base(app, "Games")
        {
            var g = Grid(2);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));   // a session on one line needs more than a game's name
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
            var note = DialogUi.Note("Your games, all time, without launchers like Steam. One is missing? Set its category to Games.", DialogUi.PageWidth);
            g.Controls.Add(note, 0, 0); g.SetColumnSpan(note, 2);
            _games = new SimpleList(new[] { "Game", "Played" }, new[] { 78 }) { EmptyText = "No games yet.", EmptyIcon = "gamepad", Clickable = true, Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), Theme.Px(12), 0) };
            _games.IconFor = app.IconFor;
            Dictionary<string, AppInfo> meta = app.Svc.Store.GetApps();
            Dictionary<string, bool> marks = app.Svc.SpicyMarksNow();
            if (app.Svc.SpicyOn)
                _games.Pepper = it => { AppInfo a; string exe = (string)it.Tag; meta.TryGetValue(exe, out a); return Service.IsSpicyApp(marks, exe, a); };
            _games.SelectedIndexChanged += delegate { Pick(); };
            g.Controls.Add(_games, 0, 1);
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _name = UI.MakeClipLabel("", Theme.Head, Theme.Fg);
            _name.Anchor = AnchorStyles.Left;
            _name.Margin = new Padding(0, 0, 0, Theme.Px(4));
            right.Controls.Add(_name, 0, 0);
            var facts = new BlockGrid { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0) };
            facts.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            facts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            string[] titles = { "First played", "Last played", "Sessions", "Average session", "Longest session" };
            _facts = new Label[titles.Length];
            int row = 0;
            foreach (string t in titles) _facts[row] = DialogUi.Fact(facts, ref row, t, "");
            facts.Opens(0, delegate { App.ShowDay(Fmt.ParseDay(_shown.FirstDay)); });
            facts.Opens(1, delegate { App.ShowDay(Fmt.ParseDay(_shown.LastDay)); });
            right.Controls.Add(facts, 0, 1);
            _sessions = new SimpleList(new[] { "Day", "Time", "Length" }, new[] { 124, 66 }) { EmptyText = "No sessions recorded.", Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            right.Controls.Add(_sessions, 0, 2);
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var bt = DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false));
            g.Controls.Add(bt, 0, 2); g.SetColumnSpan(bt, 2);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);

            _data = app.Svc.GetGames();
            var rows = new List<string[]>(); var keys = new List<string>();
            foreach (GameInfo gi in _data) { rows.Add(new[] { gi.Name, Fmt.Dur(gi.Total) }); keys.Add(gi.Exe); }
            _games.SetRows(rows, keys);
            if (_data.Count > 0) g.Controls.Add(right, 1, 1); else { g.SetColumnSpan(_games, 2); right.Dispose(); }
            if (_games.Items.Count > 0) _games.Items[0].Selected = true;
            Place(760, 500);
        }

        void Pick()
        {
            if (_games.SelectedItems.Count == 0) return;
            string exe = (string)_games.SelectedItems[0].Tag;
            GameInfo gi = _shown = _data.Find(x => x.Exe == exe);
            List<PlaySession> s = App.Svc.GetPlaySessions(exe);
            double avg = 0;
            foreach (PlaySession p in s) avg += p.Length;
            avg = s.Count > 0 ? avg / s.Count : 0;
            var cul = CultureInfo.CurrentCulture;
            _name.Text = gi.Name;
            string[] texts = { Fmt.DayLabel(Fmt.ParseDay(gi.FirstDay), true), Fmt.DayLabel(Fmt.ParseDay(gi.LastDay), true), s.Count.ToString(cul),
                               s.Count > 0 ? Fmt.Dur(avg) : "\u2013", s.Count > 0 ? Fmt.Dur(gi.Longest) : "\u2013" };
            for (int i = 0; i < texts.Length; i++) _facts[i].Text = texts[i];
            var rows = new List<string[]>();
            foreach (PlaySession p in s)
            {
                DateTime day = Tracker.LogicalDay(p.Start, App.Svc.DayStartHour);   // a game after midnight is on the day before, as everywhere
                rows.Add(new[] { Fmt.DayLabel(day, day.Year != App.Svc.Today.Year), Hours(p.Start, p.End, cul), Fmt.Dur(p.Length) });
            }
            _sessions.SetRows(rows, null);
        }

        /// <summary>"8:00 – 9:12 PM", or "11:30 AM – 1:05 PM" when the two aren't in the same half of a day.</summary>
        public static string Hours(DateTime from, DateTime to, CultureInfo cul)
        {
            bool same = (to - from).TotalHours < 12 && from.ToString("tt", cul) == to.ToString("tt", cul);
            return from.ToString(same ? "h:mm" : "h:mm tt", cul) + " – " + to.ToString("h:mm tt", cul);
        }
    }

    // ===================================================================== websites and documents
    public sealed class SitesDialog : DialogBase
    {
        readonly RangePicker _range;
        readonly SimpleList _sites, _docs, _projects;
        readonly TableLayoutPanel _grid;
        readonly Label _note;
        public SimpleList ProjectsList { get { return _projects; } }   // for tests
        public SimpleList SitesList { get { return _sites; } }         // for tests

        public SitesDialog(MainForm app) : base(app, "Websites, documents & projects")
        {
            var g = Grid(2);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            // every page: note, period switch, content, actions (ListDialog is the model)
            _note = DialogUi.Note("", DialogUi.PageWidth);
            g.Controls.Add(_note, 0, 0); g.SetColumnSpan(_note, 2);
            _range = new RangePicker(app) { Margin = new Padding(0, Theme.Px(10), 0, Theme.Px(10)) };
            _range.Changed += Reload;
            g.Controls.Add(_range, 0, 1); g.SetColumnSpan(_range, 2);
            g.Controls.Add(Ui3.Head("Websites"), 0, 2);
            g.Controls.Add(Ui3.Head("Documents"), 1, 2);
            _sites = new SimpleList(new[] { "Website", "Time" }, new[] { 80 }) { EmptyText = "No websites in this period.", Dock = DockStyle.Fill, Margin = new Padding(0, 0, Theme.Px(12), 0) };
            _sites.IconFor = (key, name) => app.SiteIconFor(name);
            _docs = new SimpleList(new[] { "Document", "App", "Time" }, new[] { 110, 80 }) { EmptyText = "No documents in this period.", Dock = DockStyle.Fill, Margin = new Padding(0) };
            g.Controls.Add(_sites, 0, 3); g.Controls.Add(_docs, 1, 3);
            // projects: the workspace or folder an editor's title names, across apps
            var ph = Ui3.Head("Projects");
            ph.Margin = new Padding(0, Theme.Px(14), 0, 0);
            g.Controls.Add(ph, 0, 4); g.SetColumnSpan(ph, 2);
            _projects = new SimpleList(new[] { "Project", "Apps", "Time" }, new[] { 200, 80 }) { EmptyText = "No projects in this period: counted from editors' window titles from now on.", Dock = DockStyle.Fill, Margin = new Padding(0) };
            g.Controls.Add(_projects, 0, 5); g.SetColumnSpan(_projects, 2);
            var bt = DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false));
            g.Controls.Add(bt, 0, 7); g.SetColumnSpan(bt, 2);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.Absolute, 0)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // (row 6: what the lists leave)
            g.RowCount = 8;   // said, or a page (which hides Close) has no row for what is left, and the last list gets it
            _grid = g;
            g.SizeChanged += delegate { FitLists(); };
            Controls.Add(g);
            Reload();
            Place(760, 640);
        }

        void FitLists() { ListFit.Rows(_grid, 5, 3, 6); }

        void Reload()
        {
            var rows = new List<string[]>();
            var names = new List<string>();
            foreach (NameTime n in App.Svc.GetSites(_range.Start, _range.End)) { rows.Add(new[] { n.Name, Fmt.Dur(n.Seconds) }); names.Add(n.Name); }
            _sites.SetRows(rows, names);   // the keys: for the icons
            rows = new List<string[]>();
            foreach (NameTime n in App.Svc.GetDocuments(_range.Start, _range.End)) rows.Add(new[] { n.Name, n.Detail, Fmt.Dur(n.Seconds) });
            _docs.SetRows(rows, null);
            Dictionary<string, bool> marks = App.Svc.SpicyMarksNow();   // the pepper (CoreSpicy.cs)
            bool shown = App.Svc.SpicyOn;
            _sites.Pepper = shown ? (Func<ListViewItem, bool>)(it => Service.IsSpicyName(marks, StatKeys.Site, it.Text)) : null;
            _docs.Pepper = shown ? (Func<ListViewItem, bool>)(it => Service.IsSpicyName(marks, StatKeys.Doc, it.Text)) : null;
            rows = new List<string[]>();
            foreach (ProjectTime p in App.Svc.GetProjects(_range.Start, _range.End)) rows.Add(new[] { p.Name, Fmt.Clip(string.Join(", ", p.Apps.ToArray()), 40), Fmt.Dur(p.Seconds) });
            _projects.SetRows(rows, null);
            Settings s = App.Svc.Store.GetSettings();
            _note.Text = "Sites come from the browser's address bar. The rest is a best guess from window titles." +
                         (!s.TrackSites ? " Website tracking is off in Settings." : "") + (!s.TrackDocs ? " Document tracking is off in Settings." : "");
            FitLists();
        }
    }

    // ===================================================================== keyboard & mouse
    /// <summary>Which keys you press most, on a standard keyboard layout.</summary>
    public sealed class KeyboardHeatmap : Control
    {
        sealed class Key { public string Label; public int Vk; public float X, Y, W; }
        static readonly List<Key> KeyLayout = BuildLayout();
        public Dictionary<int, double> Counts = new Dictionary<int, double>();
        int _hover = -1;

        public KeyboardHeatmap()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false); TabStop = false;   // it does nothing with keys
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

        const float Wide = 18.5f, High = 6.2f;   // in keys, with the gaps between the blocks of them

        /// <summary>How high it is at this width: a key gets no bigger than 52 px.</summary>
        public static int HeightFor(int width) { return (int)Math.Ceiling(High * Math.Min(Theme.Px(52), width / Wide)); }

        float Unit { get { return Math.Min(Width / Wide, Height / High); } }

        RectangleF RectOf(Key k)
        {
            float u = Unit, gap = Math.Max(2, u * 0.08f);
            return new RectangleF(k.X * u, k.Y * u + (k.Y > 0 ? u * 0.2f : 0), k.W * u - gap, u - gap);   // from the page's left edge on
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            double max = 0;
            foreach (Key k in KeyLayout) { double c; if (Counts.TryGetValue(k.Vk, out c)) max = Math.Max(max, c); }
            float u = Unit;
            using (var f = new Font(Theme.Base.FontFamily, Math.Max(6f, u * 0.31f), FontStyle.Regular, GraphicsUnit.Pixel))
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
                    Color ink = c > 0 && Contrast(Theme.Bg, fill) > Contrast(Theme.Fg, fill) ? Theme.Bg : Theme.Fg;
                    TextRenderer.DrawText(g, k.Label, f, Rectangle.Round(r), ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
        }

        /// <summary>How well one colour can be read on another (WCAG's ratio, near enough): a half-warm key is neither light nor dark.</summary>
        static double Contrast(Color a, Color b)
        {
            Func<Color, double> light = x => 0.05 + 0.2126 * Math.Pow(x.R / 255.0, 2.2) + 0.7152 * Math.Pow(x.G / 255.0, 2.2) + 0.0722 * Math.Pow(x.B / 255.0, 2.2);
            double la = light(a), lb = light(b);
            return la > lb ? la / lb : lb / la;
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
            double c = 0;
            if (found >= 0) Counts.TryGetValue(KeyLayout[found].Vk, out c);
            HoverTip.Set(this, found < 0 ? null : new HoverText(KeyLayout[found].Label, Ui3.Count(c) + (c == 1 ? " press" : " presses")));
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; Invalidate(); }
    }

    /// <summary>Where on screen you click, over all monitors.</summary>
    public sealed class ClickHeatmap : Control
    {
        public Dictionary<int, double> Heat = new Dictionary<int, double>();

        public ClickHeatmap()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false); TabStop = false;   // it does nothing with keys
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Rectangle vs;
            try { vs = SystemInformation.VirtualScreen; } catch { vs = new Rectangle(0, 0, 1920, 1080); }
            if (vs.Width <= 0 || vs.Height <= 0) vs = new Rectangle(0, 0, 1920, 1080);
            // under its heading, from the left like it; only the screens themselves are filled (two of different sizes
            // leave a corner of the rectangle around them that belongs to neither)
            float scale = Math.Min((Width - 2f) / vs.Width, (Height - 2f) / vs.Height);
            float w = vs.Width * scale, h = vs.Height * scale, ox = 0, oy = 0;
            var screens = new List<RectangleF>();   // each a block, 2 px from the next
            try { foreach (Screen s in Screen.AllScreens) screens.Add(new RectangleF(ox + (s.Bounds.Left - vs.Left) * scale + 1, oy + (s.Bounds.Top - vs.Top) * scale + 1, s.Bounds.Width * scale - 2, s.Bounds.Height * scale - 2)); }
            catch { screens.Clear(); }
            if (screens.Count == 0) screens.Add(new RectangleF(ox, oy, w, h));
            RectangleF largest = screens[0];
            foreach (RectangleF s in screens)
            {
                if (s.Width * s.Height > largest.Width * largest.Height) largest = s;
                UI.FillRound(g, s.X, s.Y, s.Width, s.Height, 8, Theme.Surface1);
            }
            if (Heat.Count == 0)
            {
                // in one screen, not across the gap between two
                Rectangle room = Rectangle.Inflate(Rectangle.Round(largest), -Theme.Px(8), 0);
                const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
                int th = TextRenderer.MeasureText(g, InputDialog.Nothing, Theme.Base, room.Size, flags).Height;
                TextRenderer.DrawText(g, InputDialog.Nothing, Theme.Base, new Rectangle(room.X, room.Y + (room.Height - th) / 2, room.Width, th), Theme.Muted, flags);
                return;
            }
            double max = 0;
            foreach (var kv in Heat) max = Math.Max(max, kv.Value);
            float cw = w / InputAggregator.GridW, ch = h / InputAggregator.GridH;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;   // or the cells have seams between them
            foreach (var kv in Heat)
            {
                int cx = kv.Key % InputAggregator.GridW, cy = kv.Key / InputAggregator.GridW;
                using (var br = new SolidBrush(Ui3.Heat(Math.Sqrt(kv.Value / max)))) g.FillRectangle(br, ox + cx * cw, oy + cy * ch, cw + 0.5f, ch + 0.5f);
            }
            // what lies outside the screens' round corners is the page again
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            using (var outside = new System.Drawing.Drawing2D.GraphicsPath(System.Drawing.Drawing2D.FillMode.Alternate))
            using (var br = new SolidBrush(BackColor))
            {
                outside.AddRectangle(new RectangleF(-1, -1, Width + 2, Height + 2));
                foreach (RectangleF s in screens) using (System.Drawing.Drawing2D.GraphicsPath p = HeroPanel.Rounded(s, 8 * Theme.S)) outside.AddPath(p, false);
                g.FillPath(br, outside);
            }
        }
    }

    public sealed class InputDialog : DialogBase
    {
        readonly RangePicker _range;
        readonly Label[] _vals = new Label[4];
        readonly KeyboardHeatmap _kb;
        readonly ClickHeatmap _clicks;
        readonly SimpleList _apps;
        readonly Label _note;
        internal const string Nothing = "Nothing counted in this period.";   // the click map and the list beside it

        public InputDialog(MainForm app) : base(app, "Keyboard & mouse")
        {
            var g = Grid(2);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            int row = 0;
            // note, period switch, content, actions: the order of every page
            _note = DialogUi.Note("Only counts are kept, never what you type or the order of keys. You can turn it off in Settings.", DialogUi.PageWidth);
            g.Controls.Add(_note, 0, row); g.SetColumnSpan(_note, 2); row++;
            _range = new RangePicker(app) { Margin = new Padding(0, Theme.Px(10), 0, Theme.Px(10)) };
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

            g.Controls.Add(_kb, 0, row); g.SetColumnSpan(_kb, 2); row++;

            g.Controls.Add(Ui3.Head("Where you click"), 0, row);
            g.Controls.Add(Ui3.Head("By app"), 1, row); row++;
            _clicks = new ClickHeatmap { Dock = DockStyle.Fill, Margin = new Padding(0, 0, Theme.Px(12), 0) };
            _apps = new SimpleList(new[] { "App", "Keys", "Clicks" }, new[] { 80, 70 }) { EmptyText = Nothing, Dock = DockStyle.Fill, Margin = new Padding(0) };
            _apps.Align(HorizontalAlignment.Right, 1);
            g.Controls.Add(_clicks, 0, row); g.Controls.Add(_apps, 1, row); row++;
            var bt = DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false));
            g.Controls.Add(bt, 0, row); g.SetColumnSpan(bt, 2);
            // note, range, stats, "Keyboard", the keyboard, heads, click map + apps, buttons
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(200)));
            RowStyle keys = g.RowStyles[4];
            g.SizeChanged += delegate { int h = KeyboardHeatmap.HeightFor(g.ClientSize.Width); if ((int)keys.Height != h) keys.Height = h; };
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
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
                int by = kb2.CompareTo(ka);   // the first number shown, or the list looks unsorted
                if (by == 0) by = cb.CompareTo(ca);
                return by != 0 ? by : string.Compare(a, b, StringComparison.CurrentCultureIgnoreCase);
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
            bool titles = app.Svc.Store.GetSettings().TrackTitles;
            var bar = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _query = UI.MakeTextBox(Theme.Px(360), titles ? "Website, document or window title" : "Website or document");
            _query.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _query.Margin = new Padding(0, 0, Theme.Px(8), 0);
            _query.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Run(); } };
            Button go = UI.MakeButton("Search", delegate { Run(); }, true);
            go.Margin = new Padding(0);
            bar.Controls.Add(_query, 0, 0); bar.Controls.Add(go, 1, 0);
            // note first, as on every page; the search box is this page's "period switch"
            _note = DialogUi.Note("", DialogUi.PageWidth);
            g.Controls.Add(_note, 0, 0);
            g.Controls.Add(bar, 0, 1);
            _list = new SimpleList(new[] { "Found", "App", "Type", "Day", "Time" }, new[] { 120, 80, 100, 70 }) { EmptyText = "Type a word above, then Search.", EmptyIcon = "search", Clickable = true, Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            _list.ItemActivate += delegate
            {
                if (_list.SelectedItems.Count > 0) { App.ShowDay(Fmt.ParseDay((string)_list.SelectedItems[0].Tag)); }
            };
            g.Controls.Add(_list, 0, 2);
            g.Controls.Add(DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 3);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
            _note.Text = "Double-click a result to see that day." + (titles ? "" : " Window titles are off in Settings.");   // what it searches: the box's hint
            ActiveControl = _query;   // the keyboard starts there (not in Shown: that comes after the first paint, and its outline would jump in)
            _noteText = _note.Text;
            Place(760, 500);
            if (_last.Length > 0) SearchFor(_last);
        }

        const int MostHits = 500;
        static string _last = "";   // looking at a result closes this page: opened again it goes on where it was (until the app closes)
        readonly string _noteText;

        /// <summary>Fill in the box and search (also used by the preview tool).</summary>
        public void SearchFor(string q) { _query.Text = q; Run(); }

        void Run()
        {
            try
            {
                List<SearchHit> hits = App.Svc.Search(_query.Text, MostHits + 1);
                bool more = hits.Count > MostHits;
                if (more) hits.RemoveAt(MostHits);
                _note.Text = _noteText + (more ? " These are the newest " + MostHits + " matches: a longer word finds fewer." : "");
                _last = _query.Text.Trim();
                var rows = new List<string[]>(); var keys = new List<string>();
                foreach (SearchHit h in hits)
                {
                    rows.Add(new[] { h.Text, h.AppName, h.Kind, Fmt.ShortDay(Fmt.ParseDay(h.Day), App.Svc.Today), Fmt.Dur(h.Seconds) });
                    keys.Add(h.Day);
                }
                _list.SetRows(rows, keys);
                _list.EmptyText = "Nothing found for \"" + _query.Text.Trim() + "\".";
            }
            catch (Exception ex) { Fail(ex); }
        }
    }

}
