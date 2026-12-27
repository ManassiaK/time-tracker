using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>Stacked bar chart (hours of a day, days of a range, or weeks), drawn by hand.</summary>
    public sealed class ChartControl : Control
    {
        public Summary Data;
        public Dictionary<string, int> Slots = new Dictionary<string, int>();   // exe -> colour slot
        /// <summary>Hour positions for the hourly chart (unused or night hours narrower). Null = evenly spaced. Must match the timeline's.</summary>
        public HourAxis Axis;
        /// <summary>The day the bar called "Today" stands for (null: none is).</summary>
        public Func<DateTime> Today;
        int _hover = -1;
        float[] _bx = new float[0], _bwid = new float[0];   // each bucket's left edge and width, from the last paint
        bool _hasLayout;

        /// <summary>A faint tint behind the narrow hours (chart columns and the timeline track).</summary>
        public static Color NarrowShade { get { return Theme.Surface1; } }   // Material's tinted container

        /// <summary>Bar index under the mouse, or -1: into <see cref="Summary.Quarters"/> when a day has them, else Buckets.</summary>
        public event Action<int> HoverChanged;
        /// <summary>A bar was clicked (bucket index into Buckets: a quarter bar gives its hour).</summary>
        public event Action<int> BarClicked;
        /// <summary>The bucket the app list is narrowed to (drawn highlighted), or -1.</summary>
        public int Selected = -1;

        public ChartControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            _grow = new Motion(this, Spring.DefaultSpatial, 1);
        }

        /// <summary>New numbers. True when they are of another period: then the bars grow, and what stands around the chart
        /// (the category bar, the timeline, the list's bars) moves with them.</summary>
        public bool SetData(Summary data, Dictionary<string, int> slots)
        {
            Data = data; Slots = slots ?? new Dictionary<string, int>();
            bool other = Another();
            // a refresh leaves the bar under the mouse lit, and its card gets the new numbers; another period has other bars
            if (other || data == null || _hover >= Bars(data).Count) SetHover(-1);
            else if (_hover >= 0) Hovered();
            if (other) _grow.Run(0, 1);
            Invalidate();
            return other;
        }

        /// <summary>Paint as if it were this high, cut off at the bottom (0: as it is): while it folds, or its bars would be
        /// squashed on the way.</summary>
        public int Full;

        // ---- the bars grow in when another period is shown (not on the refresh every few seconds)
        string _shown;
        readonly Motion _grow;

        public bool Growing { get { return _grow.Moving; } }   // for tests

        bool Another()
        {
            Summary d = Data;
            string key = d == null || d.Buckets.Count == 0 ? "" : d.Kind + d.Buckets[0].Key + d.Buckets[d.Buckets.Count - 1].Key + d.Start;
            bool other = _shown != null && key != _shown;
            _shown = key;
            return other;
        }

        // always measured with the Graphics it is drawn on: without one Windows adds a margin, NoPadding or not
        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        /// <summary>Where the hours begin, here and in the timeline under it: the room for the scale's numbers, and for "When".
        /// They end at the right edge.</summary>
        public static float PlotLeft { get { return 42 * Theme.S; } }
        /// <summary>From those words to the hours.</summary>
        public static float PlotGap { get { return 8 * Theme.S; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            _hasLayout = false;
            Summary d = Data;
            float S = Theme.S;
            int W = ClientSize.Width, H = Math.Max(Full, ClientSize.Height);
            double grown = _grow.Value;
            if (W < 60 || d == null) return;

            if (d.Total <= 0)
            {
                Size sz = TextRenderer.MeasureText(g, "No usage recorded for this period yet.", Theme.Small, Size.Empty, Flags);
                TextRenderer.DrawText(g, "No usage recorded for this period yet.", Theme.Small,
                    new Point((W - sz.Width) / 2, (H - sz.Height) / 2), Theme.Muted, Flags);
                return;
            }

            float ml = PlotLeft, mt = 6 * S, mb = 20 * S;
            float pw = W - ml, ph = H - mt - mb;
            if (pw < 10 || ph < 10) return;
            // a day with a timeline draws its quarter hours; the axis, labels and the selection stay by the hour
            List<Bucket> buckets = Bars(d);
            int per = buckets == d.Quarters ? 4 : 1;   // bars per hour bucket
            double maxSecs = 0;
            foreach (Bucket b in buckets) maxSecs = Math.Max(maxSecs, b.Total);

            double unit, top; List<double> ticks; bool hours;
            Fmt.NiceTicks(maxSecs, out unit, out ticks, out top, out hours);

            Func<double, float> y = secs => (float)(mt + ph - (secs / unit / top) * ph);

            // where each bucket sits: from the hour axis for a day (some hours narrow), otherwise evenly spaced
            int n = buckets.Count, nh = n / per;
            HourAxis ax = d.Kind == "hour" && nh == 24 ? Axis : null;
            // per bar: its left edge and width; per hour bucket: whether it is a narrow hour and its clock hour
            var bx = new float[n]; var bwid = new float[n]; var narrow = new bool[nh]; var clock = new int[nh];
            for (int h = 0; h < nh; h++)
            {
                float left, width;
                if (ax != null)
                {
                    clock[h] = int.Parse(d.Buckets[h].Key, Fmt.Inv);
                    int slot = ax.SlotOf(clock[h]);
                    left = ml + (float)(ax.Left(slot) * pw); width = (float)(ax.Width(slot) * pw); narrow[h] = ax.IsNarrow(slot);
                }
                else { left = ml + pw * h / nh; width = pw / nh; }
                for (int k = 0; k < per; k++) { bx[h * per + k] = left + width * k / per; bwid[h * per + k] = width / per; }
            }
            for (int h = 0, first = 0; h < nh; h++)   // each run of narrow hours is one strip
            {
                if (!narrow[h]) { first = h + 1; continue; }
                if (h + 1 < nh && narrow[h + 1]) continue;
                Column(g, bx[first * per], mt, bx[h * per] + bwid[h * per] * per - bx[first * per], ph, NarrowShade);
            }

            using (var grid = new Pen(Theme.Surface2))
            using (var baseline = new Pen(Theme.Border))
            {
                foreach (double t in ticks)
                {
                    float yy = y(t * unit);
                    g.DrawLine(t == 0 ? baseline : grid, ml, yy, W, yy);   // Google's charts: faint lines, a firmer base
                    string label = Fmt.TickLabel(t, hours);
                    Size ls = TextRenderer.MeasureText(g, label, Theme.Small, Size.Empty, Flags);
                    TextRenderer.DrawText(g, label, Theme.Small,
                        new Point((int)(ml - PlotGap - ls.Width), (int)(yy - ls.Height / 2f)), Theme.Muted, Flags);
                }
            }

            bool week = d.Kind == "day" && nh <= 7;   // within a week people look for the weekday; the hover card has the date too
            float labelW = (d.Kind == "hour" ? 34 : week ? 44 : 64) * S;
            int every;
            float hourW = 0;
            if (ax != null)
            {
                // label every 1, 2, 3, 4, 6 or 12 nh, by the width of a normal hour (the one being used may still be smaller)
                for (int h = 0; h < nh; h++) if (!narrow[h]) hourW = Math.Max(hourW, bwid[h * per] * per);
                if (hourW <= 0) hourW = pw / nh;
                every = 12;
                foreach (int e2 in new[] { 1, 2, 3, 4, 6, 12 }) if (e2 * hourW >= labelW) { every = e2; break; }
            }
            else every = Math.Max(1, (int)Math.Ceiling(nh / (double)Math.Max(1, (int)(pw / labelW))));

            // the selected bucket (an hour: all its bars) and the hover highlight go underneath the bars
            bool chosen = Selected >= 0 && Selected < nh;
            if (chosen) Column(g, bx[Selected * per], mt, bwid[Selected * per] * per, ph, Theme.Blend(Theme.Accent, Theme.Bg, Theme.Dark ? 0.24 : 0.14));
            if (_hover >= 0 && _hover < n && _hover / per != Selected) Column(g, bx[_hover], mt, bwid[_hover], ph, Theme.Hover);

            for (int i = 0; i < n; i++)
            {
                Bucket b = buckets[i];
                float cx = bx[i] + bwid[i] / 2;
                float bw = Math.Max(2f, Math.Min(bwid[i] * 0.72f, 40 * S));
                var bySlot = new SortedDictionary<int, double>(Comparer<int>.Create(Theme.SlotOrder));
                foreach (var kv in b.Apps)
                {
                    int k;
                    if (!Slots.TryGetValue(kv.Key, out k)) k = Theme.Slots;
                    double cur;
                    bySlot.TryGetValue(k, out cur);
                    bySlot[k] = cur + kv.Value;
                }
                // bottom up, with a thin gap between the parts
                double acc = 0, all = 0;
                var parts = new List<KeyValuePair<int, double>>();
                foreach (var kv in bySlot) if (y(0) - y(kv.Value) >= 0.5f) { parts.Add(kv); all += kv.Value; }
                float barTop = y(all * grown), tall = y(0) - barTop;
                for (int k = 0; k < parts.Count; k++)
                {
                    float y0 = y(acc * grown), y1 = y((acc + parts[k].Value) * grown);
                    acc += parts[k].Value;
                    float gap = k < parts.Count - 1 && bw > 4 && y0 - y1 > 2 * S ? Math.Max(1f, S / 2) : 0;
                    Color c = Theme.SlotColor(parts[k].Key);
                    if (chosen && i / per != Selected) c = Theme.Blend(c, Theme.Bg, 0.40);   // faded, as the category bar's other parts
                    UI.FillBar(g, cx - bw / 2, y1 + gap, bw, y0 - y1 - gap, c, barTop, tall);
                }
            }

            // x-axis labels, in three passes so the ones that matter most win any overlap:
            // 1) the first normal hour after a narrow block, 2) the start of each narrow block, 3) the regular every-N nh.
            // Inside a narrow block only its first hour is labelled; in-between labels would sit next to the wrong bar.
            // A day with few hours has room for its quarters' times too: then each label stands under its own bar.
            int minuteW = TextRenderer.MeasureText(g, "10:45", Theme.Small, Size.Empty, Flags).Width + (int)(8 * S);
            bool quarters = ax != null && per == 4 && hourW / 4 >= minuteW;
            var taken = new List<float[]>();
            bool years = d.Kind != "hour" && !week && nh > 1 && Fmt.ParseDay(d.Buckets[0].Key).Year != Fmt.ParseDay(d.Buckets[nh - 1].Key).Year;
            int yearShown = 0;   // days or weeks over a new year: the first label of each year says which one
            for (int pass = 0; pass < 3; pass++)
                for (int i = 0; i < nh; i++)
                {
                    bool edge = ax != null && (narrow[i] ? (i == 0 || !narrow[i - 1]) : (i > 0 && narrow[i - 1]));
                    bool regular = ax == null ? i % every == 0 : !narrow[i] && clock[i] % every == 0;
                    if (pass != (edge ? (narrow[i] ? 1 : 0) : regular ? 2 : -1)) continue;
                    string label = week ? Weekday(Fmt.ParseDay(d.Buckets[i].Key), Today != null ? Today() : DateTime.MinValue) : BucketLabel(d.Kind, d.Buckets[i].Key, true);
                    int labelYear = years ? Fmt.ParseDay(d.Buckets[i].Key).Year : 0;
                    if (labelYear != yearShown) label += ", " + labelYear.ToString(Fmt.Inv);
                    Size ls = TextRenderer.MeasureText(g, label, Theme.Small, Size.Empty, Flags);
                    float hx = bx[i * per], hw = bwid[i * per] * (quarters ? 1 : per);
                    float lx = hx + hw / 2 - ls.Width / 2f;
                    if (narrow[i]) lx = hx;   // a narrow block: left-align at its edge
                    lx = Math.Max(0, Math.Min(lx, W - ls.Width));
                    float rx = lx + ls.Width, gap = 4 * S;
                    bool clash = false;
                    foreach (float[] t in taken) if (lx < t[1] + gap && rx + gap > t[0]) { clash = true; break; }
                    if (clash) continue;
                    yearShown = labelYear;
                    taken.Add(new[] { lx, rx });
                    TextRenderer.DrawText(g, label, Theme.Small,
                        new Point((int)lx, (int)(H - mb / 2 - ls.Height / 2f + 2 * S)), Theme.Muted, Flags);
                }
            for (int i = 0; quarters && i < n; i++)
            {
                if (i % per == 0 || narrow[i / per] || bwid[i] < minuteW) continue;
                int h12 = clock[i / per] % 12;
                string label = (h12 == 0 ? 12 : h12).ToString(Fmt.Inv) + ":" + (i % per * 15).ToString("00", Fmt.Inv);
                Size ls = TextRenderer.MeasureText(g, label, Theme.Small, Size.Empty, Flags);
                TextRenderer.DrawText(g, label, Theme.Small,
                    new Point((int)(bx[i] + bwid[i] / 2 - ls.Width / 2f), (int)(H - mb / 2 - ls.Height / 2f + 2 * S)), Theme.Muted, Flags);
            }
            _bx = bx; _bwid = bwid; _per = per; _hasLayout = true;
        }

        /// <summary>The ground behind some bars, a little round at the top; it stands on the baseline.</summary>
        static void Column(Graphics g, float x, float y, float w, float h, Color c)
        {
            float left = (float)Math.Round(x), right = Math.Max(left + 1, (float)Math.Round(x + w)), r = 4 * Theme.S;
            SmoothingMode sm = g.SmoothingMode; PixelOffsetMode po = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            using (GraphicsPath p = UI.Corners(new RectangleF(left, (float)Math.Round(y), right - left, h), r, r, 0, 0))
            using (var br = new SolidBrush(c)) g.FillPath(br, p);
            g.SmoothingMode = sm; g.PixelOffsetMode = po;
        }

        /// <summary>The bars drawn for a summary: a day's quarter hours when it has them, else its buckets.</summary>
        public static List<Bucket> Bars(Summary d) { return d.Quarters != null && d.Quarters.Count == 4 * d.Buckets.Count ? d.Quarters : d.Buckets; }

        /// <summary>What a bar stands for: "quarter" for a quarter-hour bar, else the summary's kind.</summary>
        public static string BarKind(Summary d) { return Bars(d) == d.Quarters ? "quarter" : d.Kind; }

        /// <summary>What a bar is: "1p" or "1 PM", "Nov 30" or "Week of Nov 30". With <paramref name="today"/>, a day or
        /// week of another year says which.</summary>
        public static string BucketLabel(string kind, string key, bool shortForm, DateTime today = default(DateTime))
        {
            if (kind == "hour") return Fmt.HourLabel(int.Parse(key, Fmt.Inv), shortForm);
            if (kind == "quarter") return QuarterLabel(key, shortForm);
            DateTime dd = Fmt.ParseDay(key);
            bool year = today.Year > 1 && dd.Year != today.Year;
            string day = year ? Fmt.ShortDay(dd, today) : Fmt.ShortDay(dd);
            if (kind == "week") return (shortForm ? "" : "Week of ") + day;
            return shortForm ? day : Fmt.DayLabel(dd, year);
        }

        /// <summary>What a week's bars are called: "Mon", and "Today".</summary>
        public static string Weekday(DateTime day, DateTime today) { return day.Date == today.Date ? "Today" : day.ToString("ddd", System.Globalization.CultureInfo.CurrentCulture); }

        /// <summary>A quarter hour "13:15" as "1:15p", or "1:15–1:30 PM" (the hour's label style, with minutes).</summary>
        public static string QuarterLabel(string key, bool shortForm)
        {
            int colon = key.IndexOf(':');
            int h = int.Parse(key.Substring(0, colon), Fmt.Inv), m = int.Parse(key.Substring(colon + 1), Fmt.Inv);
            if (shortForm) return Clock(h, m, true);
            int h2 = m + 15 >= 60 ? (h + 1) % 24 : h, m2 = (m + 15) % 60;
            bool sameHalf = (h < 12) == (h2 < 12);
            return (sameHalf ? Clock(h, m, false, false) : Clock(h, m, false)) + "\u2013" + Clock(h2, m2, false);
        }

        static string Clock(int h, int m, bool shortForm, bool suffix = true)
        {
            string hh = (h == 0 || h == 12 ? 12 : h % 12).ToString(Fmt.Inv) + ":" + m.ToString("00", Fmt.Inv);
            if (!suffix) return hh;
            return hh + (shortForm ? (h < 12 ? "a" : "p") : (h < 12 ? " AM" : " PM"));
        }

        int _per = 1;   // bars per bucket at the last paint

        void SetHover(int i)
        {
            if (i == _hover) return;
            _hover = i;
            List<Bucket> bars = Data != null ? Bars(Data) : null;
            Cursor = i >= 0 && bars != null && i < bars.Count && (bars[i].Total > 0 || i / _per == Selected) ? Cursors.Hand : Cursors.Default;
            Invalidate();
            Hovered();
        }

        void Hovered()
        {
            Action<int> h = HoverChanged;
            if (h != null) h(_hover);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left || _hover < 0) return;
            Action<int> c = BarClicked;
            if (c != null) c(_hover / _per);   // a quarter bar picks its hour
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_hasLayout || Data == null) { SetHover(-1); return; }
            int found = -1;
            for (int i = 0; i < _bx.Length; i++) if (e.X >= _bx[i] && e.X < _bx[i] + _bwid[i]) { found = i; break; }
            SetHover(found);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHover(-1);
        }
    }

    /// <summary>The colour key above the chart.</summary>
    public sealed class LegendControl : Control
    {
        public readonly List<KeyValuePair<Color, string>> Entries = new List<KeyValuePair<Color, string>>();

        public LegendControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        public void SetEntries(IEnumerable<KeyValuePair<Color, string>> entries)
        {
            var list = new List<KeyValuePair<Color, string>>(entries);
            bool same = list.Count == Entries.Count;
            for (int i = 0; same && i < list.Count; i++)
                same = list[i].Key == Entries[i].Key && list[i].Value == Entries[i].Value;
            if (same) return;
            Entries.Clear(); Entries.AddRange(list);
            Invalidate();
        }

        /// <summary>What a legend without room for all ends in; its hover card has the rest.</summary>
        public static string More(int left) { return "+" + left + " more"; }

        /// <summary>How many entries of these widths a legend shows: all of them, or as many as leave room for "+2 more".</summary>
        public static int Fitting(int[] widths, int gap, int room, Func<string, int> measure)
        {
            int all = -gap, shown = widths.Length;
            foreach (int w in widths) all += w + gap;
            while (shown > 0 && all + (shown < widths.Length ? gap + measure(More(widths.Length - shown)) : 0) > room) all -= widths[--shown] + gap;
            return shown;
        }

        int _shown;        // entries drawn at the last paint
        Rectangle _more;   // the "+2 more" after them

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            const TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            Func<string, int> wide = s => TextRenderer.MeasureText(g, s, Theme.Small, Size.Empty, f).Width;
            int x = 0, dot = Theme.Px(10), toName = dot + Theme.Px(8), between = Theme.Px(18), th = TextRenderer.MeasureText(g, "Ag", Theme.Small, Size.Empty, f).Height, y = (Height - th) / 2;
            int[] need = Entries.ConvertAll(en => toName + wide(en.Value)).ToArray();
            _shown = Fitting(need, between, Width, wide);
            _more = Rectangle.Empty;
            for (int i = 0; i < _shown; i++)
            {
                UI.FillRound(g, x, (Height - dot) / 2f, dot, dot, dot / 2f / Theme.S, Entries[i].Key);
                TextRenderer.DrawText(g, Entries[i].Value, Theme.Small, new Point(x + toName, y), Theme.Fg, f);
                x += need[i] + between;
            }
            if (_shown == need.Length) return;
            _more = new Rectangle(x, y, wide(More(need.Length - _shown)), th);
            TextRenderer.DrawText(g, More(need.Length - _shown), Theme.Small, _more.Location, Theme.Muted, f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HoverText t = null;
            if (!_more.IsEmpty && Rectangle.Inflate(_more, Theme.Px(4), Theme.Px(4)).Contains(e.Location))
            {
                t = new HoverText(More(Entries.Count - _shown));
                for (int i = _shown; i < Entries.Count; i++) t.Add(Entries[i].Value, null, Entries[i].Key);
            }
            HoverTip.Set(this, t);
        }
    }

}
