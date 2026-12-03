using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TimeTracker
{
    // Level rewards on screen: the game colour (pill, XP bars, level ring, card), the reward track in Progress and its
    // nodes. The rules are in CoreRewards.cs; this file only draws them.
    public static partial class GamePaint
    {
        /// <summary>The chosen game colour (a Reward key of kind "color"), already checked against the level. Set by
        /// MainForm.RenderGame and the Customize dialog; UI thread only.</summary>
        public static string ColorKey = "default";

        // light theme: a dark colour under white text; dark theme: a light colour under black text (like Accent / AccentText)
        static readonly Dictionary<string, string[][]> Palette = new Dictionary<string, string[][]>(StringComparer.Ordinal)
        {
            { "teal", new[] { new[] { "#00796b" }, new[] { "#4dd0c4" } } },
            { "violet", new[] { new[] { "#6a4ce2" }, new[] { "#a593f2" } } },
            { "rose", new[] { new[] { "#c2185b" }, new[] { "#f48fb1" } } },
            { "obsidian", new[] { new[] { "#3d3d45" }, new[] { "#d0d0d8" } } },
            { "gold", new[] { new[] { "#8a6100" }, new[] { "#f2c230" } } },
            { "aurora", new[] { new[] { "#00796b", "#6a4ce2" }, new[] { "#4dd0c4", "#a593f2" } } },
            { "prism", new[] { new[] { "#c2185b", "#6a4ce2", "#0067c0" }, new[] { "#f48fb1", "#a593f2", "#4cc2ff" } } },
            { "sapphire", new[] { new[] { "#3949ab" }, new[] { "#9fa8ff" } } },
            { "nebula", new[] { new[] { "#3949ab", "#ad1457" }, new[] { "#9fa8ff", "#f48fb1" } } },
        };

        /// <summary>Whether a colour key has a palette entry ("default" draws with Theme.Accent).</summary>
        public static bool HasColor(string key) { return key == "default" || (key != null && Palette.ContainsKey(key)); }

        /// <summary>The colour stops for a key in the current theme: one for a solid colour, more for a gradient.</summary>
        public static Color[] Stops(string key)
        {
            string[][] p;
            if (key == null || !Palette.TryGetValue(key, out p)) return new[] { Theme.Accent };
            string[] hex = p[Theme.Dark ? 1 : 0];
            var c = new Color[hex.Length];
            for (int i = 0; i < hex.Length; i++) c[i] = ColorTranslator.FromHtml(hex[i]);
            return c;
        }

        /// <summary>The game colour as one colour (a gradient's middle), for tints and small marks.</summary>
        public static Color Xp
        {
            get
            {
                Color[] s = Stops(ColorKey);
                if (s.Length == 1) return s[0];
                if (s.Length % 2 == 1) return s[s.Length / 2];
                return Theme.Blend(s[s.Length / 2 - 1], s[s.Length / 2], 0.5);
            }
        }

        /// <summary>Text on the game colour (the level pill).</summary>
        public static Color XpText { get { return ColorKey == "default" || !HasColor(ColorKey) ? Theme.AccentText : Theme.Dark ? Color.Black : Color.White; } }

        /// <summary>A brush in the game colour across r: solid, or a left-to-right gradient. Dispose it.</summary>
        public static Brush XpBrush(RectangleF r) { return BrushFor(Stops(ColorKey), r, 0); }

        static Brush BrushFor(Color[] s, RectangleF r, float glow)
        {
            if (glow > 0) for (int i = 0; i < s.Length; i++) s[i] = Theme.Blend(Color.White, s[i], glow * 0.45);
            if (s.Length == 1 || r.Width < 1 || r.Height < 1) return new SolidBrush(s[0]);
            var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), s[0], s[s.Length - 1], LinearGradientMode.Horizontal);
            if (s.Length > 2)
            {
                var blend = new ColorBlend(s.Length) { Colors = s };
                var pos = new float[s.Length];
                for (int i = 0; i < s.Length; i++) pos[i] = i / (float)(s.Length - 1);
                blend.Positions = pos;
                b.InterpolationColors = blend;
            }
            return b;
        }

        /// <summary>A pen in the game colour (the level ring): a diagonal gradient across bounds for gradient colours.</summary>
        public static Pen XpPen(RectangleF bounds, float width)
        {
            Color[] s = Stops(ColorKey);
            if (s.Length == 1) return new Pen(s[0], width);
            using (Brush b = BrushFor(s, bounds, 0)) return new Pen(b, width);
        }

        /// <summary>Like Bar, filled with the game colour (a gradient across the whole bar, so it doesn't squash).</summary>
        public static void BarXp(Graphics g, RectangleF r, double fraction)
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
                using (Brush b = XpBrush(r))
                using (GraphicsPath p = HeroPanel.Rounded(new RectangleF(r.X, r.Y, Math.Max(w, Math.Min(r.Width, r.Height)), r.Height), rad))
                    g.FillPath(b, p);
            }
            g.SmoothingMode = old;
        }

        /// <summary>The tier colour behind a frame key (bronze 1 ... diamond 5, master 6, legend 7), 0 for the plain frame.</summary>
        public static int FrameTier(string key)
        {
            switch (key)
            {
                case "bronze": return 1;
                case "silver": return 2;
                case "gold": return 3;
                case "platinum": return 4;
                case "diamond": return 5;
                case "master": return 6;
                case "legend": return 7;
            }
            return 0;
        }

        /// <summary>A player-card frame over the card's own thin border: a tier-coloured border, doubled from gold up,
        /// with small gems on the corners for diamond. The plain frame draws nothing.</summary>
        public static void DrawFrame(Graphics g, Rectangle box, int radius, string key)
        {
            int tier = FrameTier(key);
            if (tier == 0) return;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color c = TierColor(tier);
            float w = Theme.Px(tier >= 3 ? 3 : 2);
            var outer = new RectangleF(box.X + w / 2, box.Y + w / 2, box.Width - w, box.Height - w);
            using (GraphicsPath p = HeroPanel.Rounded(outer, Math.Max(1f, radius - w / 2)))
            using (var pen = new Pen(c, w))
                g.DrawPath(pen, p);
            if (tier >= 3)
            {
                float inset = w + Theme.Px(3);
                var inner = new RectangleF(box.X + inset, box.Y + inset, box.Width - inset * 2, box.Height - inset * 2);
                using (GraphicsPath p = HeroPanel.Rounded(inner, Math.Max(1f, radius - inset)))
                using (var pen = new Pen(tier >= Game.TopTier ? TierColor(3) : Theme.Blend(c, Theme.Bg, 0.55), Math.Max(1f, Theme.S)))   // legend: a gold inner ring, like its medal
                    g.DrawPath(pen, p);
            }
            if (tier >= 5)
            {
                float s = Theme.Px(5), m = w / 2 + Theme.Px(radius > 0 ? 3 : 0);
                PointF[] corners = { new PointF(box.Left + m + s, box.Top + m + s), new PointF(box.Right - m - s, box.Top + m + s),
                                     new PointF(box.Left + m + s, box.Bottom - m - s), new PointF(box.Right - m - s, box.Bottom - m - s) };
                using (var b = new SolidBrush(c))
                using (var hi = new SolidBrush(Theme.Blend(Color.White, c, 0.55)))
                    foreach (PointF pt in corners)
                    {
                        g.FillPolygon(b, new[] { new PointF(pt.X, pt.Y - s), new PointF(pt.X + s, pt.Y), new PointF(pt.X, pt.Y + s), new PointF(pt.X - s, pt.Y) });
                        g.FillPolygon(hi, new[] { new PointF(pt.X, pt.Y - s * 0.55f), new PointF(pt.X + s * 0.4f, pt.Y - s * 0.1f), new PointF(pt.X - s * 0.1f, pt.Y - s * 0.1f) });
                    }
            }
            g.SmoothingMode = old;
        }

        /// <summary>The icon for a kind of reward.</summary>
        public static string RewardGlyph(string kind)
        {
            switch (kind)
            {
                case "color": return "palette";
                case "confetti": return "sparkle";
                case "frame": return "ribbon";
                case "title": return "tag";
            }
            return "bolt";   // perk
        }

        /// <summary>A reward-track node: a circle in the game colour with the kind's icon, or grey while locked.</summary>
        public static void DrawRewardNode(Graphics g, RectangleF r, string kind, bool unlocked)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (unlocked) using (Brush b = XpBrush(r)) g.FillEllipse(b, r);
            else
            {
                using (var b = new SolidBrush(Theme.Bg)) g.FillEllipse(b, r);
                using (var b = new SolidBrush(Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.12 : 0.07))) g.FillEllipse(b, r);
                using (var p = new Pen(Theme.Border, Math.Max(1f, Theme.S))) g.DrawEllipse(p, r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
            }
            Color fg = unlocked ? XpText : Theme.Blend(Theme.Fg, Theme.Bg, 0.45);
            using (var f = new Font(IconFont, Math.Max(6f, r.Height * 0.44f), GraphicsUnit.Pixel))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var b = new SolidBrush(fg))
            {
                System.Drawing.Text.TextRenderingHint th = g.TextRenderingHint;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.DrawString(GlyphChar(RewardGlyph(kind)), f, b, new RectangleF(r.X, r.Y + r.Height * 0.03f, r.Width, r.Height), sf);
                g.TextRenderingHint = th;
            }
            g.SmoothingMode = old;
        }
    }

    /// <summary>One row of reward tiles for a kind (colour, confetti, frame, title): a preview and a name, the one in
    /// use outlined, locked ones faded with the level they need. Clicking an unlocked tile raises Picked.</summary>
    public sealed class RewardPicker : Control
    {
        readonly string _kind;
        readonly List<Reward> _rewards;
        readonly ToolTip _tip = new ToolTip { InitialDelay = 300, AutoPopDelay = 15000, ShowAlways = true };
        int _tipFor = -2, _level = 1, _hover = -1;
        string _selected, _habit;

        public event Action<string> Picked;

        public RewardPicker(string kind)
        {
            _kind = kind;
            _rewards = Game.RewardsOf(kind);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            Cursor = Cursors.Hand;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }

        public string Kind { get { return _kind; } }
        public int Tiles { get { return _rewards.Count; } }
        public string Selected { get { return _selected; } }
        public Reward RewardAt(int i) { return _rewards[i]; }

        /// <summary>Show the level, the key in use and (for titles) what the automatic title is now.</summary>
        public void Set(int level, string selected, string habitTitle)
        {
            _level = level; _selected = selected; _habit = habitTitle;
            _tipFor = -2;
            Invalidate();
        }

        int TileW { get { return Theme.Px(_kind == "title" ? 128 : 96); } }   // titles need room for "Chronomancer"
        static int TileH { get { return Theme.Px(70); } }
        static int Gap { get { return Theme.Px(8); } }

        int Cols(int width) { return Math.Max(1, (width + Gap) / (TileW + Gap)); }

        public int HeightFor(int width)
        {
            int rows = (_rewards.Count + Cols(width) - 1) / Cols(width);
            return rows * TileH + Math.Max(0, rows - 1) * Gap + Theme.Px(2);
        }

        public Rectangle TileRect(int i)
        {
            int c = Cols(ClientSize.Width);
            return new Rectangle((i % c) * (TileW + Gap), (i / c) * (TileH + Gap), TileW, TileH);
        }

        public int TileAt(Point p)
        {
            for (int i = 0; i < _rewards.Count; i++) if (TileRect(i).Contains(p)) return i;
            return -1;
        }

        /// <summary>The name on a tile: "Lagoon", "Stars", "Bronze", "Timekeeper".</summary>
        public string ShortName(Reward r)
        {
            if (r.Kind == "title") return r.Key == "auto" ? "Automatic" : Game.TitleWord(r.Key);
            if (r.Key == "yours") return "Your colour";
            string n = r.Name;
            foreach (string end in new[] { " colour", " confetti", " frame" })
                if (n.EndsWith(end, StringComparison.Ordinal)) return n.Substring(0, n.Length - end.Length);
            return n;
        }

        public string TipFor(int i)
        {
            if (i < 0 || i >= _rewards.Count) return null;
            Reward r = _rewards[i];
            string text = r.Kind == "title" && r.Key == "auto" && _habit != null ? "Your title follows your habits (now: " + _habit + ")" : r.Text;
            return r.Name + "\n" + text + (r.Level > _level ? "\nReach level " + r.Level + " to unlock" : r.Key == _selected ? "\nIn use" : "\nClick to use");
        }

        /// <summary>What a click on tile i does: picks it if it's unlocked (and raises Picked). Tests call this.</summary>
        public bool Pick(int i)
        {
            if (i < 0 || i >= _rewards.Count || _rewards[i].Level > _level) return false;
            _selected = _rewards[i].Key;
            Invalidate();
            var h = Picked;
            if (h != null) h(_selected);
            return true;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left) Pick(TileAt(e.Location));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = TileAt(e.Location);
            if (i != _hover) { _hover = i; Invalidate(); }
            Cursor = i >= 0 && _rewards[i].Level <= _level ? Cursors.Hand : Cursors.Default;
            if (i == _tipFor) return;
            _tipFor = i;
            _tip.SetToolTip(this, TipFor(i));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            int sh = TextRenderer.MeasureText(g, "Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height;
            for (int i = 0; i < _rewards.Count; i++)
            {
                Reward r = _rewards[i];
                Rectangle t = TileRect(i);
                bool locked = r.Level > _level, sel = r.Key == _selected;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var box = new RectangleF(t.X + 1, t.Y + 1, t.Width - 2, t.Height - 2);
                using (GraphicsPath p = HeroPanel.Rounded(box, Theme.Px(8)))
                {
                    using (var b = new SolidBrush(sel || (i == _hover && !locked) ? Theme.Hover : Theme.Bg)) g.FillPath(b, p);
                    using (var pen = new Pen(sel ? Theme.Fg : Theme.Border, sel ? Math.Max(2f, Theme.Px(2)) : Math.Max(1f, Theme.S))) g.DrawPath(pen, p);
                }
                // a title tile is just its word (centred in the whole tile) unless it needs a second line
                bool wordOnly = r.Kind == "title" && r.Key != "auto" && !locked;
                var preview = wordOnly ? new Rectangle(t.X + Theme.Px(6), t.Y + Theme.Px(4), t.Width - Theme.Px(12), t.Height - Theme.Px(8))
                                       : new Rectangle(t.X + Theme.Px(8), t.Y + Theme.Px(8), t.Width - Theme.Px(16), t.Height - Theme.Px(14) - sh - Theme.Px(4));
                PaintPreview(g, preview, r);
                if (wordOnly) { g.SmoothingMode = SmoothingMode.None; continue; }
                g.SmoothingMode = SmoothingMode.None;
                if (locked)
                {
                    // fade the tile toward the background, then say what level it needs
                    using (var fade = new SolidBrush(Color.FromArgb(Theme.Dark ? 170 : 160, Theme.Bg))) g.FillRectangle(fade, preview);
                    string need = "Lv " + r.Level;
                    Size ns = TextRenderer.MeasureText(g, need, Theme.Small, Size.Empty, GamePaint.Flags);
                    float gw = sh;
                    using (var f = new Font("Segoe MDL2 Assets", Math.Max(6f, sh * 0.8f), GraphicsUnit.Pixel))
                    using (var b = new SolidBrush(Theme.Muted))
                        g.DrawString("", f, b, t.X + (t.Width - ns.Width - gw) / 2f - Theme.Px(1), t.Bottom - Theme.Px(6) - sh + Theme.Px(1));   // lock
                    TextRenderer.DrawText(g, need, Theme.Small, new Point(t.X + (t.Width - ns.Width + (int)gw) / 2, t.Bottom - Theme.Px(6) - sh), Theme.Muted, GamePaint.Flags);
                }
                else
                {
                    string name = ShortName(r);
                    TextRenderer.DrawText(g, name, Theme.Small, new Rectangle(t.X + Theme.Px(4), t.Bottom - Theme.Px(6) - sh, t.Width - Theme.Px(8), sh),
                                          sel ? Theme.Fg : Theme.Muted, GamePaint.Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
                }
            }
        }

        void PaintPreview(Graphics g, Rectangle r, Reward rw)
        {
            if (r.Width <= 2 || r.Height <= 2) return;
            float s = Theme.S;
            switch (rw.Kind)
            {
                case "color":
                {
                    // a level pill over a short XP bar, in that colour
                    string keep = GamePaint.ColorKey;
                    GamePaint.ColorKey = rw.Key;
                    try
                    {
                        Size ps = GamePaint.PillSize(g, 7);
                        var pill = new Rectangle(r.X + (r.Width - ps.Width) / 2, r.Y + Theme.Px(1), ps.Width, ps.Height);
                        GamePaint.Pill(g, pill, 7, 0);
                        GamePaint.BarXp(g, new RectangleF(r.X + Theme.Px(6), pill.Bottom + Theme.Px(5), r.Width - Theme.Px(12), Theme.Px(5)), 0.65);
                    }
                    finally { GamePaint.ColorKey = keep; }
                    break;
                }
                case "confetti":
                {
                    var rnd = new Random(rw.Key.Length * 31 + 7);
                    Color[] cs = rw.Key == "goldshower" ? new[] { Color.FromArgb(226, 166, 18), Color.FromArgb(255, 214, 64), Color.FromArgb(196, 130, 20) }
                               : rw.Key == "stars" ? new[] { Color.FromArgb(255, 200, 40), Color.FromArgb(120, 200, 255), Color.FromArgb(242, 166, 0) }
                               : rw.Key == "yours" ? new[] { GamePaint.Xp, Theme.Blend(GamePaint.Xp, Color.White, 0.6), Theme.Blend(GamePaint.Xp, Color.Black, 0.7) }
                               : new[] { Color.FromArgb(37, 125, 224), Color.FromArgb(244, 114, 48), Color.FromArgb(0, 184, 148), Color.FromArgb(238, 127, 172), Color.FromArgb(242, 166, 0) };
                    for (int k = 0; k < 9; k++)
                    {
                        float x, y;
                        if (rw.Key == "fireworks")
                        {
                            double a = k * Math.PI * 2 / 9;
                            x = r.X + r.Width / 2f + (float)Math.Cos(a) * r.Height * 0.38f; y = r.Y + r.Height / 2f + (float)Math.Sin(a) * r.Height * 0.38f;
                        }
                        else { x = r.X + (float)rnd.NextDouble() * r.Width; y = r.Y + (float)rnd.NextDouble() * r.Height; }
                        using (var b = new SolidBrush(cs[k % cs.Length]))
                        {
                            if (rw.Key == "stars")
                            {
                                var pts = new PointF[10];
                                float rad = 5 * s;
                                for (int q = 0; q < 10; q++)
                                {
                                    double qa = q * Math.PI / 5 - Math.PI / 2;
                                    float rr = q % 2 == 0 ? rad : rad * 0.45f;
                                    pts[q] = new PointF(x + (float)Math.Cos(qa) * rr, y + (float)Math.Sin(qa) * rr);
                                }
                                g.FillPolygon(b, pts);
                            }
                            else if (rw.Key == "fireworks") g.FillEllipse(b, x - 2 * s, y - 2 * s, 4 * s, 4 * s);
                            else g.FillRectangle(b, x - 3 * s, y - 1.5f * s, 6 * s, 3 * s);
                        }
                    }
                    break;
                }
                case "frame":
                {
                    var card = new Rectangle(r.X + Theme.Px(10), r.Y, r.Width - Theme.Px(20), r.Height);
                    using (GraphicsPath p = HeroPanel.Rounded(card, Theme.Px(6)))
                    {
                        using (var b = new SolidBrush(Theme.Blend(GamePaint.Xp, Theme.Bg, Theme.Dark ? 0.18 : 0.10))) g.FillPath(b, p);
                        using (var pen = new Pen(Theme.Border, Math.Max(1f, s))) g.DrawPath(pen, p);
                    }
                    GamePaint.DrawFrame(g, card, Theme.Px(6), rw.Key);
                    break;
                }
                case "title":
                {
                    string word = rw.Key == "auto" ? (_habit ?? "Auto") : Game.TitleWord(rw.Key);
                    TextRenderer.DrawText(g, word, Theme.BaseBold, r, Theme.Fg,
                        GamePaint.Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    break;
                }
            }
        }
    }

    /// <summary>Progress → Customize…: pick the colour, confetti, card frame and title your level has unlocked, and see
    /// the perks. Only opened from the Progress window; it changes how the game bits look, nothing else.</summary>
    public sealed class RewardsDialog : DialogBase
    {
        readonly List<RewardPicker> _pickers = new List<RewardPicker>();
        readonly Label _freezes, _bonus, _head;
        readonly TableLayoutPanel _grid;

        public List<RewardPicker> Pickers { get { return _pickers; } }

        public RewardsDialog(MainForm app) : base(app, "Customize")
        {
            _grid = Grid(1);
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _grid.AutoScroll = true;
            int row = 0;
            Action<Control> add = c => { _grid.Controls.Add(c, 0, row++); _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize)); };

            _head = DialogUi.Note("Levelling up unlocks these. They only change how the game bits look.", Theme.Px(520));
            _head.Margin = new Padding(0, 0, 0, Theme.Px(4));
            add(_head);
            string[] heads = { "Colour", "Confetti", "Card frame", "Title" };
            for (int i = 0; i < Game.LookKinds.Length; i++)
            {
                var h = UI.MakeLabel(heads[i], Theme.Head, Theme.Fg);
                h.Margin = new Padding(0, Theme.Px(12), 0, Theme.Px(6));
                add(h);
                var p = new RewardPicker(Game.LookKinds[i]) { Dock = DockStyle.Top, Margin = new Padding(0) };
                string kind = Game.LookKinds[i];
                p.Picked += key => Choose(kind, key);
                _pickers.Add(p);
                add(p);
            }
            var ph = UI.MakeLabel("Perks", Theme.Head, Theme.Fg);
            ph.Margin = new Padding(0, Theme.Px(14), 0, Theme.Px(4));
            add(ph);
            _freezes = UI.MakeLabel("", Theme.Base, Theme.Fg);
            _freezes.Margin = new Padding(0, Theme.Px(2), 0, Theme.Px(2));
            add(_freezes);
            _bonus = UI.MakeLabel("", Theme.Base, Theme.Fg);
            _bonus.Margin = new Padding(0, Theme.Px(2), 0, Theme.Px(2));
            add(_bonus);
            add(DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false)));
            Controls.Add(_grid);
            _grid.Layout += delegate { FitPickers(); };

            Fill();
            Rectangle wa = Screen.FromControl(app).WorkingArea;
            Place(600, Math.Max(420, Math.Min(760, (int)(wa.Height / Theme.S) - 60)));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ActiveControl = null;                       // don't let the Close button's focus scroll the list down
            _grid.AutoScrollPosition = new Point(0, 0);
        }

        void FitPickers()
        {
            int w = _grid.ClientSize.Width - _grid.Padding.Horizontal - (_grid.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0);
            if (w <= 0) return;
            foreach (RewardPicker p in _pickers)
            {
                int h = p.HeightFor(w);
                if (p.Height != h) p.Height = h;
            }
        }

        public void Fill()
        {
            try
            {
                GameState s = App.Svc.GetGame();
                Look look = App.Svc.GetLook(s);
                PlayerCard card = App.Svc.GetPlayerCard(s);
                foreach (RewardPicker p in _pickers) p.Set(s.Level, look.Of(p.Kind), card.HabitTitle);
                _freezes.Text = "Streak freezes: you can hold " + s.FreezeMax
                    + (s.FreezeMax < Game.FreezeMaxFor(int.MaxValue) ? " (" + (s.FreezeMax + 1) + " from level " + NextFreezeLevel(s.FreezeMax) + ")" : "");
                _bonus.Text = s.Level >= Game.BonusQuestLevel
                    ? "Bonus quest: a fourth, optional quest each day (+" + Game.BonusQuestXp + " XP)"
                    : "Bonus quest: a fourth, optional quest each day, from level " + Game.BonusQuestLevel;
                FitPickers();
            }
            catch (Exception ex) { Log.Error("rewards refresh failed", ex); }
        }

        static int NextFreezeLevel(int have)
        {
            for (int lv = 1; lv <= 200; lv++) if (Game.FreezeMaxFor(lv) > have) return lv;
            return 0;
        }

        void Choose(string kind, string key)
        {
            try
            {
                App.Svc.SetLook(kind, key);
                App.RefreshGame();
                foreach (Form f in Application.OpenForms)
                {
                    var pd = f as ProgressDialog;
                    if (pd != null) pd.Fill();
                }
                Fill();
                if (kind == "confetti" && App.Svc.Celebrate && Visible)
                {
                    // a quick preview over this window
                    var c = new ConfettiForm(RectangleToScreen(ClientRectangle), Environment.TickCount, key, GamePaint.Xp);
                    c.FormClosed += delegate { c.Dispose(); };
                    c.Show(this);
                }
            }
            catch (Exception ex) { Fail(ex); }
        }
    }

    /// <summary>Progress → Rewards: the last reward level you reached and the next three, joined by a line that fills
    /// with your XP. Hover a node for what it unlocks.</summary>
    public sealed class RewardTrack : Control
    {
        GameState _s;
        readonly List<int> _levels = new List<int>();
        readonly ToolTip _tip = new ToolTip { InitialDelay = 300, AutoPopDelay = 15000, ShowAlways = true };
        int _tipFor = -2;
        public const int Shown = 4;

        public RewardTrack()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            Height = PreferredHeight();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }

        public static int NodeSize { get { return Theme.Px(30); } }

        public static int PreferredHeight()
        {
            int sh = TextRenderer.MeasureText("Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height;
            return Theme.Px(4) + NodeSize + Theme.Px(5) + sh + Theme.Px(2);
        }

        /// <summary>The reward levels shown: the last one reached and the next three (or the last four, or the first four).</summary>
        public List<int> Levels { get { return _levels; } }

        public void SetState(GameState s)
        {
            _s = s;
            _levels.Clear();
            List<int> all = Game.RewardLevels();
            int last = -1;
            for (int i = 0; i < all.Count; i++) if (all[i] <= s.Level) last = i;
            int start = Math.Max(0, Math.Min(last, all.Count - Shown));
            for (int i = start; i < all.Count && _levels.Count < Shown; i++) _levels.Add(all[i]);
            _tipFor = -2;
            Invalidate();
        }

        public Rectangle NodeRect(int i)
        {
            int d = NodeSize, n = Math.Max(1, _levels.Count);
            int pad = Theme.Px(24), span = Math.Max(0, ClientSize.Width - 2 * pad);
            int cx = n == 1 ? ClientSize.Width / 2 : pad + span * i / (n - 1);
            return new Rectangle(cx - d / 2, Theme.Px(4), d, d);
        }

        /// <summary>How far the line from node i to node i+1 is filled, by XP.</summary>
        public double SegmentFill(int i)
        {
            if (_s == null || i + 1 >= _levels.Count) return 0;
            long a = Game.XpForLevel(_levels[i]), b = Game.XpForLevel(_levels[i + 1]);
            return b <= a ? 0 : Math.Max(0, Math.Min(1, (double)(_s.Xp - a) / (b - a)));
        }

        public string TipFor(int i)
        {
            if (_s == null || i < 0 || i >= _levels.Count) return null;
            int lv = _levels[i];
            var sb = new System.Text.StringBuilder("Level " + lv + ":");
            foreach (Reward r in Game.RewardsAt(lv)) sb.Append("\n").Append(r.Name).Append(". ").Append(r.Text).Append(".");
            long need = Game.XpForLevel(lv) - _s.Xp;
            sb.Append("\n").Append(lv <= _s.Level ? "Unlocked" : Game.Num(need) + " XP to go");
            return sb.ToString();
        }

        public int NodeAt(Point p)
        {
            for (int i = 0; i < _levels.Count; i++)
            {
                Rectangle r = NodeRect(i);
                r.Inflate(Theme.Px(10), Theme.Px(4));
                r.Height += Theme.Px(20);   // the "Lv 20" label under it too
                if (r.Contains(p)) return i;
            }
            return -1;
        }

        public string TipAt(Point p) { return TipFor(NodeAt(p)); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = NodeAt(e.Location);
            if (i == _tipFor) return;
            _tipFor = i;
            _tip.SetToolTip(this, i < 0 ? null : TipFor(i));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            if (_s == null || _levels.Count == 0) return;
            int lh = Math.Max(2, Theme.Px(4));
            for (int i = 0; i + 1 < _levels.Count; i++)
            {
                Rectangle a = NodeRect(i), b = NodeRect(i + 1);
                var line = new RectangleF(a.Right + Theme.Px(4), a.Top + a.Height / 2f - lh / 2f, Math.Max(1, b.Left - a.Right - Theme.Px(8)), lh);
                GamePaint.BarXp(g, line, SegmentFill(i));
            }
            for (int i = 0; i < _levels.Count; i++)
            {
                int lv = _levels[i];
                bool on = lv <= _s.Level;
                List<Reward> rs = Game.RewardsAt(lv);
                Rectangle r = NodeRect(i);
                GamePaint.DrawRewardNode(g, r, rs.Count > 0 ? rs[0].Kind : "perk", on);
                string label = "Lv " + lv + (rs.Count > 1 ? " · " + rs.Count : "");
                Size ls = TextRenderer.MeasureText(g, label, Theme.Small, Size.Empty, GamePaint.Flags);
                TextRenderer.DrawText(g, label, Theme.Small, new Point(r.Left + r.Width / 2 - ls.Width / 2, r.Bottom + Theme.Px(5)), on ? Theme.Fg : Theme.Muted, GamePaint.Flags);
            }
        }
    }
}
