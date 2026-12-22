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
            var note = DialogUi.Note("Average time a day, month by month (this month, still going, is faded). \"A day lately\": the last 3 months; \"vs before\": " +
                                     "against the 3 before; \"vs a year ago\": the last 30 days against the same days a year earlier.", DialogUi.PageWidth);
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
            int n = _data.Months.Count;
            int shown = apps ? Math.Min(rows.Count, Theme.Slots) : rows.Count;
            for (int i = 0; i < shown; i++) { values.Add(rows[i].PerDay); chartColors.Add(colors[i]); }
            if (apps && rows.Count > shown && _data.All != null)
            {
                var rest = new double[n];
                for (int m = 0; m < n; m++)
                {
                    double top = 0;
                    for (int i = 0; i < shown; i++) top += rows[i].PerDay[m];
                    rest[m] = Math.Max(0, _data.All.PerDay[m] - top);
                }
                values.Add(rest); chartColors.Add(Theme.Other);
            }
            _chart.SetData(_data.Months, values, chartColors);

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
            foreach (TrendNote n in _notes)
            {
                int h = NoteHeight(n, Width);
                Icons.DrawCentred(g, n.Direction > 0 ? "arrow_upward" : "arrow_downward", Theme.Px(8), y + pad + TextRenderer.MeasureText("Ag", Theme.Base, Size.Empty, Flags).Height * 0.74f,
                                  Theme.Px(16), ToneColor(n.Direction, n.Tone));   // Material's arrow for the way it went
                TextRenderer.DrawText(g, n.Text, Theme.Base, new Rectangle(arrowW, y + pad, Width - arrowW, h - pad), Theme.Fg, Wrap);
                y += h;
            }
        }
    }

    /// <summary>Stacked bars of the average a day per month; the current month (still going) is drawn lighter.</summary>
    public sealed class TrendChart : Control
    {
        List<string> _months = new List<string>();
        List<double[]> _values = new List<double[]>();
        List<Color> _colors = new List<Color>();
        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        public TrendChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }

        public int BarCount { get { return _months.Count; } }
        public int SeriesCount { get { return _values.Count; } }

        public void SetData(List<string> months, List<double[]> values, List<Color> colors)
        {
            _months = months ?? new List<string>();
            _values = values ?? new List<double[]>();
            _colors = colors ?? new List<Color>();
            Invalidate();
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

            using (var grid = new Pen(Theme.Grid))
                for (int k = 0; k <= lines; k++)
                {
                    int y = plot.Bottom - (int)Math.Round(k * step / top * plot.Height);
                    g.DrawLine(grid, plot.Left, y, plot.Right, y);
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
                foreach (double[] v in _values) if (i < v.Length) tall += (float)(Math.Max(0, v[i]) / top * plot.Height);
                for (int j = 0; j < _values.Count; j++)
                {
                    double v = i < _values[j].Length ? _values[j][i] : 0;
                    if (v <= 0) continue;
                    float h = (float)(v / top * plot.Height);
                    Color c = j < _colors.Count ? _colors[j] : Theme.Other;
                    if (current) c = Theme.Blend(c, Theme.Bg, 0.55);
                    UI.FillBar(g, x, y - h, bw, h, c, plot.Bottom - tall, tall);
                    y -= h;
                }
            }

            // month labels: as many as fit, always the current month; January (and the first) with its year
            int widest = TextRenderer.MeasureText(g, MonthLabel("2000-09", true), f, Size.Empty, Flags).Width + Theme.Px(10);
            int every = Math.Max(1, (int)Math.Ceiling(widest / Math.Max(1f, slot)));
            for (int i = n - 1; i >= 0; i -= every)
            {
                bool leftmost = i - every < 0;
                string lbl = MonthLabel(_months[i], leftmost || _months[i].EndsWith("-01", StringComparison.Ordinal));
                int w = TextRenderer.MeasureText(g, lbl, f, Size.Empty, Flags).Width;
                int cx = (int)(plot.Left + i * slot + slot / 2);
                int lx = Math.Max(0, Math.Min(cx - w / 2, Width - w));
                TextRenderer.DrawText(g, lbl, f, new Point(lx, plot.Bottom + Theme.Px(5)), i == n - 1 ? Theme.Fg : Theme.Muted, Flags);
            }
        }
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
        readonly SlimBar _bar = new SlimBar { Dock = DockStyle.Right, Visible = false };
        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                                      TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;

        public TrendList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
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
            int right = ClientSize.Width - (_bar.Visible ? _bar.Width + Theme.Px(6) : 0);
            int dotW = Theme.Px(20), gap = Theme.Px(14), nameMin = Theme.Px(130);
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
            Font hf = Theme.Small;
            TextRenderer.DrawText(g, _first, hf, new Rectangle(dotW, 0, nameW, head.Height), Theme.Muted, Flags);
            TextRenderer.DrawText(g, sparkMonths > 0 ? "Last " + sparkMonths + (sparkMonths == 1 ? " month" : " months") : "", hf, new Rectangle(xSpark, 0, sparkW, head.Height), Theme.Muted, Flags);
            TextRenderer.DrawText(g, "A day lately", hf, new Rectangle(xLately, 0, latelyW, head.Height), Theme.Muted, Flags | TextFormatFlags.Right);
            TextRenderer.DrawText(g, "vs before", hf, new Rectangle(xBefore, 0, beforeW, head.Height), Theme.Muted, Flags | TextFormatFlags.Right);
            if (yearCol) TextRenderer.DrawText(g, "vs a year ago", hf, new Rectangle(xYear, 0, yearW, head.Height), Theme.Muted, Flags | TextFormatFlags.Right);
            using (var pen = new Pen(Theme.Grid)) g.DrawLine(pen, 0, head.Bottom - 1, right, head.Bottom - 1);

            if (_rows.Count == 0)
            {
                TextRenderer.DrawText(g, "Nothing recorded in these months yet.", Theme.Base, new Rectangle(dotW, HeaderHeight, right - dotW, RowHeight), Theme.Muted, Flags);
                return;
            }
            g.SetClip(new Rectangle(0, HeaderHeight, right, ViewHeight));
            int first = _offset / RowHeight;
            for (int i = first; i < _rows.Count; i++)
            {
                int y = HeaderHeight + i * RowHeight - _offset;
                if (y > ClientSize.Height) break;
                TrendSeries s = _rows[i];
                Color c = i < _colors.Count ? _colors[i] : Theme.Other;
                var row = new Rectangle(0, y, right, RowHeight);
                int d = Theme.Px(8);
                using (var br = new SolidBrush(c))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.FillEllipse(br, Theme.Px(4), y + (RowHeight - d) / 2, d, d);
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
                }
                TextRenderer.DrawText(g, s.Name, Theme.Base, new Rectangle(dotW, y, nameW, RowHeight), Theme.Fg, Flags);

                // sparkline: the last months as small bars, scaled to this row's busiest month
                int nm = s.PerDay.Length, from = Math.Max(0, nm - sparkMonths);
                double peak = 0;
                for (int m = from; m < nm; m++) peak = Math.Max(peak, s.PerDay[m]);
                if (peak > 0 && nm > from)
                {
                    float slot = Math.Min(sparkW / (float)(nm - from), Theme.Px(10));   // few months: narrow bars at the right
                    float bw = Math.Max(1f, slot - Math.Max(1f, slot * 0.25f));
                    float x0 = xSpark + sparkW - slot * (nm - from);
                    int sh = RowHeight - Theme.Px(14), sb = y + RowHeight - Theme.Px(7);
                    using (var br = new SolidBrush(c))
                    using (var cur = new SolidBrush(Theme.Blend(c, Theme.Bg, 0.55)))
                        for (int m = from; m < nm; m++)
                        {
                            float h = Math.Max(s.PerDay[m] > 0 ? 1f : 0f, (float)(s.PerDay[m] / peak * sh));
                            if (h <= 0) continue;
                            g.FillRectangle(m == nm - 1 ? cur : br, x0 + (m - from) * slot, sb - h, bw, h);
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
                using (var pen = new Pen(Theme.Blend(Theme.Grid, Theme.Bg, 0.5))) g.DrawLine(pen, dotW, row.Bottom - 1, right, row.Bottom - 1);
            }
            g.ResetClip();
        }
    }

    // ===================================================================== Insights > Rhythm
    /// <summary>A weekday × hour grid: each cell's shade is its average time, against the busiest cell.</summary>
    public sealed class RhythmGrid : Control
    {
        public Rhythm Data;
        public string Category = "";
        public Color Tint = Theme.Accent;
        public event Action<string> HoverChanged;   // "Tuesday 10–11 AM: 42m on average", or "" off the grid
        int _hoverD = -1, _hoverC = -1;

        public RhythmGrid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        int LabelW { get { return TextRenderer.MeasureText("Wed", Theme.Small).Width + Theme.Px(8); } }
        int HeadH { get { return TextRenderer.MeasureText("12a", Theme.Small).Height + Theme.Px(4); } }

        RectangleF Cell(int d, int c)
        {
            float cw = (Width - LabelW) / 24f, ch = (Height - HeadH) / 7f;
            return new RectangleF(LabelW + c * cw, HeadH + d * ch, cw, ch);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (Data == null) return;
            double[,] cells = Data.Of(Category);
            double max = 0;
            foreach (double v in cells) max = Math.Max(max, v);
            float gap = Math.Max(1f, Theme.Px(2));
            for (int d = 0; d < 7; d++)
            {
                RectangleF row = Cell(d, 0);
                TextRenderer.DrawText(g, Rhythm.DayNames[d].Substring(0, 3), Theme.Small, new Rectangle(0, (int)row.Top, LabelW - Theme.Px(6), (int)row.Height),
                                      Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                for (int c = 0; c < 24; c++)
                {
                    RectangleF r = Cell(d, c);
                    double t = max > 0 ? Math.Sqrt(cells[d, c] / max) : 0;
                    Color col = cells[d, c] < 1 ? Theme.Hover : Theme.Blend(Tint, Theme.Hover, 0.15 + 0.85 * t);
                    using (var br = new SolidBrush(col)) g.FillRectangle(br, r.X, r.Y, r.Width - gap, r.Height - gap);
                    if (d == _hoverD && c == _hoverC)
                        using (var pen = new Pen(Theme.Fg)) g.DrawRectangle(pen, r.X, r.Y, r.Width - gap - 1, r.Height - gap - 1);
                }
            }
            for (int c = 0; c < 24; c += 3)
            {
                RectangleF r = Cell(0, c);
                TextRenderer.DrawText(g, Fmt.HourLabel(Data.HourOf(c), true), Theme.Small, new Point((int)r.X, 0), Theme.Muted, TextFormatFlags.NoPadding);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int d = -1, c = -1;
            if (Data != null && e.X >= LabelW && e.Y >= HeadH && Width > LabelW && Height > HeadH)
            {
                c = Math.Min(23, (int)((e.X - LabelW) / ((Width - LabelW) / 24f)));
                d = Math.Min(6, (int)((e.Y - HeadH) / ((Height - HeadH) / 7f)));
            }
            if (d == _hoverD && c == _hoverC) return;
            _hoverD = d; _hoverC = c;
            Invalidate();
            var h = HoverChanged;
            if (h != null) h(d < 0 ? "" : TextOf(d, c));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverD = _hoverC = -1;
            Invalidate();
            var h = HoverChanged;
            if (h != null) h("");
        }

        /// <summary>"Tuesday 10–11 AM: 42m on average".</summary>
        public string TextOf(int d, int c)
        {
            int hour = Data.HourOf(c);
            double v = Data.Of(Category)[d, c];
            return Rhythm.DayNames[d] + " " + Fmt.HourLabel(hour, false) + "–" + Fmt.HourLabel((hour + 1) % 24, false) + ": " +
                   (v < 30 ? "almost nothing" : Fmt.Dur(v) + " on average");
        }
    }

    public sealed class RhythmDialog : DialogBase
    {
        readonly Segmented _weeks;
        readonly ComboBox _cat;
        readonly Label _facts, _hover;
        readonly RhythmGrid _grid;
        readonly List<string> _cats = new List<string>();   // "" first, then the categories in the combo's order

        public Rhythm Data { get { return _grid.Data; } }
        public RhythmGrid View { get { return _grid; } }
        public string FactsText { get { return _facts.Text; } }

        public RhythmDialog(MainForm app) : base(app, "Rhythm")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Note("When in the week you usually use the PC: the average time in each hour of each weekday, over " +
                                         "the last weeks (today isn't counted until it's over). The stronger the colour, the more time.", DialogUi.PageWidth), 0, 0);
            var bar = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var labels = new List<string>();
            foreach (int w in Rhythm.WeekChoices) labels.Add(w + " weeks");
            _weeks = new Segmented(labels.ToArray()) { Margin = new Padding(0) };
            _weeks.Selected = 1;
            _weeks.Picked += delegate { Reload(); };
            _cat = Ui3.Combo(false, Theme.Px(150));
            _cat.Margin = new Padding(0); _cat.Anchor = AnchorStyles.Right;   // no Top or Bottom: centred beside the switch
            _cat.SelectedIndexChanged += delegate { ShowCategory(); };
            bar.Controls.Add(_weeks, 0, 0);
            bar.Controls.Add(_cat, 2, 0);
            g.Controls.Add(bar, 0, 1);
            _facts = UI.MakeLabel("", Theme.BaseBold, Theme.Fg);
            _facts.MaximumSize = new Size(Theme.Px(560), 0);
            _facts.Margin = new Padding(0, Theme.Px(12), 0, 0);
            g.Controls.Add(_facts, 0, 2);
            _grid = new RhythmGrid { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0), BackColor = Theme.Bg };
            g.Controls.Add(_grid, 0, 3);
            _hover = UI.MakeLabel(" ", Theme.Small, Theme.Muted);
            _hover.Margin = new Padding(0, Theme.Px(4), 0, 0);
            _grid.HoverChanged += t => _hover.Text = t.Length == 0 ? " " : t;
            g.Controls.Add(_hover, 0, 4);
            g.Controls.Add(DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 5);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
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
            _facts.Text = _grid.Data.Facts(cat);
            _grid.Invalidate();
        }
    }
}
