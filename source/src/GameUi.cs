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

        /// <summary>A tier's colour for text ("Gold", "Unlocked"), on what lies behind it: the colour itself is made for medals and
        /// bars, and gold or diamond can't be read in it on a light card. Lighter in dark and darker in light, only as far as needed.</summary>
        public static Color TierText(int tier, Color back)
        {
            Color c = TierColor(tier), to = Theme.Dark ? Color.White : Color.Black;
            for (int i = 1; i < 20 && Contrast(c, back) < 4.5; i++) c = Theme.Blend(to, TierColor(tier), i * 0.05);
            return c;
        }

        /// <summary>How well one colour can be read on another (WCAG: 1 to 21, small text wants 4.5).</summary>
        public static double Contrast(Color a, Color b)
        {
            double x = Light(a), y = Light(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        static double Light(Color c) { return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B); }
        static double Linear(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }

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

        /// <summary>The pepper on spicy rows (CoreSpicy.cs): a picture built into the exe (PepperIcon.cs).</summary>
        public static void DrawPepper(Graphics g, RectangleF r) { PepperIcon.Draw(g, r); }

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

        /// <summary>The share of a medal's width its rim takes on each side; the face (the picture) is the rest.</summary>
        public const float MedalRim = 0.085f;

        /// <summary>The round face inside a medal's rim, where its picture goes.</summary>
        public static RectangleF MedalFace(RectangleF r)
        {
            float rim = Math.Max(1.5f, r.Width * MedalRim);
            return RectangleF.Inflate(r, -rim, -rim);
        }

        /// <summary>A medal's face: a pale tint of the tier colour (a little dimmer in the dark theme, so it doesn't glare), or
        /// close to the background when locked.</summary>
        public static Color MedalFaceColor(int tier)
        {
            if (tier <= 0) return Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.10 : 0.045);
            return Theme.Blend(TierColor(tier), Theme.Dark ? Color.FromArgb(214, 214, 218) : Color.White, Theme.Dark ? 0.24 : 0.17);
        }

        /// <summary>A badge medal: a rim in the tier colour (crimson with a gold band for a legend) around a pale face with the
        /// badge's own picture (<see cref="BadgeArt"/>: <paramref name="art"/> is the family's id), or while a family has none its
        /// symbol in the tier colour. Tier 0: locked, all grey, the picture faded.</summary>
        public static void DrawMedal(Graphics g, RectangleF r, string glyph, int tier, bool glow = false, string art = null)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool earned = tier > 0;
            Color c = earned ? TierColor(tier) : Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.26 : 0.17);
            if (glow && earned) DrawGlow(g, r, c);
            using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), earned ? Theme.Blend(Color.White, c, 0.40) : c, c, LinearGradientMode.Vertical))
                g.FillEllipse(b, r);
            RectangleF face = MedalFace(r);
            float rim = face.X - r.X;
            if (tier == Game.TopTier)   // the top tier: a gold band round the rim
                using (var p = new Pen(Color.FromArgb(240, TierColor(3)), Math.Max(1f, rim * 0.42f)))
                    g.DrawEllipse(p, r.X + rim * 0.48f, r.Y + rim * 0.48f, r.Width - rim * 0.96f, r.Height - rim * 0.96f);
            Color fc = MedalFaceColor(tier);
            using (var b = new LinearGradientBrush(new RectangleF(face.X, face.Y - 1, face.Width, face.Height + 2), Theme.Blend(Color.White, fc, earned ? 0.5 : 0.15), fc, LinearGradientMode.Vertical))
                g.FillEllipse(b, face);
            using (var p = new Pen(Color.FromArgb(earned ? 120 : 60, Theme.Blend(Color.Black, c, 0.35)), Math.Max(1f, r.Width * 0.016f)))
                g.DrawEllipse(p, face);   // the rim's inner edge, so the face sits in it

            int px = (int)Math.Round(face.Width);
            Bitmap pic = BadgeArt.Get(art, px, !earned);
            if (pic != null)
            {
                InterpolationMode im = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;   // already that size: pixel for pixel
                g.DrawImage(pic, (float)Math.Round(face.X + (face.Width - px) / 2), (float)Math.Round(face.Y + (face.Height - px) / 2), px, px);
                g.InterpolationMode = im;
            }
            else DrawSymbol(g, r, glyph, earned ? Theme.Blend(Color.Black, c, 0.28) : Theme.Blend(Theme.Fg, Theme.Bg, 0.40),
                            earned ? c : Theme.Blend(Theme.Fg, Theme.Bg, 0.20));
            g.SmoothingMode = old;
        }

        /// <summary>A family's old symbol on the face of its medal (one with no picture yet).</summary>
        static void DrawSymbol(Graphics g, RectangleF r, string glyph, Color fg, Color inner)
        {
            if (glyph == "pepper")
            {
                float pw = r.Width * 0.60f;
                // one colour like the other glyphs: the mask's gap marks the cap off from the body
                PepperIcon.DrawMask(g, new RectangleF(r.X + (r.Width - pw) / 2, r.Y + (r.Height - pw) / 2, pw, pw), fg, fg);
            }
            else if (glyph == "flame")
            {
                float fw = r.Width * 0.38f, fh = r.Height * 0.48f;
                DrawFlame(g, new RectangleF(r.X + (r.Width - fw) / 2, r.Y + (r.Height - fh) / 2, fw, fh), fg, inner);
            }
            else
            {
                using (var f = new Font(IconFont, Math.Max(6f, r.Height * 0.40f), GraphicsUnit.Pixel))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var b = new SolidBrush(fg))
                {
                    System.Drawing.Text.TextRenderingHint th = g.TextRenderingHint;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    g.DrawString(GlyphChar(glyph), f, b, new RectangleF(r.X, r.Y + r.Height * 0.02f, r.Width, r.Height), sf);
                    g.TextRenderingHint = th;
                }
            }
        }

        /// <summary>What is still to fill of a bar or a ring: see-through, so it can be told from whatever is behind it (a card, a
        /// tinted block, the player card's gradient).</summary>
        public static Color Track { get { return Color.FromArgb(Theme.Dark ? 46 : 28, Theme.Fg); } }

        /// <summary>The space between the filled part and the track on the level ring, the XP bars and the milestone bar, as on
        /// Google's progress bars.</summary>
        public static int TrackGap { get { return Theme.Px(4); } }

        /// <summary>A progress bar; apart: with TrackGap between the filled part and the track.</summary>
        public static void Bar(Graphics g, RectangleF r, double fraction, Color fill, bool apart = false)
        {
            using (var b = new SolidBrush(fill)) Bar(g, r, fraction, b, apart ? TrackGap : 0);
        }

        static void Bar(Graphics g, RectangleF r, double fraction, Brush fill, float gap)
        {
            SmoothingMode old = g.SmoothingMode; PixelOffsetMode offset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            float w = (float)(r.Width * Math.Max(0, Math.Min(1, fraction)));
            w = w > 0.5f ? Math.Max(w, Math.Min(r.Width, r.Height)) : 0;
            float from = w > 0 && gap > 0 ? w + gap : 0;   // without a gap the track goes on under the filled part's round end
            if (r.Width - from > 0.5f)
                using (var track = new SolidBrush(Track))
                using (GraphicsPath p = HeroPanel.Rounded(new RectangleF(r.X + from, r.Y, r.Width - from, r.Height), Math.Min(r.Width - from, r.Height) / 2))
                    g.FillPath(track, p);
            if (w > 0)
                using (GraphicsPath p = HeroPanel.Rounded(new RectangleF(r.X, r.Y, w, r.Height), r.Height / 2))
                    g.FillPath(fill, p);
            g.SmoothingMode = old; g.PixelOffsetMode = offset;
        }

        public static Size PillSize(Graphics g, int level)
        {
            Size t = TextRenderer.MeasureText(g, "Lv " + level, Theme.BaseBold, Size.Empty, Flags);
            return new Size(t.Width + Theme.Px(14), t.Height + Theme.Px(4));
        }

        public static void Pill(Graphics g, Rectangle r, int level, float glow)
        {
            SmoothingMode old = g.SmoothingMode; PixelOffsetMode offset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            using (Brush b = BrushFor(Stops(ColorKey), r, glow))   // the game colour (GameRewards.cs)
            using (GraphicsPath p = HeroPanel.Rounded(r, r.Height / 2f))
                g.FillPath(b, p);
            g.SmoothingMode = old; g.PixelOffsetMode = offset;
            TextRenderer.DrawText(g, "Lv " + level, Theme.BaseBold, r, XpText, Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        /// <summary>The ring of a quest still open, on whatever is behind it: about 3:1, or it is lost between the green ones.</summary>
        static Color OpenRing { get { return Color.FromArgb(Theme.Dark ? 102 : 128, Theme.Fg); } }

        /// <summary>A round check: filled green with a tick when done, an empty ring otherwise.</summary>
        public static void Check(Graphics g, RectangleF r, bool done)
        {
            SmoothingMode old = g.SmoothingMode; PixelOffsetMode offset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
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
                using (var p = new Pen(OpenRing, Math.Max(1.5f, r.Width * 0.09f)))
                    g.DrawEllipse(p, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
            }
            g.SmoothingMode = old; g.PixelOffsetMode = offset;
        }

        public static string Days(int n) { return n + (n == 1 ? " day" : " days"); }

        /// <summary>The flame's hover text.</summary>
        public static string StreakTip(GameState s)
        {
            string head = s.Streak == 0 ? (s.TodayCounts ? "Streak started today!" : "No streak yet. Finish a daily quest to start one.")
                : s.Streak + "-day streak. " + (s.TodayCounts ? "Today counts!" : "Finish a quest today to keep it going.");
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
            var sb = new System.Text.StringBuilder("Today's quests\t" + s.QuestsDoneToday + " of " + s.MainQuestCount + " done");
            foreach (Quest q in s.Quests)
                sb.Append("\n").Append(q.Done ? "✓ " : q.Missed ? "✕ " : "○ ").Append(q.Bonus ? "Bonus: " : "").Append(q.Text).Append(q.Done ? "" : " (" + q.ProgressText + ")").Append("\t+").Append(q.Xp).Append(" XP");
            string left = QuestsLeft(s);
            if (left != null) sb.Append("\n").Append(left);
            return sb.ToString();
        }

        /// <summary>"New quests in 7h 12m", or null when the clock isn't on today.</summary>
        public static string QuestsLeft(GameState s) { return Glance.QuestsLeft(s); }

        /// <summary>A quest's picture on Progress: its icon on a tonal disc in a ring that fills as it gets done. Done: the
        /// ring is full and green and a tick sits on its corner; missed: all grey.</summary>
        public static void QuestBadge(Graphics g, RectangleF r, Quest q, Color back)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float pw = Math.Max(2f, r.Width * 0.08f), inset = pw + Math.Max(1.5f, r.Width * 0.06f);
            var ring = new RectangleF(r.X + pw / 2, r.Y + pw / 2, r.Width - pw, r.Height - pw);
            RectangleF disc = RectangleF.Inflate(r, -inset, -inset);
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            Color track = Theme.Blend(Theme.Fg, back, Theme.Dark ? 0.16 : 0.10);
            Color ink = q.Done ? Theme.Good : q.Missed ? Theme.Blend(Theme.Fg, back, 0.45) : Theme.Accent;
            Color face = q.Done ? Theme.Blend(Theme.Good, back, Theme.Dark ? 0.26 : 0.18)
                       : q.Missed ? Theme.Blend(Theme.Fg, back, Theme.Dark ? 0.10 : 0.06) : Theme.Blend(Theme.Accent, back, Theme.Dark ? 0.26 : 0.14);
            using (var p = new Pen(q.Done ? Theme.Good : track, pw)) g.DrawEllipse(p, ring);
            if (!q.Done && !q.Missed && q.Fraction > 0)
                using (var p = new Pen(Theme.Accent, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(p, ring, -90, (float)(q.Fraction * 360));
            using (var b = new SolidBrush(face)) g.FillEllipse(b, disc);
            Icons.DrawCentred(g, q.Icon, cx, cy, disc.Width * 0.60f, ink);
            if (q.Done)
            {
                // a tick on the corner, cut out of the background so it reads at any size
                float d = r.Width * 0.42f, edge = Math.Max(1.5f, r.Width * 0.05f);
                var tick = new RectangleF(r.Right - d + edge, r.Bottom - d + edge, d, d);
                PixelOffsetMode offset = g.PixelOffsetMode;
                g.PixelOffsetMode = PixelOffsetMode.Half;   // as Check draws the tick, so the cut-out stays even around it
                using (var b = new SolidBrush(back)) g.FillEllipse(b, RectangleF.Inflate(tick, edge, edge));
                g.PixelOffsetMode = offset;
                Check(g, tick, true);
            }
            g.SmoothingMode = old;
        }

        /// <summary>A quest as a dot (the header, the tray pop-up): a green tick when done, a ring that fills in the accent
        /// colour as it gets done, a grey disc once missed.</summary>
        public static void QuestDot(Graphics g, RectangleF r, Quest q)
        {
            if (q.Done) { Check(g, r, true); return; }
            SmoothingMode old = g.SmoothingMode; PixelOffsetMode offset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            if (q.Missed)
                using (var b = new SolidBrush(Color.FromArgb(82, Theme.Fg))) g.FillEllipse(b, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
            else
            {
                float pw = Math.Max(1.5f, r.Width * 0.13f);
                var rc = new RectangleF(r.X + pw / 2, r.Y + pw / 2, r.Width - pw, r.Height - pw);
                using (var p = new Pen(OpenRing, pw)) g.DrawEllipse(p, rc);
                if (q.Fraction > 0)
                    using (var p = new Pen(Theme.Accent, pw)) g.DrawArc(p, rc, -90, (float)(q.Fraction * 360));
            }
            g.SmoothingMode = old; g.PixelOffsetMode = offset;
        }

        /// <summary>The evening reminder in the tray pop-up, or null.</summary>
        public static string Nudge(GameState s, DateTime now)
        {
            if (s == null || s.TodayCounts || s.Streak < 1 || now.Hour < 18) return null;
            return "Finish 1 quest to keep your " + s.Streak + "-day streak";
        }
    }
}
