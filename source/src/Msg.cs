using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>Every message box of the app goes through here, so the tests can read and answer them: a real one would
    /// wait for a click for ever. Over a window that is up it is a card of the app's own (<see cref="MsgCard"/>); without one it is
    /// Windows' box, with Windows' sound.</summary>
    public static class Msg
    {
        /// <summary>For tests: gets the text, the buttons and which one is the default, and gives the answer. Null: show it.</summary>
        public static Func<string, MessageBoxButtons, MessageBoxDefaultButton, DialogResult> Answer;

        /// <param name="yes">What the button says that does it ("Delete"), instead of Yes. Windows' box can't say it.</param>
        /// <param name="no">The other one's ("Cancel"), instead of No.</param>
        public static DialogResult Show(IWin32Window owner, string text, string title, MessageBoxButtons buttons = MessageBoxButtons.OK,
                                        MessageBoxIcon icon = MessageBoxIcon.None, MessageBoxDefaultButton standard = MessageBoxDefaultButton.Button1,
                                        string yes = null, string no = null)
        {
            if (Answer != null) return Answer(text, buttons, standard);
            var from = owner as Control;
            if (from != null && from.IsDisposed) return MsgCard.Quiet(buttons);   // its window is gone, with whoever looked at it
            MsgCard card = null;
            try { card = MsgCard.Over(from, text, title, buttons, icon, standard, yes, no); }
            catch (Exception ex) { Log.Error("message card failed", ex); }
            if (card == null) return MessageBox.Show(owner, text, title, buttons, icon, standard);
            using (card) return card.Ask();
        }
    }

    /// <summary>A message as Google shows one: a card in the middle of the window, which goes dark behind it. It is one window exactly over the
    /// inside of the app's, and paints a darkened picture of it with the card on top: so the card's edge is smooth, without a see-through
    /// window. It opens over the top-level window, wherever in it the question comes from.</summary>
    public sealed class MsgCard : Form
    {
        const int PadPx = 24, MarginPx = 16, LeastPx = 280, MostPx = 480;
        const double Dark = 0.32;
        const TextFormatFlags Line = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        const TextFormatFlags Wrapped = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;   // the last one breaks a long path, too

        readonly Form _over;
        readonly string _whole;
        readonly DialogResult _quiet;
        readonly Motion _come;
        IntPtr _picture;   // the window behind it, and the card: as Windows keeps a picture
        Font _bodyFont;
        Rectangle _headAt;
        bool _up;

        /// <summary>What it says: the large line (may be empty) and the text under it (may be empty).</summary>
        public string Heading { get; private set; }
        public string Body { get; private set; }
        /// <summary>Where the card is, and the room its text has and needs (for tests).</summary>
        public Rectangle Card { get; private set; }
        public Rectangle BodyAt { get; private set; }
        public int BodyNeeds { get; private set; }
        /// <summary>The filled button, and the one beside it (null when there is only OK).</summary>
        public Button Primary { get; private set; }
        public Button Other { get; private set; }

        /// <summary>What closing it without a choice means.</summary>
        public static DialogResult Quiet(MessageBoxButtons buttons)
        {
            return buttons == MessageBoxButtons.OK ? DialogResult.OK : buttons == MessageBoxButtons.YesNo ? DialogResult.No : DialogResult.Cancel;
        }

        /// <summary>One over the window this control is in; null where there is none to see, or for buttons the app doesn't use.</summary>
        public static MsgCard Over(Control from, string text, string title, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton standard, string yes, string no)
        {
            Form over = from == null ? null : from.TopLevelControl as Form;
            if (buttons != MessageBoxButtons.OK && buttons != MessageBoxButtons.YesNo) return null;
            if (over == null || over.InvokeRequired || !over.IsHandleCreated || !over.Visible || over.WindowState == FormWindowState.Minimized) return null;
            if (over.ClientSize.Width < Theme.Px(200) || over.ClientSize.Height < Theme.Px(150)) return null;
            return new MsgCard(over, text ?? "", title ?? "", buttons, icon, standard, yes, no);
        }

        MsgCard(Form over, string text, string title, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton standard, string yes, string no)
        {
            _over = over;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            Font = Theme.Base;
            BackColor = Theme.Surface2;   // what its buttons take for the colour behind them
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);   // no double buffer: it paints one finished picture

            bool asks = buttons == MessageBoxButtons.YesNo;
            if (asks) Other = Choice(no ?? "No", DialogResult.No, false);   // first, as they stand and as Tab goes
            Primary = Choice(asks ? yes ?? "Yes" : "OK", asks ? DialogResult.Yes : DialogResult.OK, true);
            Button first = asks && standard == MessageBoxDefaultButton.Button2 ? Other : Primary;
            AcceptButton = first;
            // Esc and closing it: the safe answer. That is Cancel, but for the one question where Enter is safe (saving what was typed)
            _quiet = asks && first == Primary ? DialogResult.Yes : Quiet(buttons);
            CancelButton = asks ? first : Primary;
            ActiveControl = first;

            Words(text.Replace("\r\n", "\n").Trim(), title);
            _whole = Heading + (Heading.Length > 0 && Body.Length > 0 ? "\n\n" : "") + Body;
            Text = Heading.Length > 0 ? Heading : title;
            AccessibleName = _whole;   // a screen reader says all of it when the card opens
            AccessibleRole = icon == MessageBoxIcon.Warning || icon == MessageBoxIcon.Error ? AccessibleRole.Alert : AccessibleRole.Dialog;
            _come = new Motion(this, Spring.FastEffects, 0, () => Motion.Solid(this, _come.Value));
            Cover();
            _over.LocationChanged += Follow; _over.SizeChanged += Follow;
            _over.VisibleChanged += Gone; _over.FormClosed += Shut;
        }

        Button Choice(string text, DialogResult means, bool filled)
        {
            Button b = UI.MakeButton(text, null, filled);
            b.DialogResult = means;
            b.UseMnemonic = false;
            b.AutoSize = false;
            b.Size = b.GetPreferredSize(Size.Empty);
            b.TabIndex = Controls.Count;
            Controls.Add(b);
            return b;
        }

        /// <summary>The app's name says nothing over a message in the app: then its first line is the heading, when it is a short one.</summary>
        void Words(string text, string title)
        {
            Heading = title == "Time Tracker" || title == SetupWizard.Caption ? "" : title;
            Body = text;
            if (Heading.Length > 0) return;
            int end = text.IndexOf('\n');
            string first = end < 0 ? text : text.Substring(0, end);
            if (first.EndsWith(":") || first.EndsWith(".") && first.IndexOf(". ") < 0) first = first.Substring(0, first.Length - 1);
            if (first.Length == 0 || Measure(first, Theme.Title, Line, 0).Width > Math.Min(Theme.Px(MostPx), _over.ClientSize.Width - 2 * Theme.Px(MarginPx)) - 2 * Theme.Px(PadPx)) return;
            Heading = first;
            Body = end < 0 ? "" : text.Substring(end).Trim();
        }

        static Size Measure(string text, Font font, TextFormatFlags flags, int width)
        {
            return text.Length == 0 ? Size.Empty : TextRenderer.MeasureText(text, font, width > 0 ? new Size(width, int.MaxValue) : Size.Empty, flags);
        }

        /// <summary>Over the inside of the window: a new picture of it, and everything in its place.</summary>
        void Cover()
        {
            Rectangle inside = _over.RectangleToScreen(_over.ClientRectangle);
            Bounds = inside;
            int pad = Theme.Px(PadPx), between = Theme.Px(8), most = inside.Width - 2 * Theme.Px(MarginPx) - 2 * pad, high = inside.Height - 2 * Theme.Px(MarginPx);
            int choices = Primary.Width + (Other == null ? 0 : Other.Width + between);
            Size head = Measure(Heading, Theme.Title, Line, 0);
            int rest = 2 * pad + pad + Primary.Height + head.Height + (head.Height > 0 && Body.Length > 0 ? Theme.Px(10) : 0);

            // a text that is too long for the usual width makes the card wider, then its letters smaller
            Font font = Theme.Base;
            int wide = Math.Min(most, Theme.Px(MostPx) - 2 * pad);
            Size body = Measure(Body, font, Wrapped, wide);
            if (rest + body.Height > high) { wide = most; body = Measure(Body, font, Wrapped, wide); }
            if (rest + body.Height > high) { font = Theme.Small; body = Measure(Body, font, Wrapped, wide); }
            BodyNeeds = body.Height;
            body.Height = Math.Max(0, Math.Min(body.Height, high - rest));

            int w = Math.Min(Math.Max(most, choices), Math.Max(Theme.Px(LeastPx) - 2 * pad, Math.Max(choices, Math.Max(body.Width, Math.Min(head.Width, wide))))) + 2 * pad, h = rest + body.Height;
            var card = new Rectangle((inside.Width - w) / 2, (inside.Height - h) / 2, w, h);
            Card = card;
            _bodyFont = font;
            _headAt = new Rectangle(card.X + pad, card.Y + pad, w - 2 * pad, head.Height);
            BodyAt = new Rectangle(card.X + pad, card.Bottom - pad - Primary.Height - pad - body.Height, w - 2 * pad, body.Height);
            Primary.Location = new Point(card.Right - pad - Primary.Width, card.Bottom - pad - Primary.Height);
            if (Other != null) Other.Location = new Point(Primary.Left - between - Other.Width, Primary.Top);

            Bitmap all = PageFade.Under(_over, _over.ClientRectangle);   // Windows' own picture of the window: what lies over it is not in it
            bool none = all == null;
            if (none) all = new Bitmap(inside.Width, inside.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(all))
            {
                if (none) g.Clear(Theme.Window);
                using (var br = new SolidBrush(Color.FromArgb((int)Math.Round(255 * Dark), Color.Black))) g.FillRectangle(br, 0, 0, all.Width, all.Height);
                UI.FillRound(g, card.X, card.Y, card.Width, card.Height, 28, Theme.Surface2);
            }
            DropPicture();
            using (all) _picture = all.GetHbitmap();
            RoundBelow();
            Invalidate(true);
        }

        /// <summary>Windows 11 rounds a window's corners, but not this one's: at the bottom it would stick out of the app's.</summary>
        void RoundBelow()
        {
            Region before = Region;
            int d = (int)Math.Round(16 * Theme.ScreenScale());
            if (_over.WindowState == FormWindowState.Maximized || _over.FormBorderStyle == FormBorderStyle.None || !Theme.RoundCorners(_over.Handle)) Region = null;
            else
                using (var p = new GraphicsPath())
                {
                    p.AddLine(0, 0, Width, 0);
                    p.AddArc(Width - d, Height - d, d, d, 0, 90);
                    p.AddArc(0, Height - d, d, d, 90, 90);
                    p.CloseFigure();
                    Region = new Region(p);
                }
            if (before != null) before.Dispose();
        }

        /// <summary>Shows it until it is answered. The keyboard then goes back to where it was.</summary>
        public DialogResult Ask()
        {
            Control was = _over;
            for (ContainerControl c = _over; c != null && c.ActiveControl != null; c = was as ContainerControl) was = c.ActiveControl;
            ShowDialog(_over);
            if (was != _over && !was.IsDisposed && !_over.IsDisposed && _over.ContainsFocus && !was.ContainsFocus && was.CanFocus) was.Focus();
            return DialogResult == DialogResult.Yes || DialogResult == DialogResult.No ? DialogResult : _quiet;
        }

        // ---- the window under it: moved or another size (a screen was unplugged), hidden, or closed with the program
        void Follow(object s, EventArgs e)
        {
            if (IsDisposed || _over.WindowState == FormWindowState.Minimized || _over.ClientSize.Width < 1) return;
            Rectangle inside = _over.RectangleToScreen(_over.ClientRectangle);
            if (inside.Size == Size) { Location = inside.Location; return; }
            _over.Update();
            try { Cover(); } catch (Exception ex) { Log.Error("message card: following its window", ex); }
        }

        void Gone(object s, EventArgs e) { if (!_over.Visible && !IsDisposed) Close(); }
        void Shut(object s, FormClosedEventArgs e) { if (!IsDisposed) Close(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _over.LocationChanged -= Follow; _over.SizeChanged -= Follow;
                _over.VisibleChanged -= Gone; _over.FormClosed -= Shut;
            }
            DropPicture();
            base.Dispose(disposing);
        }

        void DropPicture()
        {
            if (_picture != IntPtr.Zero) DeleteObject(_picture);
            _picture = IntPtr.Zero;
        }

        // ---- it fades in, which is Windows' compositor's work: nothing is painted again
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= Motion.Layered; return cp; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Motion.Solid(this, Theme.Animate && !_up ? 0 : 1);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _up = true;
            Update();
            foreach (Control c in Controls) c.Update();
            _come.To(1);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key != (Keys.Control | Keys.C)) return base.ProcessCmdKey(ref msg, key);
            try { Clipboard.SetText(_whole); } catch (ExternalException) { }   // as in Windows' own box
            return true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (_picture == IntPtr.Zero) return;
            Rectangle r = e.ClipRectangle;
            using (Matrix m = e.Graphics.Transform)
                if (!m.IsIdentity)   // a button asks what is behind it: only the card
                {
                    using (var br = new SolidBrush(BackColor)) e.Graphics.FillRectangle(br, r);
                    return;
                }
            // copied by Windows: GDI+ takes half a second for it in a window as large as a 4K screen
            IntPtr dc = e.Graphics.GetHdc();
            IntPtr from = CreateCompatibleDC(dc), before = SelectObject(from, _picture);
            try { BitBlt(dc, r.X, r.Y, r.Width, r.Height, from, r.X, r.Y, 0xCC0020); }   // SRCCOPY
            finally { SelectObject(from, before); DeleteDC(from); e.Graphics.ReleaseHdc(dc); }
        }

        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr what);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr what);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int how);

        // the words go straight to the window: Windows smooths letters worse on a picture
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Heading.Length > 0 && e.ClipRectangle.IntersectsWith(_headAt)) TextRenderer.DrawText(e.Graphics, Heading, Theme.Title, _headAt, Theme.Fg, Line | TextFormatFlags.EndEllipsis);
            if (Body.Length > 0 && e.ClipRectangle.IntersectsWith(BodyAt)) TextRenderer.DrawText(e.Graphics, Body, _bodyFont, BodyAt, Heading.Length > 0 ? Theme.Muted : Theme.Fg, Wrapped | TextFormatFlags.EndEllipsis);
        }
    }
}
