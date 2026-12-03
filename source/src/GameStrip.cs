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
        readonly ToolTip _tip = new ToolTip { InitialDelay = 300, AutoPopDelay = 15000, ShowAlways = true };
        string _tipText;
        Rectangle _flameZone, _levelZone, _questZone;
        readonly Timer _anim = new Timer { Interval = 16 };
        readonly Stopwatch _animClock = new Stopwatch();
        bool _popFlame, _popLevel;
        const double AnimMs = 1100;

        public event Action Clicked;
        public GameState State { get { return _s; } }
        public bool Animating { get { return _anim.Enabled; } }

        public GameStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            TabStop = false;
            _anim.Tick += delegate
            {
                if (_animClock.Elapsed.TotalMilliseconds >= AnimMs) { _anim.Stop(); _popFlame = _popLevel = false; }
                Invalidate();
            };
            Height = Theme.Px(30);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _anim.Dispose(); _tip.Dispose(); }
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
                if (s.Level > old.Level) Pop(false, true);
            }
            Layout2();
            Invalidate();
        }

        public void Pop(bool flame, bool level)
        {
            _popFlame |= flame; _popLevel |= level;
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
            g.Clear(Theme.Bg);
            if (_s == null) return;
            double t = _anim.Enabled ? Math.Min(1, _animClock.Elapsed.TotalMilliseconds / AnimMs) : 1;
            int h = ClientSize.Height;

            // flame + streak number
            float bounce = _popFlame ? (float)(Math.Sin(Math.PI * Math.Min(1, t * 1.6)) * 0.45) : 0;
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
                    TextRenderer.DrawText(g, "+1", Theme.BaseBold, new Point(_flameZone.Right - p.Width / 2, (int)(h / 2 - p.Height - t * Theme.Px(6)) + Theme.Px(6)), c, GamePaint.Flags);
            }

            // level pill + XP bar
            Size pill = GamePaint.PillSize(g, _s.Level);
            float glow = _popLevel ? (float)Math.Sin(Math.PI * t) : 0;
            var pr = new Rectangle(_levelZone.Left, (h - pill.Height) / 2, pill.Width, pill.Height);
            GamePaint.Pill(g, pr, _s.Level, glow);
            if (!_compact)
            {
                int bh = Theme.Px(6);
                GamePaint.BarXp(g, new RectangleF(pr.Right + Theme.Px(8), (h - bh) / 2f, Theme.Px(64), bh), _s.LevelFraction);
            }

            // quest dots
            int dot = Theme.Px(10), gap = Theme.Px(5);
            int qi = 0;
            foreach (Quest q in _s.Quests)
            {
                if (q.Bonus) continue;
                GamePaint.Check(g, new RectangleF(_questZone.Left + qi * (dot + gap), (h - dot) / 2f, dot, dot), q.Done);
                qi++;
            }
            Quest bq = _s.BonusQuest;
            if (bq != null)
            {
                int bd = Theme.Px(8);
                float bx = _questZone.Left + qi * (dot + gap) - gap + Theme.Px(8);
                GamePaint.Check(g, new RectangleF(bx, (h - bd) / 2f, bd, bd), bq.Done);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_s == null) return;
            string text = _flameZone.Contains(e.Location) ? GamePaint.StreakTip(_s)
                        : _levelZone.Contains(e.Location) ? GamePaint.LevelTip(_s)
                        : _questZone.Contains(e.Location) ? GamePaint.QuestTip(_s) : "Your progress: click for quests and badges";
            if (text != _tipText) { _tipText = text; _tip.SetToolTip(this, text); }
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

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var h = Clicked;
            if (e.Button == MouseButtons.Left && h != null) h();
        }
    }

    /// <summary>Today's quests as rows: a check, the quest, a progress bar and its XP. Compact rows (the tray pop-up) skip the bar.</summary>
    public sealed class QuestList : Control
    {
        List<Quest> _quests = new List<Quest>();
        readonly bool _compact;

        public QuestList(bool compact)
        {
            _compact = compact;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        public List<Quest> Quests { get { return _quests; } }

        public void SetQuests(List<Quest> quests)
        {
            _quests = quests ?? new List<Quest>();
            int h = PreferredHeightNow();
            if (Height != h) Height = h;
            Invalidate();
        }

        public static int RowHeight(bool compact)
        {
            int bh = TextRenderer.MeasureText("Ag", Theme.Base, Size.Empty, GamePaint.Flags).Height;
            int sh = TextRenderer.MeasureText("Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height;
            return compact ? sh + Theme.Px(10) : bh + sh + Theme.Px(20);
        }

        public int PreferredHeightNow() { return Math.Max(1, _quests.Count) * RowHeight(_compact); }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintRows(e.Graphics, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), _quests, _compact, Theme.Bg);
        }

        /// <summary>Draw quest rows into r (shared with the tray pop-up, which paints them itself).</summary>
        public static void PaintRows(Graphics g, Rectangle r, List<Quest> quests, bool compact, Color bg)
        {
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, r);
            int rh = RowHeight(compact);
            Font main = compact ? Theme.Small : Theme.Base;
            int mh = TextRenderer.MeasureText(g, "Ag", main, Size.Empty, GamePaint.Flags).Height;
            int sh = TextRenderer.MeasureText(g, "Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height;
            if (quests.Count == 0)
            {
                TextRenderer.DrawText(g, "No quests yet", Theme.Small, new Point(r.Left, r.Top + (rh - sh) / 2), Theme.Muted, GamePaint.Flags);
                return;
            }
            for (int i = 0; i < quests.Count; i++)
            {
                Quest q = quests[i];
                int y = r.Top + i * rh;
                int cs = compact ? Theme.Px(14) : Theme.Px(22);
                int cy = compact ? y + (rh - cs) / 2 : y + Theme.Px(8);
                GamePaint.Check(g, new RectangleF(r.Left, cy, cs, cs), q.Done);
                int x = r.Left + cs + Theme.Px(compact ? 8 : 12);
                string xp = "+" + q.Xp + " XP";
                Size xs = TextRenderer.MeasureText(g, xp, Theme.Small, Size.Empty, GamePaint.Flags);
                if (compact)
                {
                    string right = q.Done ? "Done" : q.ProgressText;
                    Size rs = TextRenderer.MeasureText(g, right, Theme.Small, Size.Empty, GamePaint.Flags);
                    int ty = y + (rh - mh) / 2;
                    TextRenderer.DrawText(g, right, Theme.Small, new Point(r.Right - rs.Width, ty), q.Done ? Theme.Good : Theme.Muted, GamePaint.Flags);
                    TextRenderer.DrawText(g, q.Text, main, new Rectangle(x, ty, Math.Max(0, r.Right - rs.Width - Theme.Px(8) - x), mh),
                                          q.Done ? Theme.Muted : Theme.Fg, GamePaint.Flags | TextFormatFlags.EndEllipsis);
                }
                else
                {
                    int ty = y + Theme.Px(8) + (cs - mh) / 2;
                    TextRenderer.DrawText(g, xp, Theme.Small, new Point(r.Right - xs.Width, ty + (mh - sh) / 2), q.Done ? Theme.Good : Theme.Muted, GamePaint.Flags);
                    if (q.Bonus)
                    {
                        // a small muted tag: this one is optional (a level-30 perk)
                        const string tag = "BONUS";
                        Size ts = TextRenderer.MeasureText(g, tag, Theme.Small, Size.Empty, GamePaint.Flags);
                        var tr = new Rectangle(x, ty + (mh - ts.Height) / 2 - Theme.Px(1), ts.Width + Theme.Px(10), ts.Height + Theme.Px(2));
                        SmoothingMode old = g.SmoothingMode;
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (var tb = new SolidBrush(Theme.Hover))
                        using (GraphicsPath tp = HeroPanel.Rounded(tr, tr.Height / 2f))
                            g.FillPath(tb, tp);
                        g.SmoothingMode = old;
                        TextRenderer.DrawText(g, tag, Theme.Small, new Point(tr.X + Theme.Px(5), tr.Y + Theme.Px(1)), Theme.Muted, GamePaint.Flags);
                        x = tr.Right + Theme.Px(8);
                    }
                    TextRenderer.DrawText(g, q.Text, main, new Rectangle(x, ty, Math.Max(0, r.Right - xs.Width - Theme.Px(12) - x), mh),
                                          Theme.Fg, GamePaint.Flags | TextFormatFlags.EndEllipsis);
                    string prog = q.ProgressText;
                    Size ps = TextRenderer.MeasureText(g, prog, Theme.Small, Size.Empty, GamePaint.Flags);
                    int by = ty + mh + Theme.Px(6);
                    int barRight = r.Right - Math.Max(ps.Width, Theme.Px(96)) - Theme.Px(12);
                    GamePaint.Bar(g, new RectangleF(x, by + (sh - Theme.Px(5)) / 2f, Math.Max(Theme.Px(20), barRight - x), Theme.Px(5)), q.Fraction, q.Done ? Theme.Good : Theme.Accent);
                    TextRenderer.DrawText(g, prog, Theme.Small, new Point(r.Right - ps.Width, by), q.Done ? Theme.Good : Theme.Muted, GamePaint.Flags);
                }
            }
        }
    }
}
