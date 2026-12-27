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

        /// <summary>Where the parts lie in a bar: each as wide as its time, on whole pixels, the last one ending at the bar's edge.
        /// One with too little time to be round is a dot as wide as the bar is high, and the others share what is left.</summary>
        public static List<RectangleF> Lay(List<SplitPart> parts, RectangleF bar, float gap)
        {
            int n = parts.Count;
            double free = bar.Width - gap * (n - 1), least = Math.Max(0, Math.Min(bar.Height, free / Math.Max(1, n)));
            var dot = new bool[n];
            double time = 0, room = free;
            foreach (SplitPart p in parts) time += p.Seconds;
            for (bool again = true; again; )   // each dot leaves less for the others, which can make another one too small
            {
                again = false;
                for (int i = 0; i < n; i++)
                    if (!dot[i] && parts[i].Seconds * room < least * time) { dot[i] = again = true; time -= parts[i].Seconds; room -= least; }
            }
            var all = new List<RectangleF>();
            double x = bar.X;
            for (int i = 0; i < n; i++)
            {
                double w = dot[i] ? least : time > 0 ? parts[i].Seconds / time * room : 0;
                float left = (float)Math.Round(x), right = i == n - 1 ? bar.Right : (float)Math.Round(x + w);
                all.Add(new RectangleF(left, bar.Y, Math.Max(0, right - left), bar.Height));
                x += w + gap;
            }
            return all;
        }

        /// <summary>The hover card of a part: its name, time and share.</summary>
        public static HoverText Card(List<SplitPart> parts, int i)
        {
            if (i < 0 || i >= parts.Count) return null;
            double total = 0;
            foreach (SplitPart p in parts) total += p.Seconds;
            return new HoverText(parts[i].Name, Fmt.Dur(parts[i].Seconds), parts[i].Color)
                .Add(Math.Round(parts[i].Seconds / Math.Max(1, total) * 100).ToString(Fmt.Inv) + "% of the time");
        }

        /// <summary>The part at a point, or -1. The bar is thin, and the gaps are nothing of their own: near it is on it.</summary>
        public static int At(List<RectangleF> laid, Point p)
        {
            for (int i = 0; i < laid.Count; i++)
                if (p.X >= laid[i].Left - Theme.Px(2) && p.X < laid[i].Right + Theme.Px(2) && p.Y >= laid[i].Top - Theme.Px(6) && p.Y <= laid[i].Bottom + Theme.Px(6)) return i;
            return -1;
        }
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
        /// <summary>The part of the category bar under the mouse (on the bar or on the legend), or -1.</summary>
        public int PartHover { get { return _hover; } }
        /// <summary>The hover card of what is under the mouse, or null.</summary>
        public HoverText Card
        {
            get
            {
                if (_hover >= 0) return SplitPart.Card(Parts, _hover);
                if (_overMore && _legend.Count < Parts.Count)
                {
                    List<SplitPart> rest = Parts.GetRange(_legend.Count, Parts.Count - _legend.Count);
                    double all = 0;
                    foreach (SplitPart p in rest) all += p.Seconds;
                    var t = new HoverText(LegendControl.More(rest.Count), Fmt.Dur(all));
                    foreach (SplitPart p in rest) t.Add(p.Name, Fmt.Dur(p.Seconds), p.Color);
                    return t;
                }
                return _hoverFact >= 0 && _hoverFact < FactTips.Count && FactTips[_hoverFact] != null ? new HoverText(FactTips[_hoverFact]) : null;
            }
        }

        /// <summary>The mouse is over something else, or over nothing (<see cref="Card"/>).</summary>
        public event Action HoverChanged;
        /// <summary>A part of the split bar was clicked (index into Parts).</summary>
        public event Action<int> PartClicked;
        /// <summary>The part the app list is narrowed to (others drawn faded), or -1.</summary>
        public int Selected = -1;
        int _hover = -1, _hoverFact = -1;
        string _hoverName;   // of the part under the mouse
        bool _overMore;      // the mouse is on the legend's "+2 more"
        List<RectangleF> _partRects = new List<RectangleF>();
        readonly List<Rectangle> _factRects = new List<Rectangle>(), _legend = new List<Rectangle>();   // the legend's entries, in the order of Parts
        Rectangle _more;

        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        public HeroPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            _slide = new Motion(this, Spring.DefaultSpatial, 1);
        }

        // the category bar goes over to another period's: every category from where it was, a new one from nothing
        readonly Motion _slide;
        Dictionary<string, RectangleF> _was = new Dictionary<string, RectangleF>(), _is = new Dictionary<string, RectangleF>();

        /// <summary>The parts are another period's: move the bar there from what it shows now.</summary>
        public void Slide() { SetHover(-1); _was = _is; _slide.Run(0, 1); }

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

        static int PadX() { return Theme.Px(20); }   // as the cards under it (MainForm.CardPad)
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
        static string Shorter(string chip) { return chip.EndsWith(ThisTime, StringComparison.Ordinal) ? chip.Substring(0, chip.Length - ThisTime.Length) : chip; }
        static int ChipSides(int dir) { return Theme.Px(dir != 0 ? 16 : 0) + Theme.Px(dir != 0 ? 4 : 0) + Theme.Px(dir != 0 ? 18 : 24); }

        const int GridGap = 16;   // at least this much between the total or the chip and the tiles
        static int TileSides() { return Theme.Px(24); }
        static Font SmallestFact { get { return Theme.SmallBold; } }

        /// <summary>How wide the tiles are together: half the card. In a narrow window the first and last time of a day are too long for that,
        /// also in its smallest letters: then they take more, as far as the total and the chip (<paramref name="left"/>) leave it. Counted
        /// with the longest time there is, or they would move when a minute gets longer.</summary>
        int GridWidth(Graphics g, int room, int left)
        {
            int usual = Math.Min(Theme.Px(460), Math.Max(Theme.Px(240), room / 2)), want = 0;
            foreach (var f in Facts)
                if (System.Text.RegularExpressions.Regex.IsMatch(f.Value, @"\d:\d\d.*\d:\d\d"))
                    want = 2 * (TextRenderer.MeasureText(g, System.Text.RegularExpressions.Regex.Replace(f.Value, @"\d+:\d\d", "00:00"), SmallestFact, Size.Empty, Flags).Width + TileSides()) + TileGap();
            if (want <= usual) return usual;
            if (!string.IsNullOrEmpty(Chip))
            {
                int dir;
                string text = Shorter(ChipText(Chip, out dir));
                left = Math.Max(left, TextRenderer.MeasureText(g, text, Theme.SmallBold, Size.Empty, Flags).Width + ChipSides(dir));
            }
            return Math.Max(usual, Math.Min(want, Math.Min(room * 57 / 100, room - left - Theme.Px(GridGap))));
        }

        public void Changed()
        {
            // the parts are redone every refresh too: the category under the mouse stays lit, and its card gets the new numbers
            int same = _hover < 0 ? -1 : Parts.FindIndex(p => p.Name == _hoverName);
            if (same < 0) SetHover(-1); else _hover = same;
            if (_hover >= 0 || _overMore) Hovered();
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
            TextRenderer.DrawText(g, Total, Theme.Hero, new Point(L - Theme.Px(1), ty), Theme.Fg, Flags);
            int leftBottom = ty + big.Height;

            // right: the facts as tiles, two to a row (Material's tonal cards); a clickable one lights up under the mouse
            _factRects.Clear();
            int tileH = TileH(), gap = TileGap(), gridW = 0;
            if (Facts.Count > 0)
            {
                int cols = 2, rows = (Facts.Count + 1) / 2;
                gridW = GridWidth(g, W - L, Math.Max(cap.Width, big.Width));
                int tileW = (gridW - gap) / cols, gx = W - gridW;
                for (int i = 0; i < Facts.Count; i++)
                {
                    var f = Facts[i];
                    var r = new Rectangle(gx + (i % cols) * (tileW + gap), T + (i / cols) * (tileH + gap), tileW, tileH);
                    bool hot = i == _hoverFact;
                    UI.FillRound(g, r.X, r.Y, r.Width, r.Height, 14, hot ? Theme.Blend(Theme.Fg, Theme.Surface1, 0.08) : Theme.Surface1);
                    int ix = r.X + Theme.Px(14), iw = r.Width - TileSides();
                    int kh = TextRenderer.MeasureText(g, "Ag", Theme.Small, Size.Empty, Flags).Height;
                    TextRenderer.DrawText(g, f.Key, Theme.Small, new Rectangle(ix, r.Y + Theme.Px(6), iw, kh), quiet, Flags | TextFormatFlags.EndEllipsis);
                    // a long one ("10:10 AM – 11:39 PM") in a narrow window gets smaller letters before it loses its end
                    Font vf = UI.FitFont(g, f.Value, iw, Theme.Head, Theme.BaseBold, SmallestFact);
                    int vh = TextRenderer.MeasureText(g, "Ag", Theme.Head, Size.Empty, Flags).Height - TextRenderer.MeasureText(g, "Ag", vf, Size.Empty, Flags).Height;
                    TextRenderer.DrawText(g, f.Value, vf, new Rectangle(ix, r.Y + Theme.Px(6) + kh + vh / 2, iw, r.Height - kh - Theme.Px(6)),
                                          hot ? Theme.Accent : Theme.Fg, Flags | TextFormatFlags.EndEllipsis);
                    _factRects.Add(r);
                }
                gridW += Theme.Px(GridGap);
                leftBottom = Math.Max(leftBottom, T);
            }
            int rightBottom = Facts.Count > 0 ? T + ((Facts.Count + 1) / 2) * (tileH + gap) - gap : T;

            if (!string.IsNullOrEmpty(Chip))
            {
                int dir;
                string text = ChipText(Chip, out dir);
                int ph = ChipH(), icon = dir != 0 ? Theme.Px(16) + Theme.Px(4) : 0, sides = ChipSides(dir);
                int px = L, py = leftBottom + ChipGap(), room = W - gridW - px;
                Size cs = TextRenderer.MeasureText(g, text, Theme.SmallBold, Size.Empty, Flags);
                if (cs.Width + sides > room && Shorter(text) != text)   // "5h 16m more than yesterday" says it too
                {
                    text = Shorter(text);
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
                    UI.FillRound(g, px, py, pw, ph, ph / 2f / Theme.S, back);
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
            int focus = _hover >= 0 ? _hover : Selected;   // the others are faded
            _partRects.Clear();
            _legend.Clear();
            _more = Rectangle.Empty;
            _is = new Dictionary<string, RectangleF>();
            if (total <= 0) UI.FillRound(g, track.X, track.Y, track.Width, track.Height, bh / 2f / Theme.S, Theme.Surface2);
            else
            {
                _partRects = SplitPart.Lay(Parts, track, Theme.Px(4));
                for (int i = 0; i < Parts.Count; i++)
                {
                    Color c = Parts[i].Color;
                    if (focus >= 0 && focus != i) c = Theme.Blend(c, Theme.Bg, 0.40);
                    float bx = _partRects[i].X, bw = _partRects[i].Width;
                    if (_slide.Moving)
                    {
                        RectangleF was;
                        if (!_was.TryGetValue(Parts[i].Name, out was)) was = new RectangleF(bx + bw / 2, by, 0, bh);
                        bx = _slide.Between(was.X, bx); bw = _slide.Between(was.Width, bw);
                    }
                    _is[Parts[i].Name] = new RectangleF(bx, by, bw, bh);
                    if (bw > 0.5f) UI.FillRound(g, bx, by, bw, bh, Math.Min(bh, bw) / 2f / Theme.S, c);
                }
            }

            // legend: "● Work 2h 21m", as many as fit, then "+2 more"
            int ly = by + bh + Theme.Px(8), lx = L, dot = Theme.Px(10);
            if (total <= 0)
            {
                TextRenderer.DrawText(g, "No usage recorded for this period yet", Theme.Small, new Point(L, ly), quiet, Flags);
                return;
            }
            Func<string, int> wide = s => TextRenderer.MeasureText(g, s, Theme.Small, Size.Empty, Flags).Width;
            int th = TextRenderer.MeasureText(g, "Ag", Theme.Small, Size.Empty, Flags).Height, toName = dot + Theme.Px(8), toTime = Theme.Px(6), between = Theme.Px(20);
            int[] names = Parts.ConvertAll(p => wide(p.Name)).ToArray();
            int[] need = new int[names.Length];
            for (int i = 0; i < need.Length; i++) need[i] = toName + names[i] + toTime + wide(Fmt.Dur(Parts[i].Seconds));
            int fit = LegendControl.Fitting(need, between, W - L, wide);
            for (int i = 0; i < fit; i++)
            {
                bool lit = focus < 0 || focus == i;
                UI.FillRound(g, lx, ly + (th - dot) / 2f, dot, dot, dot / 2f / Theme.S, lit ? Parts[i].Color : Theme.Blend(Parts[i].Color, Theme.Bg, 0.40));
                TextRenderer.DrawText(g, Parts[i].Name, Theme.Small, new Point(lx + toName, ly), lit ? Theme.Fg : quiet, Flags);
                TextRenderer.DrawText(g, Fmt.Dur(Parts[i].Seconds), Theme.Small, new Point(lx + toName + names[i] + toTime, ly), quiet, Flags);
                _legend.Add(new Rectangle(lx, ly, need[i], th));
                lx += need[i] + between;
            }
            if (fit == Parts.Count) return;
            _more = new Rectangle(lx, ly, wide(LegendControl.More(Parts.Count - fit)), th);
            TextRenderer.DrawText(g, LegendControl.More(Parts.Count - fit), Theme.Small, _more.Location, quiet, Flags);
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
            if (i >= Parts.Count) i = -1;   // the mouse can move before the new parts are painted
            if (i == _hover && !_overMore) return;
            _hover = i;
            _overMore = false;
            _hoverName = i >= 0 ? Parts[i].Name : null;
            Hovered();
        }

        void SetFactHover(int i)
        {
            if (i == _hoverFact) return;
            _hoverFact = i;
            Hovered();
        }

        void Hovered()
        {
            Cursor = _hover >= 0 || _hoverFact >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
            Action h = HoverChanged;
            if (h != null) h();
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
            int found = SplitPart.At(_partRects, e.Location), near = Theme.Px(4);
            if (found < 0) found = _legend.FindIndex(r => Rectangle.Inflate(r, near, near).Contains(e.Location));   // the legend is the bar in words
            bool more = found < 0 && Rectangle.Inflate(_more, near, near).Contains(e.Location) && !_more.IsEmpty;
            if (!more) SetHover(found);
            else if (!_overMore) { SetHover(-1); _overMore = true; Hovered(); }
            SetFactHover(found >= 0 || more ? -1 : FactAt(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHover(-1);
            SetFactHover(-1);
        }
    }

    /// <summary>Material 3 Expressive's standard button group (Today / 7 days / ..., Apps / Categories): a tinted pill for each
    /// choice, as far apart as two buttons, the chosen one in the primary colour. Drawn by hand.</summary>
    public sealed class Segmented : Control
    {
        readonly string[] _items;
        int _selected, _hot = -1, _down = -1;
        readonly List<Rectangle> _rects = new List<Rectangle>();
        readonly Motion[] _tint;   // per piece: its colour when chosen
        readonly Press[] _press;   // and squarer corners while it is held

        /// <summary>Raised when the user picks a segment (not when Selected is set in code).</summary>
        public event Action<int> Picked;

        public Segmented(params string[] items)
        {
            _items = items;
            _tint = new Motion[items.Length]; _press = new Press[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                _tint[i] = new Motion(this, Spring.DefaultEffects, i == 0 ? 1 : 0);
                _press[i] = new Press(this, Spring.FastSpatial);
            }
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Font = Theme.Base;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PageTabList;
            Layout2();
        }

        public int Selected
        {
            get { return _selected; }
            set
            {
                if (value == _selected) return;
                _selected = value;
                for (int i = 0; i < _items.Length; i++) _tint[i].To(i == value);
                Invalidate();
            }
        }


        public int Count { get { return _items.Length; } }

        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        void Layout2()
        {
            _rects.Clear();
            int x = 0, h = Theme.FieldHeight, gap = Theme.Px(6);   // UI.MakeButton's
            foreach (string s in _items)
            {
                int w = TextRenderer.MeasureText(s, Theme.BaseBold, Size.Empty, Flags).Width + Theme.Px(34);
                _rects.Add(new Rectangle(x, 0, w, h));
                x += w + gap;
            }
            Size = new Size(x - gap, h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color behind = Parent != null ? Theme.BackOf(this) : Theme.Bg;
            g.Clear(behind);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            for (int i = 0; i < _rects.Count; i++)
            {
                Rectangle r = _rects[i];
                Color ink = Theme.Blend(Theme.AccentText, Theme.Fg, _tint[i].Part), fill = Theme.Blend(Theme.Accent, Theme.Surface2, _tint[i].Part);
                if (i == _hot) fill = Theme.Blend(ink, fill, 0.08);
                float round = _press[i].Corner(r.Height / 2f, Theme.Px(8));   // held: squarer, as any button
                using (GraphicsPath p = HeroPanel.Rounded(r, round))
                {
                    using (var br = new SolidBrush(fill)) g.FillPath(br, p);
                    _press[i].Paint(g, p, r, ink);
                }
                if (i == _selected && Focused && ShowFocusCues) UI.FocusRing(g, r, round, ink);
            }
            g.SmoothingMode = SmoothingMode.Default;
            g.PixelOffsetMode = PixelOffsetMode.Default;
            for (int i = 0; i < _rects.Count; i++)
                TextRenderer.DrawText(g, _items[i], Theme.BaseBold, _rects[i], Theme.Blend(Theme.AccentText, Theme.Fg, _tint[i].Part),
                                      Flags | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }

        int At(Point p) { for (int i = 0; i < _rects.Count; i++) if (_rects[i].Contains(p)) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = At(e.Location);
            if (h != _hot) { _hot = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hot = -1; foreach (Press p in _press) p.Leave(); Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = At(e.Location);
            if (e.Button != MouseButtons.Left || i < 0) return;
            _down = i;
            _press[i].Down(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            foreach (Press p in _press) p.Up();
            int i = _down;
            _down = -1;
            if (i >= 0 && e.Button == MouseButtons.Left && At(e.Location) == i) Pick(i);   // let go on it, as any button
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
