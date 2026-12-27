using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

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
            if (f is PageFade) return ((PageFade)f).Solid;
            int key, flags; byte alpha;
            return GetLayeredWindowAttributes(f.Handle, out key, out alpha, out flags) ? alpha / 255.0 : 0;
        }
    }

    /// <summary>Where a new page is from the one before, which says how it comes: another part of the app (a fade), one step
    /// deeper (it slides in from the right), or one step back (from the left).</summary>
    public enum Way { Top, Forward, Back }

    /// <summary>From one page to another. A picture of the old page lies over the window while the new one is made under it; the
    /// mouse and the keyboard go through, so nothing waits for it. Another part of the app: the picture gets see-through until
    /// the new page is all there, straight from the one to the other. Windows' compositor does that, nothing is painted again, so it is
    /// as smooth in a window as large as a 4K screen. (Google's own "fade through" goes over the bare ground: in a dark window the page
    /// blinked black, and each step painted all of it.) Between a page and what it opens both slide a little to one side
    /// meanwhile, as Google's do ("forward and backward"): then a picture of the new page comes, too.
    /// Two things no test on a hidden desktop can see, as Windows never puts the picture of that one together. The window's picture and how
    /// solid it is are given to Windows in one step (UpdateLayeredWindow): one that waits to be painted lies there black until this
    /// thread has made the new page (the user saw it: "it still flashes"). And a thread of its own takes the steps, one for each
    /// picture of the screen: this one still paints and counts, and its timer can't keep the screen's time.</summary>
    public sealed class PageFade : Form
    {
        const double Fade = 0.2;                 // seconds from the one page to the other
        // Google's (MaterialSharedAxis), for a slide: the time, the old page's share of the way, and how far they go
        const double Seconds = 0.45, Out = 0.35;
        static int Slide { get { return Theme.Px(30); } }
        /// <summary>The most a slide paints at every step, in pixels: half a 4K screen. In a larger window it can't keep up, and only fades.</summary>
        const int MostSlide = 4500000;
        readonly Form _over;
        readonly Rectangle _area;
        Layer _old, _new, _frame;  // the two pages, and what a slide paints; the last two only when it slides
        readonly Way _where;
        readonly Motion _way;      // the steps when the tests or the pictures keep the time
        readonly object _gate = new object();   // the pictures and the steps: two threads have them
        bool _held, _stopped;
        double _seconds = Fade;
        IntPtr _window, _under;
        Rectangle _card;
        double _part, _solid = 1;  // the way done, and how solid the window is, 0 to 1
        readonly Rectangle _place; // where the window's part was on the screen
        Timer _late;               // a page that asks something first (a message box): don't lie there until it is answered
        static PageFade _now;

        /// <summary>The fade on screen, or null.</summary>
        public static PageFade Current { get { return _now; } }

        /// <summary>Lay a picture of this part of the window over it. Null when nothing may move: then just change the page.
        /// One that is still on its way is in the picture as far as it got, so quick clicks go on from there.</summary>
        public static PageFade Begin(Form over, Rectangle area, Way where = Way.Top)
        {
            PageFade before = _now, now = null;
            try
            {
                if (!Motion.Possible(over) || over.WindowState == FormWindowState.Minimized || area.Width < 1 || area.Height < 1) return null;
                Layer old = before != null ? before.Seen(over, area) : null;
                if (old == null) old = Layer.Of(over, area);
                if (old == null) return null;
                now = new PageFade(over, area, old, where);
                now._window = now.Handle;
                now.Put(true, 1);   // first the picture, then the window: it is never there without one
                now.Show(over);
                return _now = now;
            }
            catch (Exception ex)
            {
                Log.Error("page fade failed", ex);
                if (now != null) now.Dispose();
                return null;
            }
            finally { if (before != null) before.Dispose(); }   // under the new one, which looks just like it
        }

        /// <summary>What you see of a fade on its way, or null for another place: made from its two pages, as whether a copy of the
        /// screen has a see-through window in it is up to Windows.</summary>
        Layer Seen(Form over, Rectangle area)
        {
            lock (_gate) _held = true;   // it waits where it is, or the picture is behind what you see
            if (over != _over || area != _area || _old == null) return null;
            Layer all;
            if (_solid < 1) using (Bitmap b = Under(over, area)) { if (b == null) return null; all = new Layer(b); }
            else all = new Layer(area.Size);
            all.Lay(_frame ?? _old, new Rectangle(Point.Empty, area.Size), 0, (byte)Math.Round(255 * _solid));
            return all;
        }

        PageFade(Form over, Rectangle area, Layer old, Way where)
        {
            _over = over; _area = area; _old = old; _where = where;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            BackColor = Theme.Window;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);   // no double buffer: it paints one finished picture
            Bounds = _place = over.RectangleToScreen(area);
            over.LocationChanged += Moved; over.SizeChanged += Moved; over.VisibleChanged += Moved;
            _way = new Motion(this, Fade, 0, Step);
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

        /// <summary>The window went or moved: its picture can't lie where it was.</summary>
        void Moved(object s, EventArgs e) { if (!IsDisposed && (!_over.Visible || _over.RectangleToScreen(_area) != _place)) Dispose(); }

        /// <summary>The new page is in place: paint it and let it come. <paramref name="card"/>: the card both pages lie on
        /// (in the window's coordinates), which then stays; empty when the whole window under the header changes.
        /// <paramref name="page"/>: what holds the new page.</summary>
        public void Go(Rectangle card, Control page)
        {
            _card = card;
            _late.Stop();
            PaintNow(_over);
            // once it is all in place: some of it is only put right after the page has opened (a box's text, a scrollbar)
            if (!IsDisposed) BeginInvoke((Action)delegate { Come(page); });
        }

        /// <summary>Paint what waits to be painted in this window and all it holds, before going on.</summary>
        public static void PaintNow(Form f) { RedrawWindow(f.Handle, IntPtr.Zero, IntPtr.Zero, 0x180); }   // RDW_UPDATENOW | RDW_ALLCHILDREN

        void Come(Control page)
        {
            if (IsDisposed || _over.IsDisposed) return;
            if (!_over.Visible) { Dispose(); return; }
            try
            {
                if (Slides) Motion.Settle(page);   // a picture doesn't grow: what fills up on it is full
                PaintNow(_over);
                if (IsDisposed) return;
                if (Slides)
                    using (Bitmap b = Under(_over, _area))
                        if (b != null) { _frame = new Layer(_area.Size); _frame.Lay(_old, new Rectangle(Point.Empty, _area.Size), 0, 255); _new = new Layer(b); _seconds = Seconds; }
            }
            catch (Exception ex) { Log.Error("page slide failed", ex); }   // then it only fades
            if (IsDisposed) return;
            if (!Equals(Motion.Clock, (Func<double>)Motion.Real)) { _way.Seconds = _seconds; _way.To(1); return; }
            _late.Interval = 2000; _late.Start();   // whatever happens to the thread, the old page doesn't stay
            _under = _over.Handle;
            try { new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "page fade" }.Start(); }
            catch (Exception ex) { Log.Error("page fade failed", ex); Dispose(); }
        }

        /// <summary>The steps, in step with the screen, on a thread of their own.</summary>
        void Run()
        {
            try
            {
                for (double start = -1; ; )
                {
                    if (DwmFlush() != 0) Thread.Sleep(10);   // until the screen has the last one
                    lock (_gate)
                    {
                        if (_stopped) return;
                        if (!IsWindowVisible(_under)) break;   // closed meanwhile: Windows leaves this one where it is, over whatever is there now
                        if (_held) continue;
                        double now = Motion.Real();
                        if (start < 0) start = now;
                        if (!Reach(Math.Min(1, (now - start) / _seconds))) break;
                    }
                }
            }
            catch (Exception ex) { Log.Error("page fade failed", ex); }
            try { BeginInvoke((Action)Dispose); }
            catch (InvalidOperationException) { }   // it has gone meanwhile
        }

        /// <summary>The pages slide, for tests.</summary>
        public bool Slides { get { return _where != Way.Top && (long)_area.Width * _area.Height <= MostSlide; } }

        void Step()
        {
            if (IsDisposed) return;
            bool on = _way.Moving;
            if (on) lock (_gate) on = Reach(_way.Part);
            if (!on) Dispose();
        }

        /// <summary>What there is to see that part of the way, 0 to 1. False: it is where the page is, so let that be seen.</summary>
        bool Reach(double way)
        {
            if (_new == null) { _solid = 1 - way; Put(false, _solid); return way < 1; }
            _part = Easing.Emphasized(way);
            if (_part > Out && Slide * (1 - _part) < 0.5) return false;
            PaintSlide();
            Put(true, 1);
            return true;
        }

        /// <summary>How solid the window is now, 0 to 1 (tests and pictures).</summary>
        public double Solid { get { return _solid; } }

        /// <summary>Gives Windows the picture and how solid it is, or only that: both are on the screen together.</summary>
        void Put(bool picture, double solid)
        {
            var blend = new Blend { Solid = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, solid))) };
            if (!picture) { UpdateLayeredWindow(_window, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref blend, 2); return; }   // ULW_ALPHA
            Size size = _area.Size; Point from = Point.Empty;
            if (!UpdateLayeredWindow(_window, IntPtr.Zero, IntPtr.Zero, ref size, (_frame ?? _old).Dc, ref from, 0, ref blend, 2))
                throw new System.ComponentModel.Win32Exception();
        }

        /// <summary>Both pages are beside their place, the old one going, the new one coming.</summary>
        void PaintSlide()
        {
            // on a card its edge stays, and what moves is cut off inside its round corners
            Rectangle r = new Rectangle(0, 0, _area.Width, _area.Height);
            if (_card.Width > 0) { r = new Rectangle(_card.X - _area.X, _card.Y - _area.Y, _card.Width, _card.Height); r.Inflate(-(int)(0.3f * Theme.CardRadius + 1), -(int)(0.3f * Theme.CardRadius + 1)); }
            bool leaving = _part < Out;
            double solid = leaving ? 1 - _part / Out : (_part - Out) / (1 - Out), way = _where == Way.Forward ? 1 : -1;
            int x = (int)Math.Round(way * Slide * (leaving ? -_part : 1 - _part));
            _frame.Fill(r, _card.Width > 0 ? Theme.Bg : Theme.Window);
            _frame.Lay(leaving ? _old : _new, r, x, (byte)Math.Round(255 * Math.Max(0, Math.Min(1, solid))));
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        /// <summary>Only for a picture of it (DrawToBitmap): on the screen Windows has it already.</summary>
        protected override void OnPaint(PaintEventArgs e) { if (_old != null) (_frame ?? _old).To(e.Graphics, e.ClipRectangle); }

        /// <summary>A picture as Windows wants it, ready to be copied and blended. GDI+ takes several times as long for one of
        /// this size.</summary>
        sealed class Layer : IDisposable
        {
            readonly IntPtr _dc, _picture, _before;

            public Layer(Bitmap b) : this(b.GetHbitmap()) { }
            public Layer(Size s) : this(Empty(s)) { }
            public IntPtr Dc { get { return _dc; } }

            /// <summary>What you see of this part of the window (<see cref="Picture"/>), or null.</summary>
            public static Layer Of(Form f, Rectangle r)
            {
                if (!Equals(Picture, (Func<Form, Rectangle, Bitmap>)FromScreen)) using (Bitmap b = Picture(f, r)) return b != null ? new Layer(b) : null;
                // straight from the screen: by way of a Bitmap it is copied three times, which takes a moment for a 4K window
                var l = new Layer(r.Size);
                Point at = f.PointToScreen(r.Location);
                IntPtr screen = GetDC(IntPtr.Zero);
                bool ok;
                DwmFlush();   // the menu this was picked from has closed, but may still be on the screen for one picture
                try { ok = BitBlt(l._dc, 0, 0, r.Width, r.Height, screen, at.X, at.Y, 0xCC0020); }   // SRCCOPY
                finally { ReleaseDC(IntPtr.Zero, screen); }
                if (!ok) { l.Dispose(); return null; }   // a locked screen
                return l;
            }
            Layer(IntPtr picture) { _picture = picture; _dc = CreateCompatibleDC(IntPtr.Zero); _before = SelectObject(_dc, picture); }

            static IntPtr Empty(Size s)
            {
                var head = new Head { Bytes = 40, Width = s.Width, Height = -s.Height, Planes = 1, Bits = 32 };
                IntPtr bits, b = CreateDIBSection(IntPtr.Zero, ref head, 0, out bits, IntPtr.Zero, 0);
                if (b == IntPtr.Zero) throw new OutOfMemoryException("no room for a picture of " + s);
                return b;
            }

            public void To(Graphics g, Rectangle r)
            {
                IntPtr dc = g.GetHdc();
                try { BitBlt(dc, r.X, r.Y, r.Width, r.Height, _dc, r.X, r.Y, 0xCC0020); }   // SRCCOPY
                finally { g.ReleaseHdc(dc); }
            }

            public void Fill(Rectangle r, Color c)
            {
                IntPtr brush = CreateSolidBrush(ColorTranslator.ToWin32(c));
                var area = new Edges { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
                FillRect(_dc, ref area, brush);
                DeleteObject(brush);
            }

            /// <summary>The part of a picture that belongs in <paramref name="r"/>, moved sideways and cut off there.</summary>
            public void Lay(Layer from, Rectangle r, int dx, byte solid)
            {
                Rectangle to = Rectangle.Intersect(new Rectangle(r.X + dx, r.Y, r.Width, r.Height), r);
                if (solid == 0 || to.Width < 1 || to.Height < 1) return;
                AlphaBlend(_dc, to.X, to.Y, to.Width, to.Height, from._dc, to.X - dx, to.Y, to.Width, to.Height, solid << 16);
            }

            public void Dispose() { SelectObject(_dc, _before); DeleteDC(_dc); DeleteObject(_picture); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_now == this) _now = null;
                _late.Dispose();
                _over.LocationChanged -= Moved; _over.SizeChanged -= Moved; _over.VisibleChanged -= Moved;
                lock (_gate)
                {
                    _stopped = true;
                    foreach (Layer l in new[] { _old, _new, _frame }) if (l != null) l.Dispose();
                    _old = _new = _frame = null;
                }
            }
            base.Dispose(disposing);
        }

        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr hwnd, IntPtr rect, IntPtr region, int flags);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screen, IntPtr at, ref Size size, IntPtr dc, ref Point from, int key, ref Blend blend, int flags);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screen, IntPtr at, IntPtr size, IntPtr dc, IntPtr from, int key, ref Blend blend, int flags);
        [StructLayout(LayoutKind.Sequential)] struct Blend { public byte Op, Flags, Solid, Format; }
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Head head, int usage, out IntPtr bits, IntPtr section, int offset);
        [StructLayout(LayoutKind.Sequential)] struct Head { public int Bytes, Width, Height; public short Planes, Bits; public int Compression, Size, Across, Down, Used, Important; }
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, int flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr what);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr what);
        [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(int color);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int how);
        [DllImport("user32.dll")] static extern int FillRect(IntPtr dc, ref Edges r, IntPtr brush);
        [StructLayout(LayoutKind.Sequential)] struct Edges { public int Left, Top, Right, Bottom; }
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
