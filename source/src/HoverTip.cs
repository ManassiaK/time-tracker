using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>One line of a hover card: its text, a value at the right edge (or null), and before it a dot in its colour or
    /// a mark (done ✓, to do ○, missed ✕), or neither.</summary>
    public sealed class HoverRow
    {
        public string Text, Value, Mark;
        public Color Dot;
        /// <summary>Whether something stands before the text.</summary>
        public bool Led { get { return Mark != null || !Dot.IsEmpty; } }
    }

    /// <summary>What a hover card says: a heading, and lines under it.</summary>
    public sealed class HoverText
    {
        public readonly HoverRow Head;
        public readonly List<HoverRow> Rows = new List<HoverRow>();

        public HoverText(string text) : this(text, null, Color.Empty) { }
        public HoverText(string text, string value) : this(text, value, Color.Empty) { }
        public HoverText(string text, string value, Color dot) { Head = new HoverRow { Text = text, Value = value, Dot = dot }; }

        public HoverText Add(string text) { return Add(text, null, Color.Empty); }
        public HoverText Add(string text, string value, Color dot) { Rows.Add(new HoverRow { Text = text, Value = value, Dot = dot }); return this; }

        /// <summary>A plain text as a card: its first line is the heading, what follows a tab stands at the right edge, and
        /// a mark at a line's start stands before it.</summary>
        public static HoverText Of(string text)
        {
            HoverText t = null;
            foreach (string line in text.Split('\n'))
            {
                int tab = line.IndexOf('\t');
                string a = tab < 0 ? line : line.Substring(0, tab), b = tab < 0 ? null : line.Substring(tab + 1);
                if (t == null) { t = new HoverText(a, b); continue; }
                bool mark = a.Length > 2 && a[1] == ' ' && "\u2713\u25CB\u2715".IndexOf(a[0]) >= 0;
                t.Rows.Add(new HoverRow { Text = mark ? a.Substring(2) : a, Value = b, Mark = mark ? a.Substring(0, 1) : null });
            }
            return t;
        }

        /// <summary>The card in words: "3 PM · 19m", then a line for each row ("Code 14m").</summary>
        public override string ToString()
        {
            var sb = new StringBuilder(Head.Text);
            if (Head.Value != null) sb.Append(" \u00b7 ").Append(Head.Value);
            foreach (HoverRow r in Rows)
            {
                sb.Append('\n').Append(r.Mark != null ? r.Mark + " " : "").Append(r.Text);
                if (r.Value != null) sb.Append(' ').Append(r.Value);
            }
            return sb.ToString();
        }
    }

    /// <summary>The app's one hover card, for everything that explains itself under the mouse; Windows' own ToolTip has
    /// another look and is used nowhere. A control calls <see cref="Set(Control, string)"/> on every mouse move with what is
    /// under the mouse (null: nothing); the card comes after a moment, follows from one thing to the next, and goes with
    /// the mouse, a click or another window. There is one at a time, and nothing is kept once it is gone.</summary>
    public static class HoverTip
    {
        const int FirstMs = 300, NextMs = 60, WatchMs = 100;   // the first card waits; a next one soon after another hardly does

        /// <summary>Whether cards really show: on in the app, off in tests and pictures, which only ask for the text.</summary>
        public static bool Live;
        /// <summary>Whether the mouse is still over the control (tests have no mouse).</summary>
        public static Func<Control, bool> Over = MouseOver;

        static Control _on;          // the control under the mouse, while it has something to say
        static HoverText _text;
        static string _key;
        static bool _pressed;        // clicked: this text has done its job, only another one shows again
        static TipWindow _window;
        static Timer _timer;
        static DateTime _hidden = DateTime.MinValue;

        /// <summary>The window of the card on screen, or null.</summary>
        public static Form Window { get { return _window; } }
        /// <summary>The card of what the mouse is over on this control, or null.</summary>
        public static HoverText CardOn(Control c) { return _on == c && c != null ? _text : null; }
        /// <summary>The same in words, "" for none.</summary>
        public static string TextOn(Control c) { HoverText t = CardOn(c); return t != null ? t.ToString() : ""; }

        /// <summary>A plain text (HoverText.Of).</summary>
        public static void Set(Control c, string text)
        {
            if (string.IsNullOrEmpty(text)) Off(c);
            else if (_on != c || _key != text) Put(c, HoverText.Of(text), text, false);
        }

        public static void Set(Control c, HoverText text)
        {
            if (text == null) { Off(c); return; }
            string key = text.ToString();
            if (_on != c || _key != key) Put(c, text, key, false);
        }

        /// <summary>At once, and also with a button down: what is being dragged.</summary>
        public static void Now(Control c, HoverText text) { Put(c, text, text.ToString(), true); }

        /// <summary>One text for a whole control.</summary>
        public static void Attach(Control c, Func<string> text) { c.MouseMove += delegate { Set(c, text()); }; }

        static void Put(Control c, HoverText text, string key, bool now)
        {
            if (_on != c)
            {
                Hide();
                _on = c;
                c.MouseLeave += Gone; c.Disposed += Gone; c.MouseDown += Pressed;
            }
            _text = text; _key = key; _pressed = false;
            if (!Live) return;
            if (_window != null || now) { ShowCard(); return; }
            if (_timer != null) return;   // already waiting: it shows what is under the mouse by then
            _timer = new Timer { Interval = (DateTime.UtcNow - _hidden).TotalMilliseconds < 500 ? NextMs : FirstMs };
            _timer.Tick += delegate { Tick(); };
            _timer.Start();
        }

        static void Tick()
        {
            try
            {
                if (_on == null || !Over(_on)) { Hide(); return; }
                if (_window == null && !_pressed) ShowCard();
            }
            catch (Exception ex) { Hide(); Log.Error("hover card failed", ex); }
        }

        static void ShowCard()
        {
            if (_timer == null) { _timer = new Timer(); _timer.Tick += delegate { Tick(); }; _timer.Start(); }
            _timer.Interval = WatchMs;   // from here on it only looks whether the mouse is still there
            if (_window == null) _window = new TipWindow();
            Point at = Cursor.Position;
            _window.Say(_text, Place(SizeOf(_text), at, Screen.FromPoint(at).WorkingArea), at);
        }

        /// <summary>Nothing under the mouse on this control any more.</summary>
        public static void Off(Control c) { if (_on == c) Hide(); }

        static void Gone(object sender, EventArgs e) { Off((Control)sender); }

        static void Pressed(object sender, MouseEventArgs e)
        {
            if (_on != sender) return;
            _pressed = true;
            CloseWindow();
        }

        static void Hide()
        {
            if (_timer != null) { _timer.Dispose(); _timer = null; }
            CloseWindow();
            if (_on == null) return;
            _on.MouseLeave -= Gone; _on.Disposed -= Gone; _on.MouseDown -= Pressed;
            _on = null; _text = null; _key = null; _pressed = false;
        }

        static void CloseWindow()
        {
            if (_window == null) return;
            _window.GoAway();
            _window = null;
            _hidden = DateTime.UtcNow;
        }

        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

        static bool MouseOver(Control c)
        {
            return !c.IsDisposed && c.IsHandleCreated && c.Visible && WindowFromPoint(Cursor.Position) == c.Handle;
        }

        /// <summary>A list shows cut-off names in a tooltip of its own, in Windows' look: that one stays off.</summary>
        public static void NoWindowsTips(ListView list)
        {
            IntPtr tips = SendMessage(list.Handle, 0x104E, IntPtr.Zero, IntPtr.Zero);   // LVM_GETTOOLTIPS
            if (tips != IntPtr.Zero) SendMessage(tips, 0x401, IntPtr.Zero, IntPtr.Zero);   // TTM_ACTIVATE, off
        }

        // ------------------------------------------------------------ the look
        /// <summary>One tone above the blocks and buttons it lies over, with a hairline a tone lighter.</summary>
        public static Color Back { get { return Theme.Surface2; } }
        public static Color Edge { get { return Theme.Surface3; } }
        static int PadX { get { return Theme.Px(12); } }
        static int PadY { get { return Theme.Px(9); } }

        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

        public static Size SizeOf(HoverText t) { return Lay(null, t, Point.Empty); }

        /// <summary>Below the pointer, to its right; above it at the bottom of the screen, and never past an edge.</summary>
        public static Rectangle Place(Size size, Point mouse, Rectangle screen)
        {
            int m = Theme.Px(4), x = mouse.X + Theme.Px(12), y = mouse.Y + Theme.Px(22);
            if (y + size.Height > screen.Bottom - m) y = mouse.Y - Theme.Px(10) - size.Height;
            x = Math.Max(screen.Left + m, Math.Min(x, screen.Right - m - size.Width));
            y = Math.Max(screen.Top + m, y);
            return new Rectangle(new Point(x, y), size);
        }

        /// <summary>Paints the card with its top left corner at a point; the ground is the window's (or the picture's).</summary>
        public static void Paint(Graphics g, HoverText t, Point at) { Lay(g, t, at); }

        /// <summary>The size of the card, painting it on the way when there is something to paint on.</summary>
        static Size Lay(Graphics g, HoverText t, Point at)
        {
            int dot = Theme.Px(8), gap = Theme.Px(20), most = Theme.Px(340);
            var rows = new List<HoverRow>();
            rows.Add(t.Head); rows.AddRange(t.Rows);
            var text = new Size[rows.Count]; var value = new Size[rows.Count];
            int width = 0, height = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                Font f = FontOf(t, i);
                int left = Indent(t, rows[i]);
                value[i] = rows[i].Value == null ? Size.Empty : TextRenderer.MeasureText(rows[i].Value, f, Size.Empty, Flags | TextFormatFlags.SingleLine);
                int right = rows[i].Value == null ? 0 : gap + value[i].Width - Slack(f);
                text[i] = TextRenderer.MeasureText(rows[i].Text, f, new Size(Math.Max(Theme.Px(60), most - left - right), int.MaxValue), Flags | TextFormatFlags.WordBreak);
                width = Math.Max(width, left + text[i].Width - Slack(f) + right);
                height += Math.Max(text[i].Height, value[i].Height) + Above(i);
            }
            if (g != null)
            {
                int y = at.Y + PadY, x = at.X + PadX;
                for (int i = 0; i < rows.Count; i++)
                {
                    Font f = FontOf(t, i);
                    y += Above(i);
                    int left = Indent(t, rows[i]);
                    if (rows[i].Mark != null)
                        TextRenderer.DrawText(g, rows[i].Mark, f, new Point(x, y), rows[i].Mark == "\u2713" ? Theme.Good : Theme.Muted, Flags | TextFormatFlags.SingleLine);
                    if (!rows[i].Dot.IsEmpty)
                    {
                        int line = TextRenderer.MeasureText("Ag", f, Size.Empty, Flags | TextFormatFlags.SingleLine).Height;
                        UI.FillRound(g, x, y + (line - dot) / 2f, dot, dot, dot / 2f / Theme.S, rows[i].Dot);
                    }
                    TextRenderer.DrawText(g, rows[i].Text, f, new Rectangle(x + left, y, text[i].Width + 1, text[i].Height), i == 0 ? Theme.Fg : Theme.Muted, Flags | TextFormatFlags.WordBreak);
                    if (rows[i].Value != null)
                        TextRenderer.DrawText(g, rows[i].Value, f, new Rectangle(x + width - value[i].Width + Slack(f), y, value[i].Width + 1, value[i].Height), Theme.Fg, Flags | TextFormatFlags.SingleLine);
                    y += Math.Max(text[i].Height, value[i].Height);
                }
            }
            return new Size(width + 2 * PadX, height + 2 * PadY);
        }

        // MeasureText says a fixed bit more than a text takes, whatever its length: without this the right margin is wider
        static int Slack(Font f)
        {
            Func<string, int> w = s => TextRenderer.MeasureText(s, f, Size.Empty, Flags | TextFormatFlags.SingleLine).Width;
            return Math.Max(0, 2 * w("0") - w("00"));
        }

        // the names after dots start in one line, also that of a line without one ("+3 more")
        static int Indent(HoverText t, HoverRow r)
        {
            bool dots = r != t.Head && r.Value != null && t.Rows.Exists(x => !x.Dot.IsEmpty);
            return r.Mark != null ? Theme.Px(18) : dots || r.Led ? Theme.Px(15) : 0;
        }
        static int Above(int i) { return i == 0 ? 0 : Theme.Px(i == 1 ? 5 : 3); }
        // a heading over lines, or with a value, is bold; a card of one line isn't
        static Font FontOf(HoverText t, int i) { return i > 0 ? Theme.Small : t.Rows.Count > 0 || t.Head.Value != null ? Theme.BaseBold : Theme.Base; }

        /// <summary>The card as a window: over everything, never in the way of the mouse or the keyboard. It comes as Google's
        /// do: from four fifths of its size, at the mouse, while it fades in; and it fades out.</summary>
        sealed class TipWindow : Form
        {
            const double Small = 0.8;
            HoverText _say;
            bool _rounded, _leaving;
            readonly Motion _size, _solid;
            Rectangle _full;       // where it is, or will be once it has grown
            Point _mouse;
            Bitmap _picture;       // the card while it grows

            public TipWindow()
            {
                _size = new Motion(this, Spring.FastSpatial, 1, Step);
                _solid = new Motion(this, Spring.FastEffects, 1, Step);
                AutoScaleMode = AutoScaleMode.None;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                DoubleBuffered = true;
                BackColor = HoverTip.Back;
                AccessibleRole = AccessibleRole.ToolTip;
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= Motion.Layered | 0x08000000 | 0x80 | 0x8;   // WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW, WS_EX_TOPMOST
                    cp.ClassStyle |= 0x20000;                // CS_DROPSHADOW
                    return cp;
                }
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                _rounded = Theme.RoundCorners(Handle);
                if (_rounded) Theme.EdgeColor(Handle, HoverTip.Edge);
            }

            public void Say(HoverText text, Rectangle at, Point mouse)
            {
                _say = text; _full = at; _mouse = mouse;
                AccessibleName = text.ToString();
                if (Visible) { _size.Jump(1); NoPicture(); Bounds = at; Invalidate(); return; }   // from one thing to the next: at once
                Bounds = at;
                Show();   // a layered window is not seen before its first Motion.Solid
                if (!Motion.Possible(this)) { Motion.Solid(this, 1); return; }
                _picture = PictureOf(text, at.Size);
                _size.Run(Small, 1);
                _solid.Run(0, 1);
            }

            /// <summary>Go the way it came: smaller and fainter.</summary>
            public void GoAway()
            {
                _leaving = true;
                if (!Motion.Possible(this)) { Dispose(); return; }
                if (_picture == null) _picture = PictureOf(_say, _full.Size);
                _size.To(Small);
                _solid.To(0);
            }

            void Step()
            {
                if (IsDisposed || Disposing) return;
                Motion.Solid(this, _solid.Part);
                if (_leaving && !_solid.Moving) { Dispose(); return; }
                double part = _size.Moving || _leaving ? Math.Min(1, _size.Value) : 1;
                if (part >= 1 && !_leaving) NoPicture();
                int w = (int)Math.Round(_full.Width * part), h = (int)Math.Round(_full.Height * part);
                double fx = Math.Max(0, Math.Min(1, (_mouse.X - _full.X) / (double)_full.Width)), fy = Math.Max(0, Math.Min(1, (_mouse.Y - _full.Y) / (double)_full.Height));
                Bounds = new Rectangle(_full.X + (int)Math.Round((_full.Width - w) * fx), _full.Y + (int)Math.Round((_full.Height - h) * fy), w, h);
                Invalidate();
                Update();
            }

            void NoPicture() { if (_picture != null) { _picture.Dispose(); _picture = null; } }

            /// <summary>The card in its own size, for shrinking: letters can't be drawn in between two sizes.</summary>
            static Bitmap PictureOf(HoverText text, Size size)
            {
                var b = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                // through a buffer, as on screen: Windows draws text with ragged edges straight onto a picture
                using (Graphics to = Graphics.FromImage(b))
                using (BufferedGraphics buf = BufferedGraphicsManager.Current.Allocate(to, new Rectangle(Point.Empty, size)))
                {
                    buf.Graphics.Clear(HoverTip.Back);
                    HoverTip.Paint(buf.Graphics, text, Point.Empty);
                    buf.Render(to);
                }
                return b;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) NoPicture();
                base.Dispose(disposing);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; }   // WM_NCHITTEST: HTTRANSPARENT, the mouse is over what lies below
                base.WndProc(ref m);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(HoverTip.Back);
                if (_picture != null)
                {
                    e.Graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
                    e.Graphics.DrawImage(_picture, ClientRectangle);
                    e.Graphics.PixelOffsetMode = PixelOffsetMode.Default;
                }
                else if (_say != null) HoverTip.Paint(e.Graphics, _say, Point.Empty);
                if (!_rounded)   // Windows 10: square, as the menus are there
                    using (var pen = new Pen(HoverTip.Edge)) e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }
        }
    }

    /// <summary>A label that ends in "…" when it has too little room, and then says all of it on a hover card. (Label's own
    /// AutoEllipsis does that with Windows' tooltip.)</summary>
    public sealed class ClipLabel : Label
    {
        public ClipLabel() { AutoEllipsis = true; UseMnemonic = false; }

        /// <summary>Whether the text doesn't fit.</summary>
        public bool Cut { get { return UI.Measure(Text, Font, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width > ClientSize.Width; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            // Label wraps a text that is too long, centres both lines and shows only the first: too high beside a button
            if (TextAlign != ContentAlignment.MiddleRight) { base.OnPaint(e); return; }
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        }

        protected override void OnMouseEnter(EventArgs e) { }   // not the base's: it is what shows Windows' tooltip
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HoverTip.Set(this, Cut ? Text : null);
        }
    }
}
