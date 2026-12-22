using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace TimeTracker
{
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
        public static readonly string[] Styles = { "classic", "stars", "yours", "fireworks", "goldshower", "snow" };

        /// <summary>How long the card naming what you earned stays up (the pieces are gone after Seconds).</summary>
        public const double NewsSeconds = 10;
        /// <summary>One piece of news on the card: its medal (or level pill) and the lines next to it.</summary>
        sealed class NewsBlock { public GameEvent Event; public List<string> Lines = new List<string>(); public bool Lead; }
        readonly List<NewsBlock> _news = new List<NewsBlock>();
        string _more;                    // "+2 more", or null
        Color _newsColor = Theme.Accent;
        bool _falling = true;            // a piece was still in the window at the last step

        public int Pieces { get { return _pieces.Count; } }
        public string Style { get { return _style; } }
        /// <summary>The card's lines from top to bottom: each event's title and text, the best badge's details, and "+N more".</summary>
        public List<string> NewsLines
        {
            get
            {
                var l = new List<string>();
                foreach (NewsBlock b in _news) l.AddRange(b.Lines);
                if (_more != null) l.Add(_more);
                return l;
            }
        }
        /// <summary>Where the card is drawn (empty when there's no news).</summary>
        public Rectangle NewsRect { get { return _news.Count == 0 ? Rectangle.Empty : CardRect(); } }

        /// <summary>Name what was earned in a card that stays a few seconds after the burst: up to three events, the first
        /// badge large, with its story (GameEvent.Details). A window too short for all of it gets fewer lines.</summary>
        public void SetNews(List<GameEvent> news)
        {
            _news.Clear();
            _more = null;
            if (news == null || news.Count == 0) { Invalidate(); return; }
            GameEvent lead = news.Find(e => e.Kind == "badge") ?? news[0];
            int shown = Math.Min(3, news.Count);
            if (news.IndexOf(lead) >= shown) lead = news[0];
            for (int i = 0; i < shown; i++)
            {
                var b = new NewsBlock { Event = news[i], Lead = news[i] == lead };
                b.Lines.Add(news[i].Title ?? "");
                if (!string.IsNullOrEmpty(news[i].Text)) b.Lines.Add(news[i].Text);
                if (b.Lead) b.Lines.AddRange(news[i].Details);
                _news.Add(b);
            }
            if (news.Count > shown) _more = "+" + (news.Count - shown) + " more";
            NewsBlock big = _news.Find(b => b.Lead);
            while (CardRect().Height > Height - Theme.Px(16))
            {
                if (big.Lines.Count > 2) big.Lines.RemoveAt(big.Lines.Count - 1);
                else if (_news.Count > 1)
                {
                    _news.RemoveAt(_news[_news.Count - 1] == big ? _news.Count - 2 : _news.Count - 1);
                    _more = "+" + (news.Count - _news.Count) + " more";
                }
                else break;
            }
            _newsColor = lead.Kind == "badge" && lead.Tier > 0 ? GamePaint.TierColor(lead.Tier) : GamePaint.Xp;
            if (_newsColor.ToArgb() == Key.ToArgb()) _newsColor = Color.FromArgb(254, 0, 254);
            Invalidate();
        }

        static int CardPad() { return Theme.Px(16); }
        static int LineGap() { return Theme.Px(3); }
        static int BlockGap() { return Theme.Px(12); }
        static int MedalSize(NewsBlock b) { return Theme.Px(b.Lead ? 56 : 32); }
        static Font LineFont(NewsBlock b, int i) { return i == 0 ? (b.Lead ? Theme.Mid : Theme.BaseBold) : i == 1 && b.Lead ? Theme.Base : Theme.Small; }
        static Size Measure(string s, Font f) { return TextRenderer.MeasureText(s, f, Size.Empty, GamePaint.Flags); }

        /// <summary>The width kept for the medals and level pills, with room for the big medal's glow.</summary>
        int IconWidth()
        {
            int w = 0;
            foreach (NewsBlock b in _news)
                w = Math.Max(w, b.Event.Kind == "badge" ? MedalSize(b) + 2 * (int)Math.Ceiling(GamePaint.GlowPad(MedalSize(b)))
                                                        : Measure("Lv " + b.Event.Level, Theme.BaseBold).Width + Theme.Px(14));
            return w;
        }

        static int TextHeight(NewsBlock b)
        {
            int h = 0;
            for (int i = 0; i < b.Lines.Count; i++) h += Measure(b.Lines[i], LineFont(b, i)).Height + (i > 0 ? LineGap() : 0);
            return h;
        }

        static int BlockHeight(NewsBlock b) { return Math.Max(TextHeight(b), b.Event.Kind == "badge" ? MedalSize(b) : 0); }

        Rectangle CardRect()
        {
            int pad = CardPad(), side = IconWidth() + Theme.Px(12), w = 0, h = 0;
            int maxText = Math.Max(Theme.Px(80), (int)(Width * 0.9) - 2 * pad - side);
            foreach (NewsBlock b in _news)
            {
                for (int i = 0; i < b.Lines.Count; i++) w = Math.Max(w, Math.Min(Measure(b.Lines[i], LineFont(b, i)).Width, maxText));
                h += BlockHeight(b) + (h > 0 ? BlockGap() : 0);
            }
            if (_more != null) h += BlockGap() + Measure(_more, Theme.Small).Height;
            int cw = w + 2 * pad + side, ch = h + 2 * pad;
            return new Rectangle((Width - cw) / 2, Math.Max(Theme.Px(8), (int)(Height * 0.28) - ch / 2), cw, ch);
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
            int pad = CardPad(), icon = IconWidth(), x = r.Left + pad + icon + Theme.Px(12), tw = r.Right - pad - x, y = r.Top + pad;
            foreach (NewsBlock b in _news)
            {
                int bh = BlockHeight(b), ms = MedalSize(b), mid = r.Left + pad + icon / 2;
                if (b.Event.Kind == "badge")
                    GamePaint.DrawMedal(g, new RectangleF(mid - ms / 2f, y + (bh - ms) / 2f, ms, ms), b.Event.Glyph ?? "ribbon", b.Event.Tier, b.Lead, b.Event.Art);
                else
                {
                    Size ps = GamePaint.PillSize(g, b.Event.Level);
                    GamePaint.Pill(g, new Rectangle(mid - ps.Width / 2, y + (bh - ps.Height) / 2, ps.Width, ps.Height), b.Event.Level, 0);
                }
                int ty = y + (bh - TextHeight(b)) / 2;
                for (int i = 0; i < b.Lines.Count; i++)
                {
                    Font f = LineFont(b, i);
                    int lh = Measure(b.Lines[i], f).Height;
                    TextRenderer.DrawText(g, b.Lines[i], f, new Rectangle(x, ty, tw, lh), i == 0 || i == 1 && b.Lead ? Theme.Fg : Theme.Muted, bg, GamePaint.Flags | TextFormatFlags.EndEllipsis);
                    ty += lh + LineGap();
                }
                y += bh + BlockGap();
            }
            if (_more != null) TextRenderer.DrawText(g, _more, Theme.Small, new Point(x, y), Theme.Muted, bg, GamePaint.Flags);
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
            else if (_style == "snow")
                colors = new[] { Color.FromArgb(110, 170, 235), Color.FromArgb(140, 190, 245), Color.FromArgb(80, 140, 215), Color.FromArgb(170, 205, 245), Color.FromArgb(125, 155, 200) };   // ice blues: seen on light and dark
            else if (_style == "yours")
            {
                Color t = tint ?? Theme.Accent;
                colors = new[] { t, Theme.Blend(t, Color.White, 0.65), Theme.Blend(t, Color.White, 0.35), Theme.Blend(t, Color.Black, 0.7), Theme.Blend(t, Color.Black, 0.85) };
            }
            for (int i = 0; i < colors.Length; i++) if (colors[i].ToArgb() == Key.ToArgb()) colors[i] = Color.FromArgb(254, 0, 254);   // never the see-through colour
            float s = Theme.S;
            int n = _style == "stars" ? 110 : _style == "fireworks" ? 135 : _style == "goldshower" ? 140 : _style == "snow" ? 130 : 150;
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
                else if (_style == "snow")
                {
                    // small flakes drifting down from the top, slower than the gold and a little sideways
                    p.X = (float)(rnd.NextDouble() * area.Width); p.Y = -(float)(rnd.NextDouble() * area.Height * 0.7) - 10 * s;
                    ang = 90 + (rnd.NextDouble() - 0.5) * 50; speed = (90 + rnd.NextDouble() * 120) * s;
                    p.Gravity = 0.08f;
                    p.W = p.H = (3 + (float)rnd.NextDouble() * 4) * s;
                    p.Spin *= 0.3f;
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

        /// <summary>No pieces, only the card with the news: when Windows' "Animation effects" are off.</summary>
        public void Still() { _pieces.Clear(); }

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
            bool falling = false;
            foreach (Piece p in _pieces)
            {
                p.Vy += gravity * p.Gravity * dt;
                p.Vx *= (float)Math.Pow(0.35, dt);
                p.Vy = Math.Min(p.Vy, 600 * Theme.S);   // flutter down rather than drop
                p.X += p.Vx * dt; p.Y += p.Vy * dt;
                p.Angle += p.Spin * dt;
                if (p.Y <= Height + 20) falling = true;
            }
            if (falling || _falling) Invalidate();   // the card alone doesn't need painting again
            _falling = falling;
            if (now >= (_news.Count > 0 ? NewsSeconds : Seconds)) { _timer.Stop(); if (Visible) Close(); return false; }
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
            if (_news.Count > 0) PaintNews(g);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
