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
