using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>One of Google's springs: Material 3's "standard" motion scheme, the calm one, with Google's own numbers.
    /// A spatial spring moves or sizes something and may overshoot a hair; an effects spring changes a colour or how
    /// see-through something is, and never does. Fast is for small things (a switch, a button), default for a part of the
    /// window, slow for all of it.</summary>
    public sealed class Spring
    {
        public readonly double Damping, Stiffness;
        Spring(double damping, double stiffness) { Damping = damping; Stiffness = stiffness; }

        public static readonly Spring FastSpatial = new Spring(0.9, 1400), DefaultSpatial = new Spring(0.9, 700), SlowSpatial = new Spring(0.9, 300);
        public static readonly Spring FastEffects = new Spring(1, 3800), DefaultEffects = new Spring(1, 1600), SlowEffects = new Spring(1, 800);
        /// <summary>A progress bar's own (ProgressIndicatorDefaults): slow, and never past what it shows.</summary>
        public static readonly Spring Progress = new Spring(1, 50);

        /// <summary>Where the spring is <paramref name="t"/> seconds on: how far it still is from its rest, and its speed.
        /// Worked out exactly, so slow and fast screens end up in the same place.</summary>
        public void After(double t, ref double offset, ref double speed)
        {
            double w = Math.Sqrt(Stiffness), x = offset, v = speed;
            if (Damping >= 1)
            {
                double c = v + w * x, fade = Math.Exp(-w * t);
                offset = (x + c * t) * fade;
                speed = (c - w * (x + c * t)) * fade;
                return;
            }
            double wd = w * Math.Sqrt(1 - Damping * Damping), a = Damping * w, s = (v + a * x) / wd;
            double e = Math.Exp(-a * t), cos = Math.Cos(wd * t), sin = Math.Sin(wd * t);
            offset = e * (x * cos + s * sin);
            speed = e * ((s * wd - a * x) * cos - (x * wd + a * s) * sin);
        }
    }

    /// <summary>Google's curves, for what takes a set time instead: the ripple and going from page to page.</summary>
    public static class Easing
    {
        /// <summary>"Standard": cubic-bezier(0.2, 0, 0, 1).</summary>
        public static double Standard(double t) { return Curve(t, 0, 0, 0.2, 0, 0, 1, 1, 1); }

        /// <summary>"Emphasized", for large changes: a soft start, off fast, and a long gentle rest.</summary>
        public static double Emphasized(double t)
        {
            return t < 0.166666 ? Curve(t, 0, 0, 0.05, 0, 0.133333, 0.06, 0.166666, 0.4) : Curve(t, 0.166666, 0.4, 0.208333, 0.82, 0.25, 1, 1, 1);
        }

        /// <summary>The height at x = t of the Bezier curve through these four points.</summary>
        static double Curve(double t, double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3)
        {
            if (t <= x0) return y0;
            if (t >= x3) return y3;
            double lo = 0, hi = 1, s = 0.5;
            for (int i = 0; i < 24; i++)
            {
                s = (lo + hi) / 2;
                if (Along(s, x0, x1, x2, x3) < t) lo = s; else hi = s;
            }
            return Along(s, y0, y1, y2, y3);
        }

        static double Along(double s, double a, double b, double c, double d)
        {
            double r = 1 - s;
            return r * r * r * a + 3 * r * r * s * b + 3 * r * s * s * c + s * s * s * d;
        }
    }

    /// <summary>A number that moves to its target on one of Google's springs (or evenly, in a set time) and has its control painted on the way; a new
    /// target on the way keeps the speed it has. It is there at once when nothing may move (<see cref="Theme.Animate"/>) or
    /// nobody could see it. All of them share one timer, which only runs while something moves.</summary>
    public sealed class Motion
    {
        readonly Control _owner;
        readonly Spring _spring;
        readonly Action _changed;
        double _value, _target, _speed, _last, _reach;   // _reach: how far this goes, which says when it is as good as there
        bool _moving, _started;

        /// <param name="changed">What to do at every step; null paints the control again.</param>
        public Motion(Control owner, Spring spring, double value = 0, Action changed = null)
        {
            _owner = owner; _spring = spring; _changed = changed;
            _value = _target = value;
        }

        /// <summary>One that goes evenly instead, from 0 to 1 in <paramref name="seconds"/>.</summary>
        public Motion(Control owner, double seconds, double value = 0, Action changed = null) : this(owner, null, value, changed) { Seconds = seconds; }

        /// <summary>How long an even one takes from 0 to 1.</summary>
        public double Seconds;

        public double Value { get { return _value; } }
        public float F { get { return (float)_value; } }
        /// <summary>The value kept between 0 and 1, for colours and sizes that can't overshoot.</summary>
        public double Part { get { return Math.Max(0, Math.Min(1, _value)); } }
        public double Target { get { return _target; } }
        public bool Moving { get { return _moving; } }

        /// <summary>Between two sizes or places.</summary>
        public float Between(float from, float to) { return from + (to - from) * F; }

        public void To(double target)
        {
            if (target == _target && (_moving || _value == target)) return;
            _target = target;
            if (!Possible(_owner)) { Jump(target); return; }
            Start();
        }

        public void To(bool on) { To(on ? 1 : 0); }

        /// <summary>Be there now.</summary>
        public void Jump(double value)
        {
            bool other = _value != value;
            _value = _target = value;
            Stop();
            if (other) Changed();
        }

        /// <summary>From here to the target, whatever it was doing.</summary>
        public void Run(double from, double to)
        {
            if (!Possible(_owner)) { Jump(to); return; }
            _value = from; _speed = 0; _target = to;
            Start();
            Changed();
        }

        /// <summary>A push (a speed, a second): it swings out and comes back to where it rests.</summary>
        public void Kick(double speed)
        {
            if (!Possible(_owner)) return;
            _speed += speed;
            Start();
        }

        /// <summary>Whether something on this control may move: motion is on, and it is on screen.</summary>
        public static bool Possible(Control c)
        {
            return Theme.Animate && c != null && c.IsHandleCreated && !c.IsDisposed && c.Visible;
        }

        void Start()
        {
            _reach = Math.Max(_moving ? _reach : 0, Math.Abs(_target - _value));
            if (_reach == 0) _reach = 1;
            if (_moving) return;
            _moving = true;
            _started = false;
            Running.Add(this);
            if (_timer == null)
            {
                _timer = new Timer { Interval = 10 };   // Windows makes it the next beat of its clock: 64 a second
                _timer.Tick += delegate { Tick(); };
            }
            _timer.Start();
        }

        void Stop()
        {
            _speed = 0;
            if (!_moving) return;
            _moving = false;
            Running.Remove(this);
            if (Running.Count == 0 && _timer != null) _timer.Stop();
        }

        void Changed() { if (_changed != null) _changed(); else if (_owner != null) _owner.Invalidate(); }

        void Step(double now)
        {
            if (!Possible(_owner)) { Jump(_target); return; }
            // it starts with the first step, not with the click: what the click did (a page filled, a period counted) may
            // have taken longer than the motion. A long step is cut for the same reason.
            double dt = _started ? Math.Min(MaxStep, now - _last) : 0;
            _started = true;
            _last = now;
            if (dt <= 0) return;
            double off = _value - _target;
            if (_spring == null)
            {
                double by = dt / Seconds;
                if (Math.Abs(off) <= by) { Jump(_target); return; }
                _value -= Math.Sign(off) * by;
                Changed();
                return;
            }
            _spring.After(dt, ref off, ref _speed);
            if (Math.Abs(off) < Rest * _reach && Math.Abs(_speed) < RestSpeed * _reach) { Jump(_target); return; }
            _value = _target + off;
            Changed();
        }

        // ---- the one timer
        const double Rest = 0.002, RestSpeed = 0.1, MaxStep = 0.064;
        static readonly List<Motion> Running = new List<Motion>();
        static readonly Stopwatch Watch = Stopwatch.StartNew();
        static Timer _timer;

        /// <summary>The time in seconds (tests and pictures step their own).</summary>
        public static Func<double> Clock = Real;
        public static double Real() { return Watch.Elapsed.TotalSeconds; }
        /// <summary>How many things move right now.</summary>
        public static int Count { get { return Running.Count; } }

        /// <summary>What moves on this control or inside it is there now.</summary>
        public static void Settle(Control c)
        {
            foreach (Motion m in Running.ToArray()) if (m._moving && (m._owner == c || c.Contains(m._owner))) m.Jump(m._target);
        }

        /// <summary>One step of everything that moves.</summary>
        public static void Tick()
        {
            double now = Clock();
            foreach (Motion m in Running.ToArray())
            {
                if (!m._moving) continue;   // another one's step ended it
                try { m.Step(now); }
                catch (Exception ex) { m._value = m._target; m.Stop(); Log.Error("motion failed", ex); }
            }
        }

        // ---- for the windows that fade
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd, int key, byte alpha, int flags);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out int key, out byte alpha, out int flags);
        public const int Layered = 0x80000;   // WS_EX_LAYERED, for CreateParams

        /// <summary>How solid a layered window is, 0 to 1. (Form.Opacity takes the style away again at 1, which can blink.)</summary>
        public static void Solid(Form f, double part)
        {
            if (f.IsHandleCreated) SetLayeredWindowAttributes(f.Handle, 0, (byte)Math.Round(255 * Math.Max(0, Math.Min(1, part))), 2);   // LWA_ALPHA
        }

        /// <summary>How solid it is now, for tests and pictures.</summary>
        public static double SolidOf(Form f)
        {
            int key, flags; byte alpha;
            return GetLayeredWindowAttributes(f.Handle, out key, out alpha, out flags) ? alpha / 255.0 : 0;
        }
    }

    /// <summary>Where a new page is from the one before, which says how it comes: another part of the app (a fade), one step
    /// deeper (it slides in from the right), or one step back (from the left).</summary>
    public enum Way { Top, Forward, Back }

    /// <summary>Google's transitions from one page to another: what was there fades into the ground, then the new page comes
    /// out of it ("top level"); between a page and what it opens both slide a little to one side meanwhile ("forward and
    /// backward"). A picture of the old page lies over the window while the new one is made under it; the mouse and
    /// the keyboard go through, so nothing waits for it. The new page shows through as it is, unless it slides: then a picture
    /// of it does.</summary>
    public sealed class PageFade : Form
    {
        // Google's (MaterialFadeThrough, MaterialSharedAxis): the time, the old page's share of the way, and how far they slide
        const double Seconds = 0.45, Out = 0.35;
        static int Slide { get { return Theme.Px(30); } }
        readonly Form _over;
        readonly Rectangle _area;
        readonly Bitmap _old;
        Bitmap _new;               // only when it slides
        IntPtr _oldPicture, _newPicture;   // the two as Windows wants them, made once
        readonly Way _where;
        readonly Motion _way;
        Rectangle _card;
        int _ground = -1;
        double _part;              // the way done, 0 to 1
        Timer _late;               // a page that asks something first (a message box): don't lie there until it is answered
        static PageFade _now;

        /// <summary>The fade on screen, or null.</summary>
        public static PageFade Current { get { return _now; } }

        /// <summary>Lay a picture of this part of the window over it. Null when nothing may move: then just change the page.</summary>
        public static PageFade Begin(Form over, Rectangle area, Way where = Way.Top)
        {
            if (_now != null) { _now.Dispose(); return null; }   // two quick clicks: the second page is there at once
            if (!Motion.Possible(over) || over.WindowState == FormWindowState.Minimized || area.Width < 1 || area.Height < 1) return null;
            Bitmap old = null;
            try
            {
                old = Picture(over, area);
                if (old == null) return null;
                _now = new PageFade(over, area, old, where);
                _now.Show(over);
                _now.Update();
                Motion.Solid(_now, 1);
                return _now;
            }
            catch (Exception ex)
            {
                Log.Error("page fade failed", ex);
                if (_now != null) _now.Dispose(); else if (old != null) old.Dispose();
                return null;
            }
        }

        PageFade(Form over, Rectangle area, Bitmap old, Way where)
        {
            _over = over; _area = area; _old = old; _where = where;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            BackColor = Theme.Window;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Bounds = over.RectangleToScreen(area);
            _way = new Motion(this, Seconds, 0, Step);
            _late = new Timer { Interval = 700 };
            _late.Tick += delegate { Dispose(); };
            _late.Start();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Motion.Layered | 0x08000000 | 0x80 | 0x20;   // WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW, WS_EX_TRANSPARENT (click-through)
                return cp;
            }
        }

        /// <summary>The new page is in place: paint it and let it come. <paramref name="card"/>: the card both pages lie on
        /// (in the window's coordinates), which then stays; empty when the whole window under the header changes.
        /// <paramref name="page"/>: what holds the new page.</summary>
        public void Go(Rectangle card, Control page)
        {
            _card = card;
            _late.Stop();
            RedrawWindow(_over.Handle, IntPtr.Zero, IntPtr.Zero, 0x180);   // RDW_UPDATENOW | RDW_ALLCHILDREN
            if (IsDisposed) return;
            if (_where == Way.Top) { _way.To(1); return; }
            // its picture once it is all in place: some of it is only put right after the page has opened (a box's text, a scrollbar)
            BeginInvoke((Action)delegate
            {
                if (IsDisposed || _over.IsDisposed) return;
                try
                {
                    Motion.Settle(page);   // a picture doesn't grow: what fills up on it is full
                    RedrawWindow(_over.Handle, IntPtr.Zero, IntPtr.Zero, 0x180);
                    _new = Under(_over, _area);
                    if (_new != null) { _oldPicture = _old.GetHbitmap(); _newPicture = _new.GetHbitmap(); }
                }
                catch (Exception ex) { Log.Error("page slide failed", ex); }   // then it only fades
                if (!IsDisposed) _way.To(1);
            });
        }

        /// <summary>The pages slide, for tests.</summary>
        public bool Slides { get { return _where != Way.Top; } }

        void Step()
        {
            if (IsDisposed) return;
            if (!_way.Moving || !_over.Visible || _over.RectangleToScreen(_area) != Bounds) { Dispose(); return; }   // done, or the window went or moved
            _part = Easing.Emphasized(_way.Part);
            if (_new != null)
            {
                if (_part > Out && Slide * (1 - _part) < 0.5) { Dispose(); return; }   // it is where the page is: let that be seen, and answer the mouse
                Invalidate(); Update();
                return;
            }
            int ground = (int)Math.Round(255 * Math.Min(1, _part / Out));
            if (ground != _ground) { _ground = ground; Invalidate(); Update(); }
            Motion.Solid(this, 1 - (_part - Out) / (1 - Out));
        }

        /// <summary>Both pages are beside their place, the old one going, the new one coming.</summary>
        void PaintSlide(Graphics g)
        {
            // on a card its edge stays, and what moves is cut off inside its round corners
            Rectangle r = new Rectangle(0, 0, _area.Width, _area.Height);
            if (_card.Width > 0) { r = new Rectangle(_card.X - _area.X, _card.Y - _area.Y, _card.Width, _card.Height); r.Inflate(-(int)(0.3f * Theme.CardRadius + 1), -(int)(0.3f * Theme.CardRadius + 1)); }
            bool leaving = _part < Out;
            double solid = leaving ? 1 - _part / Out : (_part - Out) / (1 - Out), way = _where == Way.Forward ? 1 : -1;
            int x = (int)Math.Round(way * Slide * (leaving ? -_part : 1 - _part));
            if (_card.Width > 0) Lay(g, _oldPicture, new Rectangle(0, 0, _area.Width, _area.Height), 0, 255);
            using (var b = new SolidBrush(_card.Width > 0 ? Theme.Bg : Theme.Window)) g.FillRectangle(b, r);
            Lay(g, leaving ? _oldPicture : _newPicture, r, x, (byte)Math.Round(255 * Math.Max(0, Math.Min(1, solid))));
        }

        /// <summary>The part of a picture that belongs in <paramref name="r"/>, moved sideways and cut off there. Windows does it:
        /// GDI+ takes several times as long for a see-through picture of this size.</summary>
        static void Lay(Graphics g, IntPtr picture, Rectangle r, int dx, byte solid)
        {
            Rectangle to = Rectangle.Intersect(new Rectangle(r.X + dx, r.Y, r.Width, r.Height), r);
            if (solid == 0 || to.Width < 1 || to.Height < 1) return;
            IntPtr dc = g.GetHdc(), from = CreateCompatibleDC(dc), before = SelectObject(from, picture);
            try { AlphaBlend(dc, to.X, to.Y, to.Width, to.Height, from, to.X - dx, to.Y, to.Width, to.Height, solid << 16); }
            finally { SelectObject(from, before); DeleteDC(from); g.ReleaseHdc(dc); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (_new != null) { PaintSlide(g); return; }
            if (_ground < 255 || _card.Width > 0)
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_old, new Rectangle(0, 0, _area.Width, _area.Height));
                g.CompositingMode = CompositingMode.SourceOver;
            }
            if (_ground <= 0) return;
            if (_card.Width <= 0) { using (var b = new SolidBrush(Color.FromArgb(_ground, Theme.Window))) g.FillRectangle(b, 0, 0, _area.Width, _area.Height); return; }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Color.FromArgb(_ground, Theme.Bg)))
            using (GraphicsPath p = HeroPanel.Rounded(new RectangleF(_card.X - _area.X, _card.Y - _area.Y, _card.Width, _card.Height), Theme.CardRadius))
                g.FillPath(b, p);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_now == this) _now = null;
                _late.Dispose();
                _old.Dispose();
                if (_new != null) _new.Dispose();
                if (_oldPicture != IntPtr.Zero) DeleteObject(_oldPicture);
                if (_newPicture != IntPtr.Zero) DeleteObject(_newPicture);
                _oldPicture = _newPicture = IntPtr.Zero;
            }
            base.Dispose(disposing);
        }

        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr hwnd, IntPtr rect, IntPtr region, int flags);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, int flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr what);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr what);
        [DllImport("msimg32.dll")] static extern bool AlphaBlend(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int fw, int fh, int how);

        /// <summary>The picture of a part of the window, in its coordinates (tests take their own: their desktop is never shown).</summary>
        public static Func<Form, Rectangle, Bitmap> Picture = FromScreen;

        /// <summary>The same of what lies under the fade, the new page.</summary>
        public static Func<Form, Rectangle, Bitmap> Under = FromWindow;

        /// <summary>The window as Windows keeps it for the screen, without what lies over it.</summary>
        public static Bitmap FromWindow(Form f, Rectangle r)
        {
            using (var whole = new Bitmap(f.ClientSize.Width, f.ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                DwmFlush();   // what was just painted is in it
                bool ok;
                using (Graphics g = Graphics.FromImage(whole))
                {
                    IntPtr dc = g.GetHdc();
                    try { ok = PrintWindow(f.Handle, dc, 3); }   // PW_CLIENTONLY | PW_RENDERFULLCONTENT
                    finally { g.ReleaseHdc(dc); }
                }
                return ok ? whole.Clone(r, whole.PixelFormat) : null;
            }
        }

        /// <summary>Copied from the screen: exactly what you were looking at, a page scrolled halfway down too (DrawToBitmap
        /// draws that from its top). Where another window lies over this one its pixels come along, and stay under it.</summary>
        public static Bitmap FromScreen(Form f, Rectangle r)
        {
            var b = new Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            DwmFlush();   // the menu this was picked from has closed, but may still be on the screen for one picture
            try { using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(f.PointToScreen(r.Location), Point.Empty, r.Size); return b; }
            catch (System.ComponentModel.Win32Exception) { b.Dispose(); return null; }   // a locked screen
        }
    }
}
