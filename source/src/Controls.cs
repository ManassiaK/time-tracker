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
                var bySlot = new SortedDictionary<int, double>();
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
                    Color color = kv.Key < Theme.Slots ? Theme.Series[kv.Key] : Theme.Other;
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

    /// <summary>A 24-hour strip showing which app was in front at each moment. Lines up with the hourly chart.</summary>
    public sealed class TimelineControl : Control
    {
        List<Segment> _segs = new List<Segment>();
        public Func<Segment, Color> ColorFor;
        int _hover = -1;
        public event Action<Segment> HoverChanged;   // null when nothing is under the mouse

        public TimelineControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        public void SetSegments(List<Segment> segs)
        {
            _segs = segs ?? new List<Segment>();
            _hover = -1;
            Invalidate();
        }

        // same horizontal margins as ChartControl, so 2 PM here sits under the 2 PM bar
        float Left0 { get { return 40 * Theme.S; } }
        float Width0 { get { return Math.Max(1, ClientSize.Width - 40 * Theme.S - 4 * Theme.S); } }
        /// <summary>Seconds after midnight where the strip starts (the day-start hour).</summary>
        public double Origin;
        /// <summary>Hour positions (night hours narrower). Null = evenly spaced. Must be the chart's axis.</summary>
        public HourAxis Axis;
        float X(double sec)
        {
            double f = Axis != null ? Axis.At(sec - Origin) : (sec - Origin) / 86400.0;
            return Left0 + (float)f * Width0;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            float top = Theme.Px(3), h = ClientSize.Height - Theme.Px(6);
            using (var track = new SolidBrush(Theme.Hover)) g.FillRectangle(track, Left0, top, Width0, h);
            if (Axis != null)
                using (var shade = new SolidBrush(Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.14 : 0.11)))
                    for (int i = 0; i < 24; i++)
                        if (Axis.IsNightSlot(i)) g.FillRectangle(shade, Left0 + (float)(Axis.Left(i) * Width0), top, (float)(Axis.Width(i) * Width0), h);
            for (int i = 0; i < _segs.Count; i++)
            {
                Segment s = _segs[i];
                float x0 = X(s.Start), x1 = Math.Max(X(s.End), x0 + 1);
                Color c = ColorFor != null ? ColorFor(s) : Theme.Other;
                if (i == _hover) c = Theme.Blend(c, Theme.Fg, 0.75);
                using (var br = new SolidBrush(c)) g.FillRectangle(br, x0, top, x1 - x0, h);
            }
            const TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Right;
            TextRenderer.DrawText(g, "When", Theme.Small, new Rectangle(0, 0, (int)(Left0 - 3 * Theme.S), ClientSize.Height), Theme.Muted, f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int found = -1;
            double tol = 3 * Theme.S;   // easier to hit thin slivers
            for (int i = 0; i < _segs.Count; i++)
                if (e.X >= X(_segs[i].Start) - tol && e.X <= X(_segs[i].End) + tol) { found = i; if (e.X >= X(_segs[i].Start) && e.X <= X(_segs[i].End)) break; }
            if (found == _hover) return;
            _hover = found;
            Invalidate();
            Action<Segment> h = HoverChanged;
            if (h != null) h(found >= 0 ? _segs[found] : null);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover < 0) return;
            _hover = -1;
            Invalidate();
            Action<Segment> h = HoverChanged;
            if (h != null) h(null);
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

    /// <summary>One row of the app list.</summary>
    public sealed class AppRow
    {
        public string Exe, Name;   // on a detail row, Exe is a unique key (parent exe + separator + name), not an app
        public double Seconds, Share;
        public double Limit;     // daily limit in seconds, 0 = none
        public bool Ignored;
        public bool Over { get { return Limit > 0 && Seconds >= Limit; } }

        // expandable apps (browsers -> websites, editors -> documents)
        public bool Expandable, Expanded;
        public string DetailHint;      // e.g. "12 sites", shown after the name of an expandable app
        public string Parent;          // set on a detail row: the exe of the app it belongs to
        public bool MoreRow;           // the "+N more" row at the end of an expanded app's details
        public bool IsDetail { get { return Parent != null; } }

        // change vs the previous period of the same length (the "Change" column)
        public bool HasChange;         // false: no comparison (e.g. All time)
        public double Change;          // seconds, + = more than before
        public bool IsNew;             // nothing at all in the previous period
        public int Tone;               // Categories.Tone of the app's category: colours the arrow

        // all-time hour milestones (10, 20, 50... hours), shown at the right of the name line
        public double Lifetime;        // all-time seconds; 0 = not shown
        public int MsPrev, MsNext;     // milestones either side (MsNext 0 = all passed)
        /// <summary>Shown from 1 hour in all, so apps used for a few minutes don't get clutter.</summary>
        public bool HasMilestone { get { return !IsDetail && !MoreRow && Lifetime >= 3600; } }
        public double MsFraction { get { return MsNext > 0 ? Math.Min(1, Lifetime / (MsNext * 3600.0)) : 1; } }
        /// <summary>"42h / 50h", or "5,000h" when every milestone is passed.</summary>
        public string MsText
        {
            get { string h = Game.Num(Lifetime / 3600) + "h"; return MsNext > 0 ? h + " / " + Game.Num(MsNext) + "h" : h; }
        }
        public string MsTip
        {
            get
            {
                if (!HasMilestone) return "";
                string s = MsNext > 0 ? "Next milestone: " + Game.Num(MsNext) + " hours (" + Fmt.Dur(MsNext * 3600.0 - Lifetime) + " to go)"
                                      : "Every milestone passed";
                return s + (MsPrev > 0 ? "\nReached " + Game.Num(MsPrev) + " hours in all" : "\n" + Fmt.Dur(Lifetime) + " in all so far");
            }
        }
    }

    /// <summary>Owner-drawn, double-buffered list of apps with a colour dot, icon, time and share.</summary>
    public sealed class AppList : ListView
    {
        public Func<string, Color> ColorFor;
        public Func<string, string, Bitmap> IconFor;       // exe, name -> icon or letter badge (cached by the owner)
        readonly Label _empty = new Label();
        int _hot = -1;   // expandable row under the mouse (highlighted, hand cursor)

        /// <summary>The row at a point in client coordinates, or null.</summary>
        public AppRow RowAt(int x, int y)
        {
            ListViewItem it = GetItemAt(x, y);
            return it != null ? (AppRow)it.Tag : null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            ListViewItem it = GetItemAt(e.X, e.Y);
            AppRow r = it != null ? (AppRow)it.Tag : null;
            int hot = r != null && (r.Expandable || r.MoreRow) ? it.Index : -1;
            Cursor = hot >= 0 ? Cursors.Hand : Cursors.Default;
            if (hot == _hot) return;
            int old = _hot;
            _hot = hot;
            if (old >= 0 && old < Items.Count) Invalidate(Items[old].Bounds);
            if (hot >= 0) Invalidate(Items[hot].Bounds);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hot >= 0 && _hot < Items.Count) Invalidate(Items[_hot].Bounds);
            _hot = -1;
            Cursor = Cursors.Default;
        }

        public AppList()
        {
            View = View.Details;
            FullRowSelect = true;
            HideSelection = false;
            ShowItemToolTips = true;   // the milestone hover text
            MultiSelect = false;
            HeaderStyle = ColumnHeaderStyle.Nonclickable;
            OwnerDraw = true;
            BorderStyle = BorderStyle.None;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            DoubleBuffered = true;
            Font = Theme.Base;
            Columns.Add("App", 300);
            Columns.Add("Time", Theme.Px(130), HorizontalAlignment.Right);
            Columns.Add("Share", Theme.Px(64), HorizontalAlignment.Right);
            Columns.Add("Change", Theme.Px(104), HorizontalAlignment.Right);
            // a 1px-wide image list is the standard trick to set the row height
            SmallImageList = new ImageList { ImageSize = new Size(1, Theme.Px(38)) };   // room for the name and its share bar

            _empty.Text = "Nothing yet. Use your PC and apps will show up here.";
            _empty.ForeColor = Theme.Muted;
            _empty.BackColor = Theme.Bg;
            _empty.AutoSize = true;
            _empty.Font = Theme.Base;
            Controls.Add(_empty);
            SizeChanged += delegate { FitColumns(); CenterEmpty(); };
        }

        HeaderFiller _filler;

        /// <summary>The header's empty end that HeaderFiller paints (for tests).</summary>
        public Rectangle HeaderStrip { get { return _filler != null ? _filler.EmptyStrip : Rectangle.Empty; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkControl(this);
            _filler = HeaderFiller.Attach(this);
            FitColumns();
        }

        void CenterEmpty()
        {
            _empty.Location = new Point(Math.Max(0, (ClientSize.Width - _empty.Width) / 2), Math.Max(0, (ClientSize.Height - _empty.Height) / 2));
        }

        void FitColumns()
        {
            if (Columns.Count < 4) return;
            // always leave room for the vertical scrollbar so a horizontal one never appears
            // (ClientSize already excludes a visible scrollbar; when there is none yet, keep room for one)
            int rowsH = Items.Count * (SmallImageList != null ? SmallImageList.ImageSize.Height : 30) + Theme.Px(30);
            int sb = rowsH > ClientSize.Height ? 0 : SystemInformation.VerticalScrollBarWidth;
            int w = ClientSize.Width - Columns[1].Width - Columns[2].Width - Columns[3].Width - sb;
            if (w > 100 && Columns[0].Width != w) Columns[0].Width = w;
        }

        public string SelectedExe
        {
            get { return SelectedItems.Count > 0 ? ((AppRow)SelectedItems[0].Tag).Exe : null; }
        }

        public AppRow SelectedRow
        {
            get { return SelectedItems.Count > 0 ? (AppRow)SelectedItems[0].Tag : null; }
        }

        static string Text0(AppRow r) { return r.Name + (r.Ignored ? "  (not tracked)" : ""); }
        static string Text1(AppRow r) { return r.MoreRow ? "" : Fmt.Dur(r.Seconds) + (r.Limit > 0 ? " / " + Fmt.Dur(r.Limit) : ""); }
        static string Text2(AppRow r) { return r.MoreRow ? "" : Math.Round(r.Share * 100).ToString(Fmt.Inv) + "%"; }
        public static string Text3(AppRow r)
        {
            if (!r.HasChange || r.IsDetail) return "";
            if (r.IsNew) return "new";
            if (Math.Abs(r.Change) < 60) return "\u2013";
            return (r.Change > 0 ? "\u25B2 " : "\u25BC ") + Fmt.Dur(Math.Abs(r.Change));
        }
        /// <summary>Colour of the change text: green when it's good news (more productive / less distracting time), red when not.</summary>
        public static Color ChangeColor(AppRow r)
        {
            if (!r.HasChange || r.IsNew || Math.Abs(r.Change) < 60) return Theme.Muted;
            int s = Math.Sign(r.Change) * r.Tone;
            return s > 0 ? Theme.Good : s < 0 ? Theme.Bad : Theme.Muted;
        }

        public void SetRows(List<AppRow> rows)
        {
            string selected = SelectedExe;
            int top = 0;
            bool sameOrder = rows.Count == Items.Count;
            for (int i = 0; sameOrder && i < rows.Count; i++)
                sameOrder = ((AppRow)Items[i].Tag).Exe == rows[i].Exe;

            BeginUpdate();
            try
            {
                if (sameOrder)
                {
                    for (int i = 0; i < rows.Count; i++)
                    {
                        ListViewItem it = Items[i];
                        it.Tag = rows[i];
                        it.Text = Text0(rows[i]);
                        it.SubItems[1].Text = Text1(rows[i]);
                        it.SubItems[2].Text = Text2(rows[i]);
                        it.SubItems[3].Text = Text3(rows[i]);
                        it.ToolTipText = rows[i].MsTip;
                    }
                }
                else
                {
                    // the order changed (an app overtook another): rebuild, but keep the scroll position
                    top = TopItem != null ? TopItem.Index : 0;
                    Items.Clear();
                    _hot = -1;
                    var items = new ListViewItem[rows.Count];
                    for (int i = 0; i < rows.Count; i++)
                    {
                        AppRow r = rows[i];
                        var it = new ListViewItem(Text0(r)) { Tag = r };
                        it.SubItems.Add(Text1(r));
                        it.SubItems.Add(Text2(r));
                        it.SubItems.Add(Text3(r));
                        it.ToolTipText = r.MsTip;
                        items[i] = it;
                    }
                    Items.AddRange(items);
                    if (selected != null)
                    {
                        foreach (ListViewItem it in Items)
                            if (((AppRow)it.Tag).Exe == selected) { it.Selected = true; it.Focused = true; break; }
                    }
                }
            }
            finally { EndUpdate(); }
            if (top > 0 && top < Items.Count) { try { TopItem = Items[top]; } catch (Exception) { } }
            _empty.Visible = rows.Count == 0;
            FitColumns();
            CenterEmpty();
            Invalidate();
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            using (var br = new SolidBrush(Theme.Bg)) e.Graphics.FillRectangle(br, e.Bounds);
            using (var pen = new Pen(Theme.Grid)) e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
                        | (e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
            Rectangle r = Rectangle.Inflate(e.Bounds, -Theme.Px(8), 0);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.Small, r, Theme.Muted, flags);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e) { /* drawn per sub item */ }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            Graphics g = e.Graphics;
            var row = (AppRow)e.Item.Tag;
            bool sel = e.Item.Selected;
            Rectangle b = e.Bounds;
            Color back = sel ? Theme.Blend(Theme.Accent, Theme.Bg, 0.22)
                       : e.Item.Index == _hot ? Theme.Hover
                       : row.IsDetail ? DetailBack : Theme.Bg;
            using (var br = new SolidBrush(back)) g.FillRectangle(br, b);
            Color fore = row.Ignored ? Theme.Muted : Theme.Fg;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                        | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;

            if (e.ColumnIndex == 0 && row.IsDetail)
            {
                // a website / document under its app: indented to the app's icon, with a guide line on the left
                int x = b.Left + Theme.Px(8) + Theme.Px(8) + Theme.Px(8);
                using (var pen = new Pen(Theme.Border, Math.Max(1f, Theme.S)))
                    g.DrawLine(pen, x + Theme.Px(8), b.Top, x + Theme.Px(8), b.Bottom);
                x += Theme.Px(18) + Theme.Px(8);
                int right = Math.Min(b.Right, b.Left + Columns[0].Width);
                var tr = new Rectangle(x, b.Top, Math.Max(0, right - x - Theme.Px(6)), b.Height - (row.MoreRow ? 0 : BarSpace));
                TextRenderer.DrawText(g, e.SubItem.Text, Theme.Base, tr, row.MoreRow ? Theme.Accent : fore, flags | TextFormatFlags.Left);
                if (!row.MoreRow)
                {
                    Color pc = ColorFor != null ? ColorFor(row.Parent) : Theme.Other;
                    DrawShareBar(g, x, right - Theme.Px(16), b.Bottom - BarSpace, Theme.Px(3), row.Share, Theme.Blend(pc, back, 0.6));
                }
            }
            else if (e.ColumnIndex == 0)
            {
                int dot = Theme.Px(8), icon = Theme.Px(18), gap = Theme.Px(8);
                int x = b.Left + Theme.Px(8);
                int cy = b.Top + (b.Height - BarSpace) / 2;   // dot, icon, name, hint and chevron share the line above the share bar
                Color c = ColorFor != null ? ColorFor(row.Exe) : Theme.Other;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var br = new SolidBrush(c)) g.FillEllipse(br, x, cy - dot / 2, dot, dot);
                g.SmoothingMode = SmoothingMode.Default;
                x += dot + gap;
                Bitmap bmp = IconFor != null ? IconFor(row.Exe, row.Name) : null;
                if (bmp != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bmp, new Rectangle(x, cy - icon / 2, icon, icon));
                }
                x += icon + gap;
                int right = Math.Min(b.Right, b.Left + Columns[0].Width);   // never paint over the Time column
                int nameRight = right;
                if (row.HasMilestone)
                {
                    int w = MilestoneWidth(g, row);
                    if (right - Theme.Px(16) - w - x >= Theme.Px(90))   // only when the name keeps room
                    {
                        DrawMilestone(g, row, right - Theme.Px(16) - w, cy, back);
                        nameRight = right - Theme.Px(16) - w - Theme.Px(4);
                    }
                }
                var tr = new Rectangle(x, b.Top, Math.Max(0, nameRight - x - Theme.Px(6)), b.Height - BarSpace);
                TextRenderer.DrawText(g, e.SubItem.Text, Theme.Base, tr, fore, flags | TextFormatFlags.Left);
                DrawShareBar(g, x, right - Theme.Px(16), b.Bottom - BarSpace, Theme.Px(4), row.Share, row.Ignored ? Theme.Muted : c);
                right = nameRight;   // the hint and chevron stop before the milestone
                if (row.Expandable)
                {
                    // after the name: "12 sites" and a chevron (› closed, ⌄ open), so it reads as clickable
                    Size ns = TextRenderer.MeasureText(g, e.SubItem.Text, Theme.Base, new Size(int.MaxValue, b.Height), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    int hx = x + Math.Min(ns.Width, tr.Width) + Theme.Px(10);
                    Color hc = e.Item.Index == _hot ? Theme.Accent : Theme.Muted;
                    if (!string.IsNullOrEmpty(row.DetailHint) && hx < right - Theme.Px(60))
                    {
                        Size hs = TextRenderer.MeasureText(g, row.DetailHint, Theme.Small, new Size(int.MaxValue, b.Height), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        TextRenderer.DrawText(g, row.DetailHint, Theme.Small, new Rectangle(hx, tr.Top, hs.Width + Theme.Px(4), tr.Height), hc, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.Left);
                        hx += hs.Width + Theme.Px(6);
                    }
                    if (hx < right - Theme.Px(14)) DrawChevron(g, hx + Theme.Px(5), cy, Theme.Px(4), row.Expanded, hc);
                }
            }
            else
            {
                var tr = new Rectangle(b.Left, b.Top, b.Width - Theme.Px(8), b.Height - (row.MoreRow ? 0 : BarSpace));
                Color c = e.ColumnIndex == 3 ? ChangeColor(row)
                        : e.ColumnIndex == 2 || row.IsDetail ? Theme.Muted : (e.ColumnIndex == 1 && row.Over ? Theme.Warn : fore);
                TextRenderer.DrawText(g, e.SubItem.Text, e.ColumnIndex == 3 ? Theme.Small : Theme.Base, tr, c, flags | TextFormatFlags.Right);
            }
        }

        const TextFormatFlags MsFlags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        static int MsRing { get { return Theme.Px(12); } }

        /// <summary>Width of the milestone marker: a progress ring and "42h / 50h".</summary>
        public static int MilestoneWidth(Graphics g, AppRow r)
        {
            return MsRing + Theme.Px(5) + TextRenderer.MeasureText(g, r.MsText, Theme.Small, Size.Empty, MsFlags).Width;
        }

        /// <summary>The ring fills toward the next milestone in the colour of the last one reached (grey before the
        /// first, then bronze 10h, silver 20h, gold 50h, platinum 100h, diamond 200h); the text turns accent when the next one is close.</summary>
        static void DrawMilestone(Graphics g, AppRow r, int x, int cy, Color back)
        {
            int d = MsRing;
            float pw = Math.Max(1.5f, 2f * Theme.S);
            var rc = new RectangleF(x + pw / 2, cy - d / 2f + pw / 2, d - pw, d - pw);
            int tier = Service.MilestoneTier(r.Lifetime / 3600);
            Color fill = tier > 0 ? GamePaint.TierColor(tier) : Theme.Accent;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var track = new Pen(Theme.Blend(Theme.Fg, back, Theme.Dark ? 0.16 : 0.12), pw)) g.DrawEllipse(track, rc);
            float sweep = (float)(r.MsFraction * 360);
            if (r.MsNext == 0)
                using (var br = new SolidBrush(fill)) g.FillEllipse(br, rc);
            else if (sweep >= 1)
                using (var pen = new Pen(fill, pw)) g.DrawArc(pen, rc, -90, sweep);
            g.SmoothingMode = SmoothingMode.Default;
            bool close = r.MsNext > 0 && r.MsFraction >= 0.9;
            int th = TextRenderer.MeasureText(g, r.MsText, Theme.Small, Size.Empty, MsFlags).Height;
            TextRenderer.DrawText(g, r.MsText, Theme.Small, new Point(x + d + Theme.Px(5), cy - th / 2), close ? Theme.Accent : Theme.Muted, MsFlags);
        }

        /// <summary>Space under the name for the share bar (the bar sits at the top of it).</summary>
        static int BarSpace { get { return Theme.Px(12); } }

        /// <summary>A rounded track from x0 to x1 with the share filled in the app's colour.</summary>
        static void DrawShareBar(Graphics g, int x0, int x1, int y, int h, double share, Color c)
        {
            int w = x1 - x0;
            if (w < Theme.Px(20)) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath tp = HeroPanel.Rounded(new RectangleF(x0, y, w, h), h / 2f))
            using (var br = new SolidBrush(Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.08 : 0.06))) g.FillPath(br, tp);
            float fw = (float)(Math.Max(0, Math.Min(1, share)) * w);
            if (fw >= 1)
                using (GraphicsPath fp = HeroPanel.Rounded(new RectangleF(x0, y, Math.Max(fw, h), h), h / 2f))
                using (var br = new SolidBrush(c)) g.FillPath(br, fp);
            g.SmoothingMode = SmoothingMode.Default;
        }

        /// <summary>Background of website / document rows: a faint tint that groups them under their app.</summary>
        public static Color DetailBack { get { return Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.05 : 0.03); } }

        /// <summary>A small chevron centred on (cx, cy): pointing right when closed, down when open.</summary>
        static void DrawChevron(Graphics g, int cx, int cy, int r, bool open, Color c)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(c, Math.Max(1.5f, 1.6f * Theme.S)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (open) g.DrawLines(pen, new[] { new Point(cx - r, cy - r / 2), new Point(cx, cy + r / 2), new Point(cx + r, cy - r / 2) });
                else g.DrawLines(pen, new[] { new Point(cx - r / 2, cy - r), new Point(cx + r / 2, cy), new Point(cx - r / 2, cy + r) });
            }
            g.SmoothingMode = SmoothingMode.Default;
        }
    }

    /// <summary>A small on/off switch.</summary>
    public sealed class Toggle : Control
    {
        bool _checked;
        public event EventHandler CheckedChanged;

        public Toggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Size = new Size(Theme.Px(42), Theme.Px(22));
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                EventHandler h = CheckedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        /// <summary>Set without raising CheckedChanged.</summary>
        public void SetSilently(bool v) { _checked = v; Invalidate(); }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Checked = !Checked; Focus(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space) { Checked = !Checked; e.Handled = true; }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int h = Math.Min(Height - 2, Theme.Px(20)), w = Math.Min(Width - 2, Theme.Px(40));
            var r = new Rectangle(1, (Height - h) / 2, w, h);
            using (GraphicsPath path = Pill(r))
            {
                if (_checked) { using (var br = new SolidBrush(Theme.Accent)) g.FillPath(br, path); }
                else using (var pen = new Pen(Theme.Muted, 1.5f)) g.DrawPath(pen, path);
            }
            int k = h - Theme.Px(8);
            int kx = _checked ? r.Right - k - Theme.Px(4) : r.Left + Theme.Px(4);
            using (var br = new SolidBrush(_checked ? Theme.AccentText : Theme.Muted))
                g.FillEllipse(br, kx, r.Top + (h - k) / 2, k, k);
            if (Focused)
            {
                using (var pen = new Pen(Theme.Border) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        static GraphicsPath Pill(Rectangle r)
        {
            var p = new GraphicsPath();
            int d = r.Height;
            p.AddArc(r.Left, r.Top, d, d, 90, 180);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 180);
            p.CloseFigure();
            return p;
        }
    }

    /// <summary>Factory for consistently themed standard controls.</summary>
    public static class UI
    {
        public static Button MakeButton(string text, EventHandler onClick, bool selected)
        {
            var b = new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                Font = Theme.Base,
                Padding = new Padding(Theme.Px(8), Theme.Px(2), Theme.Px(8), Theme.Px(2)),
                Margin = new Padding(0, 0, Theme.Px(6), 0),
                Cursor = Cursors.Hand
            };
            if (onClick != null) b.Click += onClick;
            Style(b, selected);
            return b;
        }

        public static void Style(Button b, bool selected)
        {
            b.BackColor = selected ? Theme.Accent : Theme.Button;
            b.ForeColor = selected ? Theme.AccentText : Theme.Fg;
            b.FlatAppearance.BorderColor = selected ? Theme.Accent : Theme.Border;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.MouseOverBackColor = selected ? Theme.Accent : Theme.ButtonHover;
            b.FlatAppearance.MouseDownBackColor = selected ? Theme.Accent : Theme.Border;
        }

        public static Label MakeLabel(string text, Font font, Color color)
        {
            return new Label
            {
                Text = text, Font = font, ForeColor = color, BackColor = Color.Transparent,
                AutoSize = true, Margin = new Padding(0), UseMnemonic = false
            };
        }

        public static TextBox MakeTextBox(int widthPx)
        {
            return new TextBox
            {
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Theme.Input,
                ForeColor = Theme.Fg,
                Font = Theme.Base,
                Width = widthPx
            };
        }

        public static Panel MakeLine()
        {
            return new Panel { Height = 1, Dock = DockStyle.Top, BackColor = Theme.Grid, Margin = new Padding(0, Theme.Px(8), 0, Theme.Px(8)) };
        }
    }

    /// <summary>A ListView-based table for the dialogs (days and titles), themed to match.</summary>
    public sealed class SimpleList : ListView
    {
        /// <summary>Columns after the first get fixed widths (px at 96 DPI); the first fills the rest. The last is right-aligned.</summary>
        public SimpleList(string col1, string col2) : this(new[] { col1, col2 }, new[] { 100 }) { }

        public SimpleList(string[] cols, int[] widths)
        {
            View = View.Details;
            FullRowSelect = true;
            HideSelection = false;
            MultiSelect = false;
            HeaderStyle = ColumnHeaderStyle.Nonclickable;
            OwnerDraw = true;
            BorderStyle = BorderStyle.None;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            DoubleBuffered = true;
            Font = Theme.Base;
            Columns.Add(cols[0], 200);
            for (int i = 1; i < cols.Length; i++)
                Columns.Add(cols[i], Theme.Px(i - 1 < widths.Length ? widths[i - 1] : 100), i == cols.Length - 1 ? HorizontalAlignment.Right : HorizontalAlignment.Left);
            SmallImageList = new ImageList { ImageSize = new Size(1, Theme.Px(26)) };
            SizeChanged += delegate { Fit(); };
        }

        HeaderFiller _filler;

        /// <summary>The header's empty end that HeaderFiller paints (for tests).</summary>
        public Rectangle HeaderStrip { get { return _filler != null ? _filler.EmptyStrip : Rectangle.Empty; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkControl(this);
            _filler = HeaderFiller.Attach(this);
            Fit();
        }

        void Fit()
        {
            if (Columns.Count < 2) return;
            int others = 0;
            for (int i = 1; i < Columns.Count; i++) others += Columns[i].Width;
            int w = ClientSize.Width - others - SystemInformation.VerticalScrollBarWidth;
            if (w > 60 && Columns[0].Width != w) Columns[0].Width = w;
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            using (var br = new SolidBrush(Theme.Bg)) e.Graphics.FillRectangle(br, e.Bounds);
            using (var pen = new Pen(Theme.Grid)) e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
                        | (e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.Small, Rectangle.Inflate(e.Bounds, -Theme.Px(8), 0), Theme.Muted, flags);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e) { }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            Rectangle b = e.Bounds;
            Color back = e.Item.Selected ? Theme.Blend(Theme.Accent, Theme.Bg, 0.22) : Theme.Bg;
            using (var br = new SolidBrush(back)) e.Graphics.FillRectangle(br, b);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                        | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding
                        | (e.ColumnIndex == Columns.Count - 1 && e.ColumnIndex > 0 ? TextFormatFlags.Right : TextFormatFlags.Left);
            var tr = new Rectangle(b.Left + Theme.Px(8), b.Top, b.Width - Theme.Px(16), b.Height);
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, Theme.Base, tr, Theme.Fg, flags);
        }

        public void SetRows(List<string[]> rows, List<string> keys)
        {
            BeginUpdate();
            try
            {
                Items.Clear();
                for (int i = 0; i < rows.Count; i++)
                {
                    var it = new ListViewItem(rows[i][0]) { Tag = keys != null ? keys[i] : null };
                    for (int c = 1; c < Columns.Count; c++) it.SubItems.Add(c < rows[i].Length ? rows[i][c] : "");
                    Items.Add(it);
                }
            }
            finally { EndUpdate(); }
        }
    }
}
