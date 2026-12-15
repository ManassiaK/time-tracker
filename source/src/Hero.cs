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
            int facts = 4 * (cap + Theme.Px(3));
            return 2 * PadY() + Math.Max(cap + big, facts) + BarGap() + BarH() + Theme.Px(8) + small + Theme.Px(2);
        }

        static int PadX() { return Theme.Px(18); }
        static int PadY() { return Theme.Px(14); }

        /// <summary>The card behind the summary: the colour of what most of the time went to, running into the second
        /// one's, so the window looks different on a work day and on a gaming day. The accent colour with no time yet.</summary>
        static void PaintCard(Graphics g, Rectangle box, List<SplitPart> parts)
        {
            SplitPart first = null, second = null;
            foreach (SplitPart p in parts)
            {
                if (p.Seconds <= 0) continue;
                if (first == null || p.Seconds > first.Seconds) { second = first; first = p; }
                else if (second == null || p.Seconds > second.Seconds) second = p;
            }
            Color a = first != null ? first.Color : Theme.Accent, b = second != null ? second.Color : a;
            Color c1 = Theme.Blend(a, Theme.Bg, Theme.Dark ? 0.36 : 0.24), c2 = Theme.Blend(b, Theme.Bg, Theme.Dark ? 0.20 : 0.13);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var lg = new LinearGradientBrush(box, c1, c2, LinearGradientMode.ForwardDiagonal))
            using (GraphicsPath p = Rounded(new RectangleF(box.X + 0.5f, box.Y + 0.5f, box.Width - 1, box.Height - 1), Theme.Px(14)))
            {
                // in between, the two meet in the window's own colour a little, so blue into orange doesn't turn muddy
                lg.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { c1, Theme.Blend(Theme.Blend(c1, c2, 0.5), Theme.Bg, 0.72), c2 },
                    Positions = new[] { 0f, 0.6f, 1f }
                };
                g.FillPath(lg, p);
                using (var pen = new Pen(Theme.Blend(a, Theme.Bg, Theme.Dark ? 0.45 : 0.35), Math.Max(1f, Theme.S))) g.DrawPath(pen, p);
            }
            g.SmoothingMode = SmoothingMode.Default;
        }

        static int BarH() { return Theme.Px(12); }
        static int BarGap() { return Theme.Px(12); }

        public void Changed()
        {
            _hover = -1;
            if (FactClick(_hoverFact) == null) SetFactHover(-1);   // the facts are redone every refresh: the one under the mouse stays lit
            Invalidate();
        }

        Action FactClick(int i) { return i >= 0 && i < FactClicks.Count ? FactClicks[i] : null; }

        public static Color ToneColor(int tone) { return tone > 0 ? Theme.Good : tone < 0 ? Theme.Bad : Theme.Muted; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            if (ClientSize.Width < 80 + 2 * PadX()) return;
            PaintCard(g, ClientRectangle, Parts);
            int L = PadX(), T = PadY(), W = ClientSize.Width - PadX();   // the card's inside: left, top and right edge
            Color quiet = Theme.Blend(Theme.Fg, Theme.Bg, 0.68);         // the muted grey is too faint on the tint

            // left: caption over the big total, chip beside it
            Size cap = TextRenderer.MeasureText(g, Caption, Theme.Base, Size.Empty, Flags);
            TextRenderer.DrawText(g, Caption, Theme.Base, new Point(L, T), quiet, Flags);
            Size big = TextRenderer.MeasureText(g, Total, Theme.Hero, Size.Empty, Flags);
            int ty = T + cap.Height - Theme.Px(2);
            TextRenderer.DrawText(g, Total, Theme.Hero, new Point(L - Theme.Px(2), ty), Theme.Fg, Flags);
            int leftBottom = ty + big.Height;

            // right: facts as two aligned columns
            int factsW = 0, keyW = 0, valW = 0, rowH = cap.Height + Theme.Px(3);
            _factRects.Clear();
            foreach (var f in Facts)
            {
                keyW = Math.Max(keyW, TextRenderer.MeasureText(g, f.Key, Theme.Base, Size.Empty, Flags).Width);
                valW = Math.Max(valW, TextRenderer.MeasureText(g, f.Value, Theme.BaseBold, Size.Empty, Flags).Width);
            }
            if (Facts.Count > 0)
            {
                factsW = keyW + Theme.Px(16) + valW;
                int fx = W - factsW, fy = T + Theme.Px(2);
                for (int i = 0; i < Facts.Count; i++)
                {
                    var f = Facts[i];
                    // a clickable value turns the accent colour under the mouse, like a link
                    TextRenderer.DrawText(g, f.Key, Theme.Base, new Point(fx, fy), quiet, Flags);
                    TextRenderer.DrawText(g, f.Value, Theme.BaseBold, new Point(fx + keyW + Theme.Px(16), fy), i == _hoverFact ? Theme.Accent : Theme.Fg, Flags);
                    _factRects.Add(new Rectangle(fx, fy, factsW, rowH));
                    fy += rowH;
                }
            }
            int rightBottom = T + Facts.Count * rowH;

            if (!string.IsNullOrEmpty(Chip))
            {
                Size cs = TextRenderer.MeasureText(g, Chip, Theme.Small, Size.Empty, Flags);
                int ph = cs.Height + Theme.Px(8), pw = cs.Width + Theme.Px(20);
                int px = L + big.Width + Theme.Px(14), py = ty + (big.Height - ph) / 2 + Theme.Px(2);
                int limit = W - factsW - Theme.Px(16);
                if (px + pw <= limit)
                {
                    Color tc = ToneColor(ChipTone);
                    Color bg = ChipTone == 0 ? Theme.Hover : Theme.Blend(tc, Theme.Bg, Theme.Dark ? 0.22 : 0.12);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (GraphicsPath p = Rounded(new RectangleF(px, py, pw, ph), ph / 2f))
                    using (var br = new SolidBrush(bg)) g.FillPath(br, p);
                    g.SmoothingMode = SmoothingMode.Default;
                    TextRenderer.DrawText(g, Chip, Theme.Small, new Point(px + Theme.Px(10), py + (ph - cs.Height) / 2), ChipTone == 0 ? Theme.Fg : tc, Flags);
                }
            }

            // the split bar: one rounded block per part, with thin gaps
            int by = Math.Max(leftBottom, rightBottom) + BarGap(), bh = BarH();
            var track = new RectangleF(L, by, W - L - 1, bh);
            double total = 0;
            foreach (SplitPart p in Parts) total += p.Seconds;
            _partRects.Clear();
            if (total <= 0) UI.FillRound(g, track.X, track.Y, track.Width, track.Height, 4, Theme.Blend(Theme.Fg, Theme.Bg, 0.12));
            else
            {
                float x = L, gap = Math.Max(1f, 2 * Theme.S);
                for (int i = 0; i < Parts.Count; i++)
                {
                    float w = (float)(Parts[i].Seconds / total * track.Width);
                    _partRects.Add(new RectangleF(x, by, w, bh));
                    Color c = Parts[i].Color;
                    int focus = _hover >= 0 ? _hover : Selected;
                    if (focus >= 0 && focus != i) c = Theme.Blend(c, Theme.Bg, 0.45);
                    UI.FillRound(g, x, by, w - (i < Parts.Count - 1 ? gap : 0), bh, 4, c);
                    x += w;
                }
            }

            // legend: "● Work 2h 21m", as many as fit
            int ly = by + bh + Theme.Px(8), lx = L, dot = Theme.Px(8);
            if (total <= 0)
            {
                TextRenderer.DrawText(g, "No usage recorded for this period yet", Theme.Small, new Point(L, ly), quiet, Flags);
                return;
            }
            for (int i = 0; i < Parts.Count; i++)
            {
                string t = Parts[i].Name + "  " + Fmt.Dur(Parts[i].Seconds);
                Size ts = TextRenderer.MeasureText(g, t, Theme.Small, Size.Empty, Flags);
                int need = dot + Theme.Px(6) + ts.Width;
                if (lx + need > W) break;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var br = new SolidBrush(Parts[i].Color)) g.FillEllipse(br, lx, ly + (ts.Height - dot) / 2, dot, dot);
                g.SmoothingMode = SmoothingMode.Default;
                TextRenderer.DrawText(g, t, Theme.Small, new Point(lx + dot + Theme.Px(6), ly), i == _hover || i == Selected ? Theme.Fg : quiet, Flags);
                lx += need + Theme.Px(18);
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

    /// <summary>A pill-shaped segmented switch (Today / 7 days / ..., Apps / Categories). Drawn by hand.</summary>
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

        void Layout2()
        {
            _rects.Clear();
            int pad = Theme.Px(3), x = pad;
            int th = TextRenderer.MeasureText("Ag", Theme.Base, Size.Empty, Flags).Height;
            int h = th + Theme.Px(12);
            foreach (string s in _items)
            {
                int w = TextRenderer.MeasureText(s, Theme.Base, Size.Empty, Flags).Width + Theme.Px(28);
                _rects.Add(new Rectangle(x, pad, w, h));
                x += w;
            }
            Size = new Size(x + pad, h + 2 * pad);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color trackC = Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.09 : 0.06);
            using (GraphicsPath p = HeroPanel.Rounded(new RectangleF(0, 0, Width - 1, Height - 1), Theme.Px(9)))
            using (var br = new SolidBrush(trackC)) g.FillPath(br, p);
            for (int i = 0; i < _rects.Count; i++)
            {
                Rectangle r = _rects[i];
                if (i == _selected)
                {
                    Color pill = Theme.Blend(Theme.Accent, Theme.Dark ? Theme.Bg : Color.White, Theme.Dark ? 0.30 : 0.14);
                    using (GraphicsPath p = HeroPanel.Rounded(new RectangleF(r.X, r.Y, r.Width, r.Height - 1), Theme.Px(7)))
                    {
                        using (var br = new SolidBrush(pill)) g.FillPath(br, p);
                        using (var pen = new Pen(Theme.Blend(Theme.Accent, Theme.Bg, Theme.Dark ? 0.45 : 0.35))) g.DrawPath(pen, p);
                    }
                }
                else if (i == _hot)
                {
                    using (GraphicsPath p = HeroPanel.Rounded(new RectangleF(r.X, r.Y, r.Width, r.Height - 1), Theme.Px(7)))
                    using (var br = new SolidBrush(Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.14 : 0.10))) g.FillPath(br, p);
                }
                TextRenderer.DrawText(g, _items[i], i == _selected ? Theme.BaseBold : Theme.Base, r,
                    i == _selected ? Theme.Blend(Theme.Accent, Theme.Fg, Theme.Dark ? 0.35 : 0.75) : Theme.Muted, Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            g.SmoothingMode = SmoothingMode.Default;
            if (Focused && ShowFocusCues && _selected >= 0 && _selected < _rects.Count)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(_rects[_selected], -Theme.Px(3), -Theme.Px(3)));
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
