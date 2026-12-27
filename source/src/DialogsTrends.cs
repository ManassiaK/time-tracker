using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace TimeTracker
{
    // ===================================================================== Insights > Trends
    /// <summary>Months of history as averages a day: a stacked chart, a few sentences on what changed most, and a list
    /// with a sparkline per app or category, its recent average and how that compares with before and with a year ago.</summary>
    public sealed class TrendsDialog : DialogBase
    {
        static readonly int[] RangeMonths = { 12, 24, 0 };
        readonly Segmented _group, _range;
        readonly TrendNotesView _notes;
        readonly TrendChart _chart;
        readonly TrendList _list;
        readonly TableLayoutPanel _grid;
        Trends _data = new Trends();

        public Trends Data { get { return _data; } }          // for tests
        public TrendChart Chart { get { return _chart; } }    // for tests
        public TrendList List { get { return _list; } }       // for tests
        public TrendNotesView Notes { get { return _notes; } } // for tests

        public TrendsDialog(MainForm app) : base(app, "Trends")
        {
            var g = _grid = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var note = DialogUi.Note("Average time a day. Lately: the last 3 months; before: the 3 before; a year ago: the same 30 days.", DialogUi.PageWidth);
            g.Controls.Add(note, 0, 0);

            var bar = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _group = new Segmented("Categories", "Apps") { Margin = new Padding(0) };
            _range = new Segmented("12 months", "2 years", "All") { Margin = new Padding(0) };
            _group.Picked += delegate { Reload(); };
            _range.Picked += delegate { Reload(); };
            bar.Controls.Add(_group, 0, 0);
            bar.Controls.Add(_range, 2, 0);
            g.Controls.Add(bar, 0, 1);

            _notes = new TrendNotesView { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(12), 0, 0) };
            _notes.SizeChanged += delegate { FitNotes(); };   // only the width matters: its height follows, so no loop
            g.Controls.Add(_notes, 0, 2);
            _chart = new TrendChart { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(8), 0, 0) };
            g.Controls.Add(_chart, 0, 3);
            _list = new TrendList { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(12), 0, 0) };
            g.Controls.Add(_list, 0, 4);
            var bt = DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false));
            g.Controls.Add(bt, 0, 5);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(30)));
            g.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(200)));
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
            Reload();
            Place(780, 760);
            LeastHeight(520);
        }

        /// <summary>The notes' row as tall as they need at the current width (a long one wraps).</summary>
        void FitNotes()
        {
            if (_grid == null || _grid.RowStyles.Count < 3) return;   // still being built
            int w = _notes.Width > 1 ? _notes.Width : _grid.ClientSize.Width - _grid.Padding.Horizontal;
            float h = _notes.HeightFor(w) + _notes.Margin.Vertical;
            if (Math.Abs(_grid.RowStyles[2].Height - h) > 0.5f) _grid.RowStyles[2].Height = h;
        }

        /// <summary>For tests: what the switches do.</summary>
        public void Pick(bool apps, int range)
        {
            _group.Selected = apps ? 1 : 0;
            _range.Selected = range;
            Reload();
        }

        void Reload()
        {
            try { _data = App.Svc.GetTrends(RangeMonths[Math.Max(0, Math.Min(_range.Selected, RangeMonths.Length - 1))]); }
            catch (Exception ex) { Log.Error("trends failed", ex); _data = new Trends(); }
            bool apps = _group.Selected == 1;
            List<TrendSeries> rows = apps ? _data.Apps : _data.Categories;
            var colors = new List<Color>();
            // an app takes its category's colour, as in the main window: a category's 2nd and 3rd app a shade fainter
            var perCat = new Dictionary<int, int>();
            for (int i = 0; i < rows.Count; i++)
            {
                if (!apps) { colors.Add(App.CategoryColor(rows[i].Name)); continue; }
                if (i >= Theme.Slots) { colors.Add(Theme.Other); continue; }
                int cat = App.CategorySlot(rows[i].Category), seen;
                perCat.TryGetValue(cat, out seen);
                perCat[cat] = seen + 1;
                colors.Add(Theme.SlotColor(cat + Theme.ShadeStep * Math.Min(2, seen)));
            }

            // the chart: every category, or the top apps and the rest as one grey "other"
            var values = new List<double[]>();
            var chartColors = new List<Color>();
            var names = new List<string>();
            int n = _data.Months.Count;
            int shown = apps ? Math.Min(rows.Count, Theme.Slots) : rows.Count;
            for (int i = 0; i < shown; i++) { values.Add(rows[i].PerDay); chartColors.Add(colors[i]); names.Add(rows[i].Name); }
            if (apps && rows.Count > shown && _data.All != null)
            {
                var rest = new double[n];
                for (int m = 0; m < n; m++)
                {
                    double top = 0;
                    for (int i = 0; i < shown; i++) top += rows[i].PerDay[m];
                    rest[m] = Math.Max(0, _data.All.PerDay[m] - top);
                }
                values.Add(rest); chartColors.Add(Theme.Other); names.Add("Other apps");
            }
            _chart.SetData(_data.Months, names, values, chartColors);

            string empty = _data.All == null || double.IsNaN(_data.All.Before)
                ? "Comparisons start once about four months are recorded."
                : "No big changes lately: nothing moved more than 20% from the 3 months before.";
            _notes.SetNotes(_data.Notes, empty);
            FitNotes();
            _list.SetRows(rows, colors, _data.HasYear, apps ? "App" : "Category", n);
        }
    }

    /// <summary>The sentences at the top of Trends, each after a coloured arrow (green good news, red bad, grey neutral).</summary>
    public sealed class TrendNotesView : Control
    {
        List<TrendNote> _notes = new List<TrendNote>();
        string _empty = "";
        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                                      TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;

        public TrendNotesView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false); TabStop = false;
            BackColor = Theme.Bg;
            Font = Theme.Base;
        }

        public int LineHeight { get { return Theme.Px(26); } }
        public int Count { get { return _notes.Count; } }

        const TextFormatFlags Wrap = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;

        int ArrowWidth { get { return Theme.Px(24); } }

        /// <summary>One note's height at a width: a line, or more when it wraps.</summary>
        int NoteHeight(TrendNote n, int width)
        {
            int textH = TextRenderer.MeasureText(n.Text, Theme.Base, new Size(Math.Max(1, width - ArrowWidth), 0), Wrap).Height;
            int lineH = TextRenderer.MeasureText("Ag", Theme.Base, Size.Empty, Flags).Height;
            return LineHeight + Math.Max(0, textH - lineH);
        }

        /// <summary>The height all the notes need at a width (long ones wrap).</summary>
        public int HeightFor(int width)
        {
            if (_notes.Count == 0) return LineHeight;
            int h = 0;
            foreach (TrendNote n in _notes) h += NoteHeight(n, width);
            return h;
        }

        public void SetNotes(List<TrendNote> notes, string empty)
        {
            _notes = notes ?? new List<TrendNote>();
            _empty = empty ?? "";
            Invalidate();
        }

        /// <summary>Green for good news, red for bad, grey when the category is neutral.</summary>
        public static Color ToneColor(int direction, int tone)
        {
            int v = direction * tone;
            return v > 0 ? Theme.Good : v < 0 ? Theme.Bad : Theme.Muted;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            if (_notes.Count == 0)
            {
                TextRenderer.DrawText(g, _empty, Theme.Base, new Rectangle(0, 0, Width, LineHeight), Theme.Muted, Flags);
                return;
            }
            int arrowW = ArrowWidth, y = 0;
            int pad = (LineHeight - TextRenderer.MeasureText("Ag", Theme.Base, Size.Empty, Flags).Height) / 2;
            float middle = TextRenderer.MeasureText("Ag", Theme.Base, Size.Empty, Wrap).Height / 2f;   // of the first line (with VerticalCenter in the flags Windows measures half a line)
            foreach (TrendNote n in _notes)
            {
                int h = NoteHeight(n, Width);
                Icons.DrawCentred(g, n.Direction > 0 ? "arrow_upward" : "arrow_downward", Theme.Px(8), y + pad + middle, Theme.Px(16), ToneColor(n.Direction, n.Tone));   // Material's arrow for the way it went
                TextRenderer.DrawText(g, n.Text, Theme.Base, new Rectangle(arrowW, y + pad, Width - arrowW, h - pad), Theme.Fg, Wrap);
                y += h;
            }
        }
    }

    /// <summary>Stacked bars of the average a day per month; the current month (still going) is drawn lighter. The month under
    /// the mouse is lit, and a hover card says its numbers.</summary>
    public sealed class TrendChart : Control
    {
        List<string> _months = new List<string>(), _names = new List<string>();
        List<double[]> _values = new List<double[]>();
        List<Color> _colors = new List<Color>();
        Rectangle _plot;    // where the last paint put the bars
        int _hover = -1;
        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        public TrendChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false); TabStop = false;
            BackColor = Theme.Bg;
        }

        public int BarCount { get { return _months.Count; } }
        public int SeriesCount { get { return _values.Count; } }

        /// <summary>The months labelled in the last paint, left to right (for tests).</summary>
        public readonly List<string> Labels = new List<string>();

        public void SetData(List<string> months, List<string> names, List<double[]> values, List<Color> colors)
        {
            _hover = -1;
            HoverTip.Off(this);
            _months = months ?? new List<string>();
            _names = names ?? new List<string>();
            _values = values ?? new List<double[]>();
            _colors = colors ?? new List<Color>();
            Invalidate();
        }

        /// <summary>A month's column, all the way up: what is lit under the mouse.</summary>
        public Rectangle Column(int i)
        {
            float slot = _plot.Width / (float)Math.Max(1, _months.Count);
            int x = _plot.Left + (int)Math.Round(i * slot);
            return new Rectangle(x, _plot.Top, _plot.Left + (int)Math.Round((i + 1) * slot) - x, _plot.Height);
        }

        void Hover(int i)
        {
            if (i == _hover) return;
            if (_hover >= 0) Invalidate(Rectangle.Inflate(Column(_hover), 1, 1));
            _hover = i;
            if (i >= 0) Invalidate(Rectangle.Inflate(Column(i), 1, 1));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int at = -1;
            for (int i = 0; i < _months.Count && at < 0; i++) if (Column(i).Contains(e.Location)) at = i;
            Hover(at);
            HoverTip.Set(this, at < 0 ? null : CardOf(at));
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover(-1); }

        /// <summary>A month's hover card: its total a day, then what took most of it.</summary>
        HoverText CardOf(int month)
        {
            const int most = 6;
            var parts = new List<int>();
            double total = 0;
            for (int j = 0; j < _values.Count; j++)
            {
                double v = month < _values[j].Length ? _values[j][month] : 0;
                total += v;
                if (v >= 0.5) parts.Add(j);
            }
            DateTime d;
            string name = DateTime.TryParseExact(_months[month] + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString("MMMM yyyy", CultureInfo.CurrentCulture) : _months[month];
            if (parts.Count == 0) return new HoverText(name).Add("Nothing tracked");
            var t = new HoverText(name + (month == _months.Count - 1 ? " so far" : ""), Fmt.Dur(total) + " a day");
            parts.Sort((a, b) => _values[b][month] != _values[a][month] ? _values[b][month].CompareTo(_values[a][month]) : a.CompareTo(b));
            int shown = parts.Count > most + 1 ? most : parts.Count;   // "+1 more" would take the line that one needs
            for (int k = 0; k < shown; k++) t.Add(parts[k] < _names.Count ? _names[parts[k]] : "", Fmt.Dur(_values[parts[k]][month]), _colors[parts[k]]);
            double rest = 0;
            for (int k = shown; k < parts.Count; k++) rest += _values[parts[k]][month];
            if (shown < parts.Count) t.Add("+" + (parts.Count - shown) + " more", Fmt.Dur(rest), Color.Empty);
            return t;
        }

        /// <summary>A round step for the axis lines: about 4 of them up to the tallest month.</summary>
        public static double Step(double max)
        {
            double[] steps = { 900, 1800, 3600, 7200, 10800, 14400, 21600, 28800, 43200 };
            foreach (double s in steps) if (max / s <= 4) return s;
            return 86400;
        }

        static string AxisLabel(double secs)
        {
            if (secs <= 0) return "0h";
            return secs % 3600 == 0 ? (secs / 3600).ToString("0", CultureInfo.CurrentCulture) + "h" : Fmt.Dur(secs);
        }

        public static string MonthLabel(string month, bool withYear)
        {
            DateTime d;
            if (!DateTime.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return month;
            return d.ToString(withYear ? "MMM yyyy" : "MMM", CultureInfo.CurrentCulture);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            int n = _months.Count;
            double max = 0;
            for (int i = 0; i < n; i++)
            {
                double sum = 0;
                foreach (double[] v in _values) if (i < v.Length) sum += v[i];
                max = Math.Max(max, sum);
            }
            if (max <= 0) max = 3600;
            double step = Step(max), top = Math.Ceiling(max / step) * step;
            int lines = (int)Math.Round(top / step);
            Font f = Theme.Small;
            int labelH = TextRenderer.MeasureText(g, "Ag", f, Size.Empty, Flags).Height;
            int labelW = 0;
            for (int k = 0; k <= lines; k++) labelW = Math.Max(labelW, TextRenderer.MeasureText(g, AxisLabel(k * step), f, Size.Empty, Flags).Width);
            labelW += Theme.Px(8);
            var plot = new Rectangle(labelW, labelH / 2, Math.Max(1, Width - labelW - Theme.Px(2)), Math.Max(1, Height - labelH / 2 - labelH - Theme.Px(8)));
            _plot = plot;
            if (_hover >= 0 && _hover < n)
            {
                Rectangle lit = Column(_hover);
                UI.FillRound(g, lit.X, lit.Y, lit.Width, lit.Height, 8, Theme.Hover);
            }

            using (var grid = new Pen(Theme.Grid))
            using (var baseline = new Pen(Theme.Border))
                for (int k = 0; k <= lines; k++)
                {
                    int y = plot.Bottom - (int)Math.Round(k * step / top * plot.Height);
                    g.DrawLine(k == 0 ? baseline : grid, plot.Left, y, plot.Right, y);
                    string lbl = AxisLabel(k * step);
                    int w = TextRenderer.MeasureText(g, lbl, f, Size.Empty, Flags).Width;
                    TextRenderer.DrawText(g, lbl, f, new Point(labelW - Theme.Px(6) - w, y - labelH / 2), Theme.Muted, Flags);
                }
            if (n == 0) return;

            float slot = plot.Width / (float)n;
            float bw = Math.Max(1f, Math.Min(slot * 0.62f, Theme.Px(44)));
            for (int i = 0; i < n; i++)
            {
                float x = plot.Left + i * slot + (slot - bw) / 2;
                float y = plot.Bottom;
                bool current = i == n - 1;
                float tall = 0;
                int topmost = -1;
                foreach (double[] v in _values) if (i < v.Length) tall += (float)(Math.Max(0, v[i]) / top * plot.Height);
                for (int j = 0; j < _values.Count; j++) if (i < _values[j].Length && _values[j][i] > 0) topmost = j;
                for (int j = 0; j < _values.Count; j++)
                {
                    double v = i < _values[j].Length ? _values[j][i] : 0;
                    if (v <= 0) continue;
                    float h = (float)(v / top * plot.Height);
                    Color c = j < _colors.Count ? _colors[j] : Theme.Other;
                    if (current) c = Theme.Blend(c, Theme.Bg, 0.55);
                    float gap = j != topmost && bw > 4 && h > 2 * Theme.S ? Math.Max(1f, Theme.S / 2) : 0;   // as on Home
                    UI.FillBar(g, x, y - h + gap, bw, h - gap, c, plot.Bottom - tall, tall);
                    y -= h;
                }
            }

            // month labels: the current month first, then the oldest and every January, with their year, then every 1, 2, 3 or 6
            // months between them; one that would come close to another stays out
            int room = Theme.Px(12);
            float need = (Wide(g, "2000-09", true) + Wide(g, "2000-09", false)) / 2f + Theme.Px(6);
            int every = 12;
            foreach (int m in new[] { 1, 2, 3, 6 }) if (m * slot >= need) { every = m; break; }
            var order = new List<int> { n - 1, 0 };
            for (int i = n - 1; i >= 0; i--) if (_months[i].EndsWith("-01", StringComparison.Ordinal)) order.Add(i);
            if (every < 12) for (int i = n - 1; i >= 0; i -= every) order.Add(i);
            var taken = new SortedDictionary<int, int>();   // month -> its label's left edge
            foreach (int i in order)
            {
                if (taken.ContainsKey(i)) continue;
                int w = Wide(g, _months[i], Dated(i)), lx = Math.Max(0, Math.Min((int)(plot.Left + i * slot + slot / 2) - w / 2, Width - w));
                bool clash = false;
                foreach (var t in taken) if (lx < t.Value + Wide(g, _months[t.Key], Dated(t.Key)) + room && lx + w + room > t.Value) clash = true;
                if (clash) continue;
                taken[i] = lx;
                TextRenderer.DrawText(g, MonthLabel(_months[i], Dated(i)), f, new Point(lx, plot.Bottom + Theme.Px(5)), i == n - 1 ? Theme.Fg : Theme.Muted, Flags);
            }
            Labels.Clear();
            foreach (int i in taken.Keys) Labels.Add(MonthLabel(_months[i], Dated(i)));
        }

        /// <summary>The oldest month and every January say their year.</summary>
        bool Dated(int i) { return i == 0 || _months[i].EndsWith("-01", StringComparison.Ordinal); }

        static int Wide(Graphics g, string month, bool year) { return TextRenderer.MeasureText(g, MonthLabel(month, year), Theme.Small, Size.Empty, Flags).Width; }
    }

    /// <summary>The rows of Trends: name, a sparkline of the months, the average a day lately, and the changes. Scrolls itself.</summary>
    public sealed class TrendList : Control
    {
        List<TrendSeries> _rows = new List<TrendSeries>();
        List<Color> _colors = new List<Color>();
        bool _year;
        string _first = "App";
        int _months, _offset;
        bool _syncing;
        readonly HashSet<int> _cut = new HashSet<int>();   // the rows whose name didn't fit in the last paint
        readonly SlimBar _bar = new SlimBar { Dock = DockStyle.Right, Visible = false };
        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                                      TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;

        public TrendList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false); TabStop = false;
            BackColor = Theme.Bg;
            Controls.Add(_bar);
            _bar.ValueChanged += delegate { if (!_syncing && _bar.Value != _offset) { _offset = _bar.Value; Invalidate(); } };
        }

        /// <summary>For tests: whether the last paint had room for the year column and the sparklines.</summary>
        public bool YearShown { get; private set; }
        public bool SparkShown { get; private set; }

        public int RowHeight { get { return Theme.Px(38); } }
        public int HeaderHeight { get { return Theme.Px(26); } }
        public int Count { get { return _rows.Count; } }
        public TrendSeries Row(int i) { return _rows[i]; }

        public void SetRows(List<TrendSeries> rows, List<Color> colors, bool year, string first, int months)
        {
            _rows = rows ?? new List<TrendSeries>();
            _colors = colors ?? new List<Color>();
            _year = year; _first = first; _months = months;
            _offset = 0;
            SyncBar();
            Invalidate();
        }

        int ContentHeight { get { return _rows.Count * RowHeight; } }
        int ViewHeight { get { return Math.Max(1, ClientSize.Height - HeaderHeight); } }

        public int ScrollOffset
        {
            get { return _offset; }
            set
            {
                int v = Math.Max(0, Math.Min(value, Math.Max(0, ContentHeight - ViewHeight)));
                if (v == _offset) return;
                _offset = v;
                if (_bar.Visible) { _syncing = true; _bar.Value = Math.Min(v, _bar.Maximum); _syncing = false; }
                Invalidate();
            }
        }

        void SyncBar()
        {
            _syncing = true;
            bool need = ContentHeight > ViewHeight;
            _bar.Visible = need;
            if (need)
            {
                _bar.Top = HeaderHeight; _bar.Height = ViewHeight;
                _bar.Minimum = 0; _bar.LargeChange = ViewHeight; _bar.SmallChange = RowHeight;
                _bar.Maximum = ContentHeight - 1;
                _offset = Math.Min(_offset, ContentHeight - ViewHeight);
                _bar.Value = Math.Max(0, _offset);
            }
            else _offset = 0;
            _syncing = false;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SyncBar();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int lines = SystemInformation.MouseWheelScrollLines;
            int step = lines < 0 ? ViewHeight : Math.Max(1, lines) * Theme.Px(20);
            ScrollOffset = _offset - e.Delta * step / 120;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = e.Y < HeaderHeight ? -1 : (e.Y - HeaderHeight + _offset) / RowHeight;
            HoverTip.Set(this, i >= 0 && i < _rows.Count && _cut.Contains(i) ? _rows[i].Name : null);
        }

        public static string ChangeTextFor(double change, double now, double then) { int d; return ChangeText(change, now, then, out d); }

        /// <summary>"▲ 30%", "new", "–": and which way it went.</summary>
        public static string ChangeText(double change, double now, double then, out int direction)
        {
            direction = 0;
            if (double.IsNaN(now) || double.IsNaN(then)) return "–";
            if (then < 60) { if (now >= 60) { direction = 1; return "new"; } return "–"; }
            long pct = (long)Math.Round(Math.Abs(change) * 100);
            if (pct == 0) return "same";
            direction = change > 0 ? 1 : -1;
            return (direction > 0 ? "▲ " : "▼ ") + pct.ToString("N0", CultureInfo.CurrentCulture) + "%";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            int edge = ClientSize.Width - (_bar.Visible ? _bar.Width + Theme.Px(6) : 0), right = edge - Theme.Px(14);   // a row's block, and what is in it
            int dotW = Theme.Px(30), gap = Theme.Px(14), nameMin = Theme.Px(110);
            int yearW = Theme.Px(100), beforeW = Theme.Px(84), latelyW = Theme.Px(84);
            // narrow: the sparkline shrinks first, then goes, then the year column goes
            int sparkW = Math.Min(Theme.Px(130), right - dotW - nameMin - gap * 2 - latelyW - beforeW - yearW);
            if (sparkW < Theme.Px(50)) sparkW = 0;
            bool yearCol = right - dotW - nameMin - gap - latelyW - beforeW - yearW - (sparkW > 0 ? sparkW + gap : 0) >= 0;
            if (!yearCol) yearW = 0;
            int xYear = right - yearW, xBefore = xYear - beforeW, xLately = xBefore - latelyW;
            int xSpark = xLately - gap - sparkW;
            int nameW = Math.Max(Theme.Px(40), (sparkW > 0 ? xSpark : xLately) - gap - dotW);
            int sparkMonths = sparkW > 0 ? Math.Min(_months, 24) : 0;
            YearShown = yearCol; SparkShown = sparkW > 0;

            // header
            var head = new Rectangle(0, 0, right, HeaderHeight);
            Font hf = Theme.SmallBold;
            TextRenderer.DrawText(g, _first, hf, new Rectangle(dotW, 0, nameW, head.Height), Theme.Muted, Flags);
            TextRenderer.DrawText(g, sparkMonths > 0 ? "Last " + sparkMonths + (sparkMonths == 1 ? " month" : " months") : "", hf, new Rectangle(xSpark, 0, sparkW, head.Height), Theme.Muted, Flags);
            TextRenderer.DrawText(g, "A day lately", hf, new Rectangle(xLately, 0, latelyW, head.Height), Theme.Muted, Flags | TextFormatFlags.Right);
            TextRenderer.DrawText(g, "vs before", hf, new Rectangle(xBefore, 0, beforeW, head.Height), Theme.Muted, Flags | TextFormatFlags.Right);
            if (yearCol) TextRenderer.DrawText(g, "vs a year ago", hf, new Rectangle(xYear, 0, yearW, head.Height), Theme.Muted, Flags | TextFormatFlags.Right);

            if (_rows.Count == 0)
            {
                TextRenderer.DrawText(g, "Nothing recorded in these months yet.", Theme.Base, new Rectangle(dotW, HeaderHeight, right - dotW, RowHeight), Theme.Muted, Flags);
                return;
            }
            g.SetClip(new Rectangle(0, HeaderHeight, edge, ViewHeight));
            int first = _offset / RowHeight, line = Theme.Px(1);
            _cut.Clear();
            for (int i = first; i < _rows.Count; i++)
            {
                int y = HeaderHeight + i * RowHeight - _offset;
                if (y > ClientSize.Height) break;
                TrendSeries s = _rows[i];
                Color c = i < _colors.Count ? _colors[i] : Theme.Other;
                UI.FillBlock(g, new RectangleF(0, y + line, edge, RowHeight - 2 * line), i == 0, i == _rows.Count - 1, false, Theme.Surface1);
                int d = Theme.Px(8);
                using (var br = new SolidBrush(c))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.FillEllipse(br, Theme.Px(14), y + (RowHeight - d) / 2, d, d);
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
                }
                if (TextRenderer.MeasureText(g, s.Name, Theme.Base, Size.Empty, Flags & ~TextFormatFlags.EndEllipsis).Width > nameW) _cut.Add(i);
                TextRenderer.DrawText(g, s.Name, Theme.Base, new Rectangle(dotW, y, nameW, RowHeight), Theme.Fg, Flags);

                // sparkline: the last months as small bars, scaled to this row's busiest month; none for seconds a day, which would look like hours
                int nm = s.PerDay.Length, from = Math.Max(0, nm - sparkMonths);
                double peak = 0;
                for (int m = from; m < nm; m++) peak = Math.Max(peak, s.PerDay[m]);
                if (peak >= 60 && nm > from)
                {
                    float slot = sparkW / (float)Math.Max(12, nm - from);   // from under the heading; few months: as narrow as those of a year
                    float bw = Math.Max(1f, slot - Math.Max(1f, slot * 0.25f));
                    int sh = RowHeight - Theme.Px(14), sb = y + RowHeight - Theme.Px(7);
                    for (int m = from; m < nm; m++)
                    {
                        float h = s.PerDay[m] > 0 ? Math.Max(1f, (float)(s.PerDay[m] / peak * sh)) : 0;
                        UI.FillBar(g, xSpark + (m - from) * slot, sb - h, bw, h, m == nm - 1 ? Theme.Blend(c, Theme.Surface1, 0.55) : c, sb - h, h);
                    }
                }

                TextRenderer.DrawText(g, double.IsNaN(s.Recent) ? "–" : Fmt.Dur(s.Recent), Theme.Base, new Rectangle(xLately, y, latelyW, RowHeight), Theme.Fg, Flags | TextFormatFlags.Right);
                int dir;
                string before = ChangeText(s.Change, s.Recent, s.Before, out dir);
                UI.DrawChange(g, before, Theme.Base, new Rectangle(xBefore, y, beforeW, RowHeight), dir == 0 ? Theme.Muted : TrendNotesView.ToneColor(dir, s.Tone), Flags);
                if (yearCol)
                {
                    string year = _year ? ChangeText(s.YearChange, s.Month, s.YearAgo, out dir) : "–";
                    if (!_year) dir = 0;
                    UI.DrawChange(g, year, Theme.Base, new Rectangle(xYear, y, yearW, RowHeight), dir == 0 ? Theme.Muted : TrendNotesView.ToneColor(dir, s.Tone), Flags);
                }
            }
            g.ResetClip();
        }
    }

    // ===================================================================== Insights > Rhythm
    /// <summary>A weekday × hour grid: each cell's shade is its average time, against the busiest cell. The cells don't stretch
    /// with a tall page: they stay at the top.</summary>
    public sealed class RhythmGrid : Control
    {
        public Rhythm Data;
        public string Category = "";
        public Color Tint = Theme.Accent;
        /// <summary>Whether "Less ... More" stands under the grid.</summary>
        public bool ShowScale;

        int _hoverD = -1, _hoverC = -1;

        public RhythmGrid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false); TabStop = false;
        }

        // measured once: asked for with every cell
        readonly int LabelW = TextRenderer.MeasureText("Wed", Theme.Small).Width + Theme.Px(8);
        readonly int HeadH = TextRenderer.MeasureText("12a", Theme.Small).Height + Theme.Px(4);
        int ScaleH { get { return ShowScale ? HeadH + Theme.Px(6) : 0; } }
        float ColW { get { return (Width - LabelW) / 24f; } }
        float RowH { get { return Math.Max(1, Math.Min(Theme.Px(64), (Height - HeadH - ScaleH) / 7f)); } }
        static int Gap { get { return Math.Max(1, Theme.Px(2)); } }
        const int Round = 4;

        /// <summary>Where a weekday's hour is drawn, on whole pixels.</summary>
        public Rectangle CellRect(int d, int c)
        {
            float cw = ColW, ch = RowH;
            int left = LabelW, top = HeadH;
            int x = left + (int)Math.Round(c * cw), y = top + (int)Math.Round(d * ch);
            return new Rectangle(x, y, Math.Max(1, left + (int)Math.Round((c + 1) * cw) - x - Gap), Math.Max(1, top + (int)Math.Round((d + 1) * ch) - y - Gap));
        }

        /// <summary>The colour of an hour with this share (0 to 1) of the busiest one's strength.</summary>
        Color Shade(double t) { return Theme.Blend(Tint, Theme.Hover, 0.15 + 0.85 * t); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (Data == null) return;
            double[,] cells = Data.Of(Category);
            double max = 0;
            foreach (double v in cells) max = Math.Max(max, v);
            for (int d = 0; d < 7; d++)
            {
                Rectangle row = CellRect(d, 0);
                TextRenderer.DrawText(g, Rhythm.DayNames[d].Substring(0, 3), Theme.Small, new Rectangle(0, row.Top, LabelW - Theme.Px(6), row.Height),
                                      Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                for (int c = 0; c < 24; c++)
                {
                    Rectangle r = CellRect(d, c);
                    UI.FillRound(g, r.X, r.Y, r.Width, r.Height, Round, cells[d, c] < 1 ? Theme.Hover : Shade(max > 0 ? Math.Sqrt(cells[d, c] / max) : 0));
                }
            }
            if (_hoverD >= 0)
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                Shades.Ring(g, CellRect(_hoverD, _hoverC), Round * Theme.S, Theme.Accent);
            }
            if (ShowScale)
            {
                Rectangle end = CellRect(6, 23);
                Shades.Scale(g, end.Right, end.Bottom + Theme.Px(10), Theme.Px(14), Gap, 3 * Theme.S, l => l == 0 ? Theme.Hover : Shade(l / 4.0));
            }
            for (int c = 0; c < 24; c += 3)
            {
                TextRenderer.DrawText(g, Fmt.HourLabel(Data.HourOf(c), true), Theme.Small, new Point(CellRect(0, c).X, 0), Theme.Muted, TextFormatFlags.NoPadding);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int d = -1, c = -1;
            if (Data != null && Width > LabelW && e.X >= LabelW && e.Y >= HeadH && e.Y < CellRect(6, 0).Bottom)
            {
                c = Math.Min(23, (int)((e.X - LabelW) / ColW));
                d = Math.Min(6, (int)((e.Y - HeadH) / RowH));
            }
            if (d == _hoverD && c == _hoverC) return;
            _hoverD = d; _hoverC = c;
            Invalidate();
            HoverTip.Set(this, d < 0 ? null : TextOf(d, c));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverD = _hoverC = -1;
            Invalidate();
        }

        /// <summary>The hover card's text: "Tuesday 10–11 AM", then "42m on average".</summary>
        public string TextOf(int d, int c)
        {
            int hour = Data.HourOf(c);
            double v = Data.Of(Category)[d, c];
            return Rhythm.DayNames[d] + " " + Fmt.HourLabel(hour, false) + "–" + Fmt.HourLabel((hour + 1) % 24, false) + "\n" +
                   (v < 30 ? "almost nothing" : Fmt.Dur(v) + " on average");
        }
    }

    public sealed class RhythmDialog : DialogBase
    {
        readonly Segmented _weeks;
        readonly ComboBox _cat;
        readonly Label _facts;
        readonly RhythmGrid _grid;
        readonly List<string> _cats = new List<string>();   // "" first, then the categories in the combo's order

        public Rhythm Data { get { return _grid.Data; } }
        public RhythmGrid View { get { return _grid; } }
        public string FactsText { get { return _facts.Text; } }

        public RhythmDialog(MainForm app) : base(app, "Rhythm")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Note("Your usual week, without today. The stronger the colour, the more time in that hour.", DialogUi.PageWidth), 0, 0);
            var bar = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var labels = new List<string>();
            foreach (int w in Rhythm.WeekChoices) labels.Add(w + " weeks");
            _weeks = new Segmented(labels.ToArray()) { Margin = new Padding(0) };
            _weeks.Selected = 1;
            _weeks.Picked += delegate { Reload(); };
            ThemedCombo cat = Ui3.Combo(false, Theme.Px(150));
            cat.Tonal = true;
            _cat = cat;
            _cat.Margin = new Padding(0); _cat.Anchor = AnchorStyles.Right;   // no Top or Bottom: centred beside the switch
            _cat.SelectedIndexChanged += delegate { ShowCategory(); };
            bar.Controls.Add(_weeks, 0, 0);
            bar.Controls.Add(_cat, 2, 0);
            g.Controls.Add(bar, 0, 1);
            _facts = UI.MakeLabel("", Theme.BaseBold, Theme.Fg);
            _facts.MaximumSize = new Size(DialogUi.PageWidth, 0);
            _facts.Margin = new Padding(0, Theme.Px(12), 0, 0);
            g.Controls.Add(_facts, 0, 2);
            _grid = new RhythmGrid { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0), BackColor = Theme.Bg, ShowScale = true };
            g.Controls.Add(_grid, 0, 3);
            g.Controls.Add(DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 4);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
            Reload();
            Place(600, 470);
        }

        /// <summary>Show 4, 12 or 52 weeks (an index of Rhythm.WeekChoices).</summary>
        public void PickWeeks(int i) { _weeks.Selected = Math.Max(0, Math.Min(i, Rhythm.WeekChoices.Length - 1)); Reload(); }

        /// <summary>Show "" (everything) or one category; false when it isn't in the list.</summary>
        public bool PickCategory(string cat)
        {
            int i = _cats.FindIndex(c => string.Equals(c, cat ?? "", StringComparison.OrdinalIgnoreCase));
            if (i < 0) return false;
            _cat.SelectedIndex = i;
            return true;
        }

        void Reload()
        {
            string was = _cats.Count > 0 && _cat.SelectedIndex > 0 ? _cats[_cat.SelectedIndex] : "";
            _grid.Data = App.Svc.GetRhythm(Rhythm.WeekChoices[Math.Max(0, _weeks.Selected)]);
            _cats.Clear(); _cats.Add("");
            _cats.AddRange(_grid.Data.Categories);
            _cat.BeginUpdate();
            _cat.Items.Clear();
            foreach (string c in _cats) _cat.Items.Add(c.Length == 0 ? "Everything" : c);
            _cat.EndUpdate();
            int keep = _cats.FindIndex(c => string.Equals(c, was, StringComparison.OrdinalIgnoreCase));
            _cat.SelectedIndex = Math.Max(0, keep);   // raises ShowCategory
            ShowCategory();
        }

        void ShowCategory()
        {
            string cat = _cat.SelectedIndex > 0 ? _cats[_cat.SelectedIndex] : "";
            _grid.Category = cat;
            _grid.Tint = cat.Length == 0 ? Theme.Accent : App.CategoryColor(cat);
            _facts.Text = DialogUi.Unbroken(_grid.Data.Facts(cat));
            _grid.Invalidate();
        }
    }
}
