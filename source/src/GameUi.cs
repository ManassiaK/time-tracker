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

        public static bool HasGlyph(string glyph) { return IsPainted(glyph) || Glyphs.ContainsKey(glyph); }

        /// <summary>A glyph drawn by hand in DrawMedal, not a font character: the flame and the pepper.</summary>
        public static bool IsPainted(string glyph) { return glyph == "flame" || glyph == "pepper"; }

        /// <summary>The pepper on spicy rows (CoreSpicy.cs): red with a green stem, in light and dark.</summary>
        public static void DrawPepper(Graphics g, RectangleF r)
        {
            Color stem = Theme.Dark ? Color.FromArgb(74, 200, 110) : Color.FromArgb(22, 150, 70);
            DrawPepper(g, r, PepperRed, stem, Color.FromArgb(Theme.Dark ? 120 : 150, Color.White));
        }

        /// <summary>The pepper's red (tests look for it).</summary>
        public static Color PepperRed { get { return Theme.Dark ? Color.FromArgb(244, 80, 72) : Color.FromArgb(220, 38, 38); } }

        /// <summary>A chili pepper filling r (square): the stem top left, the tip curling down to the bottom right. A shine line
        /// along its back when <paramref name="shine"/> isn't transparent.</summary>
        public static void DrawPepper(Graphics g, RectangleF r, Color body, Color stem, Color shine)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Func<float, float, PointF> P = (x, y) => new PointF(r.Left + x * r.Width, r.Top + y * r.Height);
            using (var path = new GraphicsPath())
            {
                path.AddBezier(P(0.14f, 0.36f), P(0.22f, 0.24f), P(0.42f, 0.22f), P(0.55f, 0.27f));
                path.AddBezier(P(0.55f, 0.27f), P(0.74f, 0.34f), P(0.84f, 0.62f), P(0.94f, 0.95f));
                path.AddBezier(P(0.94f, 0.95f), P(0.60f, 0.88f), P(0.20f, 0.68f), P(0.14f, 0.36f));
                path.CloseFigure();
                using (var b = new SolidBrush(body)) g.FillPath(b, path);
            }
            if (shine.A > 0)
                using (var p = new Pen(shine, Math.Max(1f, r.Width * 0.07f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawBezier(p, P(0.50f, 0.38f), P(0.62f, 0.42f), P(0.70f, 0.55f), P(0.75f, 0.68f));
            using (var path = new GraphicsPath())
            {
                path.AddBezier(P(0.08f, 0.38f), P(0.12f, 0.20f), P(0.44f, 0.12f), P(0.58f, 0.26f));
                path.AddBezier(P(0.58f, 0.26f), P(0.44f, 0.36f), P(0.24f, 0.44f), P(0.08f, 0.38f));
                path.CloseFigure();
                using (var b = new SolidBrush(stem)) g.FillPath(b, path);
            }
            using (var p = new Pen(stem, Math.Max(1.2f, r.Width * 0.10f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawBezier(p, P(0.34f, 0.24f), P(0.32f, 0.14f), P(0.28f, 0.08f), P(0.20f, 0.04f));
            g.SmoothingMode = old;
        }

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
            if (glyph == "pepper")
            {
                float pw = r.Width * 0.54f;
                Color stem = tier > 0 ? Theme.Blend(Color.Black, c, 0.28) : Theme.Blend(Theme.Fg, Theme.Bg, 0.62);   // a darker cap, so it reads as a pepper
                DrawPepper(g, new RectangleF(r.X + (r.Width - pw) / 2, r.Y + (r.Height - pw) / 2, pw, pw), fg, stem, Color.Transparent);
            }
            else if (glyph == "flame")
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
                 + " (you earn one every " + Game.FreezeEvery + " days; it saves your streak on a missed day)\nDays with the PC off don't count against it.";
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
}
