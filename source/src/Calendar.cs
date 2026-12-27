using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>What the grids of shaded squares (Calendar, Rhythm) draw the same way.</summary>
    static class Shades
    {
        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        /// <summary>A text's size as the paint will draw it: measured without a Graphics, Windows ignores NoPadding and says too much.</summary>
        public static Size Measure(Graphics g, string text) { return TextRenderer.MeasureText(g, text, Theme.Small, Size.Empty, Flags); }

        /// <summary>The ring around a square (the one under the mouse, or today), in the gap beside it.</summary>
        public static void Ring(Graphics g, RectangleF r, float radius, Color c)
        {
            float w = Math.Max(1.5f, Theme.S * 1.5f);
            using (var p = new Pen(c, w))
            using (var path = HeroPanel.Rounded(new RectangleF(r.X - w / 2, r.Y - w / 2, r.Width + w, r.Height + w), radius + w / 2)) g.DrawPath(p, path);
        }

        /// <summary>The scale under a grid: "Less", its five shades, "More", ending at <paramref name="right"/>. Returns where it starts.</summary>
        public static int Scale(Graphics g, int right, int y, int square, int gap, float radius, Func<int, Color> shade)
        {
            Size less = Measure(g, "Less"), more = Measure(g, "More");
            int room = Theme.Px(6), x = right - more.Width;
            TextRenderer.DrawText(g, "More", Theme.Small, new Point(x, y), Theme.Muted, Flags);
            x -= room - gap;
            for (int l = 4; l >= 0; l--)
            {
                x -= square + gap;
                UI.FillRound(g, x, y + (more.Height - square) / 2, square, square, radius / Theme.S, shade(l));
            }
            x -= room + less.Width;
            TextRenderer.DrawText(g, "Less", Theme.Small, new Point(x, y), Theme.Muted, Flags);
            return x;
        }
    }

    /// <summary>A year as one strip of days, a column per week (Monday on top), shaded by hours. Hover for the day,
    /// click to open it.</summary>
    public sealed class CalendarStrip : Control
    {
        CalendarYear _year;
        int _metric;
        Color _tint;
        DateTime _hover = DateTime.MinValue;

        /// <summary>Raised with the day you click (only days up to today).</summary>
        public event Action<DateTime> DayClicked;

        public CalendarStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false); TabStop = false;   // nothing here for the keyboard
            BackColor = Theme.Bg;
            Font = Theme.Small;
        }

        public void SetData(CalendarYear year, int metric)
        {
            _year = year; _metric = metric;
            HoverTip.Off(this);
            Invalidate();
        }

        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        static int LeftPad { get { return TextRenderer.MeasureText("Wed", Theme.Small, Size.Empty, Flags).Width + Theme.Px(8); } }
        static int TopPad { get { return TextRenderer.MeasureText("Ag", Theme.Small, Size.Empty, Flags).Height + Theme.Px(6); } }
        /// <summary>Square plus gap that fits 53 weeks in a width, never bigger than 16 + 3 px at 96 DPI.</summary>
        static int UnitFor(int width) { return Math.Max(3, Math.Min(Theme.Px(19), (width - LeftPad) / 53)); }
        static int GapFor(int width) { int u = UnitFor(width); return Math.Max(1, Math.Min(Theme.Px(3), (int)Math.Round(u * 0.18))); }

        /// <summary>The square size at a width: the squares shrink so a whole year always fits.</summary>
        public static int CellFor(int width) { return UnitFor(width) - GapFor(width); }

        /// <summary>The height the strip needs at a width: month names, 7 rows, then the legend line.</summary>
        public static int HeightFor(int width)
        {
            return TopPad + 7 * UnitFor(width) + Theme.Px(10) + TextRenderer.MeasureText("Ag", Theme.Small, Size.Empty, Flags).Height + Theme.Px(2);
        }

        public int Cell { get { return CellFor(Width); } }
        int Gap { get { return GapFor(Width); } }

        static int Column(DateTime d, out int row)
        {
            var jan1 = new DateTime(d.Year, 1, 1);
            int idx = (d - jan1).Days + ((int)jan1.DayOfWeek + 6) % 7;   // Monday first
            row = idx % 7;
            return idx / 7;
        }

        /// <summary>Where a day's square is drawn.</summary>
        public Rectangle CellRect(DateTime d)
        {
            int row, col = Column(d, out row), c = Cell;
            return new Rectangle(LeftPad + col * (c + Gap), TopPad + row * (c + Gap), c, c);
        }

        /// <summary>The day under a point, or MinValue.</summary>
        public DateTime DayAt(Point p)
        {
            if (_year == null) return DateTime.MinValue;
            int c = Cell;
            if (p.X < LeftPad || p.Y < TopPad) return DateTime.MinValue;
            int col = (p.X - LeftPad) / (c + Gap), row = (p.Y - TopPad) / (c + Gap);
            if (row > 6 || (p.X - LeftPad) % (c + Gap) >= c || (p.Y - TopPad) % (c + Gap) >= c) return DateTime.MinValue;
            var jan1 = new DateTime(_year.Year, 1, 1);
            int idx = col * 7 + row - ((int)jan1.DayOfWeek + 6) % 7;
            if (idx < 0) return DateTime.MinValue;
            DateTime d = jan1.AddDays(idx);
            return d.Year == _year.Year ? d : DateTime.MinValue;
        }

        /// <summary>The colour of shade 0 (no use) to 4.</summary>
        public Color Shade(int level)
        {
            if (level <= 0) return Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.09 : 0.07);
            double t = new[] { 0, 0.22, 0.45, 0.7, 1.0 }[Math.Min(4, level)];
            return Theme.Blend(Hue, Theme.Bg, 0.12 + 0.88 * t);
        }

        /// <summary>A category's colour, as everywhere else (the main window's; set by the page). Null: the accent.</summary>
        public Func<string, Color> CategoryColor;

        /// <summary>The colour of a page about one app or category (its category's), whose days are then shaded by one category's
        /// steps and say only their own time. Empty: the year of everything.</summary>
        public Color Tint { get { return _tint; } set { _tint = value; Invalidate(); } }

        /// <summary>The shade of a day (0 to 4) with this much time.</summary>
        public int LevelOf(double seconds) { return CalendarYear.Level(seconds, _tint.IsEmpty ? _metric : 1); }

        /// <summary>All = the accent; a category uses its own colour, as everywhere else.</summary>
        Color Hue
        {
            get
            {
                if (!_tint.IsEmpty) return _tint;
                string cat = _year != null ? _year.CategoryOf(_metric) : null;
                return cat != null && CategoryColor != null ? CategoryColor(cat) : Theme.Accent;
            }
        }

        /// <summary>The hover card for a point, or null: the day, its total and its categories.</summary>
        public HoverText TipAt(Point p)
        {
            DateTime d = DayAt(p);
            if (d == DateTime.MinValue || _year == null) return null;
            string head = d.ToString("ddd, MMM d, yyyy", CultureInfo.CurrentCulture);
            if (d > _year.Today) return new HoverText(head);
            double total = _year.At(d, 0);
            if (total < CalendarYear.MinSeconds) return new HoverText(head).Add("Nothing tracked");
            var t = new HoverText(head, Fmt.Dur(total));
            if (!_tint.IsEmpty) return t;   // the total is one app's or category's: the day's other categories don't add up to it
            var cats = new List<KeyValuePair<string, double>>();
            for (int m = 1; m <= _year.Categories.Count; m++)   // every real category with a minute or more
            {
                double v = _year.At(d, m);
                if (v >= CalendarYear.MinSeconds) cats.Add(new KeyValuePair<string, double>(_year.CategoryOf(m), v));
            }
            cats.Sort((a, b) => b.Value.CompareTo(a.Value));
            foreach (var c in cats) t.Add(c.Key, Fmt.Dur(c.Value), CategoryColor != null ? CategoryColor(c.Key) : Color.Empty);
            return t;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            DateTime d = DayAt(e.Location);
            bool clickable = d != DateTime.MinValue && _year != null && d <= _year.Today;
            Cursor = clickable ? Cursors.Hand : Cursors.Default;
            if (d != _hover) { _hover = d; Invalidate(); }
            HoverTip.Set(this, TipAt(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = DateTime.MinValue;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left || _year == null) return;
            DateTime d = DayAt(e.Location);
            if (d != DateTime.MinValue && d <= _year.Today && DayClicked != null) DayClicked(d);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            if (_year == null) return;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;   // sharp edges
            int c = Cell, unit = c + Gap, left = LeftPad, top = TopPad;   // once: asked for every day (CellRect), measuring took most of the paint
            float radius = Math.Max(1.5f, c / 4.5f);
            int labelRight = -1;
            Rectangle today = Rectangle.Empty, hover = Rectangle.Empty;
            Color future = Theme.Blend(Theme.Fg, Theme.Bg, 0.10);
            for (DateTime d = new DateTime(_year.Year, 1, 1); d.Year == _year.Year; d = d.AddDays(1))
            {
                int row, col = Column(d, out row);
                var r = new Rectangle(left + col * unit, top + row * unit, c, c);   // CellRect
                if (d.Day == 1)
                {
                    // the month's name over the week its first day is in, unless the last one is still in the way
                    string m = d.ToString("MMM", CultureInfo.CurrentCulture);
                    if (r.Left > labelRight)
                    {
                        TextRenderer.DrawText(g, m, Theme.Small, new Point(r.Left, 0), Theme.Muted, Flags);
                        labelRight = r.Left + Shades.Measure(g, m).Width + Theme.Px(4);
                    }
                }
                if (d > _year.Today)
                {
                    using (var p = new Pen(future)) using (var path = HeroPanel.Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), radius)) g.DrawPath(p, path);
                    continue;
                }
                using (var b = new SolidBrush(Shade(LevelOf(_year.At(d, _metric)))))
                using (var path = HeroPanel.Rounded(r, radius)) g.FillPath(b, path);
                if (d == _hover) hover = r; else if (d == _year.Today) today = r;
            }
            // last: small squares stand so close that the next ones would cover a ring
            if (!today.IsEmpty) Shades.Ring(g, today, radius, Theme.Fg);
            if (!hover.IsEmpty) Shades.Ring(g, hover, radius, Theme.Accent);
            string[] names = { CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames[1], "", CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames[3], "",
                               CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames[5], "", "" };
            for (int i = 0; i < 7; i++)
                if (names[i] != "")
                {
                    // centred on the row, never clipped to it (the squares can be smaller than the text)
                    Size ns = Shades.Measure(g, names[i]);
                    TextRenderer.DrawText(g, names[i], Theme.Small, new Point(left - Theme.Px(6) - ns.Width, top + i * unit + (c - ns.Height) / 2), Theme.Muted, Flags);
                }

            // the legend under the grid: "Click a day to open it" on the left, Less [shades] More on the right
            int ly = top + 7 * unit + Theme.Px(10);
            int lx = Shades.Scale(g, left + 53 * unit - (unit - c), ly, Math.Min(c, Shades.Measure(g, "More").Height), unit - c, radius, Shade);
            string hint = "Click a day to open it";
            if (Shades.Measure(g, hint).Width < lx - left - Theme.Px(12))
                TextRenderer.DrawText(g, hint, Theme.Small, new Point(left, ly), Theme.Muted, Flags);
        }
    }

    /// <summary>Insights > Calendar: the year at a glance.</summary>
    public sealed class CalendarDialog : DialogBase
    {
        readonly CalendarStrip _strip;
        readonly ComboBox _metric;   // a drop-down: a switch cut off the last categories, your own among them
        readonly Label _yearLabel;
        readonly Button _prev, _next;
        readonly Label[] _factValue = new Label[4], _factText = new Label[4];
        readonly RowStyle _stripRow;
        int _year;
        CalendarYear _data;

        public CalendarStrip Strip { get { return _strip; } }
        public int Year { get { return _year; } }
        /// <summary>The metric drop-down's labels: "All categories", then every real category (for tests).</summary>
        public readonly string[] MetricLabels;
        public void PickMetric(int metric) { _metric.SelectedIndex = metric; }
        public string FactsText { get { var l = new List<string>(); for (int i = 0; i < 4; i++) l.Add(_factValue[i].Text + " " + _factText[i].Text); return string.Join(" | ", l.ToArray()); } }
        public bool CanGoBack { get { return _prev.Enabled; } }
        public bool CanGoForward { get { return _next.Enabled; } }

        public CalendarDialog(MainForm app) : base(app, "Calendar")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            // the year to show, then the metric: all time or one of the real categories (as many as there are), then the strip
            var yr = UI.CentreRow(new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, Theme.Px(10)) });
            _prev = UI.MakeNavButton(false, delegate { ShowYear(_year - 1); });
            _yearLabel = UI.MakeLabel("", Theme.Mid, Theme.Fg);
            _yearLabel.Margin = new Padding(Theme.Px(14), 0, Theme.Px(14), 0);
            _next = UI.MakeNavButton(true, delegate { ShowYear(_year + 1); });
            yr.Controls.Add(_prev); yr.Controls.Add(_yearLabel); yr.Controls.Add(_next);
            g.Controls.Add(yr, 0, 0);
            var labels = new List<string> { "All categories" };
            labels.AddRange(app.Svc.AllCategories());
            MetricLabels = labels.ToArray();
            ThemedCombo metric = Ui3.Combo(false, Theme.Px(180));
            metric.Tonal = true;
            _metric = metric;
            _metric.Margin = new Padding(0, 0, 0, Theme.Px(14));
            _metric.Items.AddRange(MetricLabels);
            _metric.SelectedIndex = 0;
            _metric.SelectedIndexChanged += delegate { Render(); };
            g.Controls.Add(_metric, 0, 1);

            _strip = new CalendarStrip { Dock = DockStyle.Fill, Margin = new Padding(0), CategoryColor = app.CategoryColor };
            _strip.DayClicked += d => App.ShowDay(d);
            g.Controls.Add(_strip, 0, 2);

            var facts = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = new Padding(0, Theme.Px(14), 0, 0) };
            for (int i = 0; i < 4; i++)
            {
                facts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
                var p = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 0, Theme.Px(8), 0) };
                _factValue[i] = UI.MakeLabel("", Theme.Mid, Theme.Fg);
                _factText[i] = UI.MakeLabel("", Theme.Small, Theme.Muted);
                p.Controls.Add(_factValue[i]); p.Controls.Add(_factText[i]);
                facts.Controls.Add(p, i, 0);
            }
            g.Controls.Add(facts, 0, 3);
            g.Controls.Add(DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 4);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _stripRow = new RowStyle(SizeType.Absolute, Theme.Px(150));
            g.RowStyles.Add(_stripRow);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(g);

            // as wide as a year needs, but never wider than the screen (the squares shrink to fit)
            Rectangle wa = Screen.FromControl(app).WorkingArea;
            int maxW = (int)((wa.Width - 40) / Theme.S);
            int w = Math.Max(480, Math.Min(900, maxW));
            Place(w, 300);
            MinimumSize = new Size(Math.Min(Width, Theme.Px(480)), Height);
            _year = App.Svc.Today.Year;
            ShowYear(_year);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            // the strip's row follows its width (smaller squares, shorter strip), and the window grows to fit it
            if (_strip != null)
            {
                int h = CalendarStrip.HeightFor(Math.Max(1, _strip.Width));
                if (Math.Abs(_stripRow.Height - h) > 0.5f) _stripRow.Height = h;
            }
            base.OnLayout(e);
        }

        // before the first paint, not in OnShown: that comes after it, and the page would be drawn twice
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            FitHeight();
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            FitHeight();
        }

        /// <summary>Make the window just tall enough for its content.</summary>
        void FitHeight()
        {
            PerformLayout();
            var g = (TableLayoutPanel)Controls[0];
            // the content's height at the current width (wrapped labels included)
            int want = g.GetPreferredSize(new Size(g.ClientSize.Width, 0)).Height;
            int h = want + (Height - ClientSize.Height);
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            h = Math.Min(h, wa.Height);
            MinimumSize = new Size(MinimumSize.Width, Math.Min(MinimumSize.Height, h));
            if (Math.Abs(Height - h) > 2) Height = h;
            MinimumSize = new Size(MinimumSize.Width, h);
        }

        public void ShowYear(int year)
        {
            try
            {
                _data = App.Svc.GetCalendar(year);
                _year = Math.Max(_data.FirstYear, Math.Min(_data.LastYear, year));
                if (_year != year) _data = App.Svc.GetCalendar(_year);
                _yearLabel.Text = _year.ToString(CultureInfo.CurrentCulture);
                _prev.Enabled = _year > _data.FirstYear;
                _next.Enabled = _year < _data.LastYear;
                Render();
            }
            catch (Exception ex) { Log.Error("calendar failed", ex); }
        }

        void Render()
        {
            if (_data == null) return;
            int m = _metric.SelectedIndex;
            _strip.SetData(_data, m);
            int used, run; double total, best; string bestDay;
            _data.Facts(m, out used, out total, out bestDay, out best, out run);
            string cat = _data.CategoryOf(m);
            Set(0, used == 1 ? "1 day" : used.ToString("#,0", CultureInfo.CurrentCulture) + " days", cat == null ? "with the PC on" : "with " + cat);
            Set(1, Fmt.Dur(total), cat == null ? "in all" : "of " + cat);
            Set(2, bestDay == null ? "–" : Fmt.Dur(best), bestDay == null ? "busiest day" : "busiest day, " + Fmt.ShortDay(Fmt.ParseDay(bestDay)));
            Set(3, run == 1 ? "1 day" : run.ToString("#,0", CultureInfo.CurrentCulture) + " days", "longest run in a row");
        }

        void Set(int i, string value, string text) { _factValue[i].Text = value; _factText[i].Text = text; }

    }
}
