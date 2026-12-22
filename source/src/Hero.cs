using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>One slice of the hero's day-split bar (a category, usually).</summary>
    public sealed class SplitPart
    {
        public string Name;
        public double Seconds;
        public Color Color;
    }

    /// <summary>
    /// The summary at the top of the main window: the period's total in large type, a "vs before" chip
    /// (green / red / grey by what changed, see Categories.Tone), a few facts on the right, and a bar
    /// that splits the time by category with a small legend under it. Drawn by hand.
    /// </summary>
    public sealed class HeroPanel : Control
    {
        public string Caption = "Today", Total = "0m";
        public string Chip;            // e.g. "▼ 42m less than yesterday at this time"; null = none
        public int ChipTone;           // +1 good (green), -1 bad (red), 0 neutral (grey)
        public List<KeyValuePair<string, string>> Facts = new List<KeyValuePair<string, string>>();
        public List<SplitPart> Parts = new List<SplitPart>();
        /// <summary>What a click on each fact does, in the order of <see cref="Facts"/> (null or missing: not clickable).</summary>
        public List<Action> FactClicks = new List<Action>();
        /// <summary>The line shown for each clickable fact under the mouse, in the order of <see cref="Facts"/>.</summary>
        public List<string> FactTips = new List<string>();
        /// <summary>The mouse moved onto a clickable fact (its tip) or off it (null).</summary>
        public event Action<string> FactHover;

        /// <summary>Index into Parts under the mouse, or -1.</summary>
        public event Action<int> HoverChanged;
        /// <summary>A part of the split bar was clicked (index into Parts).</summary>
        public event Action<int> PartClicked;
        /// <summary>The part the app list is narrowed to (others drawn faded), or -1.</summary>
        public int Selected = -1;
        int _hover = -1, _hoverFact = -1;
        readonly List<RectangleF> _partRects = new List<RectangleF>();
        readonly List<Rectangle> _factRects = new List<Rectangle>();

        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        public HeroPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        /// <summary>The height this control needs at the current theme scale.</summary>
        public static int PreferredHeightNow()
        {
            int cap = TextRenderer.MeasureText("Ag", Theme.Base, Size.Empty, Flags).Height;
            int big = TextRenderer.MeasureText("0h", Theme.Hero, Size.Empty, Flags).Height;
            int small = TextRenderer.MeasureText("Ag", Theme.Small, Size.Empty, Flags).Height;
            int left = cap + big + ChipGap() + ChipH();
            int tiles = 2 * TileH() + TileGap();
            return 2 * PadY() + Math.Max(left, tiles) + BarGap() + BarH() + Theme.Px(8) + small + Theme.Px(2);
        }

        static int PadX() { return Theme.Px(24); }
        static int PadY() { return Theme.Px(16); }
        static int ChipGap() { return Theme.Px(6); }
        static int ChipH() { return TextRenderer.MeasureText("Ag", Theme.SmallBold, Size.Empty, Flags).Height + Theme.Px(10); }
        static int TileH() { return TextRenderer.MeasureText("Ag", Theme.Small, Size.Empty, Flags).Height + TextRenderer.MeasureText("Ag", Theme.Head, Size.Empty, Flags).Height + Theme.Px(12); }
        static int TileGap() { return Theme.Px(6); }

        static int BarH() { return Theme.Px(12); }
        static int BarGap() { return Theme.Px(14); }

        /// <summary>The chip's text without the ▲ or ▼ it starts with (an arrow icon is drawn instead), and which way.</summary>
        static string ChipText(string chip, out int dir)
        {
            dir = 0;
            if (chip.StartsWith("\u25B2 ", StringComparison.Ordinal)) { dir = 1; return chip.Substring(2); }
            if (chip.StartsWith("\u25BC ", StringComparison.Ordinal)) { dir = -1; return chip.Substring(2); }
            return chip;
        }

        const string ThisTime = " at this time";   // the end of today's chip

        public void Changed()
        {
            _hover = -1;
            if (FactClick(_hoverFact) == null) SetFactHover(-1);   // the facts are redone every refresh: the one under the mouse stays lit
            Invalidate();
        }

        Action FactClick(int i) { return i >= 0 && i < FactClicks.Count ? FactClicks[i] : null; }

        public static Color ToneColor(int tone) { return tone > 0 ? Theme.Good : tone < 0 ? Theme.Bad : Theme.Muted; }

        /// <summary>The chip's fill and text colours for a tone: Material's green or red container, grey for neither.</summary>
        public static void ChipColors(int tone, out Color back, out Color ink)
        {
            if (tone > 0) { back = Theme.GoodSoft; ink = Theme.GoodSoftText; }
            else if (tone < 0) { back = Theme.Blend(Theme.Bad, Theme.Bg, Theme.Dark ? 0.24 : 0.14); ink = Theme.Dark ? Theme.Bad : Theme.Blend(Theme.Bad, Color.Black, 0.80); }
            else { back = Theme.Surface2; ink = Theme.Fg; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Theme.BackOf(this) : Theme.Window);
            CardTable.PaintCard(g, new RectangleF(0, 0, ClientSize.Width, ClientSize.Height));
            if (ClientSize.Width < 80 + 2 * PadX()) return;
            int L = PadX(), T = PadY(), W = ClientSize.Width - PadX();   // the card's inside: left, top and right edge
            Color quiet = Theme.Muted;

            // left: caption over the big total, the chip under it
            Size cap = TextRenderer.MeasureText(g, Caption, Theme.Base, Size.Empty, Flags);
            TextRenderer.DrawText(g, Caption, Theme.Base, new Point(L, T), quiet, Flags);
            Size big = TextRenderer.MeasureText(g, Total, Theme.Hero, Size.Empty, Flags);
            int ty = T + cap.Height;
            TextRenderer.DrawText(g, Total, Theme.Hero, new Point(L - Theme.Px(3), ty), Theme.Fg, Flags);
            int leftBottom = ty + big.Height;

            // right: the facts as tiles, two to a row (Material's tonal cards); a clickable one lights up under the mouse
            _factRects.Clear();
            int tileH = TileH(), gap = TileGap(), gridW = 0;
            if (Facts.Count > 0)
            {
                int cols = 2, rows = (Facts.Count + 1) / 2;
                gridW = Math.Min(Theme.Px(460), Math.Max(Theme.Px(240), (W - L) / 2));
                int tileW = (gridW - gap) / cols, gx = W - gridW;
                for (int i = 0; i < Facts.Count; i++)
                {
                    var f = Facts[i];
                    var r = new Rectangle(gx + (i % cols) * (tileW + gap), T + (i / cols) * (tileH + gap), tileW, tileH);
                    bool hot = i == _hoverFact;
                    UI.FillRound(g, r.X, r.Y, r.Width, r.Height, 14, hot ? Theme.Blend(Theme.Fg, Theme.Surface1, 0.08) : Theme.Surface1);
                    int ix = r.X + Theme.Px(14), iw = r.Width - Theme.Px(24);
                    int kh = TextRenderer.MeasureText(g, "Ag", Theme.Small, Size.Empty, Flags).Height;
                    TextRenderer.DrawText(g, f.Key, Theme.Small, new Rectangle(ix, r.Y + Theme.Px(6), iw, kh), quiet, Flags | TextFormatFlags.EndEllipsis);
                    // a long one ("10:10 AM – 11:39 PM") in a narrow window gets smaller letters before it loses its end
                    Font vf = UI.FitFont(g, f.Value, iw, Theme.Head, Theme.BaseBold, Theme.SmallBold);
                    int vh = TextRenderer.MeasureText(g, "Ag", Theme.Head, Size.Empty, Flags).Height - TextRenderer.MeasureText(g, "Ag", vf, Size.Empty, Flags).Height;
                    TextRenderer.DrawText(g, f.Value, vf, new Rectangle(ix, r.Y + Theme.Px(6) + kh + vh / 2, iw, r.Height - kh - Theme.Px(6)),
                                          hot ? Theme.Accent : Theme.Fg, Flags | TextFormatFlags.EndEllipsis);
                    _factRects.Add(r);
                }
                gridW += Theme.Px(20);
                leftBottom = Math.Max(leftBottom, T);
            }
            int rightBottom = Facts.Count > 0 ? T + ((Facts.Count + 1) / 2) * (tileH + gap) - gap : T;

            if (!string.IsNullOrEmpty(Chip))
            {
                int dir;
                string text = ChipText(Chip, out dir);
                int ph = ChipH(), icon = dir != 0 ? Theme.Px(16) + Theme.Px(4) : 0, sides = icon + Theme.Px(dir != 0 ? 18 : 24);
                int px = L, py = leftBottom + ChipGap(), room = W - gridW - px;
                Size cs = TextRenderer.MeasureText(g, text, Theme.SmallBold, Size.Empty, Flags);
                if (cs.Width + sides > room && text.EndsWith(ThisTime, StringComparison.Ordinal))   // "5h 16m more than yesterday" says it too
                {
                    text = text.Substring(0, text.Length - ThisTime.Length);
                    cs = TextRenderer.MeasureText(g, text, Theme.SmallBold, Size.Empty, Flags);
                }
                int pw = cs.Width + sides;
                // too long for the room beside the tiles: the end gives way (the whole sentence is in the tray's glance too)
                int full = cs.Width;
                if (pw > room) { cs.Width = Math.Max(0, cs.Width - (pw - room)); pw = room; }
                if (cs.Width >= Math.Min(full, Theme.Px(60)) && cs.Width > 0)   // cut too short to read: no chip
                {
                    Color back, ink;
                    ChipColors(ChipTone, out back, out ink);
                    UI.FillRound(g, px, py, pw, ph, 8, back);
                    int x = px + Theme.Px(dir != 0 ? 8 : 12);
                    if (dir != 0) { Icons.DrawCentred(g, dir > 0 ? "arrow_upward" : "arrow_downward", x + Theme.Px(8), py + ph / 2f, Theme.Px(16), ink); x += icon; }
                    TextRenderer.DrawText(g, text, Theme.SmallBold, new Rectangle(x, py + (ph - cs.Height) / 2, cs.Width + Theme.Px(2), cs.Height), ink, Flags | TextFormatFlags.EndEllipsis);
                }
            }
            leftBottom += ChipGap() + ChipH();

            // the split bar: one fully rounded block per part, with small gaps
            int by = Math.Max(leftBottom, rightBottom) + BarGap(), bh = BarH();
            var track = new RectangleF(L, by, W - L, bh);
            double total = 0;
            foreach (SplitPart p in Parts) total += p.Seconds;
            _partRects.Clear();
            if (total <= 0) UI.FillRound(g, track.X, track.Y, track.Width, track.Height, 6, Theme.Surface2);
            else
            {
                float x = L, pgap = Math.Max(2f, 4 * Theme.S);
                for (int i = 0; i < Parts.Count; i++)
                {
                    float w = (float)(Parts[i].Seconds / total * track.Width);
                    _partRects.Add(new RectangleF(x, by, w, bh));
                    Color c = Parts[i].Color;
                    int focus = _hover >= 0 ? _hover : Selected;
                    if (focus >= 0 && focus != i) c = Theme.Blend(c, Theme.Bg, 0.40);
                    float bw = w - (i < Parts.Count - 1 ? pgap : 0);
                    if (bw > 0.5f) UI.FillRound(g, x, by, bw, bh, Math.Min(6f, bw / 2f / Theme.S), c);
                    x += w;
                }
            }

            // legend: "● Work 2h 21m", as many as fit
            int ly = by + bh + Theme.Px(8), lx = L, dot = Theme.Px(10);
            if (total <= 0)
            {
                TextRenderer.DrawText(g, "No usage recorded for this period yet", Theme.Small, new Point(L, ly), quiet, Flags);
                return;
            }
            for (int i = 0; i < Parts.Count; i++)
            {
                string name = Parts[i].Name, dur = Fmt.Dur(Parts[i].Seconds);
                Size ns = TextRenderer.MeasureText(g, name, Theme.Small, Size.Empty, Flags), ds = TextRenderer.MeasureText(g, dur, Theme.Small, Size.Empty, Flags);
                int need = dot + Theme.Px(8) + ns.Width + Theme.Px(6) + ds.Width;
                bool time = lx + need <= W;   // no room for its time: the name alone says what the colour is
                if (!time) need -= Theme.Px(6) + ds.Width;
                if (lx + need > W) break;
                bool lit = _hover < 0 && Selected < 0 || i == _hover || i == Selected;
                UI.FillRound(g, lx, ly + (ns.Height - dot) / 2f, dot, dot, 5, Parts[i].Color);
                TextRenderer.DrawText(g, name, Theme.Small, new Point(lx + dot + Theme.Px(8), ly), lit ? Theme.Fg : quiet, Flags);
                if (time) TextRenderer.DrawText(g, dur, Theme.Small, new Point(lx + dot + Theme.Px(8) + ns.Width + Theme.Px(6), ly), quiet, Flags);
                lx += need + Theme.Px(20);
            }
        }

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        void SetHover(int i)
        {
            if (i == _hover) return;
            _hover = i;
            Cursor = _hover >= 0 || _hoverFact >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
            Action<int> h = HoverChanged;
            if (h != null) h(i);
        }

        void SetFactHover(int i)
        {
            if (i == _hoverFact) return;
            _hoverFact = i;
            Cursor = _hover >= 0 || _hoverFact >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
            Action<string> h = FactHover;
            if (h != null) h(i >= 0 && i < FactTips.Count ? FactTips[i] : null);
        }

        /// <summary>The clickable fact at this point, or -1.</summary>
        public int FactAt(Point p)
        {
            for (int i = 0; i < _factRects.Count; i++)
                if (_factRects[i].Contains(p) && FactClick(i) != null) return i;
            return -1;
        }

        /// <summary>Do what a click on this fact does (false when it isn't clickable).</summary>
        public bool ClickFact(int i)
        {
            Action a = FactClick(i);
            if (a == null) return false;
            a();
            return true;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            if (_hover >= 0)
            {
                Action<int> c = PartClicked;
                if (c != null) c(_hover);
                return;
            }
            int f = FactAt(e.Location);
            if (f >= 0) ClickFact(f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int found = -1;
            for (int i = 0; i < _partRects.Count; i++)
            {
                RectangleF r = _partRects[i];
                if (e.X >= r.Left && e.X < r.Right && e.Y >= r.Top - Theme.Px(6) && e.Y <= r.Bottom + Theme.Px(6)) { found = i; break; }
            }
            SetHover(found);
            SetFactHover(found >= 0 ? -1 : FactAt(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHover(-1);
            SetFactHover(-1);
        }
    }

    /// <summary>Material 3's segmented button (Today / 7 days / ..., Apps / Categories): an outlined pill split by thin
    /// lines, the chosen segment filled in the secondary container colour with a tick before its label. Drawn by hand.</summary>
    public sealed class Segmented : Control
    {
        readonly string[] _items;
        int _selected, _hot = -1;
        readonly List<Rectangle> _rects = new List<Rectangle>();

        /// <summary>Raised when the user picks a segment (not when Selected is set in code).</summary>
        public event Action<int> Picked;

        public Segmented(params string[] items)
        {
            _items = items;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Font = Theme.Base;
            Cursor = Cursors.Hand;
            Layout2();
        }

        public int Selected
        {
            get { return _selected; }
            set { if (value != _selected) { _selected = value; Invalidate(); } }
        }

        public int Count { get { return _items.Length; } }

        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        static int Tick { get { return Theme.Px(16); } }
        static int TickGap { get { return Theme.Px(6); } }

        void Layout2()
        {
            _rects.Clear();
            int x = 0;
            int th = TextRenderer.MeasureText("Ag", Theme.BaseBold, Size.Empty, Flags).Height;
            int h = th + Theme.Px(12);
            // room for the tick in every segment, so picking one doesn't move the others
            foreach (string s in _items)
            {
                int w = TextRenderer.MeasureText(s, Theme.BaseBold, Size.Empty, Flags).Width + Tick + TickGap + Theme.Px(24);
                _rects.Add(new Rectangle(x, 0, w, h));
                x += w;
            }
            Size = new Size(x + 1, h + 1);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color behind = Parent != null ? Theme.BackOf(this) : Theme.Bg;
            g.Clear(behind);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            var outer = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
            using (GraphicsPath pill = HeroPanel.Rounded(outer, outer.Height / 2f))
            {
                Region clip = g.Clip;
                g.SetClip(pill, CombineMode.Intersect);
                for (int i = 0; i < _rects.Count; i++)
                {
                    Rectangle r = _rects[i];
                    Color fill = i == _selected ? Theme.AccentSoft : behind;
                    if (i == _hot) fill = Theme.Blend(i == _selected ? Theme.AccentSoftText : Theme.Fg, fill, 0.08);
                    if (fill != behind) using (var br = new SolidBrush(fill)) g.FillRectangle(br, r.X, r.Y, r.Width + 1, r.Height + 1);
                }
                g.Clip = clip;
                using (var pen = new Pen(Theme.Outline))
                {
                    g.DrawPath(pen, pill);
                    g.SmoothingMode = SmoothingMode.None;
                    for (int i = 1; i < _rects.Count; i++) g.DrawLine(pen, _rects[i].X, 1, _rects[i].X, Height - 2);
                }
            }
            g.SmoothingMode = SmoothingMode.Default;
            g.PixelOffsetMode = PixelOffsetMode.Default;
            for (int i = 0; i < _rects.Count; i++)
            {
                Rectangle r = _rects[i];
                bool sel = i == _selected;
                Color ink = sel ? Theme.AccentSoftText : Theme.Fg;
                int tw = TextRenderer.MeasureText(g, _items[i], Theme.BaseBold, Size.Empty, Flags).Width;
                // the label centred, and the tick before it pushing it over by half its width
                int x = r.X + (r.Width - tw) / 2 + (sel ? (Tick + TickGap) / 2 : 0);
                if (sel) Icons.DrawCentred(g, "check", x - TickGap - Tick / 2f, r.Y + r.Height / 2f, Tick, ink);
                TextRenderer.DrawText(g, _items[i], Theme.BaseBold, new Rectangle(x, r.Y, tw + Theme.Px(2), r.Height), ink, Flags | TextFormatFlags.VerticalCenter);
            }
            if (Focused && ShowFocusCues && _selected >= 0 && _selected < _rects.Count)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(_rects[_selected], -Theme.Px(4), -Theme.Px(4)));
        }

        int At(Point p) { for (int i = 0; i < _rects.Count; i++) if (_rects[i].Contains(p)) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = At(e.Location);
            if (h != _hot) { _hot = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hot = -1; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = At(e.Location);
            if (e.Button == MouseButtons.Left && i >= 0) Pick(i);
        }

        /// <summary>Select a segment as if the user clicked it (raises Picked).</summary>
        public void Pick(int i)
        {
            if (i < 0 || i >= _items.Length) return;
            Selected = i;
            Action<int> h = Picked;
            if (h != null) h(i);
        }

        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left && _selected > 0) Pick(_selected - 1);
            else if (e.KeyCode == Keys.Right && _selected < _items.Length - 1) Pick(_selected + 1);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }
}
