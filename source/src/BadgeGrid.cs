using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>Every achievement as a card (best tier earned, tier pips, progress toward the next tier), under
    /// foldable section headings. On top: "Recently earned" (what it was for and when, in slimmer cards) and "Closest to
    /// unlocking". Secret badges show as "???" until earned.</summary>
    public sealed class BadgeGrid : Control
    {
        public sealed class FamilyView
        {
            public string Family, Name, Glyph, Art, Section;
            public bool Secret, NoDate;
            public List<Badge> Tiers = new List<Badge>();
            public Badge Best { get { Badge b = null; foreach (Badge t in Tiers) if (t.Earned) b = t; return b; } }
            public Badge Next { get { foreach (Badge t in Tiers) if (!t.Earned) return t; return null; } }
            public bool Hidden { get { return Secret && Best == null; } }   // a secret not found yet
        }

        /// <summary>One thing on the grid: a section heading or a card.</summary>
        sealed class Item { public string Section; public int Family = -1; public Rectangle Rect; }

        public const string ClosestSection = "Closest to unlocking", RecentSection = "Recently earned";
        const int MaxRecent = 8;
        static readonly HashSet<string> Folded = new HashSet<string>();   // remembered while the app runs

        List<FamilyView> _families = new List<FamilyView>();
        readonly List<int> _closest = new List<int>(), _recent = new List<int>();
        int _thisWeek;         // badges earned in the last 7 days
        DateTime _today;
        List<Item> _items = new List<Item>();
        int _layoutWidth = -1, _contentH = 1, _offset;
        bool _syncing;   // Items() is setting the bar up: its ValueChanged is not the user scrolling
        readonly SlimBar _bar = new SlimBar { Dock = DockStyle.Right, Visible = false };
        readonly ToolTip _tip = new ToolTip { InitialDelay = 300, AutoPopDelay = 20000, ShowAlways = true };
        int _tipFor = -2;

        /// <summary>The grid is only as tall as its view and scrolls its cards itself: with every badge unfolded at a big
        /// window size they come to more than 64K px, past what a window (and so a scrolling panel's child) can be.</summary>
        public BadgeGrid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            BackColor = Theme.Bg;
            Controls.Add(_bar);
            _bar.ValueChanged += delegate { if (!_syncing && _bar.Value != _offset) { _offset = _bar.Value; Scrolled(); } };
            _bar.Released += delegate { if (Dragged != null) Dragged(); };
        }

        /// <summary>Takes a turn of the wheel, in pixels (down is positive), in place of the grid: the page around it moves
        /// first (ProgressPage.ScrollPage). False: nothing left to scroll.</summary>
        public Func<int, bool> Wheel;
        /// <summary>The scroll bar was let go of / a section was folded or unfolded.</summary>
        public Action Dragged, Toggled;

        /// <summary>The height of all the headings and cards at the current width.</summary>
        public int ContentHeight { get { Items(); return _contentH; } }
        /// <summary>How far down the cards are scrolled (0 = top), clamped to the content.</summary>
        public int ScrollOffset
        {
            get { return _offset; }
            set
            {
                Items();
                int v = Math.Max(0, Math.Min(value, MaxScroll));
                if (v == _offset) return;
                _offset = v;
                if (_bar.Visible) _bar.Value = v;
                Scrolled();
            }
        }
        public int MaxScroll { get { Items(); return Math.Max(0, _contentH - ClientSize.Height); } }
        /// <summary>The width the cards are laid out in (the client width less the scroll bar when it shows).</summary>
        public int CardsWidth { get { Items(); return _layoutWidth; } }

        void Scrolled()
        {
            _tipFor = -2;
            _tip.SetToolTip(this, null);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int by = WheelPixels(e);
            if (Wheel == null) { ScrollOffset = _offset + by; return; }
            var he = e as HandledMouseEventArgs;
            if (Wheel(by) && he != null) he.Handled = true;   // else Windows hands it on to the page as well
        }

        /// <summary>How far a turn of the wheel scrolls, in pixels: down is positive.</summary>
        public int WheelPixels(MouseEventArgs e)
        {
            int lines = SystemInformation.MouseWheelScrollLines;
            int step = lines < 0 ? ClientSize.Height : Math.Max(1, lines) * Theme.Px(20);   // -1 = a page per notch
            return -e.Delta * step / 120;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }

        public List<FamilyView> Families { get { return _families; } }
        /// <summary>Indexes into Families of the cards in the "Closest to unlocking" row.</summary>
        public List<int> Closest { get { return _closest; } }
        /// <summary>Indexes into Families of the badges earned last, newest first (the row shows the first few: RecentShown).</summary>
        public List<int> Recent { get { return _recent; } }
        /// <summary>How many of them fit the row: two full lines of cards, or four in a single column.</summary>
        public int RecentShown { get { return RecentFor(Columns(CardsWidth)); } }
        public int RecentRows { get { int c = Columns(CardsWidth); return (RecentShown + c - 1) / c; } }
        int RecentFor(int cols) { return Math.Min(_recent.Count, cols == 1 ? 4 : cols * 2 <= MaxRecent ? cols * 2 : Math.Min(cols, MaxRecent)); }

        public static List<FamilyView> Group(List<Badge> badges)
        {
            var list = new List<FamilyView>();
            var byId = new Dictionary<string, FamilyView>();
            foreach (Badge b in badges)
            {
                FamilyView f;
                if (!byId.TryGetValue(b.Family, out f))
                {
                    f = new FamilyView { Family = b.Family, Name = b.Name, Glyph = b.Glyph, Art = b.Art, Section = b.Section ?? "Other", Secret = b.Secret, NoDate = b.NoDate };
                    byId[b.Family] = f; list.Add(f);
                }
                f.Tiers.Add(b);
            }
            return list;
        }

        /// <summary>The badges to show; today is for "Today", "Yesterday"... on the recent ones.</summary>
        public void SetBadges(List<Badge> badges, DateTime today)
        {
            _families = Group(badges);
            _today = today;
            _recent.Clear();
            foreach (Badge b in Game.RecentBadges(badges, MaxRecent)) _recent.Add(_families.FindIndex(f => f.Family == b.Family));
            _thisWeek = Game.EarnedInLast(badges, 7, today);
            _closest.Clear();
            var near = new List<int>();
            for (int i = 0; i < _families.Count; i++)
            {
                FamilyView f = _families[i];
                Badge n = f.Next;
                if (f.Secret || f.NoDate || n == null || n.Retired || n.Fraction <= 0 || n.Fraction >= 1) continue;
                near.Add(i);
            }
            near.Sort((a, b) => _families[b].Next.Fraction.CompareTo(_families[a].Next.Fraction));
            for (int i = 0; i < near.Count && i < 4; i++) _closest.Add(near[i]);
            _tipFor = -2;
            Relayout();
        }

        static int CardH() { return Theme.Px(90); }
        static int RecentH() { return Theme.Px(52); }
        static int Gap() { return Theme.Px(10); }
        static int HeadH() { return TextRenderer.MeasureText("Ag", Theme.BaseBold, Size.Empty, GamePaint.Flags).Height + Theme.Px(14); }
        /// <summary>The least height worth showing: the "Recently earned" heading and one full line of its cards.</summary>
        public static int LeastHeight() { return HeadH() + RecentH() + Theme.Px(6); }
        static int Columns(int width) { return Math.Max(1, (width + Gap()) / (Theme.Px(250) + Gap())); }

        public bool IsFolded(string section) { return Folded.Contains(section); }

        public void ToggleSection(string section)
        {
            if (!Folded.Remove(section)) Folded.Add(section);
            Relayout();
            if (Toggled != null) Toggled();
        }

        /// <summary>The sections in order, each with the indexes of its families.</summary>
        List<KeyValuePair<string, List<int>>> Sections(int cols)
        {
            var r = new List<KeyValuePair<string, List<int>>>();
            if (_recent.Count > 0) r.Add(new KeyValuePair<string, List<int>>(RecentSection, _recent.GetRange(0, RecentFor(cols))));
            if (_closest.Count > 0) r.Add(new KeyValuePair<string, List<int>>(ClosestSection, new List<int>(_closest)));
            var order = new List<string>(Game.Sections);
            foreach (FamilyView f in _families) if (!order.Contains(f.Section)) order.Add(f.Section);
            foreach (string s in order)
            {
                var ids = new List<int>();
                for (int i = 0; i < _families.Count; i++) if (_families[i].Section == s) ids.Add(i);
                if (ids.Count > 0) r.Add(new KeyValuePair<string, List<int>>(s, ids));
            }
            return r;
        }

        List<Item> LayoutItems(int width, out int height)
        {
            var items = new List<Item>();
            int cols = Columns(width), cw = (width - (cols - 1) * Gap()) / cols, y = 0;
            foreach (var sec in Sections(cols))
            {
                int ch = sec.Key == RecentSection ? RecentH() : CardH();
                items.Add(new Item { Section = sec.Key, Rect = new Rectangle(0, y, width, HeadH()) });
                y += HeadH();
                if (!Folded.Contains(sec.Key))
                {
                    for (int k = 0; k < sec.Value.Count; k++)
                        items.Add(new Item { Section = sec.Key, Family = sec.Value[k], Rect = new Rectangle(k % cols * (cw + Gap()), y + k / cols * (ch + Gap()), cw, ch) });
                    int rows = (sec.Value.Count + cols - 1) / cols;
                    y += rows * ch + Math.Max(0, rows - 1) * Gap() + Theme.Px(14);
                }
                else y += Theme.Px(4);
            }
            height = Math.Max(1, y);
            return items;
        }

        public int HeightFor(int width)
        {
            int h;
            LayoutItems(Math.Max(1, width), out h);
            return h;
        }

        Size _layoutFor = Size.Empty;

        bool _ownBar = true;
        /// <summary>Off while the page around it scrolls as a whole and shows a scrollbar there: never two side by side (the
        /// wheel moves both, ProgressPage.ScrollPage).</summary>
        public bool OwnBar { get { return _ownBar; } set { if (_ownBar == value) return; _ownBar = value; Relayout(); } }

        /// <summary>Lays the cards out for the current size (once per size or change), showing the scroll bar when they
        /// don't fit and keeping the scroll position inside the content.</summary>
        List<Item> Items()
        {
            Size cs = ClientSize;
            if (_layoutWidth > 0 && cs == _layoutFor) return _items;
            int full = Math.Max(1, cs.Width), h;
            List<Item> items = LayoutItems(full, out h);
            bool need = cs.Height > 0 && h > cs.Height;
            int w = full;
            if (need && _ownBar) { w = Math.Max(1, full - SlimLook.Gutter); items = LayoutItems(w, out h); }
            _items = items; _contentH = h; _layoutWidth = w; _layoutFor = cs;
            _offset = Math.Max(0, Math.Min(_offset, h - cs.Height));
            if (need)
            {
                _syncing = true;
                _bar.Minimum = 0;
                _bar.Maximum = h - 1;                       // the reachable top is Maximum - LargeChange + 1 = h - view
                _bar.LargeChange = Math.Max(1, cs.Height);
                _bar.SmallChange = Theme.Px(40);
                _bar.Value = _offset;
                _syncing = false;
            }
            _bar.Visible = need && _ownBar;
            return _items;
        }

        void Relayout()
        {
            _layoutWidth = -1;
            Items();
            Invalidate();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            Relayout();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            int sh = TextRenderer.MeasureText(g, "Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height;
            int bh = TextRenderer.MeasureText(g, "Ag", Theme.BaseBold, Size.Empty, GamePaint.Flags).Height;
            foreach (Item it in Items())
            {
                Rectangle r = it.Rect;
                r.Offset(0, -_offset);
                if (!r.IntersectsWith(e.ClipRectangle)) continue;
                if (it.Family < 0) PaintHeading(g, it, r, bh, sh);
                else if (it.Section == RecentSection) PaintRecent(g, r, _families[it.Family], bh, sh);
                else PaintCard(g, r, _families[it.Family], bh, sh);
            }
        }

        void PaintHeading(Graphics g, Item it, Rectangle r, int bh, int sh)
        {
            bool folded = Folded.Contains(it.Section);
            int earned = 0, total = 0;
            foreach (FamilyView f in _families)
            {
                if (it.Section != ClosestSection && f.Section != it.Section) continue;
                foreach (Badge b in f.Tiers) { total++; if (b.Earned) earned++; }
            }
            int cy = r.Top + (r.Height - Theme.Px(4)) / 2;
            UI.DrawChevron(g, r.Left + Theme.Px(6), cy, Theme.Px(4), folded ? Arrow.Right : Arrow.Down, Theme.Muted);
            int x = r.Left + Theme.Px(18);
            Size ns = TextRenderer.MeasureText(g, it.Section, Theme.BaseBold, Size.Empty, GamePaint.Flags);
            TextRenderer.DrawText(g, it.Section, Theme.BaseBold, new Point(x, cy - bh / 2), Theme.Fg, GamePaint.Flags);
            string count = it.Section == ClosestSection ? "almost there" : it.Section == RecentSection ? _thisWeek + " in the last 7 days" : earned + " of " + total;
            TextRenderer.DrawText(g, count, Theme.Small, new Point(x + ns.Width + Theme.Px(8), cy - sh / 2 + Theme.Px(1)), Theme.Muted, GamePaint.Flags);
            using (var pen = new Pen(Theme.Grid, Math.Max(1f, Theme.S)))
            {
                Size cs = TextRenderer.MeasureText(g, count, Theme.Small, Size.Empty, GamePaint.Flags);
                int lx = x + ns.Width + Theme.Px(8) + cs.Width + Theme.Px(10);
                if (lx < r.Right) g.DrawLine(pen, lx, cy, r.Right, cy);
            }
        }

        /// <summary>A badge's name, with its tier's name after it only where that ends before the limit (a narrow card goes without).</summary>
        static void PaintName(Graphics g, string name, Badge best, int x, int y, int limit, int bh, int sh)
        {
            Size ns = TextRenderer.MeasureText(g, name, Theme.BaseBold, Size.Empty, GamePaint.Flags);
            TextRenderer.DrawText(g, name, Theme.BaseBold, new Rectangle(x, y, Math.Max(0, limit - x), bh), Theme.Fg, GamePaint.Flags | TextFormatFlags.EndEllipsis);
            if (best != null && best.Tier != Game.SpecialTier
                && x + ns.Width + Theme.Px(6) + TextRenderer.MeasureText(g, best.TierName, Theme.Small, Size.Empty, GamePaint.Flags).Width <= limit)
                TextRenderer.DrawText(g, best.TierName, Theme.Small, new Point(x + ns.Width + Theme.Px(6), y + (bh - sh) / 2 + Theme.Px(1)), GamePaint.TierColor(best.Tier), GamePaint.Flags);
        }

        /// <summary>A badge you earned: its medal, when, and what it was for, on a card tinted in its tier's colour.</summary>
        void PaintRecent(Graphics g, Rectangle r, FamilyView f, int bh, int sh)
        {
            Badge b = f.Best;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var fill = new SolidBrush(Theme.Blend(GamePaint.TierColor(b.Tier), Theme.Bg, Theme.Dark ? 0.16 : 0.10)))
            using (GraphicsPath p = HeroPanel.Rounded(r, Theme.Px(8)))
                g.FillPath(fill, p);
            g.SmoothingMode = SmoothingMode.None;
            int ms = Theme.Px(32);
            GamePaint.DrawMedal(g, new RectangleF(r.Left + Theme.Px(10), r.Top + (r.Height - ms) / 2f, ms, ms), f.Glyph, b.Tier, false, b.Art);
            int x = r.Left + Theme.Px(10) + ms + Theme.Px(10), right = r.Right - Theme.Px(10), y = r.Top + (r.Height - bh - Theme.Px(2) - sh) / 2;
            string when = Game.WhenText(b.EarnedDay, _today);
            Size ws = TextRenderer.MeasureText(g, when, Theme.Small, Size.Empty, GamePaint.Flags);
            TextRenderer.DrawText(g, when, Theme.Small, new Point(right - ws.Width, y + (bh - sh) / 2 + Theme.Px(1)), Theme.Muted, GamePaint.Flags);
            PaintName(g, b.Name, b, x, y, right - ws.Width - Theme.Px(8), bh, sh);
            TextRenderer.DrawText(g, b.Text, Theme.Small, new Rectangle(x, y + bh + Theme.Px(2), Math.Max(0, right - x), sh), Theme.Muted, GamePaint.Flags | TextFormatFlags.EndEllipsis);
        }

        void PaintCard(Graphics g, Rectangle r, FamilyView f, int bh, int sh)
        {
            Badge best = f.Best, next = f.Next;
            bool hidden = f.Hidden;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.06 : 0.04)))
            using (GraphicsPath p = HeroPanel.Rounded(r, Theme.Px(8)))
                g.FillPath(b, p);
            g.SmoothingMode = SmoothingMode.None;
            int ms = Theme.Px(46);
            GamePaint.DrawMedal(g, new RectangleF(r.Left + Theme.Px(12), r.Top + (r.Height - ms) / 2f, ms, ms), hidden ? "question" : f.Glyph, best == null ? 0 : best.Tier, true, hidden ? "question" : f.Art);

            int x = r.Left + Theme.Px(12) + ms + Theme.Px(12), right = r.Right - Theme.Px(12);
            int y = r.Top + Theme.Px(10);
            // tier pips on the right of the name line
            int pip = Theme.Px(8), pg = Theme.Px(4);
            int pipsW = f.Tiers.Count * pip + (f.Tiers.Count - 1) * pg;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int t = 0; t < f.Tiers.Count; t++)
            {
                var pr = new RectangleF(right - pipsW + t * (pip + pg), y + (bh - pip) / 2f, pip, pip);
                if (f.Tiers[t].Earned) using (var b = new SolidBrush(GamePaint.TierColor(f.Tiers[t].Tier))) g.FillEllipse(b, pr);
                else using (var p = new Pen(Theme.Border, Math.Max(1f, Theme.S))) g.DrawEllipse(p, pr.X + 0.5f, pr.Y + 0.5f, pr.Width - 1, pr.Height - 1);
            }
            g.SmoothingMode = SmoothingMode.None;
            PaintName(g, hidden ? "???" : f.Name, best, x, y, right - pipsW - Theme.Px(8), bh, sh);

            y += bh + Theme.Px(3);
            Badge shown = next ?? best;
            string text = hidden ? "A secret badge. Keep going to find it" : shown.Text;
            TextRenderer.DrawText(g, text, Theme.Small, new Rectangle(x, y, Math.Max(0, right - x), sh), Theme.Muted, GamePaint.Flags | TextFormatFlags.EndEllipsis);
            y += sh + Theme.Px(6);
            if (hidden) return;
            if (next != null)
            {
                if (next.Tier == Game.SpecialTier && next.Target <= 1) return;   // a yes/no one-off: no bar to fill
                string prog = next.ProgressText;
                Size ps = TextRenderer.MeasureText(g, prog, Theme.Small, Size.Empty, GamePaint.Flags);
                GamePaint.Bar(g, new RectangleF(x, y + (sh - Theme.Px(5)) / 2f, Math.Max(Theme.Px(16), right - ps.Width - Theme.Px(8) - x), Theme.Px(5)),
                              next.Fraction, GamePaint.TierColor(next.Tier));
                TextRenderer.DrawText(g, prog, Theme.Small, new Point(right - ps.Width, y), Theme.Muted, GamePaint.Flags);
            }
            else
            {
                string when = f.NoDate || best.EarnedDay == null ? "" : " \u00b7 " + Fmt.ShortDay(Fmt.ParseDay(best.EarnedDay), _today);
                string done = (best.Tier == Game.SpecialTier ? "Unlocked" : "All tiers earned") + when;
                TextRenderer.DrawText(g, done, Theme.Small, new Point(x, y), GamePaint.TierColor(best.Tier), GamePaint.Flags);
            }
        }

        /// <summary>Every tier of a family, earned or not (index into Families).</summary>
        public string TipFor(int i)
        {
            if (i < 0 || i >= _families.Count) return null;
            return FamilyTip(_families[i], _today);
        }

        /// <summary>A family's hover text: its name, then every tier with what it takes, when it was earned or how far you
        /// are, and its XP. The player card's medals say the same.</summary>
        public static string FamilyTip(FamilyView f, DateTime today)
        {
            if (f.Hidden) return "Secret badge\nIt shows itself when you earn it.";
            var sb = new System.Text.StringBuilder(f.Name);
            foreach (Badge b in f.Tiers)
            {
                sb.Append("\n").Append(b.Earned ? "\u2713 " : "\u25CB ");
                if (b.Tier != Game.SpecialTier) sb.Append(b.TierName).Append(": ");
                sb.Append(b.Text);
                if (b.Earned) sb.Append(f.NoDate ? "" : " (" + Fmt.ShortDay(Fmt.ParseDay(b.EarnedDay), today) + ")");
                else if (!(b.Tier == Game.SpecialTier && b.Target <= 1)) sb.Append(" (" + b.ProgressText + ")");
                sb.Append("  +").Append(Game.Num(b.Xp)).Append(" XP");
            }
            if (f.Next != null && f.Next.Retired) sb.Append("\nIt stops here: the quests changed, and what it counts isn't given any more.");
            return sb.ToString();
        }

        /// <summary>The family of the card at a point on the control (index into Families), or -1.</summary>
        public int CardAt(Point p)
        {
            if (p.X >= _layoutWidth) return -1;   // the scroll bar
            p.Offset(0, _offset);
            foreach (Item it in Items()) if (it.Family >= 0 && it.Rect.Contains(p)) return it.Family;
            return -1;
        }

        /// <summary>The section heading at a point on the control, or null.</summary>
        public string SectionAt(Point p)
        {
            if (p.X >= _layoutWidth) return null;
            p.Offset(0, _offset);
            foreach (Item it in Items()) if (it.Family < 0 && it.Rect.Contains(p)) return it.Section;
            return null;
        }

        /// <summary>Where a section's heading sits in the content (for tests and scrolling), or -1.</summary>
        public int SectionTop(string section)
        {
            foreach (Item it in Items()) if (it.Family < 0 && it.Section == section) return it.Rect.Top;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = SectionAt(e.Location) != null ? Cursors.Hand : Cursors.Default;
            int i = CardAt(e.Location);
            if (i == _tipFor) return;
            _tipFor = i;
            _tip.SetToolTip(this, i < 0 ? null : TipFor(i));
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            string s = SectionAt(e.Location);
            if (s != null && e.Button == MouseButtons.Left) ToggleSection(s);
        }
    }
}
