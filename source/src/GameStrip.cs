using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>The header's game strip: streak flame, level and XP bar, today's quest dots. Click opens Progress.</summary>
    public sealed class GameStrip : Control
    {
        GameState _s;
        bool _compact;
        Rectangle _flameZone, _levelZone, _questZone;
        readonly Timer _anim = new Timer { Interval = 16 };
        readonly Stopwatch _animClock = new Stopwatch();
        bool _popFlame, _popLevel;
        const double AnimMs = 1100;

        public event Action Clicked;
        public GameState State { get { return _s; } }
        public bool Animating { get { return _anim.Enabled; } }
        readonly Motion _xp, _flame;   // the XP bar's fill, and how much larger the flame is than usual
        readonly Press _press;         // the level is the strip's button: a click anywhere waves there
        const double FlameKick = 19.8;   // makes the flame almost half as large again

        public GameStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            TabStop = false;
            _xp = new Motion(this, Spring.DefaultSpatial);
            _flame = new Motion(this, Spring.SlowSpatial);
            _press = new Press(this);
            _anim.Tick += delegate
            {
                if (_animClock.Elapsed.TotalMilliseconds >= AnimMs) { _anim.Stop(); _popFlame = _popLevel = false; }
                Invalidate();
            };
            Height = Theme.Px(30);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _anim.Dispose();
            base.Dispose(disposing);
        }

        /// <summary>Show a new state. Today first counting pops the flame ("+1"); a new level makes the pill glow.</summary>
        public void SetState(GameState s, bool compact)
        {
            GameState old = _s;
            _s = s;
            _compact = compact;
            if (old != null && s != null)
            {
                if (s.TodayCounts && !old.TodayCounts) Pop(true, false);
                if (s.Level > old.Level) { Pop(false, true); _xp.Run(0, s.LevelFraction); }
            }
            if (s != null) { if (old == null) _xp.Jump(s.LevelFraction); else _xp.To(s.LevelFraction); }
            Layout2();
            Invalidate();
        }

        public void Pop(bool flame, bool level)
        {
            if (!Motion.Possible(this)) return;
            _popFlame |= flame; _popLevel |= level;
            if (flame) _flame.Kick(FlameKick);
            _animClock.Restart();
            _anim.Start();
        }

        /// <summary>The width the strip needs for a state, with or without the XP bar.</summary>
        public int WidthFor(GameState s, bool compact)
        {
            Rectangle a, b, c;
            return Zones(s, compact, out a, out b, out c);
        }

        static int Zones(GameState s, bool compact, out Rectangle flame, out Rectangle level, out Rectangle quests)
        {
            int h = Theme.Px(30), x = 0;
            Size num = TextRenderer.MeasureText(s.Streak.ToString(), Theme.BaseBold, Size.Empty, GamePaint.Flags);
            flame = new Rectangle(x, 0, Theme.Px(20) + num.Width + Theme.Px(4), h);
            x = flame.Right + Theme.Px(12);
            Size t = TextRenderer.MeasureText("Lv " + s.Level, Theme.BaseBold, Size.Empty, GamePaint.Flags);
            int pill = t.Width + Theme.Px(14), barW = compact ? 0 : Theme.Px(64);
            level = new Rectangle(x, 0, pill + (barW > 0 ? Theme.Px(8) + barW : 0), h);
            x = level.Right + Theme.Px(14);
            int dot = Theme.Px(10), gap = Theme.Px(5), n = Math.Max(1, s.MainQuestCount);
            int bonus = s.BonusQuest != null ? Theme.Px(8) + Theme.Px(8) : 0;   // a small extra dot for the bonus quest
            quests = new Rectangle(x, 0, n * dot + (n - 1) * gap + bonus + Theme.Px(2), h);
            return quests.Right + Theme.Px(4);
        }

        void Layout2()
        {
            if (_s == null) { Width = 0; return; }
            int w = Zones(_s, _compact, out _flameZone, out _levelZone, out _questZone);
            Size want = new Size(w, Theme.Px(30));
            if (Size != want) Size = want;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.BackOf(this));   // the header sits on the window's tinted ground
            if (_s == null) return;
            double t = _anim.Enabled ? Math.Min(1, _animClock.Elapsed.TotalMilliseconds / AnimMs) : 1;
            int h = ClientSize.Height;

            // flame + streak number
            float bounce = _flame.F;
            float fw = Theme.Px(16) * (1 + bounce), fh = Theme.Px(20) * (1 + bounce);
            int tier = Game.FlameTier(Math.Max(_s.Streak, _s.TodayCounts ? 1 : 0));
            if (tier >= 2) { fw *= 1.08f; fh *= 1.08f; }
            Color outer, inner;
            GamePaint.FlameColors(tier, _s.TodayCounts, out outer, out inner);
            float fx = _flameZone.Left + Theme.Px(8) - fw / 2, fy = (h - fh) / 2f;
            GamePaint.DrawFlame(g, new RectangleF(fx, fy, fw, fh), outer, inner);
            Size num = TextRenderer.MeasureText(g, _s.Streak.ToString(), Theme.BaseBold, Size.Empty, GamePaint.Flags);
            TextRenderer.DrawText(g, _s.Streak.ToString(), Theme.BaseBold, new Point(_flameZone.Left + Theme.Px(20), (h - num.Height) / 2),
                                  _s.TodayCounts ? Theme.Fg : Theme.Muted, GamePaint.Flags);
            if (_popFlame && t < 1)
            {
                // "+1" floats up from the flame and fades
                int alpha = (int)(255 * (1 - t));
                Color c = Theme.Blend(Theme.Good, Theme.Bg, 1 - t);
                Size p = TextRenderer.MeasureText(g, "+1", Theme.BaseBold, Size.Empty, GamePaint.Flags);
                if (alpha > 10)
                    TextRenderer.DrawText(g, "+1", Theme.BaseBold, new Point(_flameZone.Right - p.Width / 2, (int)(h / 2 - p.Height - (1 - Math.Pow(1 - t, 3)) * Theme.Px(6)) + Theme.Px(6)), c, GamePaint.Flags);
            }

            // level pill + XP bar
            Size pill = GamePaint.PillSize(g, _s.Level);
            float glow = _popLevel ? (float)Math.Sin(Math.PI * t) : 0;
            var pr = new Rectangle(_levelZone.Left, (h - pill.Height) / 2, pill.Width, pill.Height);
            GamePaint.Pill(g, pr, _s.Level, glow);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            using (GraphicsPath p = HeroPanel.Rounded(pr, pr.Height / 2f)) _press.Paint(g, p, pr, Theme.AccentText);
            g.SmoothingMode = SmoothingMode.Default; g.PixelOffsetMode = PixelOffsetMode.Default;
            if (!_compact)
            {
                int bh = Theme.Px(6);
                GamePaint.BarXp(g, new RectangleF(pr.Right + Theme.Px(8), (h - bh) / 2f, Theme.Px(64), bh), _xp.Part);
            }

            // quest dots
            int dot = Theme.Px(10), gap = Theme.Px(5);
            int qi = 0;
            foreach (Quest q in _s.Quests)
            {
                if (q.Bonus) continue;
                GamePaint.QuestDot(g, new RectangleF(_questZone.Left + qi * (dot + gap), (h - dot) / 2f, dot, dot), q);
                qi++;
            }
            Quest bq = _s.BonusQuest;
            if (bq != null)
            {
                int bd = Theme.Px(8);
                float bx = _questZone.Left + qi * (dot + gap) - gap + Theme.Px(8);
                GamePaint.QuestDot(g, new RectangleF(bx, (h - bd) / 2f, bd, bd), bq);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_s != null) HoverTip.Set(this, TipAt(e.Location) ?? "Your progress: click for quests and badges");
        }

        /// <summary>The hover text at a point (for tests).</summary>
        public string TipAt(Point p)
        {
            if (_s == null) return null;
            return _flameZone.Contains(p) ? GamePaint.StreakTip(_s) : _levelZone.Contains(p) ? GamePaint.LevelTip(_s) : _questZone.Contains(p) ? GamePaint.QuestTip(_s) : null;
        }
        public Rectangle FlameZone { get { return _flameZone; } }
        public Rectangle LevelZone { get { return _levelZone; } }
        public Rectangle QuestZone { get { return _questZone; } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) _press.Down(_levelZone.Contains(e.Location) ? e.Location : new Point(e.X < _levelZone.Left ? _levelZone.Left : _levelZone.Right, e.Y));
        }
        protected override void OnMouseUp(MouseEventArgs e) { _press.Up(); base.OnMouseUp(e); }
        protected override void OnMouseLeave(EventArgs e) { _press.Leave(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var h = Clicked;
            if (e.Button == MouseButtons.Left && h != null) h();
        }
    }

    /// <summary>Today's quests on the Progress page, in one small row: a box for each with the quest's icon in a ring that
    /// fills as it gets done (GamePaint.QuestBadge), its name, how far you are and its XP. Hovering one tells it in full;
    /// clicking one that can be swapped or acted on raises QuestClicked (Progress opens a menu). The tray pop-up lists
    /// them in rows (PaintRows).</summary>
    public sealed class QuestList : Control
    {
        List<Quest> _quests = new List<Quest>();
        int _hover = -1, _down = -1;
        bool _swapUsed;
        readonly Press _press;   // the box _down, one that can be clicked

        /// <summary>A quest's box was clicked: its place in the list, and the point under the box to open a menu at.</summary>
        public event Action<int, Point> QuestClicked;

        public QuestList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _press = new Press(this);
            TabStop = false;
            Height = PreferredHeight();
        }

        public List<Quest> Quests { get { return _quests; } }

        /// <summary>Today's quests, and whether today's swap is used (the hover text says when one can still be swapped).</summary>
        public void SetQuests(List<Quest> quests, bool swapUsed)
        {
            _quests = quests ?? new List<Quest>();
            _swapUsed = swapUsed;
            _hover = Math.Min(_hover, _quests.Count - 1);
            Invalidate();
        }

        public void SetQuests(List<Quest> quests) { SetQuests(quests, false); }

        static int SmallH() { return TextRenderer.MeasureText("Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height; }
        static int BaseH() { return TextRenderer.MeasureText("Ag", Theme.Base, Size.Empty, GamePaint.Flags).Height; }
        static int BadgeSize() { return Theme.Px(32); }

        /// <summary>The name and the progress line, or the quest's picture, with their margins.</summary>
        public static int PreferredHeight() { return Math.Max(BaseH() + SmallH() + Theme.Px(16), BadgeSize() + Theme.Px(14)); }

        int _rows = 1;

        /// <summary>Four quests in a narrow window go in two rows of two, or their names would be cut off. Progress calls this
        /// with the width it will have, before it measures the page.</summary>
        public void FitTo(int width)
        {
            int n = _quests.Count;
            _rows = n > 3 && (width - (n - 1) * Theme.Px(10)) / n < Theme.Px(150) ? 2 : 1;
            int h = _rows * PreferredHeight() + (_rows - 1) * Theme.Px(10);
            if (Height != h) Height = h;
        }

        /// <summary>The box of a quest; they share the width equally.</summary>
        public Rectangle BoxRect(int i)
        {
            int n = Math.Max(1, (_quests.Count + _rows - 1) / _rows), gap = Theme.Px(10), w = (ClientSize.Width - (n - 1) * gap) / n;
            int h = (ClientSize.Height - (_rows - 1) * gap) / _rows;
            return new Rectangle(i % n * (w + gap), i / n * (h + gap), w, h);
        }

        /// <summary>A click on this quest does something: it can be swapped for another.</summary>
        public bool Clickable(int i)
        {
            if (i < 0 || i >= _quests.Count) return false;
            Quest q = _quests[i];
            return !q.Done && q.Swappable && !_swapUsed;
        }

        public string TipFor(int i)
        {
            if (i < 0 || i >= _quests.Count) return null;
            Quest q = _quests[i];
            var sb = new System.Text.StringBuilder((q.Bonus ? "Bonus quest: " : "") + q.Text + "\n" + q.ProgressText + " · +" + q.Xp + " XP");
            if (!string.IsNullOrEmpty(q.Hint)) sb.Append("\n").Append(q.Hint);
            if (q.Bonus) sb.Append("\nOptional: it keeps your streak, but all three don't need it");
            if (q.Missed) sb.Append("\nIt's too late for this one today");
            if (q.Swapped) sb.Append("\nSwapped in today");
            if (q.Done) return sb.ToString();
            bool swap = q.Swappable && !_swapUsed;
            if (swap) sb.Append("\nClick to swap it for another quest (one swap a day)");
            else if (_swapUsed && !q.Swapped) sb.Append("\nToday's swap is used: a new one comes tomorrow");
            return sb.ToString();
        }

        int At(Point p)
        {
            for (int i = 0; i < _quests.Count; i++) if (BoxRect(i).Contains(p)) return i;
            return -1;
        }

        public string TipAt(Point p) { return TipFor(At(p)); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int at = At(e.Location);
            if (at != _hover)
            {
                _hover = at;
                Cursor = Clickable(at) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            HoverTip.Set(this, TipFor(at));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _press.Leave();
            if (_hover < 0) return;
            _hover = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int at = At(e.Location);
            if (Clickable(at)) { _down = at; _press.Down(e.Location); }
        }
        protected override void OnMouseUp(MouseEventArgs e) { _press.Up(); base.OnMouseUp(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int at = At(e.Location);
            var h = QuestClicked;
            if (h == null || !Clickable(at) || (e.Button != MouseButtons.Left && e.Button != MouseButtons.Right)) return;
            Rectangle r = BoxRect(at);
            h(at, new Point(r.Left, r.Bottom + Theme.Px(4)));
        }

        /// <summary>A box's colour: the cards' tile colour, a pale green once done, a shade deeper under the mouse when a click
        /// does something.</summary>
        Color BoxColor(int i)
        {
            Quest q = _quests[i];
            Color c = q.Done ? Theme.Blend(Theme.Good, Theme.Bg, Theme.Dark ? 0.18 : 0.10) : Theme.Surface1;
            return i == _hover && Clickable(i) ? Theme.Blend(Theme.Fg, c, 0.08) : c;   // Material's hover, as on buttons
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            int sh = SmallH(), bh = BaseH();
            if (_quests.Count == 0)
            {
                TextRenderer.DrawText(g, "No quests yet", Theme.Small, new Point(0, (ClientSize.Height - sh) / 2), Theme.Muted, GamePaint.Flags);
                return;
            }
            int pad = Theme.Px(10), d = Math.Max(Theme.Px(16), Math.Min(BadgeSize(), BoxRect(0).Height - Theme.Px(10))), gap = Theme.Px(9);
            int room = Math.Max(0, BoxRect(0).Width - pad - d - gap - Theme.Px(8));
            // the whole sentences when the boxes are wide enough for all of them, else all in short
            bool full = _quests.TrueForAll(q => q.Short == null || Width1(g, q.Text, Theme.Base) <= room);
            for (int i = 0; i < _quests.Count; i++)
            {
                Quest q = _quests[i];
                Rectangle r = BoxRect(i);
                int y = r.Top + (r.Height - bh - sh - Theme.Px(2)) / 2;
                Color back = BoxColor(i);
                UI.FillRound(g, r.X, r.Y, r.Width, r.Height, 12, back);
                if (i == _down)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
                    using (GraphicsPath p = HeroPanel.Rounded(r, 12 * Theme.S)) _press.Paint(g, p, r, Theme.Fg);
                    g.SmoothingMode = SmoothingMode.Default; g.PixelOffsetMode = PixelOffsetMode.Default;
                }
                GamePaint.QuestBadge(g, new RectangleF(r.Left + pad, r.Top + (r.Height - d) / 2f, d, d), q, back);
                int x = r.Left + pad + d + gap, py = y + bh + Theme.Px(2);
                string name = full ? q.Text : q.Short;
                Font nf = UI.FitFont(g, name, room, Theme.Base, Theme.Small);   // narrow boxes: smaller letters before a cut
                TextRenderer.DrawText(g, name, nf, new Rectangle(x, nf == Theme.Base ? y : y + (bh - sh) / 2, room, bh), q.Missed ? Theme.Muted : Theme.Fg,
                                      GamePaint.Flags | TextFormatFlags.EndEllipsis);
                // what's left of a time quest is shorter than "3h 05m of 4h" (the ring shows how far it is; the hover text has both)
                string prog = q.IsTime && !q.Done && !q.Missed ? Game.Span(Math.Max(60, q.Target - q.Progress)) + " to go" : q.ProgressText;
                if (q.Bonus && Width1(g, "Bonus · " + prog, Theme.Small) <= room) prog = "Bonus · " + prog;   // the XP is in the heading and the hover text
                Color c = q.Done ? Theme.Good : Theme.Muted;
                TextRenderer.DrawText(g, prog, Theme.Small, new Rectangle(x, py, room, sh), c, GamePaint.Flags | TextFormatFlags.EndEllipsis);
            }
        }

        static int Width1(Graphics g, string s, Font f) { return TextRenderer.MeasureText(g, s, f, Size.Empty, GamePaint.Flags).Width; }

        // ---------------------------------------------------------------- the tray pop-up's rows
        public static int RowHeight() { return SmallH() + Theme.Px(10); }

        /// <summary>Draw quests as rows into r, for the tray pop-up: a dot that fills as the quest gets done, the quest and
        /// how far it is.</summary>
        public static void PaintRows(Graphics g, Rectangle r, List<Quest> quests, Color bg)
        {
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, r);
            int rh = RowHeight(), sh = SmallH(), cs = Theme.Px(14);
            if (quests.Count == 0)
            {
                TextRenderer.DrawText(g, "No quests yet", Theme.Small, new Point(r.Left, r.Top + (rh - sh) / 2), Theme.Muted, GamePaint.Flags);
                return;
            }
            for (int i = 0; i < quests.Count; i++)
            {
                Quest q = quests[i];
                int y = r.Top + i * rh, ty = y + (rh - sh) / 2, x = r.Left + cs + Theme.Px(8);
                GamePaint.QuestDot(g, new RectangleF(r.Left, y + (rh - cs) / 2, cs, cs), q);
                Size rs = TextRenderer.MeasureText(g, q.ProgressText, Theme.Small, Size.Empty, GamePaint.Flags);
                TextRenderer.DrawText(g, q.ProgressText, Theme.Small, new Point(r.Right - rs.Width, ty), q.Done ? Theme.Good : Theme.Muted, GamePaint.Flags);
                TextRenderer.DrawText(g, q.Text, Theme.Small, new Rectangle(x, ty, Math.Max(0, r.Right - rs.Width - Theme.Px(8) - x), sh),
                                      q.Done || q.Missed ? Theme.Muted : Theme.Fg, GamePaint.Flags | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
