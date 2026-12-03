using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>Drawing for the game bits: the streak flame, badge medals, bars and the level pill.</summary>
    public static partial class GamePaint
    {
        public const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        const string IconFont = "Segoe MDL2 Assets";

        public static Color TierColor(int tier)
        {
            switch (tier)
            {
                case 1: return Color.FromArgb(196, 122, 58);    // bronze
                case 2: return Color.FromArgb(143, 158, 176);   // silver
                case 3: return Color.FromArgb(226, 166, 18);    // gold
                case 4: return Color.FromArgb(124, 108, 240);   // platinum
                case 5: return Color.FromArgb(0, 196, 222);     // diamond
                case 6: return Color.FromArgb(22, 170, 110);    // master: emerald
                case 7: return Color.FromArgb(224, 46, 72);     // legend: crimson (its medal gets a gold ring)
                case Game.SpecialTier: return Color.FromArgb(226, 84, 150);   // special: one-off, seasonal and secret badges
            }
            return Theme.Muted;
        }

        /// <summary>Flame colours by streak step (Game.FlameTier): orange, gold at 7, blue at 30, purple at 100; grey until today counts.</summary>
        public static void FlameColors(int tier, bool lit, out Color outer, out Color inner)
        {
            if (!lit || tier <= 0) { outer = Theme.Blend(Theme.Fg, Theme.Bg, 0.30); inner = Theme.Blend(Theme.Fg, Theme.Bg, 0.12); return; }
            switch (tier)
            {
                case 3: outer = Color.FromArgb(234, 170, 8); inner = Color.FromArgb(254, 232, 140); break;
                case 4: outer = Color.FromArgb(59, 130, 246); inner = Color.FromArgb(191, 219, 254); break;
                case 5: outer = Color.FromArgb(168, 85, 247); inner = Color.FromArgb(233, 213, 255); break;
                default: outer = Color.FromArgb(249, 115, 22); inner = Color.FromArgb(253, 210, 120); break;
            }
        }

        /// <summary>A flame filling r (about 4:5, taller than wide).</summary>
        public static void DrawFlame(Graphics g, RectangleF r, Color outer, Color inner)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Func<float, float, PointF> P = (x, y) => new PointF(r.Left + x * r.Width, r.Top + y * r.Height);
            using (var path = new GraphicsPath())
            {
                path.AddBezier(P(0.50f, 0.00f), P(0.64f, 0.18f), P(0.94f, 0.36f), P(0.94f, 0.64f));
                path.AddBezier(P(0.94f, 0.64f), P(0.94f, 0.87f), P(0.74f, 1.00f), P(0.50f, 1.00f));
                path.AddBezier(P(0.50f, 1.00f), P(0.26f, 1.00f), P(0.06f, 0.87f), P(0.06f, 0.64f));
                path.AddBezier(P(0.06f, 0.64f), P(0.06f, 0.47f), P(0.17f, 0.35f), P(0.27f, 0.27f));
                path.AddBezier(P(0.27f, 0.27f), P(0.29f, 0.39f), P(0.35f, 0.45f), P(0.41f, 0.47f));
                path.AddBezier(P(0.41f, 0.47f), P(0.39f, 0.30f), P(0.43f, 0.13f), P(0.50f, 0.00f));
                path.CloseFigure();
                using (var b = new SolidBrush(outer)) g.FillPath(b, path);
            }
            using (var path = new GraphicsPath())
            {
                path.AddBezier(P(0.50f, 0.44f), P(0.61f, 0.56f), P(0.73f, 0.67f), P(0.73f, 0.79f));
                path.AddBezier(P(0.73f, 0.79f), P(0.73f, 0.91f), P(0.63f, 0.97f), P(0.50f, 0.97f));
                path.AddBezier(P(0.50f, 0.97f), P(0.37f, 0.97f), P(0.27f, 0.91f), P(0.27f, 0.79f));
                path.AddBezier(P(0.27f, 0.79f), P(0.27f, 0.67f), P(0.39f, 0.56f), P(0.50f, 0.44f));
                path.CloseFigure();
                using (var b = new SolidBrush(inner)) g.FillPath(b, path);
            }
            g.SmoothingMode = old;
        }

        /// <summary>Segoe MDL2 Assets icons, by the names the badge table uses (CoreBadges.cs).</summary>
        static readonly Dictionary<string, string> Glyphs = new Dictionary<string, string>
        {
            { "clock", "\uE823" }, { "work", "\uE821" }, { "calendar", "\uE787" }, { "stopwatch", "\uE916" }, { "moon", "\uE708" },
            { "sun", "\uE706" }, { "compass", "\uE909" }, { "game", "\uE7FC" }, { "target", "\uE81D" }, { "flag", "\uE7C1" },
            { "keyboard", "\uE765" }, { "star", "\uE734" }, { "gauge", "\uEC48" }, { "briefcase", "\uEB4E" }, { "chart", "\uE9D2" },
            { "home", "\uE80F" }, { "bolt", "\uE945" }, { "sparkle", "\uF133" }, { "cup", "\uEC32" }, { "pizza", "\uED56" },
            { "heartbeat", "\uE95E" }, { "timer", "\uEC92" }, { "bulb", "\uEA80" }, { "eye", "\uE7B3" }, { "power", "\uE7E8" },
            { "clockcheck", "\uECC5" }, { "sync", "\uE895" }, { "like", "\uE8E1" }, { "smile", "\uE76E" }, { "tools", "\uEC7A" },
            { "grid", "\uE80A" }, { "checklist", "\uEADF" }, { "leaf", "\uEC0A" }, { "ribbon", "\uEB95" }, { "swap", "\uE8AB" },
            { "cap", "\uE7BE" }, { "palette", "\uE790" }, { "pin", "\uE707" }, { "trend", "\uEAFC" }, { "layers", "\uE81E" },
            { "shield", "\uEC1B" }, { "puzzle", "\uEA86" }, { "heart", "\uEB51" }, { "shuffle", "\uE8B1" }, { "globe", "\uE774" },
            { "doc", "\uE8A5" }, { "save", "\uE74E" }, { "code", "\uE943" }, { "terminal", "\uE756" }, { "calc", "\uE8EF" },
            { "pencil", "\uE70F" }, { "brush", "\uE771" }, { "music", "\uE8D6" }, { "chat", "\uE8BD" }, { "people", "\uE716" },
            { "globe2", "\uE12B" }, { "tv", "\uE7F4" }, { "gear", "\uE713" }, { "library", "\uE8F1" }, { "repeat", "\uE8EB" },
            { "cart", "\uE7BF" }, { "keyboard2", "\uE1E4" }, { "hand", "\uF271" }, { "mouse", "\uE962" }, { "updown", "\uE8CB" },
            { "play", "\uE768" }, { "taskview", "\uE7C4" }, { "up", "\uE7B5" }, { "letters", "\uE8C1" }, { "headphones", "\uE7F6" },
            { "check", "\uE930" }, { "starfill", "\uE735" }, { "bank", "\uE825" }, { "recycle", "\uE7AD" }, { "thermo", "\uE9CA" },
            { "warn", "\uE7BA" }, { "bell", "\uEA8F" }, { "question", "\uE9CE" }, { "key", "\uE8D7" }, { "x", "\uEA39" },
            { "tag", "\uE8EC" }, { "list", "\uE9D5" },
            { "robot", "\uE99A" }, { "mail", "\uE715" }, { "book", "\uE736" }, { "camera", "\uE722" }, { "mic", "\uE720" },
            { "video", "\uE714" }, { "cube", "\uF158" }, { "copy", "\uE8C8" }, { "cloud", "\uE753" }, { "news", "\uE8A1" },
            { "folder", "\uF12B" }, { "shop", "\uE719" }, { "error", "\uE783" },
        };

        public static bool HasGlyph(string glyph) { return glyph == "flame" || Glyphs.ContainsKey(glyph); }

        public static string GlyphChar(string glyph)
        {
            string c;
            return glyph != null && Glyphs.TryGetValue(glyph, out c) ? c : "\uE734";   // star
        }

        /// <summary>Space a medal's glow takes outside its circle, so callers can leave room.</summary>
        public static float GlowPad(float medal) { return medal * 0.17f; }

        /// <summary>A faint halo plus a thin ring in the tier colour, marking an earned medal.</summary>
        static void DrawGlow(Graphics g, RectangleF r, Color c)
        {
            float pad = GlowPad(r.Width);
            int steps = 5;
            for (int i = steps; i >= 1; i--)
            {
                float grow = pad * i / steps;
                int a = (int)((Theme.Dark ? 75 : 60) * (steps - i + 1) / (float)steps);
                using (var b = new SolidBrush(Color.FromArgb(a, c)))
                    g.FillEllipse(b, r.X - grow, r.Y - grow, r.Width + grow * 2, r.Height + grow * 2);
            }
            float gap = Math.Max(1.5f, r.Width * 0.05f), w = Math.Max(1.2f, r.Width * 0.032f);
            using (var p = new Pen(Color.FromArgb(Theme.Dark ? 210 : 190, c), w))
                g.DrawEllipse(p, r.X - gap, r.Y - gap, r.Width + gap * 2, r.Height + gap * 2);
        }

        /// <summary>A badge medal: tier-coloured when earned (tier > 0), grey when locked.</summary>
        public static void DrawMedal(Graphics g, RectangleF r, string glyph, int tier, bool glow = false)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color c = tier > 0 ? TierColor(tier) : Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.16 : 0.10);
            if (glow && tier > 0) DrawGlow(g, r, c);
            Color top = tier > 0 ? Theme.Blend(Color.White, c, 0.30) : c;
            using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), top, c, LinearGradientMode.Vertical))
                g.FillEllipse(b, r);
            if (tier > 0)
            {
                float inset = r.Width * 0.09f;
                bool legend = tier == Game.TopTier;   // the top tier: a gold ring instead of the white one
                using (var p = new Pen(legend ? Color.FromArgb(235, TierColor(3)) : Color.FromArgb(110, Color.White), Math.Max(1f, r.Width * (legend ? 0.05f : 0.035f))))
                    g.DrawEllipse(p, r.X + inset, r.Y + inset, r.Width - inset * 2, r.Height - inset * 2);
            }
            Color fg = tier > 0 ? Color.White : Theme.Blend(Theme.Fg, Theme.Bg, 0.42);
            if (glyph == "flame")
            {
                float fw = r.Width * 0.40f, fh = r.Height * 0.50f;
                Color inner = tier > 0 ? Theme.Blend(Color.White, c, 0.35) : Theme.Blend(Theme.Fg, Theme.Bg, 0.20);
                DrawFlame(g, new RectangleF(r.X + (r.Width - fw) / 2, r.Y + (r.Height - fh) / 2, fw, fh), fg, inner);
            }
            else
            {
                using (var f = new Font(IconFont, Math.Max(6f, r.Height * 0.42f), GraphicsUnit.Pixel))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var b = new SolidBrush(fg))
                {
                    System.Drawing.Text.TextRenderingHint th = g.TextRenderingHint;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    g.DrawString(GlyphChar(glyph), f, b, new RectangleF(r.X, r.Y + r.Height * 0.02f, r.Width, r.Height), sf);
                    g.TextRenderingHint = th;
                }
            }
            g.SmoothingMode = old;
        }

        public static void Bar(Graphics g, RectangleF r, double fraction, Color fill)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float rad = r.Height / 2;
            using (var track = new SolidBrush(Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.14 : 0.09)))
            using (GraphicsPath p = HeroPanel.Rounded(r, rad))
                g.FillPath(track, p);
            float w = (float)(r.Width * Math.Max(0, Math.Min(1, fraction)));
            if (w > 0.5f)
            {
                using (var b = new SolidBrush(fill))
                using (GraphicsPath p = HeroPanel.Rounded(new RectangleF(r.X, r.Y, Math.Max(w, Math.Min(r.Width, r.Height)), r.Height), rad))
                    g.FillPath(b, p);
            }
            g.SmoothingMode = old;
        }

        public static Size PillSize(Graphics g, int level)
        {
            Size t = TextRenderer.MeasureText(g, "Lv " + level, Theme.BaseBold, Size.Empty, Flags);
            return new Size(t.Width + Theme.Px(14), t.Height + Theme.Px(4));
        }

        public static void Pill(Graphics g, Rectangle r, int level, float glow)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Brush b = BrushFor(Stops(ColorKey), r, glow))   // the game colour (GameRewards.cs)
            using (GraphicsPath p = HeroPanel.Rounded(r, r.Height / 2f))
                g.FillPath(b, p);
            g.SmoothingMode = old;
            TextRenderer.DrawText(g, "Lv " + level, Theme.BaseBold, r, XpText, Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        /// <summary>A round check: filled green with a tick when done, an empty ring otherwise.</summary>
        public static void Check(Graphics g, RectangleF r, bool done)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (done)
            {
                using (var b = new SolidBrush(Theme.Good)) g.FillEllipse(b, r);
                using (var p = new Pen(Theme.Dark ? Theme.Bg : Color.White, Math.Max(1.5f, r.Width * 0.13f)))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    g.DrawLines(p, new[]
                    {
                        new PointF(r.X + r.Width * 0.28f, r.Y + r.Height * 0.52f),
                        new PointF(r.X + r.Width * 0.44f, r.Y + r.Height * 0.67f),
                        new PointF(r.X + r.Width * 0.73f, r.Y + r.Height * 0.36f)
                    });
                }
            }
            else
            {
                using (var p = new Pen(Theme.Border, Math.Max(1.5f, r.Width * 0.09f)))
                    g.DrawEllipse(p, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
            }
            g.SmoothingMode = old;
        }

        public static string Days(int n) { return n + (n == 1 ? " day" : " days"); }

        /// <summary>The flame's hover text.</summary>
        public static string StreakTip(GameState s)
        {
            string head = s.Streak == 0 ? (s.TodayCounts ? "Streak started today!" : "No streak yet. Finish a daily quest to start one.")
                : s.TodayCounts ? Days(s.Streak) + " streak. Today counts!"
                : Days(s.Streak) + " streak. Finish a quest today to keep it going.";
            return head + "\nBest: " + Days(s.BestStreak) + "\nFreezes: " + s.Freezes + " of " + s.FreezeMax
                 + " (you earn one every " + Game.FreezeEvery + " days; it saves your streak on a missed day)";
        }

        public static string LevelTip(GameState s)
        {
            return "Level " + s.Level + ": " + Game.Num(s.Xp - s.LevelStart) + " of " + Game.Num(s.NextLevel - s.LevelStart) + " XP to level " + (s.Level + 1)
                 + "\n+" + Game.Num(s.TodayXp) + " XP today · " + Game.Num(s.Xp) + " XP in all"
                 + (s.NextReward != null ? "\nNext reward: " + s.NextReward.Name + " at level " + s.NextReward.Level : "");
        }

        public static string QuestTip(GameState s)
        {
            var sb = new System.Text.StringBuilder("Today's quests (" + s.QuestsDoneToday + " of " + s.MainQuestCount + " done):");
            foreach (Quest q in s.Quests)
                sb.Append("\n").Append(q.Done ? "✓ " : "○ ").Append(q.Bonus ? "Bonus: " : "").Append(q.Text).Append(q.Done ? "" : "  (" + q.ProgressText + ")").Append("  +").Append(q.Xp).Append(" XP");
            return sb.ToString();
        }

        /// <summary>The evening reminder in the tray pop-up, or null.</summary>
        public static string Nudge(GameState s, DateTime now)
        {
            if (s == null || s.TodayCounts || s.Streak < 1 || now.Hour < 18) return null;
            return "Finish 1 quest to keep your " + s.Streak + "-day streak";
        }
    }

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

    /// <summary>Every achievement as a card (best tier earned, tier pips, progress toward the next tier), under
    /// foldable section headings, with a "Closest to unlocking" row on top. Secret badges show as "???" until earned.</summary>
    public sealed class BadgeGrid : Control
    {
        public sealed class FamilyView
        {
            public string Family, Name, Glyph, Section;
            public bool Secret, NoDate;
            public List<Badge> Tiers = new List<Badge>();
            public Badge Best { get { Badge b = null; foreach (Badge t in Tiers) if (t.Earned) b = t; return b; } }
            public Badge Next { get { foreach (Badge t in Tiers) if (!t.Earned) return t; return null; } }
            public bool Hidden { get { return Secret && Best == null; } }   // a secret not found yet
        }

        /// <summary>One thing on the grid: a section heading or a card.</summary>
        sealed class Item { public string Section; public int Family = -1; public Rectangle Rect; }

        public const string ClosestSection = "Closest to unlocking";
        static readonly HashSet<string> Folded = new HashSet<string>();   // remembered while the app runs

        List<FamilyView> _families = new List<FamilyView>();
        readonly List<int> _closest = new List<int>();
        List<Item> _items = new List<Item>();
        int _layoutWidth = -1, _contentH = 1, _offset;
        bool _syncing;   // Items() is setting the bar up: its ValueChanged is not the user scrolling
        readonly VScrollBar _bar = new VScrollBar { Dock = DockStyle.Right, Visible = false, TabStop = false };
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
            _bar.HandleCreated += delegate { Theme.DarkControl(_bar); };
        }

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
            int lines = SystemInformation.MouseWheelScrollLines;
            int step = lines < 0 ? ClientSize.Height : Math.Max(1, lines) * Theme.Px(20);   // -1 = a page per notch
            ScrollOffset = _offset - e.Delta * step / 120;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }

        public List<FamilyView> Families { get { return _families; } }
        /// <summary>Indexes into Families of the cards in the "Closest to unlocking" row.</summary>
        public List<int> Closest { get { return _closest; } }

        public static List<FamilyView> Group(List<Badge> badges)
        {
            var list = new List<FamilyView>();
            var byId = new Dictionary<string, FamilyView>();
            foreach (Badge b in badges)
            {
                FamilyView f;
                if (!byId.TryGetValue(b.Family, out f))
                {
                    f = new FamilyView { Family = b.Family, Name = b.Name, Glyph = b.Glyph, Section = b.Section ?? "Other", Secret = b.Secret, NoDate = b.NoDate };
                    byId[b.Family] = f; list.Add(f);
                }
                f.Tiers.Add(b);
            }
            return list;
        }

        public void SetBadges(List<Badge> badges)
        {
            _families = Group(badges);
            _closest.Clear();
            var near = new List<int>();
            for (int i = 0; i < _families.Count; i++)
            {
                FamilyView f = _families[i];
                Badge n = f.Next;
                if (f.Secret || f.NoDate || n == null || n.Fraction <= 0 || n.Fraction >= 1) continue;
                near.Add(i);
            }
            near.Sort((a, b) => _families[b].Next.Fraction.CompareTo(_families[a].Next.Fraction));
            for (int i = 0; i < near.Count && i < 4; i++) _closest.Add(near[i]);
            _tipFor = -2;
            Relayout();
        }

        static int CardH() { return Theme.Px(82); }
        static int Gap() { return Theme.Px(10); }
        static int HeadH() { return TextRenderer.MeasureText("Ag", Theme.BaseBold, Size.Empty, GamePaint.Flags).Height + Theme.Px(14); }
        static int Columns(int width) { return Math.Max(1, (width + Gap()) / (Theme.Px(250) + Gap())); }

        public bool IsFolded(string section) { return Folded.Contains(section); }

        public void ToggleSection(string section)
        {
            if (!Folded.Remove(section)) Folded.Add(section);
            Relayout();
        }

        /// <summary>The sections in order, each with the indexes of its families.</summary>
        List<KeyValuePair<string, List<int>>> Sections()
        {
            var r = new List<KeyValuePair<string, List<int>>>();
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
            foreach (var sec in Sections())
            {
                items.Add(new Item { Section = sec.Key, Rect = new Rectangle(0, y, width, HeadH()) });
                y += HeadH();
                if (!Folded.Contains(sec.Key))
                {
                    for (int k = 0; k < sec.Value.Count; k++)
                        items.Add(new Item { Section = sec.Key, Family = sec.Value[k], Rect = new Rectangle(k % cols * (cw + Gap()), y + k / cols * (CardH() + Gap()), cw, CardH()) });
                    int rows = (sec.Value.Count + cols - 1) / cols;
                    y += rows * CardH() + Math.Max(0, rows - 1) * Gap() + Theme.Px(14);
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
            if (need) { w = Math.Max(1, full - SystemInformation.VerticalScrollBarWidth); items = LayoutItems(w, out h); }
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
            if (_bar.Visible != need) _bar.Visible = need;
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
            DrawChevronAt(g, r.Left + Theme.Px(6), cy, Theme.Px(4), !folded, Theme.Muted);
            int x = r.Left + Theme.Px(18);
            Size ns = TextRenderer.MeasureText(g, it.Section, Theme.BaseBold, Size.Empty, GamePaint.Flags);
            TextRenderer.DrawText(g, it.Section, Theme.BaseBold, new Point(x, cy - bh / 2), Theme.Fg, GamePaint.Flags);
            string count = it.Section == ClosestSection ? "almost there" : earned + " of " + total;
            TextRenderer.DrawText(g, count, Theme.Small, new Point(x + ns.Width + Theme.Px(8), cy - sh / 2 + Theme.Px(1)), Theme.Muted, GamePaint.Flags);
            using (var pen = new Pen(Theme.Grid, Math.Max(1f, Theme.S)))
            {
                Size cs = TextRenderer.MeasureText(g, count, Theme.Small, Size.Empty, GamePaint.Flags);
                int lx = x + ns.Width + Theme.Px(8) + cs.Width + Theme.Px(10);
                if (lx < r.Right) g.DrawLine(pen, lx, cy, r.Right, cy);
            }
        }

        static void DrawChevronAt(Graphics g, int x, int cy, int s, bool open, Color c)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(c, Math.Max(1.5f, 1.6f * Theme.S)))
            {
                if (open) g.DrawLines(pen, new[] { new PointF(x - s, cy - s / 2f), new PointF(x, cy + s / 2f), new PointF(x + s, cy - s / 2f) });
                else g.DrawLines(pen, new[] { new PointF(x - s / 2f, cy - s), new PointF(x + s / 2f, cy), new PointF(x - s / 2f, cy + s) });
            }
            g.SmoothingMode = old;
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
            GamePaint.DrawMedal(g, new RectangleF(r.Left + Theme.Px(12), r.Top + (r.Height - ms) / 2f, ms, ms), hidden ? "question" : f.Glyph, best == null ? 0 : best.Tier, true);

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
            string name = hidden ? "???" : f.Name;
            Size ns = TextRenderer.MeasureText(g, name, Theme.BaseBold, Size.Empty, GamePaint.Flags);
            TextRenderer.DrawText(g, name, Theme.BaseBold, new Rectangle(x, y, Math.Max(0, right - pipsW - Theme.Px(8) - x), bh), Theme.Fg, GamePaint.Flags | TextFormatFlags.EndEllipsis);
            if (best != null && best.Tier != Game.SpecialTier && x + ns.Width + Theme.Px(8) < right - pipsW - Theme.Px(40))
                TextRenderer.DrawText(g, best.TierName, Theme.Small, new Point(x + ns.Width + Theme.Px(6), y + (bh - sh) / 2 + Theme.Px(1)), GamePaint.TierColor(best.Tier), GamePaint.Flags);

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
                string when = f.NoDate || best.EarnedDay == null ? "" : " \u00b7 " + Fmt.ShortDay(Fmt.ParseDay(best.EarnedDay));
                string done = (best.Tier == Game.SpecialTier ? "Unlocked" : "All tiers earned") + when;
                TextRenderer.DrawText(g, done, Theme.Small, new Point(x, y), GamePaint.TierColor(best.Tier), GamePaint.Flags);
            }
        }

        /// <summary>Every tier of a family, earned or not (index into Families).</summary>
        public string TipFor(int i)
        {
            if (i < 0 || i >= _families.Count) return null;
            FamilyView f = _families[i];
            if (f.Hidden) return "Secret badge\nIt shows itself when you earn it.";
            var sb = new System.Text.StringBuilder(f.Name);
            foreach (Badge b in f.Tiers)
            {
                sb.Append("\n").Append(b.Earned ? "\u2713 " : "\u25CB ");
                if (b.Tier != Game.SpecialTier) sb.Append(b.TierName).Append(": ");
                sb.Append(b.Text);
                if (b.Earned) sb.Append(f.NoDate ? "" : " (" + Fmt.ShortDay(Fmt.ParseDay(b.EarnedDay)) + ")");
                else if (!(b.Tier == Game.SpecialTier && b.Target <= 1)) sb.Append(" (" + b.ProgressText + ")");
                sb.Append("  +").Append(Game.Num(b.Xp)).Append(" XP");
            }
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

    /// <summary>The player card: level ring, title, XP, streak, hours, top app and three badges. Also saved as a PNG.</summary>
    public sealed class PlayerCardPanel : Control
    {
        PlayerCard _card;
        GameState _state;

        public PlayerCardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            Height = PreferredHeight();
        }

        public PlayerCard Card { get { return _card; } }
        /// <summary>The card frame (a Reward key of kind "frame", checked against the level).</summary>
        public string Frame = "plain";

        public static int PreferredHeight()
        {
            int bh = TextRenderer.MeasureText("Ag", Theme.BaseBold, Size.Empty, GamePaint.Flags).Height;
            int sh = TextRenderer.MeasureText("Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height;
            int mh = TextRenderer.MeasureText("Ag", Theme.Mid, Size.Empty, GamePaint.Flags).Height;
            int top = Theme.Px(18) + mh + Theme.Px(2) + sh + Theme.Px(8) + Theme.Px(8);
            int stats = Theme.Px(16) + bh + Theme.Px(2) + sh;
            int show = Theme.Px(16) + Theme.Px(30);
            return Math.Max(Theme.Px(150), top + stats + show + Theme.Px(18));
        }

        public void SetCard(PlayerCard card, GameState state)
        {
            _card = card; _state = state;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintCard(e.Graphics, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), Theme.Bg);
        }

        /// <summary>The card as an image, for "Save card as image".</summary>
        public Bitmap Render()
        {
            int w = Math.Max(Theme.Px(520), Width), h = PreferredHeight() + Theme.Px(24);
            var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Theme.Bg);
                PaintCard(g, new Rectangle(Theme.Px(12), Theme.Px(12), w - Theme.Px(24), h - Theme.Px(24)), Theme.Bg);
            }
            return bmp;
        }

        void PaintCard(Graphics g, Rectangle r, Color bg)
        {
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, r);
            if (_card == null || _state == null || r.Width < Theme.Px(200)) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle box = new Rectangle(r.Left, r.Top, r.Width - 1, r.Height - 1);
            Color tint = GamePaint.Xp;
            Color c1 = Theme.Blend(tint, Theme.Bg, Theme.Dark ? 0.22 : 0.12), c2 = Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.05 : 0.0);
            using (var lg = new LinearGradientBrush(box, c1, c2, LinearGradientMode.ForwardDiagonal))
            using (GraphicsPath p = HeroPanel.Rounded(box, Theme.Px(14)))
            {
                g.FillPath(lg, p);
                using (var pen = new Pen(Theme.Blend(tint, Theme.Bg, Theme.Dark ? 0.35 : 0.25), Math.Max(1f, Theme.S))) g.DrawPath(pen, p);
            }
            GamePaint.DrawFrame(g, box, Theme.Px(14), Frame);

            int pad = Theme.Px(18);
            int bh = TextRenderer.MeasureText(g, "Ag", Theme.BaseBold, Size.Empty, GamePaint.Flags).Height;
            int sh = TextRenderer.MeasureText(g, "Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height;
            int mh = TextRenderer.MeasureText(g, "Ag", Theme.Mid, Size.Empty, GamePaint.Flags).Height;

            // level ring
            int D = Theme.Px(92), th = Theme.Px(8);
            var ring = new RectangleF(box.Left + pad + th / 2f, box.Top + pad + th / 2f, D - th, D - th);
            using (var track = new Pen(Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.16 : 0.10), th)) g.DrawEllipse(track, ring);
            float sweep = (float)(360 * _state.LevelFraction);
            if (sweep > 0.5f)
                using (Pen arc = GamePaint.XpPen(ring, th))
                {
                    arc.StartCap = arc.EndCap = LineCap.Round;
                    g.DrawArc(arc, ring, -90, sweep);
                }
            g.SmoothingMode = SmoothingMode.None;
            string lv = _state.Level.ToString();
            Size ls = TextRenderer.MeasureText(g, lv, Theme.Big, Size.Empty, GamePaint.Flags);
            Size cap = TextRenderer.MeasureText(g, "LEVEL", Theme.Small, Size.Empty, GamePaint.Flags);
            int cx = box.Left + pad + D / 2, cy = box.Top + pad + D / 2;
            int stack = cap.Height + ls.Height - Theme.Px(4);
            TextRenderer.DrawText(g, "LEVEL", Theme.Small, new Point(cx - cap.Width / 2, cy - stack / 2), Theme.Muted, GamePaint.Flags);
            TextRenderer.DrawText(g, lv, Theme.Big, new Point(cx - ls.Width / 2, cy - stack / 2 + cap.Height - Theme.Px(4)), Theme.Fg, GamePaint.Flags);

            // title, XP line and bar
            int x0 = box.Left + pad + D + Theme.Px(20), right = box.Right - pad;
            int y = box.Top + pad;
            TextRenderer.DrawText(g, _card.Title, Theme.Mid, new Rectangle(x0, y, right - x0, mh), Theme.Fg, GamePaint.Flags | TextFormatFlags.EndEllipsis);
            y += mh + Theme.Px(2);
            string xp = Game.Num(_state.Xp - _state.LevelStart) + " / " + Game.Num(_state.NextLevel - _state.LevelStart) + " XP to level " + (_state.Level + 1);
            string today = "+" + Game.Num(_state.TodayXp) + " XP today";
            Size tsz = TextRenderer.MeasureText(g, today, Theme.Small, Size.Empty, GamePaint.Flags);
            TextRenderer.DrawText(g, xp, Theme.Small, new Rectangle(x0, y, right - x0 - tsz.Width - Theme.Px(8), sh), Theme.Muted, GamePaint.Flags | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, today, Theme.Small, new Point(right - tsz.Width, y), Theme.Good, GamePaint.Flags);
            y += sh + Theme.Px(8);
            GamePaint.BarXp(g, new RectangleF(x0, y, right - x0, Theme.Px(8)), _state.LevelFraction);
            y += Theme.Px(8) + Theme.Px(16);

            // stats: streak, hours, top app, badges
            string[] vals =
            {
                GamePaint.Days(_state.Streak),
                _card.TotalSeconds >= 36000 ? Game.Num(_card.TotalSeconds / 3600) + "h" : Fmt.Dur(_card.TotalSeconds),
                _card.TopApp ?? "—",
                _card.BadgesEarned + " of " + _card.BadgesTotal
            };
            string[] labels = { "streak · best " + _state.BestStreak, "tracked", "top app", "badges" };
            int cols = vals.Length, cw = (right - x0) / cols;
            for (int i = 0; i < cols; i++)
            {
                int sx = x0 + i * cw, tx = sx;
                if (i == 0)
                {
                    Color o, inn;
                    int tier = Game.FlameTier(Math.Max(_state.Streak, _state.TodayCounts ? 1 : 0));
                    GamePaint.FlameColors(tier, _state.TodayCounts || _state.Streak > 0, out o, out inn);
                    GamePaint.DrawFlame(g, new RectangleF(sx, y + Theme.Px(1), Theme.Px(14), Theme.Px(17)), o, inn);
                    tx += Theme.Px(19);
                }
                TextRenderer.DrawText(g, vals[i], Theme.BaseBold, new Rectangle(tx, y, cw - (tx - sx) - Theme.Px(6), bh), Theme.Fg, GamePaint.Flags | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, labels[i], Theme.Small, new Rectangle(sx, y + bh + Theme.Px(2), cw - Theme.Px(6), sh), Theme.Muted, GamePaint.Flags | TextFormatFlags.EndEllipsis);
            }

            // showcase badges along the bottom, under the ring
            int by = Math.Max(y + bh + sh + Theme.Px(16), box.Top + pad + D + Theme.Px(14));
            int msz = Theme.Px(30), bx = box.Left + pad;
            if (_card.Showcase.Count == 0)
            {
                TextRenderer.DrawText(g, "Badges you earn show up here", Theme.Small, new Point(bx, by + (msz - sh) / 2), Theme.Muted, GamePaint.Flags);
            }
            else
            {
                int slot = (right - bx) / 3;
                for (int i = 0; i < _card.Showcase.Count; i++)
                {
                    Badge b = _card.Showcase[i];
                    int sx = bx + i * slot;
                    GamePaint.DrawMedal(g, new RectangleF(sx, by, msz, msz), b.Glyph, b.Tier);
                    int tx = sx + msz + Theme.Px(8);
                    TextRenderer.DrawText(g, b.Name, Theme.BaseBold, new Rectangle(tx, by + (msz - bh - sh) / 2, slot - msz - Theme.Px(14), bh), Theme.Fg, GamePaint.Flags | TextFormatFlags.EndEllipsis);
                    TextRenderer.DrawText(g, b.TierName, Theme.Small, new Point(tx, by + (msz - bh - sh) / 2 + bh), GamePaint.TierColor(b.Tier), GamePaint.Flags);
                }
            }
            string brand = "Time Tracker" + (_card.Since != null ? " · since " + Fmt.ShortDay(Fmt.ParseDay(_card.Since)) : "");
            Size brs = TextRenderer.MeasureText(g, brand, Theme.Small, Size.Empty, GamePaint.Flags);
            if (_card.Showcase.Count < 3)
                TextRenderer.DrawText(g, brand, Theme.Small, new Point(right - brs.Width, by + (msz - sh) / 2), Theme.Blend(Theme.Fg, Theme.Bg, 0.40), GamePaint.Flags);
        }
    }

    /// <summary>Insights → Progress & badges: the player card, today's quests, every achievement.</summary>
    public sealed class ProgressDialog : DialogBase
    {
        readonly PlayerCardPanel _card;
        readonly QuestList _quests;
        readonly BadgeGrid _badges;
        readonly Label _questHead, _badgeHead, _rewardHead;
        readonly RewardTrack _track;
        readonly RowStyle _trackRow;
        readonly Button _customize;
        readonly Timer _timer = new Timer { Interval = 5000 };

        public PlayerCardPanel CardPanel { get { return _card; } }
        public QuestList QuestControl { get { return _quests; } }
        public BadgeGrid BadgeControl { get { return _badges; } }
        public RewardTrack RewardControl { get { return _track; } }
        public Label RewardHead { get { return _rewardHead; } }

        public ProgressDialog(MainForm app) : base(app, "Progress")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            int row = 0;
            Action<Control, SizeType, float> add = (c, t, v) => { g.Controls.Add(c, 0, row++); g.RowStyles.Add(new RowStyle(t, v)); };

            _card = new PlayerCardPanel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            add(_card, SizeType.Absolute, PlayerCardPanel.PreferredHeight());

            // rewards: the next few things a level unlocks, and the way to the Customize dialog (GameRewards.cs)
            var rh = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, Theme.Px(14), 0, Theme.Px(4)), BackColor = Theme.Bg };
            rh.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            rh.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _rewardHead = UI.MakeLabel("Rewards", Theme.Head, Theme.Fg);
            _rewardHead.Anchor = AnchorStyles.Left;
            _rewardHead.AutoEllipsis = true;
            _customize = UI.MakeButton("Customize…", delegate { App.OpenRewards(); }, false);
            _customize.Anchor = AnchorStyles.Right;
            _customize.Margin = new Padding(Theme.Px(8), 0, 0, 0);
            rh.Controls.Add(_rewardHead, 0, 0);
            rh.Controls.Add(_customize, 1, 0);
            add(rh, SizeType.AutoSize, 0);
            _track = new RewardTrack { Dock = DockStyle.Top, Margin = new Padding(0) };
            add(_track, SizeType.Absolute, RewardTrack.PreferredHeight());
            _trackRow = g.RowStyles[g.RowStyles.Count - 1];

            _questHead = UI.MakeLabel("Today's quests", Theme.Head, Theme.Fg);
            _questHead.Margin = new Padding(0, Theme.Px(16), 0, Theme.Px(6));
            add(_questHead, SizeType.AutoSize, 0);
            _quests = new QuestList(false) { Dock = DockStyle.Top, Margin = new Padding(0) };
            add(_quests, SizeType.AutoSize, 0);

            _badgeHead = UI.MakeLabel("Badges", Theme.Head, Theme.Fg);
            _badgeHead.Margin = new Padding(0, Theme.Px(14), 0, Theme.Px(8));
            add(_badgeHead, SizeType.AutoSize, 0);
            // the grid scrolls itself: at big sizes all the cards together are taller than a window can be (64K px)
            _badges = new BadgeGrid { Dock = DockStyle.Fill, Margin = new Padding(0) };
            _badges.Resize += delegate { FitTrack(); };
            add(_badges, SizeType.Percent, 100);

            var note = DialogUi.Note("XP: 1 a minute (Work 2) · quests 50–75, all three +" + Game.AllQuestsBonus + " · badges " + Game.TierXp[1] + "–" + Game.TierXp[Game.TopTier] + " (one-offs " + Game.TierXp[Game.SpecialTier] + ")"
                + " · focus sessions " + Game.FocusXpPerMinute + " a minute · streaks of 3, 7, 30 and 100 days. A day with a quest done keeps your streak."
                + " Levels unlock looks (Customize…), more streak freezes and, from level " + Game.BonusQuestLevel + ", an optional bonus quest.", Theme.Px(560));
            note.Margin = new Padding(0, Theme.Px(10), 0, 0);
            add(note, SizeType.AutoSize, 0);

            var save = UI.MakeButton("Save card as image…", delegate { SaveCard(); }, false);
            add(DialogUi.Buttons(save, UI.MakeButton("Close", delegate { Close(); }, false)), SizeType.AutoSize, 0);
            Controls.Add(g);

            _timer.Tick += delegate { Fill(); };
            Activated += delegate { Fill(); };
            Fill();
            Rectangle wa = Screen.FromControl(app).WorkingArea;
            // tall enough that the badges keep a good share under the card, rewards and quests
            Place(640, Math.Max(420, Math.Min(900, (int)(wa.Height / Theme.S) - 60)));
            RestoreSize(app.Svc.ProgressSize);
            FormClosing += delegate
            {
                string s = SizeText();
                if (s != null) try { App.Svc.SetProgressSize(s); } catch (Exception ex) { Log.Error("saving progress size failed", ex); }
            };
            _timer.Start();
        }

        /// <summary>The reward track folds away (its row goes to 0; the heading stays) when the badges would get
        /// too little room, as on a short screen at a big window size.</summary>
        public bool TrackShown { get { return _trackRow.Height > 0; } }

        void FitTrack()
        {
            int th = RewardTrack.PreferredHeight(), room = Theme.Px(150);
            if (TrackShown && _badges.Height < room) _trackRow.Height = 0;
            else if (!TrackShown && _badges.Height >= room + th) _trackRow.Height = th;
        }

        public void Fill()
        {
            try
            {
                GameState s = App.Svc.GetGame();
                Look look = App.Svc.GetLook(s);
                GamePaint.ColorKey = look.Color;
                _card.Frame = look.Frame;
                _card.SetCard(App.Svc.GetPlayerCard(s), s);
                _track.SetState(s);
                Reward next = s.NextReward;
                _rewardHead.Text = next != null ? "Rewards · next: " + next.Name + " at level " + next.Level : "Rewards · all " + (Game.Rewards.Length - Game.LookKinds.Length) + " unlocked";
                _quests.SetQuests(s.Quests);
                _questHead.Text = "Today's quests · " + s.QuestsDoneToday + " of " + s.MainQuestCount + " done"
                    + (s.BonusQuest != null && s.BonusQuest.Done ? " · bonus done" : "");
                _badges.SetBadges(s.Badges);
                _badgeHead.Text = "Badges · " + s.BadgesEarned + " of " + s.Badges.Count;
                FitTrack();
            }
            catch (Exception ex) { Log.Error("progress refresh failed", ex); }
        }

        void SaveCard()
        {
            try
            {
                using (var dlg = new SaveFileDialog { Filter = "PNG image (*.png)|*.png", FileName = "TimeTracker-card.png", Title = "Save your player card" })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    using (Bitmap b = _card.Render()) b.Save(dlg.FileName, ImageFormat.Png);
                    App.Svc.NoteCardSaved();
                }
            }
            catch (Exception ex) { Fail(ex); }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Stop();
            _timer.Dispose();
            base.OnFormClosed(e);
        }
    }

    /// <summary>App details: how far the app is toward its next hour milestone (10, 20, 50, 100, 200... hours).</summary>
    public sealed class MilestoneBar : Control
    {
        double _total; int _prev, _next;

        public MilestoneBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            Height = TextRenderer.MeasureText("Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height + Theme.Px(12);
        }

        public void Set(double total, int prev, int next) { _total = total; _prev = prev; _next = next; Invalidate(); }

        public string Caption { get { return _next > 0 ? "Next milestone: " + Game.Num(_next) + " hours" : "Every milestone passed (" + Game.Num(_prev) + " hours)"; } }
        public string Detail { get { return _next > 0 ? Fmt.Dur(_total) + " of " + Game.Num(_next) + "h" : Fmt.Dur(_total); } }
        public double Fraction { get { return _next > 0 ? Math.Min(1, _total / (_next * 3600.0)) : 1; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            int sh = TextRenderer.MeasureText(g, "Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height;
            Size ds = TextRenderer.MeasureText(g, Detail, Theme.Small, Size.Empty, GamePaint.Flags);
            int W = ClientSize.Width;
            TextRenderer.DrawText(g, Caption, Theme.Small, new Rectangle(0, 0, Math.Max(0, W - ds.Width - Theme.Px(8)), sh), Theme.Muted, GamePaint.Flags | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, Detail, Theme.Small, new Point(W - ds.Width, 0), Theme.Muted, GamePaint.Flags);
            GamePaint.Bar(g, new RectangleF(0, sh + Theme.Px(5), Math.Max(1, W - 1), Theme.Px(5)), Fraction, _next > 0 ? Theme.Accent : GamePaint.TierColor(3));
        }
    }

    /// <summary>A short confetti burst over the main window for a level-up or a new badge. Click-through and never
    /// takes focus; it closes itself when the pieces have fallen.</summary>
    public sealed class ConfettiForm : Form
    {
        sealed class Piece { public float X, Y, Vx, Vy, Angle, Spin, W, H, Gravity = 1; public bool Star; public Color Color; }

        static readonly Color Key = Color.FromArgb(255, 0, 255);
        readonly List<Piece> _pieces = new List<Piece>();
        readonly Timer _timer = new Timer { Interval = 16 };
        readonly Stopwatch _clock = new Stopwatch();
        readonly string _style;
        double _last;
        public const double Seconds = 2.4;
        /// <summary>The styles (Reward keys of kind "confetti", CoreRewards.cs).</summary>
        public static readonly string[] Styles = { "classic", "stars", "yours", "fireworks", "goldshower" };

        /// <summary>How long the card naming what you earned stays up (the pieces are gone after Seconds).</summary>
        public const double NewsSeconds = 6;
        readonly List<string> _lines = new List<string>();
        Color _newsColor = Theme.Accent;

        public int Pieces { get { return _pieces.Count; } }
        public string Style { get { return _style; } }
        /// <summary>The card's lines: the top event's title and text, then up to two more titles and "+N more".</summary>
        public List<string> NewsLines { get { return new List<string>(_lines); } }
        /// <summary>Where the card is drawn (empty when there's no news).</summary>
        public Rectangle NewsRect { get { return _lines.Count == 0 ? Rectangle.Empty : CardRect(); } }

        /// <summary>Name what was earned in a small card that stays a few seconds after the burst.</summary>
        public void SetNews(List<GameEvent> news)
        {
            _lines.Clear();
            if (news == null || news.Count == 0) { Invalidate(); return; }
            GameEvent top = news[0];
            _lines.Add(top.Title ?? "");
            _lines.Add(top.Text ?? "");
            for (int i = 1; i < news.Count && i < 3; i++) _lines.Add(news[i].Title ?? "");
            if (news.Count > 3) _lines.Add("+" + (news.Count - 3) + " more");
            _newsColor = top.Kind == "badge" && top.Tier > 0 ? GamePaint.TierColor(top.Tier) : GamePaint.Xp;
            if (_newsColor.ToArgb() == Key.ToArgb()) _newsColor = Color.FromArgb(254, 0, 254);
            Invalidate();
        }

        Font LineFont(int i) { return i == 0 ? Theme.BaseBold : i == 1 ? Theme.Small : Theme.Base; }

        Rectangle CardRect()
        {
            int pad = Theme.Px(14), bar = Theme.Px(5), gap = Theme.Px(3), w = 0, h = 0;
            int maxText = Math.Max(Theme.Px(80), (int)(Width * 0.9) - 2 * pad - bar);
            for (int i = 0; i < _lines.Count; i++)
            {
                Size s = TextRenderer.MeasureText(_lines[i], LineFont(i), Size.Empty, GamePaint.Flags);
                w = Math.Max(w, Math.Min(s.Width, maxText));
                h += s.Height + (i > 0 ? gap : 0);
            }
            int cw = w + 2 * pad + bar, ch = h + 2 * pad;
            return new Rectangle((Width - cw) / 2, Math.Max(Theme.Px(8), (int)(Height * 0.22) - ch / 2), cw, ch);
        }

        void PaintNews(Graphics g)
        {
            Rectangle r = CardRect();
            Color bg = Theme.Dark ? Theme.Blend(Color.White, Theme.Bg, 0.08) : Color.FromArgb(254, 254, 254);
            using (var path = HeroPanel.Rounded(r, Theme.Px(8)))
            {
                using (var b = new SolidBrush(bg)) g.FillPath(b, path);
                using (var p = new Pen(_newsColor, Math.Max(1, Theme.Px(2)))) g.DrawPath(p, path);
            }
            int pad = Theme.Px(14), bar = Theme.Px(5), gap = Theme.Px(3);
            using (var b = new SolidBrush(_newsColor)) g.FillRectangle(b, r.Left + pad - Theme.Px(2), r.Top + pad, bar - Theme.Px(2), r.Height - 2 * pad);
            int x = r.Left + pad + bar + Theme.Px(4), y = r.Top + pad, tw = r.Right - pad - x + Theme.Px(4);
            for (int i = 0; i < _lines.Count; i++)
            {
                Font f = LineFont(i);
                int lh = TextRenderer.MeasureText(_lines[i], f, Size.Empty, GamePaint.Flags).Height;
                TextRenderer.DrawText(g, _lines[i], f, new Rectangle(x, y, tw, lh), i == 1 ? Theme.Muted : Theme.Fg, bg, GamePaint.Flags | TextFormatFlags.EndEllipsis);
                y += lh + gap;
            }
        }
        /// <summary>Every piece's colour (for tests: none may be the transparency key).</summary>
        public List<Color> Colors { get { var l = new List<Color>(); foreach (Piece p in _pieces) l.Add(p.Color); return l; } }

        /// <summary>A burst in one of the Styles; tint is your game colour, for "yours".</summary>
        public ConfettiForm(Rectangle area, int seed, string style = "classic", Color? tint = null)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Bounds = area;
            BackColor = Key;
            TransparencyKey = Key;
            DoubleBuffered = true;
            _style = Array.IndexOf(Styles, style) >= 0 ? style : "classic";
            var rnd = new Random(seed);
            Color[] colors = { Color.FromArgb(37, 125, 224), Color.FromArgb(244, 114, 48), Color.FromArgb(0, 184, 148), Color.FromArgb(242, 166, 0),
                               Color.FromArgb(238, 127, 172), Color.FromArgb(106, 76, 226), Color.FromArgb(226, 166, 18) };
            if (_style == "stars")
                colors = new[] { Color.FromArgb(255, 214, 64), Color.FromArgb(255, 236, 150), Color.FromArgb(250, 250, 250), Color.FromArgb(120, 200, 255), Color.FromArgb(242, 166, 0) };
            else if (_style == "goldshower")
                colors = new[] { Color.FromArgb(226, 166, 18), Color.FromArgb(255, 214, 64), Color.FromArgb(255, 240, 180), Color.FromArgb(196, 130, 20), Color.FromArgb(250, 250, 250) };
            else if (_style == "yours")
            {
                Color t = tint ?? Theme.Accent;
                colors = new[] { t, Theme.Blend(t, Color.White, 0.65), Theme.Blend(t, Color.White, 0.35), Theme.Blend(t, Color.Black, 0.7), Theme.Blend(t, Color.Black, 0.85) };
            }
            for (int i = 0; i < colors.Length; i++) if (colors[i].ToArgb() == Key.ToArgb()) colors[i] = Color.FromArgb(254, 0, 254);   // never the see-through colour
            float s = Theme.S;
            int n = _style == "stars" ? 110 : _style == "fireworks" ? 135 : _style == "goldshower" ? 140 : 150;
            for (int i = 0; i < n; i++)
            {
                var p = new Piece
                {
                    Angle = (float)(rnd.NextDouble() * 360), Spin = (float)((rnd.NextDouble() - 0.5) * 900),
                    W = (7 + (float)rnd.NextDouble() * 6) * s, H = (4 + (float)rnd.NextDouble() * 3) * s,
                    Color = colors[rnd.Next(colors.Length)]
                };
                double ang, speed;
                if (_style == "fireworks")
                {
                    // three bursts high in the window, in every direction
                    int burst = i % 3;
                    p.X = area.Width * (0.25f + 0.25f * burst); p.Y = area.Height * 0.35f;
                    ang = rnd.NextDouble() * 360; speed = (300 + rnd.NextDouble() * 380) * s;
                    p.Gravity = 0.45f;
                    p.W = p.H = (4 + (float)rnd.NextDouble() * 3) * s;
                }
                else if (_style == "goldshower")
                {
                    // falling from the top, staggered so it keeps coming
                    p.X = (float)(rnd.NextDouble() * area.Width); p.Y = -(float)(rnd.NextDouble() * area.Height * 0.6) - 10 * s;
                    ang = 90 + (rnd.NextDouble() - 0.5) * 30; speed = (180 + rnd.NextDouble() * 220) * s;
                    p.Gravity = 0.25f;
                }
                else
                {
                    // two bursts from the lower corners, aimed up and inward
                    bool left = i % 2 == 0;
                    p.X = left ? area.Width * 0.08f : area.Width * 0.92f; p.Y = area.Height * 0.95f;
                    ang = (left ? -60 : -120) + (rnd.NextDouble() - 0.5) * 50; speed = (950 + rnd.NextDouble() * 800) * s;
                }
                if (_style == "stars") { p.Star = true; p.W = p.H = (10 + (float)rnd.NextDouble() * 7) * s; p.Spin *= 0.5f; }
                p.Vx = (float)(Math.Cos(ang * Math.PI / 180) * speed); p.Vy = (float)(Math.Sin(ang * Math.PI / 180) * speed);
                _pieces.Add(p);
            }
            _timer.Tick += delegate { Step(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80 | 0x20 | 0x08000000;   // WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT (click-through) | WS_EX_NOACTIVATE
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _clock.Start();
            _timer.Start();
        }

        /// <summary>Advance the pieces (the timer calls this; tests call it directly). Returns false once it's over.</summary>
        public bool Step()
        {
            double now = _clock.IsRunning ? _clock.Elapsed.TotalSeconds : _last + 0.016;
            float dt = (float)Math.Min(0.05, Math.Max(0, now - _last));
            _last = now;
            float gravity = 1300 * Theme.S;
            foreach (Piece p in _pieces)
            {
                p.Vy += gravity * p.Gravity * dt;
                p.Vx *= (float)Math.Pow(0.35, dt);
                p.Vy = Math.Min(p.Vy, 600 * Theme.S);   // flutter down rather than drop
                p.X += p.Vx * dt; p.Y += p.Vy * dt;
                p.Angle += p.Spin * dt;
            }
            Invalidate();
            if (now >= (_lines.Count > 0 ? NewsSeconds : Seconds)) { _timer.Stop(); if (Visible) Close(); return false; }
            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Key);
            g.SmoothingMode = SmoothingMode.None;   // no anti-aliasing: blended edges would show the key colour
            foreach (Piece p in _pieces)
            {
                if (p.Y > Height + 20 || p.Y < -40 || p.X < -20 || p.X > Width + 20) continue;
                double a = p.Angle * Math.PI / 180;
                if (p.Star)
                {
                    var star = new PointF[10];
                    for (int k = 0; k < 10; k++)
                    {
                        double ka = a + k * Math.PI / 5 - Math.PI / 2;
                        float rad = k % 2 == 0 ? p.W / 2 : p.W / 2 * 0.45f;
                        star[k] = new PointF(p.X + (float)Math.Cos(ka) * rad, p.Y + (float)Math.Sin(ka) * rad);
                    }
                    using (var b = new SolidBrush(p.Color)) g.FillPolygon(b, star);
                    continue;
                }
                float cos = (float)Math.Cos(a), sin = (float)Math.Sin(a), squash = (float)Math.Abs(Math.Cos(a * 1.7));
                float hw = p.W / 2, hh = Math.Max(1f, p.H / 2 * (0.3f + 0.7f * squash));
                var pts = new PointF[4];
                float[,] c = { { -hw, -hh }, { hw, -hh }, { hw, hh }, { -hw, hh } };
                for (int k = 0; k < 4; k++) pts[k] = new PointF(p.X + c[k, 0] * cos - c[k, 1] * sin, p.Y + c[k, 0] * sin + c[k, 1] * cos);
                using (var b = new SolidBrush(p.Color)) g.FillPolygon(b, pts);
            }
            if (_lines.Count > 0) PaintNews(g);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
