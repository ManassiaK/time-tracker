using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>How the app's scrollbars look: a thin rounded thumb and no track. Shared by <see cref="SlimBar"/>
    /// (a control) and <see cref="SlimScroll"/> (which stands in for a native control's own scrollbar).</summary>
    public static class SlimLook
    {
        /// <summary>The width a scrollbar takes from the content.</summary>
        public static int Gutter { get { return Theme.Px(10); } }

        /// <summary>The thumb's length for a view of <paramref name="page"/> out of <paramref name="range"/>.</summary>
        public static int ThumbLength(int track, int range, int page)
        {
            if (range <= 0 || track <= 0) return 0;
            int len = (int)Math.Round((double)track * page / range);
            return Math.Max(Math.Min(track, Theme.Px(24)), Math.Min(track, len));
        }

        public static int ThumbTop(int track, int range, int page, int pos)
        {
            int free = track - ThumbLength(track, range, page), max = range - page;
            if (free <= 0 || max <= 0) return 0;
            return (int)Math.Round((double)free * Math.Max(0, Math.Min(pos, max)) / max);
        }

        /// <summary>The position that puts the thumb's top at <paramref name="top"/>.</summary>
        public static int PosAt(int track, int range, int page, int top)
        {
            int free = track - ThumbLength(track, range, page), max = range - page;
            if (free <= 0 || max <= 0) return 0;
            return (int)Math.Round((double)max * Math.Max(0, Math.Min(top, free)) / free);
        }

        public static void Draw(Graphics g, Rectangle r, Color back, int range, int page, int pos, bool hot)
        {
            using (var b = new SolidBrush(back)) g.FillRectangle(b, r);
            if (page <= 0 || range <= page || r.Height <= 0) return;
            int len = ThumbLength(r.Height, range, page), top = ThumbTop(r.Height, range, page, pos);
            float w = (hot ? 8f : 4f) * Theme.S;   // under the mouse as wide as the gutter lets it be
            float x = r.Right - 2f * Theme.S - w / 2f;
            float y0 = r.Top + top + w / 2f + Theme.S, y1 = r.Top + top + len - w / 2f - Theme.S;
            if (y1 < y0) y1 = y0;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Theme.Blend(Theme.Muted, back, hot ? 0.9 : Theme.Dark ? 0.55 : 0.65), w))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawLine(pen, x, y0, x, y1);
            }
            g.SmoothingMode = old;
        }
    }

    /// <summary>A vertical scrollbar drawn by the app, with the few members of <c>VScrollBar</c> its users need.
    /// The reachable maximum is <c>Maximum - LargeChange + 1</c>, as there.</summary>
    public sealed class SlimBar : Control
    {
        int _min, _max = 100, _large = 10, _value;
        bool _hot, _drag;
        int _grab;

        public event EventHandler ValueChanged;
        /// <summary>The user let go of the thumb (or of the track, after a click there).</summary>
        public event EventHandler Released;

        public SlimBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Width = SlimLook.Gutter;
        }

        public int Minimum { get { return _min; } set { _min = value; Clamp(); } }
        public int Maximum { get { return _max; } set { _max = value; Clamp(); } }
        public int LargeChange { get { return _large; } set { _large = Math.Max(1, value); Clamp(); } }
        public int SmallChange { get; set; }
        public int Value { get { return _value; } set { Set(value); } }

        int Range { get { return _max - _min + 1; } }
        int Top0 { get { return Math.Max(_min, _max - _large + 1); } }

        void Clamp() { Set(_value); Invalidate(); }

        void Set(int v)
        {
            v = Math.Max(_min, Math.Min(v, Top0));
            if (v == _value) return;
            _value = v;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color back = Parent != null ? Parent.BackColor : Theme.Bg;
            SlimLook.Draw(e.Graphics, ClientRectangle, back, Range, _large, _value - _min, _hot || _drag);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hot = false; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int len = SlimLook.ThumbLength(Height, Range, _large), top = SlimLook.ThumbTop(Height, Range, _large, _value - _min);
            _drag = true;
            if (e.Y >= top && e.Y < top + len) _grab = e.Y - top;
            else { _grab = len / 2; Set(_min + SlimLook.PosAt(Height, Range, _large, e.Y - _grab)); }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_drag) Set(_min + SlimLook.PosAt(Height, Range, _large, e.Y - _grab));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool was = _drag;
            _drag = false;
            Invalidate();
            if (was && Released != null) Released(this, EventArgs.Empty);
        }
    }

    /// <summary>Stands in for the vertical scrollbar Windows gives a list or a scrolling panel: the native one is
    /// taken away (its style is dropped each time Windows works out the frame, which leaves wheel, keys and the
    /// control's own scrolling as they were), and a <see cref="SlimLook.Gutter"/> wide strip beside the client area
    /// shows the thumb and takes the mouse. Horizontal scrollbars stay Windows' own.</summary>
    public sealed class SlimScroll : NativeWindow
    {
        const int WM_SIZE = 0x5, WM_PAINT = 0xF, WM_NCCALCSIZE = 0x83, WM_NCHITTEST = 0x84, WM_NCPAINT = 0x85,
            WM_NCMOUSEMOVE = 0xA0, WM_NCLBUTTONDOWN = 0xA1, WM_NCLBUTTONDBLCLK = 0xA3, WM_KEYDOWN = 0x100, WM_VSCROLL = 0x115,
            WM_MOUSEMOVE = 0x200, WM_LBUTTONUP = 0x202, WM_MOUSEWHEEL = 0x20A, WM_CAPTURECHANGED = 0x215,
            WM_NCMOUSELEAVE = 0x2A2, WM_PRINT = 0x317;
        const int GWL_STYLE = -16, WS_VSCROLL = 0x00200000, HTBORDER = 18, SB_VERT = 1, SIF_ALL = 0x17,
            LVM_SCROLL = 0x1014, PRF_NONCLIENT = 2, TME_LEAVE = 2, TME_NONCLIENT = 0x10;
        const int SWP_FRAME = 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020;   // no size, move, z-order or activation; frame changed

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SCROLLINFO { public int cbSize, fMask, nMin, nMax, nPage, nPos, nTrackPos; }
        [StructLayout(LayoutKind.Sequential)] struct TRACKMOUSEEVENT { public int cbSize, dwFlags; public IntPtr hwnd; public int dwHoverTime; }

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, int flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref POINT p);
        [DllImport("user32.dll")] static extern bool GetScrollInfo(IntPtr hwnd, int bar, ref SCROLLINFO si);
        [DllImport("user32.dll")] static extern IntPtr GetWindowDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT e);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

        readonly Control _c;
        bool _reserved, _hot, _drag, _busy;
        int _flips, _flipAt, _grab, _lastRange = -1, _lastPage = -1, _lastPos = -1;

        SlimScroll(Control c) { _c = c; }

        /// <summary>Gives a ListView or a scrolling panel the slim scrollbar, for as long as it lives.</summary>
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, SlimScroll> All = new System.Runtime.CompilerServices.ConditionalWeakTable<Control, SlimScroll>();

        public static SlimScroll Attach(Control c)
        {
            SlimScroll s;
            if (All.TryGetValue(c, out s)) return s;
            s = new SlimScroll(c);
            All.Add(c, s);
            c.HandleCreated += delegate { s.Hook(); };
            c.HandleDestroyed += delegate { s.ReleaseHandle(); };
            if (c.IsHandleCreated) s.Hook();
            return s;
        }

        void Hook()
        {
            if (Handle != IntPtr.Zero) ReleaseHandle();
            _reserved = false; _drag = false; _hot = false;
            AssignHandle(_c.Handle);
            Reframe();
        }

        /// <summary>Whether the strip is there now (the content doesn't fit).</summary>
        public bool Shown { get { return _reserved; } }

        /// <summary>The scroll position, in the control's own units (rows for a list, pixels for a panel).</summary>
        public int Position { get { int range, page, pos; Info(out range, out page, out pos); return pos; } }

        /// <summary>The largest position.</summary>
        public int MaxPosition { get { int range, page, pos; Info(out range, out page, out pos); return Math.Max(0, range - page); } }

        void Info(out int range, out int page, out int pos)
        {
            range = 0; page = 0; pos = 0;
            ScrollableControl sc = _c as ScrollableControl;
            if (sc != null)
            {
                if (!sc.VerticalScroll.Visible) return;
                // DisplayRectangle leaves out the padding, which is scrolled with the rest
                range = sc.DisplayRectangle.Height + sc.Padding.Vertical; page = sc.ClientRectangle.Height; pos = sc.Padding.Top - sc.DisplayRectangle.Y;
                return;
            }
            if (Handle == IntPtr.Zero) return;
            var si = new SCROLLINFO();
            si.cbSize = Marshal.SizeOf(typeof(SCROLLINFO)); si.fMask = SIF_ALL;
            if (!GetScrollInfo(Handle, SB_VERT, ref si)) return;
            range = si.nMax - si.nMin + 1; page = si.nPage; pos = si.nPos - si.nMin;
        }

        bool Needed()
        {
            int range, page, pos;
            Info(out range, out page, out pos);
            return range > 0 && range > page;
        }

        /// <summary>Scrolls to a position (clamped), the way dragging the thumb does.</summary>
        public void ScrollTo(int target)
        {
            int range, page, pos;
            Info(out range, out page, out pos);
            target = Math.Max(0, Math.Min(target, range - page));
            if (target == pos) return;
            ScrollableControl sc = _c as ScrollableControl;
            ListView lv = _c as ListView;
            if (sc != null) sc.AutoScrollPosition = new Point(-sc.AutoScrollPosition.X, target);
            else if (lv != null && lv.Items.Count > 0)
            {
                int rowH = Math.Max(1, lv.GetItemRect(0).Height);
                SendMessage(Handle, LVM_SCROLL, IntPtr.Zero, (IntPtr)((target - pos) * rowH));
            }
            Sync();
        }

        /// <summary>The strip in window coordinates (the client area's right neighbour).</summary>
        Rectangle Strip(out Point windowAt)
        {
            RECT w, cl; var p = new POINT();
            GetWindowRect(Handle, out w); GetClientRect(Handle, out cl); ClientToScreen(Handle, ref p);
            windowAt = new Point(w.L, w.T);
            return new Rectangle(p.X - w.L + cl.R, p.Y - w.T, SlimLook.Gutter, cl.B);
        }

        void Reframe()
        {
            if (Handle == IntPtr.Zero || _busy) return;
            _busy = true;
            try { SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_FRAME); }
            finally { _busy = false; }
        }

        /// <summary>After anything that may have scrolled or changed the content: show, hide or redraw the thumb.</summary>
        void Sync()
        {
            if (Handle == IntPtr.Zero) return;
            int range, page, pos;
            Info(out range, out page, out pos);
            bool need = range > 0 && range > page;
            if (need != _reserved)
            {
                // a few tries a quarter second: should the control and this ever disagree, the strip must not flip without end
                int now = Environment.TickCount;
                if (unchecked(now - _flipAt) > 250) { _flipAt = now; _flips = 0; }
                if (_flips < 3) { _flips++; Reframe(); }
                return;
            }
            if (!need || (range == _lastRange && page == _lastPage && pos == _lastPos)) return;
            PaintStrip();
        }

        void Draw(Graphics g, Rectangle strip)
        {
            int range, page, pos;
            Info(out range, out page, out pos);
            _lastRange = range; _lastPage = page; _lastPos = pos;
            SlimLook.Draw(g, strip, _c.BackColor, range, page, pos, _hot || _drag);
        }

        void PaintStrip()
        {
            if (!_reserved || Handle == IntPtr.Zero) return;
            IntPtr dc = GetWindowDC(Handle);
            if (dc == IntPtr.Zero) return;
            try
            {
                Point at;
                Rectangle strip = Strip(out at);
                using (Graphics g = Graphics.FromHdc(dc)) Draw(g, strip);
            }
            catch (Exception ex) { Log.Error("slim scrollbar", ex); }
            finally { ReleaseDC(Handle, dc); }
        }

        void DragTo(int thumbTop)
        {
            int range, page, pos;
            Info(out range, out page, out pos);
            Point at;
            int track = Strip(out at).Height;
            ScrollTo(SlimLook.PosAt(track, range, page, thumbTop));
        }

        static int SignedHigh(IntPtr l) { return (short)(((long)l >> 16) & 0xFFFF); }
        static int SignedLow(IntPtr l) { return (short)((long)l & 0xFFFF); }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_NCCALCSIZE:
                {
                    int style = GetWindowLong(m.HWnd, GWL_STYLE);
                    bool had = (style & WS_VSCROLL) != 0;
                    if (had) SetWindowLong(m.HWnd, GWL_STYLE, style & ~WS_VSCROLL);
                    base.WndProc(ref m);
                    _reserved = had || Needed();
                    if (_reserved && m.LParam != IntPtr.Zero)
                    {
                        int left = Marshal.ReadInt32(m.LParam, 0), right = Marshal.ReadInt32(m.LParam, 8);
                        Marshal.WriteInt32(m.LParam, 8, Math.Max(left, right - SlimLook.Gutter));
                    }
                    return;
                }
                case WM_NCHITTEST:
                {
                    base.WndProc(ref m);
                    if (!_reserved) return;
                    Point at;
                    Rectangle strip = Strip(out at);
                    if (strip.Contains(SignedLow(m.LParam) - at.X, SignedHigh(m.LParam) - at.Y)) m.Result = (IntPtr)HTBORDER;
                    return;
                }
                case WM_NCPAINT:
                    base.WndProc(ref m);
                    PaintStrip();
                    return;
                case WM_PRINT:
                    base.WndProc(ref m);
                    if (_reserved && ((long)m.LParam & PRF_NONCLIENT) != 0 && m.WParam != IntPtr.Zero)
                    {
                        try
                        {
                            Point at;
                            Rectangle strip = Strip(out at);
                            using (Graphics g = Graphics.FromHdc(m.WParam)) Draw(g, strip);
                        }
                        catch (Exception ex) { Log.Error("slim scrollbar", ex); }
                    }
                    return;
                case WM_NCMOUSEMOVE:
                    if (_reserved && (long)m.WParam == HTBORDER && !_hot)
                    {
                        _hot = true;
                        var t = new TRACKMOUSEEVENT();
                        t.cbSize = Marshal.SizeOf(typeof(TRACKMOUSEEVENT)); t.dwFlags = TME_LEAVE | TME_NONCLIENT; t.hwnd = m.HWnd;
                        TrackMouseEvent(ref t);
                        PaintStrip();
                    }
                    break;
                case WM_NCMOUSELEAVE:
                    if (_hot) { _hot = false; PaintStrip(); }
                    break;
                case WM_NCLBUTTONDOWN:
                case WM_NCLBUTTONDBLCLK:
                    if (_reserved && (long)m.WParam == HTBORDER)
                    {
                        Point at;
                        Rectangle strip = Strip(out at);
                        int y = SignedHigh(m.LParam) - at.Y - strip.Y;
                        int range, page, pos;
                        Info(out range, out page, out pos);
                        int len = SlimLook.ThumbLength(strip.Height, range, page), top = SlimLook.ThumbTop(strip.Height, range, page, pos);
                        _drag = true;
                        _c.Capture = true;
                        if (y >= top && y < top + len) _grab = y - top;
                        else { _grab = len / 2; DragTo(y - _grab); }
                        PaintStrip();
                        return;
                    }
                    break;
                case WM_MOUSEMOVE:
                    if (_drag) { DragTo(SignedHigh(m.LParam) - _grab); return; }
                    break;
                case WM_LBUTTONUP:
                    if (_drag) { _drag = false; _c.Capture = false; PaintStrip(); return; }
                    break;
                case WM_CAPTURECHANGED:
                    if (_drag) { _drag = false; PaintStrip(); }
                    break;
            }
            base.WndProc(ref m);
            // not inside a resize: a frame change there re-enters the layout that is resizing the control
            if (m.Msg == WM_SIZE) { if (_c.IsHandleCreated && !_c.Disposing) _c.BeginInvoke((MethodInvoker)delegate { Sync(); }); return; }
            if (m.Msg == WM_PAINT || m.Msg == WM_VSCROLL || m.Msg == WM_MOUSEWHEEL || m.Msg == WM_KEYDOWN) Sync();
        }
    }
}
