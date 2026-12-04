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
        /// <summary>Hour positions for the hourly chart (night hours narrower). Null = evenly spaced. Must match the timeline's.</summary>
        public HourAxis Axis;
        int _hover = -1;
        float[] _bx = new float[0], _bwid = new float[0];   // each bucket's left edge and width, from the last paint
        bool _hasLayout;

        /// <summary>A faint tint behind night hours (chart columns and the timeline track).</summary>
        public static Color NightShade { get { return Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.07 : 0.045); } }

        /// <summary>Bucket index under the mouse, or -1.</summary>
        public event Action<int> HoverChanged;
        /// <summary>A bar was clicked (bucket index).</summary>
        public event Action<int> BarClicked;
        /// <summary>The bucket the app list is narrowed to (drawn highlighted), or -1.</summary>
        public int Selected = -1;

        public ChartControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        public void SetData(Summary data, Dictionary<string, int> slots)
        {
            Data = data; Slots = slots ?? new Dictionary<string, int>();
            _hover = -1;
            Invalidate();
        }

        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            _hasLayout = false;
            Summary d = Data;
            float S = Theme.S;
            int W = ClientSize.Width, H = ClientSize.Height;
            if (W < 60 || d == null) return;

            if (d.Total <= 0)
            {
                Size sz = TextRenderer.MeasureText("No usage recorded for this period yet.", Theme.Small, Size.Empty, Flags);
                TextRenderer.DrawText(g, "No usage recorded for this period yet.", Theme.Small,
                    new Point((W - sz.Width) / 2, (H - sz.Height) / 2), Theme.Muted, Flags);
                return;
            }

            float ml = 40 * S, mr = 4 * S, mt = 6 * S, mb = 20 * S;
            float pw = W - ml - mr, ph = H - mt - mb;
            if (pw < 10 || ph < 10) return;
            List<Bucket> buckets = d.Buckets;
            double maxSecs = 0;
            foreach (Bucket b in buckets) maxSecs = Math.Max(maxSecs, b.Total);

            double unit, top; List<double> ticks; bool hours;
            Fmt.NiceTicks(maxSecs, out unit, out ticks, out top, out hours);

            Func<double, float> y = secs => (float)(mt + ph - (secs / unit / top) * ph);

            // where each bucket sits: from the hour axis for a day (night hours narrow), otherwise evenly spaced
            int n = buckets.Count;
            HourAxis ax = d.Kind == "hour" && n == 24 ? Axis : null;
            var bx = new float[n]; var bwid = new float[n]; var night = new bool[n]; var clock = new int[n];
            for (int i = 0; i < n; i++)
            {
                if (ax != null)
                {
                    clock[i] = int.Parse(buckets[i].Key, Fmt.Inv);
                    int slot = ax.SlotOf(clock[i]);
                    bx[i] = ml + (float)(ax.Left(slot) * pw); bwid[i] = (float)(ax.Width(slot) * pw); night[i] = ax.IsNightSlot(slot);
                }
                else { bx[i] = ml + pw * i / n; bwid[i] = pw / n; }
            }
            using (var shade = new SolidBrush(NightShade))
                for (int i = 0; i < n; i++) if (night[i]) g.FillRectangle(shade, bx[i], mt, bwid[i], ph);

            using (var grid = new Pen(Theme.Grid))
            {
                foreach (double t in ticks)
                {
                    float yy = y(t * unit);
                    g.DrawLine(grid, ml, yy, W - mr, yy);
                    string label = Fmt.TickLabel(t, hours);
                    Size ls = TextRenderer.MeasureText(label, Theme.Small, Size.Empty, Flags);
                    TextRenderer.DrawText(g, label, Theme.Small,
                        new Point((int)(ml - 8 * S - ls.Width), (int)(yy - ls.Height / 2f)), Theme.Muted, Flags);
                }
            }

            float labelW = (d.Kind == "hour" ? 34 : 64) * S;
            int every;
            if (ax != null)
            {
                // label every 1, 2, 3, 4, 6 or 12 hours, by the width of a normal (day) hour
                float dayHour = 0;
                for (int i = 0; i < n; i++) if (!night[i]) { dayHour = bwid[i]; break; }
                if (dayHour <= 0) dayHour = pw / n;
                every = 12;
                foreach (int e2 in new[] { 1, 2, 3, 4, 6, 12 }) if (e2 * dayHour >= labelW) { every = e2; break; }
            }
            else every = Math.Max(1, (int)Math.Ceiling(n / (double)Math.Max(1, (int)(pw / labelW))));

            // the selected bucket and the hover highlight go underneath the bars
            if (Selected >= 0 && Selected < n)
            {
                using (var sel = new SolidBrush(Theme.Blend(Theme.Accent, Theme.Bg, Theme.Dark ? 0.24 : 0.14)))
                    g.FillRectangle(sel, bx[Selected], mt, bwid[Selected], ph);
                using (var line = new SolidBrush(Theme.Accent))
                    g.FillRectangle(line, bx[Selected], mt + ph + 1 * S, bwid[Selected], 2 * S);   // just under the baseline, below the bar
            }
            if (_hover >= 0 && _hover < n && _hover != Selected)
            {
                using (var hl = new SolidBrush(Theme.Hover))
                    g.FillRectangle(hl, bx[_hover], mt, bwid[_hover], ph);
            }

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
                double acc = 0;
                foreach (var kv in bySlot)
                {
                    float y0 = y(acc), y1 = y(acc + kv.Value);
                    acc += kv.Value;
                    if (y0 - y1 < 0.5f) continue;
                    Color color = Theme.SlotColor(kv.Key);
                    using (var br = new SolidBrush(color))
                        g.FillRectangle(br, cx - bw / 2, y1, bw, y0 - y1);
                    if (bw > 4)
                    {
                        using (var pen = new Pen(Theme.Bg, 1f))
                            g.DrawRectangle(pen, cx - bw / 2, y1, bw, y0 - y1);
                    }
                }
            }

            // x-axis labels, in two passes so the ones that matter most win any overlap:
            // 1) the edges of squeezed night blocks (night start, and the first day hour after it), 2) the regular every-N hours.
            // Inside a night block only its first hour is labelled; in-between labels would sit next to the wrong bar.
            var taken = new List<float[]>();
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < n; i++)
                {
                    bool edge = ax != null && (night[i] ? (i == 0 || !night[i - 1]) : (i > 0 && night[i - 1]));
                    bool regular = ax == null ? i % every == 0 : !night[i] && clock[i] % every == 0;
                    if (pass == 0 ? !edge : (edge || !regular)) continue;
                    string label = BucketLabel(d.Kind, buckets[i].Key, true);
                    Size ls = TextRenderer.MeasureText(label, Theme.Small, Size.Empty, Flags);
                    float lx = bx[i] + bwid[i] / 2 - ls.Width / 2f;
                    if (night[i]) lx = Math.Max(ml - 4 * S, bx[i]);   // night start: left-align at the block's edge
                    float rx = lx + ls.Width, gap = 4 * S;
                    bool clash = false;
                    foreach (float[] t in taken) if (lx < t[1] + gap && rx + gap > t[0]) { clash = true; break; }
                    if (clash) continue;
                    taken.Add(new[] { lx, rx });
                    TextRenderer.DrawText(g, label, Theme.Small,
                        new Point((int)lx, (int)(H - mb / 2 - ls.Height / 2f + 2 * S)), Theme.Muted, Flags);
                }
            _bx = bx; _bwid = bwid; _hasLayout = true;
        }

        public static string BucketLabel(string kind, string key, bool shortForm)
        {
            if (kind == "hour") return Fmt.HourLabel(int.Parse(key, Fmt.Inv), shortForm);
            DateTime dd = Fmt.ParseDay(key);
            if (kind == "week") return (shortForm ? "" : "Week of ") + Fmt.ShortDay(dd);
            return shortForm ? Fmt.ShortDay(dd) : Fmt.DayLabel(dd, false);
        }

        void SetHover(int i)
        {
            if (i == _hover) return;
            _hover = i;
            Cursor = i >= 0 && Data != null && i < Data.Buckets.Count && (Data.Buckets[i].Total > 0 || i == Selected) ? Cursors.Hand : Cursors.Default;
            Invalidate();
            Action<int> h = HoverChanged;
            if (h != null) h(i);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left || _hover < 0) return;
            Action<int> c = BarClicked;
            if (c != null) c(_hover);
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

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            float S = Theme.S;
            float x = 0, sw = 9 * S, mid = Height / 2f;
            const TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            foreach (var en in Entries)
            {
                Size ts = TextRenderer.MeasureText(en.Value, Theme.Small, Size.Empty, f);
                if (x + sw + 6 * S + ts.Width > Width)
                {
                    TextRenderer.DrawText(g, "…", Theme.Small, new Point((int)x, (int)(mid - ts.Height / 2f)), Theme.Muted, f);
                    break;
                }
                using (var br = new SolidBrush(en.Key)) g.FillRectangle(br, x, mid - sw / 2, sw, sw);
                TextRenderer.DrawText(g, en.Value, Theme.Small, new Point((int)(x + sw + 5 * S), (int)(mid - ts.Height / 2f)), Theme.Fg, f);
                x += sw + 5 * S + ts.Width + 14 * S;
            }
        }
    }

}
