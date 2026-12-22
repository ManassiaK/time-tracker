using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>What Google's buttons do under a click: the corners get squarer, and a soft-edged wave in the text's colour
    /// spreads from the mouse over the button and fades once it is let go. Both play long enough to be seen however short
    /// the click. The numbers are Google's (Material's web ripple, the buttons of its Android library).
    /// Where nothing may move (<see cref="Motion.Possible"/>) a pressed control is squarer and tinted at once.</summary>
    public sealed class Press
    {
        const double Grow = 0.45, In = 0.105, Out = 0.375, Least = 0.225;   // seconds: the wave's way, its coming and going, and how long it stays at least
        const double Tint = 0.12, Enough = 0.75;                            // how strong it is, and how square a short click gets the corners

        readonly Control _owner;
        readonly Action _changed;
        readonly Motion _shape, _wave, _seen;
        bool _held, _byMouse;
        PointF? _at;   // where the wave starts; null: the middle

        /// <param name="changed">What to do at every step; null paints the control again.</param>
        public Press(Control owner, Action changed = null)
        {
            _owner = owner;
            _changed = changed;
            _shape = new Motion(owner, Spring.DefaultEffects, 0, Step);
            _wave = new Motion(owner, Grow, 0, Step);
            _seen = new Motion(owner, In, 0, Step);
        }

        public bool Held { get { return _held; } }

        /// <summary>How far it is pressed, 0 to 1.</summary>
        public double Part { get { return _shape.Part; } }

        /// <summary>A corner between its usual roundness and the pressed one.</summary>
        public float Corner(float usual, float pressed) { return usual + (Math.Min(usual, pressed) - usual) * (float)_shape.Part; }

        /// <summary>The mouse went down here.</summary>
        public void Down(PointF at) { _byMouse = true; Start(at); }

        /// <summary>It was let go.</summary>
        public void Up()
        {
            if (!_held) return;
            _held = false;
            Settle();
            Changed();
        }

        /// <summary>The mouse left, or the control was turned off.</summary>
        public void Leave() { _byMouse = false; Up(); }

        /// <summary>It was clicked: by the keyboard the wave comes from the middle, a click of the mouse has its own already.</summary>
        public void Clicked()
        {
            if (!_byMouse) Tap(null);
            _byMouse = false;
        }

        /// <summary>Pressed and let go.</summary>
        public void Tap(PointF? at) { Start(at); Up(); }

        void Start(PointF? at)
        {
            _held = true;
            _at = at;
            _shape.To(1);
            if (Motion.Possible(_owner)) { _wave.Run(0, 1); _seen.Seconds = In; _seen.To(1); }
            Changed();
        }

        void Step() { Settle(); Changed(); }

        void Settle()
        {
            if (_held) return;
            if (_shape.Target == 1 && _shape.Value > Enough) _shape.To(0);
            if (_seen.Target == 1 && _wave.Value * Grow >= Least) { _seen.Seconds = Out; _seen.To(0); }
        }

        void Changed() { if (_changed != null) _changed(); else _owner.Invalidate(); }

        /// <summary>Paint the wave over the control's colour, under its text. <paramref name="shape"/> is what it stays
        /// inside, <paramref name="r"/> that shape's bounds, <paramref name="ink"/> the text's colour.</summary>
        public void Paint(Graphics g, GraphicsPath shape, RectangleF r, Color ink)
        {
            bool still = _held && _seen.Value == 0 && !_seen.Moving;
            double seen = still ? 1 : _seen.Part, way = still ? 1 : Ease(_wave.Part);
            int alpha = (int)Math.Round(255 * Tint * seen);
            if (alpha <= 0 || r.Width <= 0 || r.Height <= 0) return;
            Color full = Color.FromArgb(alpha, ink);
            if (way >= 1) { using (var b = new SolidBrush(full)) g.FillPath(b, shape); return; }

            const float solid = 0.65f;   // of the wave; the rest is its soft edge
            float longer = Math.Max(r.Width, r.Height), across = (float)Math.Sqrt(r.Width * r.Width + r.Height * r.Height);
            float end = Math.Max((across + Theme.Px(10) + Math.Max(0.35f * longer, Theme.Px(75))) / 2f, across / 2f / solid);
            float radius = 0.1f * longer + (end - 0.1f * longer) * (float)way;
            float mx = r.X + r.Width / 2f, my = r.Y + r.Height / 2f;
            float x = _at.HasValue ? _at.Value.X + (mx - _at.Value.X) * (float)way : mx, y = _at.HasValue ? _at.Value.Y + (my - _at.Value.Y) * (float)way : my;
            using (var circle = new GraphicsPath())
            {
                circle.AddEllipse(x - radius, y - radius, 2 * radius, 2 * radius);
                using (var b = new PathGradientBrush(circle))   // paints nothing outside its circle, and the shape's own edge stays smooth
                {
                    b.CenterPoint = new PointF(x, y);
                    b.CenterColor = full;
                    b.SurroundColors = new[] { Color.FromArgb(0, ink) };
                    b.Blend = new Blend { Positions = new[] { 0f, 1 - solid, 1f }, Factors = new[] { 0f, 1f, 1f } };
                    g.FillPath(b, shape);
                }
            }
        }

        /// <summary>Google's standard easing, cubic-bezier(0.2, 0, 0, 1): off at once, then slower and slower.</summary>
        public static double Ease(double t)
        {
            if (t <= 0) return 0;
            if (t >= 1) return 1;
            double lo = 0, hi = 1, s = t;
            for (int i = 0; i < 24; i++)
            {
                s = (lo + hi) / 2;
                if (0.6 * (1 - s) * (1 - s) * s + s * s * s < t) lo = s; else hi = s;
            }
            return 3 * (1 - s) * s * s + s * s * s;
        }
    }
}
