using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>An on/off switch, Material 3's: an outlined track with a small grey knob when off, a filled track with a
    /// big knob carrying a tick when on.</summary>
    public sealed class Toggle : Control
    {
        bool _checked, _over;
        public event EventHandler CheckedChanged;

        public Toggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Size = new Size(Theme.Px(46), Theme.Px(26));
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                EventHandler h = CheckedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        /// <summary>Set without raising CheckedChanged.</summary>
        public void SetSilently(bool v) { _checked = v; Invalidate(); }

        /// <summary>When set, turning the switch on calls this instead (for a menu of choices); turning it off stays a click.</summary>
        public Action AskOn;
        /// <summary>What a click on it does (also for its label).</summary>
        public void Flip() { if (!_checked && AskOn != null) AskOn(); else Checked = !Checked; }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Flip(); Focus(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space) { Flip(); e.Handled = true; }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _over = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color behind = BackColor.A == 255 ? BackColor : Theme.BackOf(this);
            g.Clear(behind);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            float line = Math.Max(1.5f, 2 * Theme.S);
            float h = Math.Min(Height - 2 * line, Theme.Px(24)), w = Math.Min(Width - 2 * line, Theme.Px(42));
            var r = new RectangleF(line, (Height - h) / 2f, w, h);
            using (GraphicsPath path = HeroPanel.Rounded(r, h / 2f))
            {
                if (_checked) { using (var br = new SolidBrush(Theme.Accent)) g.FillPath(br, path); }
                else
                {
                    using (var br = new SolidBrush(Theme.Blend(Theme.Fg, behind, Theme.Dark ? 0.16 : 0.10))) g.FillPath(br, path);
                    using (var pen = new Pen(Theme.Outline, line)) g.DrawPath(pen, path);
                }
            }
            // the knob: small and grey when off, big with a tick when on; under the mouse a soft halo around it
            float k = _checked ? h - Theme.Px(6) : h * 0.5f;
            float kc = _checked ? r.Right - h / 2f : r.Left + h / 2f, ky = r.Top + h / 2f;
            if (_over && Enabled)
            {
                float halo = h + Theme.Px(4);
                using (var br = new SolidBrush(Color.FromArgb(_checked ? 40 : 26, _checked ? Theme.Accent : Theme.Fg)))
                    g.FillEllipse(br, kc - halo / 2f, ky - halo / 2f, halo, halo);
                if (!_checked) k += Theme.Px(2);
            }
            using (var br = new SolidBrush(_checked ? Theme.AccentText : Theme.Outline))
                g.FillEllipse(br, kc - k / 2f, ky - k / 2f, k, k);
            if (_checked) Icons.DrawCentred(g, "check", kc, ky, k * 0.72f, Theme.Accent);
            if (Focused && ShowFocusCues)
            {
                using (var pen = new Pen(Theme.Accent, line))
                using (GraphicsPath ring = HeroPanel.Rounded(new RectangleF(r.X - line, r.Y - line, r.Width + 2 * line, r.Height + 2 * line), h / 2f + line))
                    g.DrawPath(pen, ring);
            }
        }
    }

    /// <summary>Menus in Theme colours (Windows draws them white, also in dark mode). Theme.Init installs it for every menu.</summary>
    public sealed class ThemedMenuRenderer : ToolStripProfessionalRenderer
    {
        sealed class Table : ProfessionalColorTable
        {
            // Material's menu surface (surface container) with the usual 8% state layer for the item under the mouse
            static Color Back { get { return Theme.Dark ? ColorTranslator.FromHtml("#282a2c") : Color.White; } }
            static Color Pick { get { return Theme.Dark ? Theme.Blend(Theme.Fg, Back, 0.12) : Theme.Blend(Theme.Fg, Color.White, 0.08); } }
            public override Color ToolStripDropDownBackground { get { return Back; } }
            public override Color ImageMarginGradientBegin { get { return Back; } }
            public override Color ImageMarginGradientMiddle { get { return Back; } }
            public override Color ImageMarginGradientEnd { get { return Back; } }
            public override Color MenuBorder { get { return Theme.Border; } }
            public override Color MenuItemBorder { get { return Pick; } }
            public override Color MenuItemSelected { get { return Pick; } }
            public override Color MenuItemSelectedGradientBegin { get { return Pick; } }
            public override Color MenuItemSelectedGradientEnd { get { return Pick; } }
            public override Color MenuItemPressedGradientBegin { get { return Pick; } }
            public override Color MenuItemPressedGradientMiddle { get { return Pick; } }
            public override Color MenuItemPressedGradientEnd { get { return Pick; } }
            public override Color SeparatorDark { get { return Theme.Border; } }
            public override Color SeparatorLight { get { return Back; } }
        }

        public ThemedMenuRenderer() : base(new Table()) { RoundedEdges = false; }

        // Windows 11 rounds the menu window and draws its edge; elsewhere the menu keeps its square, drawn border
        static bool _rounded;
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is ToolStripDropDown && e.ToolStrip.IsHandleCreated) _rounded = Theme.RoundCorners(e.ToolStrip.Handle);
            base.OnRenderToolStripBackground(e);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (!(_rounded && e.ToolStrip is ToolStripDropDown)) base.OnRenderToolStripBorder(e);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // an item with its own colour keeps it; the rest follow the theme
            e.TextColor = !e.Item.Enabled ? Theme.Muted : e.Item.ForeColor == SystemColors.ControlText ? Theme.Fg : e.Item.ForeColor;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item != null && !e.Item.Enabled ? Theme.Muted : Theme.Fg;
            base.OnRenderArrow(e);
        }
    }

    /// <summary>The app's one arrow, a chevron drawn by <see cref="UI.DrawChevron"/> (a font's ‹ and ▾ come out thin,
    /// small and different from each other).</summary>
    public enum Arrow { None, Left, Right, Down }

    /// <summary>A Material 3 button, pill-shaped: outlined (the usual) or filled (UI.Style's selected). Colours come from the
    /// usual Button properties; a transparent BackColor is the colour behind it, and empty hover and press colours are
    /// Material's state layers, the text colour at 8% and 12% over it. Without text it is an icon button: a chevron or
    /// a Material icon (<see cref="Icon"/>) on a round hover.</summary>
    public sealed class RoundButton : Button
    {
        bool _over, _down;
        Arrow _arrow;
        string _icon;

        /// <summary>A Material icon (Icons) drawn before the text, or alone without text; null for none.</summary>
        public string Icon
        {
            get { return _icon; }
            set { if (_icon == value) return; _icon = value; if (Parent != null) Parent.PerformLayout(this, "Icon"); Invalidate(); }
        }

        static int IconSize { get { return Theme.Px(18); } }
        static int IconGap { get { return Theme.Px(8); } }

        /// <summary>A chevron drawn with the text: Left before it ("Back"), Right or Down after it (Down: the button
        /// opens a menu). Without text the chevron is the whole button (previous, next).</summary>
        public Arrow Arrow
        {
            get { return _arrow; }
            set { if (_arrow == value) return; _arrow = value; if (Parent != null) Parent.PerformLayout(this, "Arrow"); Invalidate(); }
        }

        static int ArrowHalf { get { return Theme.Px(4); } }
        static int ArrowGap { get { return Theme.Px(7); } }
        int ArrowWidth { get { return _arrow == Arrow.Down ? 2 * ArrowHalf : ArrowHalf; } }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size s = base.GetPreferredSize(proposedSize);
            if (_arrow != Arrow.None && Text.Length > 0) s.Width += ArrowGap + ArrowWidth;
            if (_icon != null && Text.Length > 0) s.Width += IconSize + IconGap - Theme.Px(4);
            s.Width = Math.Max(s.Width, s.Height + Theme.Px(24));   // a pill, never squarer than this
            return s;
        }

        bool IconOnly { get { return Text.Length == 0 && (_arrow != Arrow.None || _icon != null); } }

        protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _over = _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { _over = _down = false; base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color behind = Theme.BackOf(this);
            // WinForms paints no background for a button, see-through or not (ButtonBase is Opaque: OnPaintBackground never
            // comes), so all of it is painted here. Without that the screen showed what the shared paint buffer held last;
            // the pictures never did, as DrawToBitmap draws the parent onto the same bitmap first.
            g.Clear(behind);
            if (BackColor.A < 255) PaintParent(g);   // a rounded panel's ends stay round under a see-through button
            Color back = BackColor.A == 255 ? BackColor : behind;
            Color over = FlatAppearance.MouseOverBackColor, down = FlatAppearance.MouseDownBackColor;
            if (over.IsEmpty) over = Theme.Blend(ForeColor, back, 0.08);
            if (down.IsEmpty) down = Theme.Blend(ForeColor, back, 0.12);
            Color fill = !Enabled ? back : _down ? down : _over ? over : back;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            bool cue = Focused && ShowFocusCues;
            // the keyboard's focus ring, drawn inside the edge: a pen is centred on its line, and half of it outside the
            // button was cut off flat
            float ringW = Math.Max(1.5f, 2 * Theme.S), inset = (ringW - 1) / 2f;
            if (IconOnly)
            {
                // an icon button: no edge, a round state layer under the mouse
                float d = Math.Min(Width, Height) - 1;
                var circle = new RectangleF((Width - d) / 2f, (Height - d) / 2f, d, d);
                if (fill != back) using (var b = new SolidBrush(fill)) g.FillEllipse(b, circle);
                if (cue) using (var pen = new Pen(Theme.Accent, ringW)) g.DrawEllipse(pen, RectangleF.Inflate(circle, -inset, -inset));
            }
            else
            {
                var box = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
                using (GraphicsPath path = HeroPanel.Rounded(box, box.Height / 2f))
                {
                    using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                    if (cue)
                    {
                        RectangleF rb = RectangleF.Inflate(box, -inset, -inset);
                        using (GraphicsPath ring = HeroPanel.Rounded(rb, rb.Height / 2f))
                        using (var pen = new Pen(Theme.Accent, ringW)) g.DrawPath(pen, ring);
                    }
                    else if (FlatAppearance.BorderSize > 0)
                        using (var pen = new Pen(Enabled ? FlatAppearance.BorderColor : Theme.Blend(Theme.Fg, back, 0.12))) g.DrawPath(pen, path);
                }
            }
            g.SmoothingMode = SmoothingMode.Default;
            g.PixelOffsetMode = PixelOffsetMode.Default;
            Color ink = Enabled ? ForeColor : Theme.Blend(Theme.Fg, fill, 0.38);
            TextFormatFlags tf = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | (UseMnemonic ? TextFormatFlags.HidePrefix : TextFormatFlags.NoPrefix);
            if (IconOnly)
            {
                if (_icon != null) Icons.DrawCentred(g, _icon, Width / 2f, Height / 2f, Math.Min(Theme.Px(22), Math.Min(Width, Height) - Theme.Px(10)), ink);
                else UI.DrawChevron(g, Width / 2f, Height / 2f, ArrowHalf, _arrow, ink);
                return;
            }
            tf |= TextFormatFlags.NoPadding | TextFormatFlags.Left;
            int tw = TextRenderer.MeasureText(g, Text, Font, Size.Empty, tf).Width;
            // the icon, the text and the chevron as one centred group
            int iw = _icon != null ? IconSize + IconGap : 0, aw = _arrow != Arrow.None ? ArrowWidth + ArrowGap : 0;
            int x = (Width - iw - tw - aw) / 2;
            if (_icon != null) { Icons.DrawCentred(g, _icon, x + IconSize / 2f, Height / 2f, IconSize, ink); x += iw; }
            bool first = _arrow == Arrow.Left;
            if (first) { UI.DrawChevron(g, x + ArrowWidth / 2f, Height / 2f, ArrowHalf, _arrow, ink); x += aw; }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, tw + Theme.Px(2), Height), ink, tf);
            // an arrow that opens a menu is quieter than the word, as in the drop-downs
            if (_arrow != Arrow.None && !first)
                UI.DrawChevron(g, x + tw + ArrowGap + ArrowWidth / 2f, Height / 2f + (_arrow == Arrow.Down ? Theme.S : 0), ArrowHalf, _arrow,
                               _arrow == Arrow.Down ? Theme.Blend(ink, fill, 0.6) : ink);
        }

        /// <summary>What the parent paints where this button lies (its background and its own painting), as WinForms does
        /// for a see-through control that is not a button.</summary>
        void PaintParent(Graphics g)
        {
            Control p = Parent;
            if (p == null) return;
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(-Left, -Top);
                var pe = new PaintEventArgs(g, Bounds);   // made from a Graphics: disposing it would not free anything
                InvokePaintBackground(p, pe);
                InvokePaint(p, pe);
            }
            catch (Exception ex) { Log.Error("RoundButton: painting the parent under it", ex); }   // the plain colour stays
            finally { g.Restore(state); }
        }
    }

    /// <summary>The fold switch above the chart: a chevron, down while the chart shows and right while it is folded,
    /// then with the words that say what a click brings back.</summary>
    public sealed class FoldSwitch : Control
    {
        const TextFormatFlags Flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.Left;
        bool _open = true, _over;

        public FoldSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = Theme.Small;
            BackColor = Theme.Bg;
            Cursor = Cursors.Hand;
            TabStop = false;
            Fit();
        }

        public bool Open { get { return _open; } }

        /// <summary>Open: the chevron alone. Folded: the chevron and <paramref name="caption"/>.</summary>
        public void Set(bool open, string caption)
        {
            _open = open;
            Text = open ? "" : caption;
            Fit();
            Invalidate();
        }

        void Fit()
        {
            int w = Theme.Px(14);
            if (Text.Length > 0) w += Theme.Px(6) + TextRenderer.MeasureText(Text, Font, Size.Empty, Flags).Width;
            Size = new Size(w, Theme.Px(18));
        }

        protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _over = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Color c = _over ? Theme.Fg : Theme.Muted;
            UI.DrawChevron(g, Theme.Px(6), Height / 2f, Theme.Px(4), _open ? Arrow.Down : Arrow.Right, c);
            if (Text.Length > 0) TextRenderer.DrawText(g, Text, Font, new Rectangle(Theme.Px(20), 0, Width - Theme.Px(20), Height), c, Flags);
        }
    }

    /// <summary>A one-line text box with rounded corners: Windows paints it square, this rounds the frame afterwards.</summary>
    public sealed class RoundTextBox : TextBox
    {
        const int WM_PAINT = 0x000F, WM_NCPAINT = 0x0085, WM_PRINT = 0x0317, WM_SETFOCUS = 0x0007, WM_KILLFOCUS = 0x0008;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            try
            {
                if (m.Msg == WM_PAINT || m.Msg == WM_NCPAINT || m.Msg == WM_SETFOCUS || m.Msg == WM_KILLFOCUS) Theme.PaintWindow(this, Frame);
                else if (m.Msg == WM_PRINT && m.WParam != IntPtr.Zero)   // DrawToBitmap: the pictures
                    using (Graphics g = Graphics.FromHdc(m.WParam)) Frame(g);
            }
            catch (Exception) { }   // painting must never take the window down
        }

        void Frame(Graphics g)
        {
            var r = new Rectangle(0, 0, Width, Height);
            using (var pen = new Pen(BackColor)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);   // the square border goes
            Theme.RoundFrame(g, r, Theme.BackOf(this), Focused ? Theme.Accent : Theme.Border);
        }
    }

    /// <summary>Factory for consistently themed standard controls.</summary>
    public static class UI
    {
        /// <summary>A menu of the pause choices (Tracker.PauseChoices); <paramref name="after"/> runs once one is picked.</summary>
        public static ContextMenuStrip PauseMenu(Tracker tracker, Action after)
        {
            var menu = new ContextMenuStrip { Font = Theme.Base };
            AddPauseChoices(menu.Items, tracker, after);
            return menu;
        }

        /// <summary>The first of these fonts the text fits in <paramref name="room"/> px with; the last one when it fits with none.</summary>
        public static Font FitFont(Graphics g, string text, int room, params Font[] fonts)
        {
            foreach (Font f in fonts) if (TextRenderer.MeasureText(g, text, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width <= room) return f;
            return fonts[fonts.Length - 1];
        }

        /// <summary>Whether a drop-down list is open somewhere in here: Esc closes that, not the page.</summary>
        public static bool DropDownOpen(Control root)
        {
            var combo = root as ComboBox;
            if (combo != null && combo.DroppedDown) return true;
            foreach (Control c in root.Controls) if (DropDownOpen(c)) return true;
            return false;
        }

        /// <summary>Opens a menu under a control on each call; a click on the control while it is open only closes it (the
        /// mouse press outside the menu has already done that).</summary>
        public static Action Opener(ContextMenuStrip menu, Control under)
        {
            DateTime closedAt = DateTime.MinValue;
            menu.Closed += delegate { closedAt = DateTime.Now; };
            return delegate { if ((DateTime.Now - closedAt).TotalMilliseconds >= 250) menu.Show(under, new Point(0, under.Height)); };
        }

        public static void AddPauseChoices(ToolStripItemCollection items, Tracker tracker, Action after)
        {
            foreach (var c in Tracker.PauseChoices)
            {
                int minutes = c.Value;
                var mi = new ToolStripMenuItem(c.Key);
                mi.Click += delegate { tracker.PauseFor(minutes, DateTime.Now); after(); };
                items.Add(mi);
            }
        }

        public static Button MakeButton(string text, EventHandler onClick, bool selected)
        {
            var b = new RoundButton
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                Font = Theme.BaseBold,   // Material's label type: the medium weight
                Padding = new Padding(Theme.Px(12), Theme.Px(4), Theme.Px(12), Theme.Px(4)),
                Margin = new Padding(0, 0, Theme.Px(6), 0),
                Cursor = Cursors.Hand
            };
            if (onClick != null) b.Click += onClick;
            Style(b, selected);
            return b;
        }

        /// <summary>A button with a chevron beside its text: Left for the way back, Down for one that opens a menu.</summary>
        public static Button MakeButton(string text, Arrow arrow, EventHandler onClick)
        {
            Button b = MakeButton(text, onClick, false);
            ((RoundButton)b).Arrow = arrow;
            return b;
        }

        /// <summary>A "previous" or "next" button, the same wherever something is stepped through (the main window's
        /// days, the calendar's years, the reports).</summary>
        public static Button MakeNavButton(bool forward, EventHandler onClick)
        {
            Button b = MakeButton("", forward ? Arrow.Right : Arrow.Left, onClick);
            b.AutoSize = false;
            b.Padding = new Padding(0);
            b.Margin = new Padding(0);
            b.ForeColor = Theme.Muted;   // Material's standard icon button: the icon in the quiet text colour
            b.Size = new Size(Theme.Px(34), Theme.Px(32));
            return b;
        }

        /// <summary>A round icon button with a Material icon (Icons), no edge (Material's standard icon button).</summary>
        public static Button MakeIconButton(string icon, string tip, EventHandler onClick)
        {
            Button b = MakeButton("", onClick, false);
            ((RoundButton)b).Icon = icon;
            b.AutoSize = false;
            b.Padding = new Padding(0);
            b.Margin = new Padding(0);
            b.ForeColor = Theme.Fg;
            b.AccessibleName = tip;
            b.Size = new Size(Theme.Px(40), Theme.Px(40));
            return b;
        }

        /// <summary>A change such as "\u25B2 30%" drawn right-aligned in r (flags: single line, no padding), its triangle as
        /// Material's arrow icon before the amount; any other text as it is.</summary>
        public static void DrawChange(Graphics g, string text, Font font, Rectangle r, Color c, TextFormatFlags flags)
        {
            flags |= TextFormatFlags.Right;
            if (text != null && text.Length > 2 && (text[0] == '\u25B2' || text[0] == '\u25BC') && text[1] == ' ')
            {
                bool up = text[0] == '\u25B2';
                text = text.Substring(2);
                var measure = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | (flags & TextFormatFlags.NoPadding);   // no ellipsis: it shrinks an unbounded measure
                int tw = TextRenderer.MeasureText(g, text, font, Size.Empty, measure).Width;
                float a = TextRenderer.MeasureText(g, "Ag", font, Size.Empty, measure).Height * 0.85f;
                Icons.DrawCentred(g, up ? "arrow_upward" : "arrow_downward", r.Right - tw - Theme.Px(2) - a / 2f, r.Top + r.Height / 2f, a, c);
            }
            TextRenderer.DrawText(g, text, font, r, c, flags);
        }

        /// <summary>One chart bar, or one part of a stacked one, flat in its colour (Google's charts). The bar as a whole,
        /// from <paramref name="top"/> and <paramref name="height"/> tall, has a round top, however thin its topmost part
        /// is. Set on whole pixels sideways, so its sides stay sharp.</summary>
        public static void FillBar(Graphics g, float x, float y, float w, float h, Color c, float top, float height)
        {
            if (h <= 0 || w <= 0) return;
            float x0 = (float)Math.Round(x), w0 = Math.Max(1f, (float)Math.Round(w));
            SmoothingMode sm = g.SmoothingMode; PixelOffsetMode po = g.PixelOffsetMode;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using (var br = new SolidBrush(c))
            {
                float r = Math.Min(Math.Min(w0 / 2f, 6f * Theme.S), height);
                if (r < 1.5f || y - top >= r) g.FillRectangle(br, x0, y, w0, h);
                else
                {
                    // this part's slice of the round top, half a pixel at a time, then straight down
                    var left = new List<PointF>(); var right = new List<PointF>();
                    for (float at = y; ; at += 0.5f)
                    {
                        float yy = Math.Min(at, y + h), up = Math.Max(0, r - (yy - top));
                        float inset = r - (float)Math.Sqrt(Math.Max(0, r * r - up * up));
                        left.Add(new PointF(x0 + inset, yy)); right.Add(new PointF(x0 + w0 - inset, yy));
                        if (yy >= y + h) break;
                        if (up <= 0) at = y + h;
                    }
                    right.Reverse();
                    left.AddRange(right);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.FillPolygon(br, left.ToArray());
                }
            }
            g.SmoothingMode = sm; g.PixelOffsetMode = po;
        }

        /// <summary>A filled box with rounded corners (the radius in 96-DPI pixels).</summary>
        public static void FillRound(Graphics g, float x, float y, float w, float h, float radius, Color c)
        {
            if (w <= 0 || h <= 0) return;
            SmoothingMode sm = g.SmoothingMode; PixelOffsetMode po = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            using (GraphicsPath p = HeroPanel.Rounded(new RectangleF(x, y, w, h), radius * Theme.S))
            using (var br = new SolidBrush(c)) g.FillPath(br, p);
            g.SmoothingMode = sm; g.PixelOffsetMode = po;
        }

        /// <summary>A chevron centred on (cx, cy): <paramref name="r"/> to each side across its open end, half that
        /// deep. Every arrow in the app is this one (buttons, drop-downs, the fold switch, list rows, badge groups).</summary>
        public static void DrawChevron(Graphics g, float cx, float cy, float r, Arrow dir, Color c)
        {
            if (dir == Arrow.None) return;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = r / 2f;
            using (var pen = new Pen(c, Math.Max(1.5f, 1.6f * Theme.S)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, dir == Arrow.Down ? new[] { new PointF(cx - r, cy - h), new PointF(cx, cy + h), new PointF(cx + r, cy - h) }
                               : dir == Arrow.Left ? new[] { new PointF(cx + h, cy - r), new PointF(cx - h, cy), new PointF(cx + h, cy + r) }
                               : new[] { new PointF(cx - h, cy - r), new PointF(cx + h, cy), new PointF(cx - h, cy + r) });
            g.SmoothingMode = old;
        }

        /// <summary>Material 3's two buttons: filled in the primary colour (<paramref name="selected"/>: the one thing to do
        /// on a page) or outlined, its text in the primary colour on whatever is behind it.</summary>
        public static void Style(Button b, bool selected)
        {
            b.BackColor = selected ? Theme.Accent : Color.Transparent;
            b.ForeColor = selected ? Theme.AccentText : Theme.Accent;
            b.FlatAppearance.BorderColor = selected ? Theme.Accent : Theme.Outline;
            b.FlatAppearance.BorderSize = selected ? 0 : 1;
            b.FlatAppearance.MouseOverBackColor = Color.Empty;    // RoundButton lays Material's state layers over it
            b.FlatAppearance.MouseDownBackColor = Color.Empty;
        }

        /// <summary>A tonal button (Material's secondary container): quieter than a filled one, louder than an outlined one.</summary>
        public static void Tonal(Button b)
        {
            b.BackColor = Theme.AccentSoft;
            b.ForeColor = Theme.AccentSoftText;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.Empty;
            b.FlatAppearance.MouseDownBackColor = Color.Empty;
        }

        public static Label MakeLabel(string text, Font font, Color color)
        {
            return new Label
            {
                Text = text, Font = font, ForeColor = color, BackColor = Color.Transparent,
                AutoSize = true, Margin = new Padding(0), UseMnemonic = false
            };
        }

        public static TextBox MakeTextBox(int widthPx)
        {
            var t = new RoundTextBox
            {
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Theme.Input,
                ForeColor = Theme.Fg,
                Font = Theme.Base,
                Width = widthPx
            };
            t.HandleCreated += delegate { Theme.PadText(t); };
            return t;
        }

        /// <summary>Keeps the controls of a one-line row (text boxes, drop-downs, buttons, labels) centred on each other:
        /// they have different heights, and a flow panel lines them up by their tops.</summary>
        public static FlowLayoutPanel CentreRow(FlowLayoutPanel row)
        {
            row.Layout += delegate
            {
                int max = 0;
                foreach (Control c in row.Controls) max = Math.Max(max, c.Height);
                foreach (Control c in row.Controls)
                {
                    int top = (max - c.Height) / 2;
                    if (c.Margin.Top != top || c.Margin.Bottom != 0) c.Margin = new Padding(c.Margin.Left, top, c.Margin.Right, 0);
                }
            };
            return row;
        }

        public static Panel MakeLine()
        {
            return new Panel { Height = 1, Dock = DockStyle.Top, BackColor = Theme.Grid, Margin = new Padding(0, Theme.Px(8), 0, Theme.Px(8)) };
        }
    }

    /// <summary>A ListView-based table for the dialogs (days and titles), themed to match.</summary>
    /// <summary>
    /// A ComboBox in Theme colours. WinForms' flat combo paints its border in SystemColors.Window and its button in
    /// SystemColors.Control whatever the theme (white boxes in dark mode), so this draws the items, the border and the
    /// arrow itself. Use it for every combo box (UI3.Combo makes one).
    /// </summary>
    public sealed class ThemedCombo : ComboBox
    {
        const int WM_PAINT = 0x000F, WM_PRINT = 0x0317, WM_PRINTCLIENT = 0x0318;

        public ThemedCombo()
        {
            FlatStyle = FlatStyle.Flat;
            DrawMode = DrawMode.OwnerDrawFixed;
            BackColor = Theme.Input;
            ForeColor = Theme.Fg;
            Font = Theme.Base;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (DropDownStyle == ComboBoxStyle.DropDown) Theme.PadText(this);   // the typed text lines up with the drawn items
            FitLater();
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); FitLater(); }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); FitLater(); }

        bool _fitting;
        /// <summary>FitText once Windows is done with the box: it places the text field and selects the text after telling us.</summary>
        void FitLater()
        {
            if (_fitting || DropDownStyle != ComboBoxStyle.DropDown || !IsHandleCreated) return;
            _fitting = true;
            BeginInvoke((Action)delegate { _fitting = false; if (!IsDisposed) FitText(); });
        }

        /// <summary>The text field of an editable box: Windows makes it too short for Google Sans Flex (the text sat low, cut
        /// off at the bottom) and selects all of it whenever the box is resized. Centred here, and nothing selected.</summary>
        void FitText()
        {
            if (DropDownStyle != ComboBoxStyle.DropDown || !IsHandleCreated) return;
            Theme.CentreEdit(this, TextRenderer.MeasureText("Ag", Font, Size.Empty, TextFormatFlags.NoPadding).Height);
            if (!Focused && SelectionLength > 0) Select(0, 0);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            ItemHeight = Font.Height + 1;   // owner-drawn items don't follow the font by themselves
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            bool box = (e.State & DrawItemState.ComboBoxEdit) != 0;   // the closed box, not a row of the open list
            bool sel = !box && (e.State & DrawItemState.Selected) != 0;
            using (var br = new SolidBrush(sel ? Theme.Blend(Theme.Accent, Theme.Input, 0.30) : Theme.Input)) e.Graphics.FillRectangle(br, e.Bounds);
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var r = new Rectangle(e.Bounds.Left + Theme.Px(3), e.Bounds.Top, e.Bounds.Width - Theme.Px(3), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, r, Enabled ? Theme.Fg : Theme.Muted,
                                  TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                                  TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        const int WM_MOUSEWHEEL = 0x020A;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEWHEEL && !DroppedDown)   // the wheel scrolls the page: over a closed box it would change a setting unseen
            {
                if (Parent != null) SendMessage(Parent.Handle, m.Msg, m.WParam, m.LParam);
                return;
            }
            base.WndProc(ref m);
            try
            {
                if (m.Msg == WM_PAINT && IsHandleCreated)
                    using (Graphics g = Graphics.FromHwnd(Handle)) PaintChrome(g);
                else if ((m.Msg == WM_PRINT || m.Msg == WM_PRINTCLIENT) && m.WParam != IntPtr.Zero)   // DrawToBitmap: the pictures
                    using (Graphics g = Graphics.FromHdc(m.WParam)) PaintChrome(g);
            }
            catch (Exception) { }   // painting must never take the window down
        }

        /// <summary>The border and the drop-down button over what the flat style drew.</summary>
        void PaintChrome(Graphics g)
        {
            Rectangle r = ClientRectangle;
            if (r.Width < 4 || r.Height < 4) return;
            if (DropDownStyle != ComboBoxStyle.Simple)
            {
                int bw = SystemInformation.HorizontalScrollBarArrowWidth + 2;
                var btn = new Rectangle(r.Right - bw - 1, r.Top + 1, bw, r.Height - 2);
                using (var br = new SolidBrush(Theme.Input)) g.FillRectangle(br, btn);
                // the button is as wide as Windows makes it, whatever the size setting: at 200% the arrow gives way
                float half = Math.Min(3.5f * Theme.S, btn.Width / 2f - 2f * Theme.S);
                UI.DrawChevron(g, btn.Left + btn.Width / 2f, btn.Top + btn.Height / 2f, half, Arrow.Down, Enabled ? Theme.Muted : Theme.Border);
            }
            using (var pen = new Pen(Theme.Input)) { g.DrawRectangle(pen, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3); g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1); }   // the flat style's rings
            Theme.RoundFrame(g, r, Theme.BackOf(this), Focused || DroppedDown ? Theme.Accent : Theme.Border);
        }
    }

    /// <summary>Paints the part of a details list below its last row: Windows draws column lines down it, which look like
    /// stray marks under a short or empty list. An empty list can say why it's empty there.</summary>
    public static class ListTail
    {
        public const int WM_PAINT = 0x000F, WM_PRINT = 0x0317, WM_PRINTCLIENT = 0x0318;

        /// <summary>Call from the list's WndProc, after base.WndProc.</summary>
        public static void After(ListView lv, ref Message m, int headerHeight, string emptyText)
        {
            try
            {
                if (m.Msg == WM_PAINT && lv.IsHandleCreated)
                    using (Graphics g = Graphics.FromHwnd(lv.Handle)) Paint(lv, g, headerHeight, emptyText);
                else if ((m.Msg == WM_PRINT || m.Msg == WM_PRINTCLIENT) && m.WParam != IntPtr.Zero)   // DrawToBitmap: the pictures
                    using (Graphics g = Graphics.FromHdc(m.WParam)) Paint(lv, g, headerHeight, emptyText);
            }
            catch (Exception) { }   // painting must never take the window down
        }

        /// <summary>Where the empty part starts (for tests).</summary>
        public static Rectangle Area(ListView lv, int headerHeight)
        {
            int top = lv.Items.Count > 0 ? lv.GetItemRect(lv.Items.Count - 1).Bottom : headerHeight;
            top = Math.Max(headerHeight, top);
            Size c = lv.ClientSize;
            return top >= c.Height ? Rectangle.Empty : new Rectangle(0, top, c.Width, c.Height - top);
        }

        static void Paint(ListView lv, Graphics g, int headerHeight, string emptyText)
        {
            Rectangle r = Area(lv, headerHeight);
            if (r.IsEmpty) return;
            using (var br = new SolidBrush(lv.BackColor)) g.FillRectangle(br, r);
            if (lv.Items.Count == 0 && !string.IsNullOrEmpty(emptyText))
                TextRenderer.DrawText(g, emptyText, Theme.Base, new Rectangle(r.Left + Theme.Px(8), r.Top + Theme.Px(8), r.Width - Theme.Px(16), r.Height - Theme.Px(8)),
                                      Theme.Muted, lv.BackColor, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    public sealed class SimpleList : ListView
    {
        /// <summary>Shown in place of rows while the list is empty ("No limits yet").</summary>
        public string EmptyText;

        /// <summary>The height of the column header row.</summary>
        public int HeaderHeight { get { int h = _filler != null ? _filler.Height : 0; return h > 0 ? h : Font.Height + Theme.Px(10); } }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            ListTail.After(this, ref m, HeaderHeight, EmptyText);
        }

        /// <summary>An icon before the first column: (row key, text) -> picture, or null for none (the space is kept, so names line
        /// up). The app list's cache: MainForm.IconFor.</summary>
        public Func<string, string, Bitmap> IconFor;

        /// <summary>Whether a row gets the spicy pepper after its first column's text (null: none do).</summary>
        public Func<ListViewItem, bool> Pepper;

        /// <summary>Columns after the first get fixed widths (px at 96 DPI); the first fills the rest. The last is right-aligned.</summary>
        public SimpleList(string col1, string col2) : this(new[] { col1, col2 }, new[] { 100 }) { }

        public SimpleList(string[] cols, int[] widths)
        {
            View = View.Details;
            FullRowSelect = true;
            HideSelection = false;
            MultiSelect = false;
            HeaderStyle = ColumnHeaderStyle.Nonclickable;
            OwnerDraw = true;
            BorderStyle = BorderStyle.None;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            DoubleBuffered = true;
            Font = Theme.Base;
            Columns.Add(cols[0], 200);
            for (int i = 1; i < cols.Length; i++)
                Columns.Add(cols[i], Theme.Px(i - 1 < widths.Length ? widths[i - 1] : 100), i == cols.Length - 1 ? HorizontalAlignment.Right : HorizontalAlignment.Left);
            SmallImageList = new ImageList { ImageSize = new Size(1, Theme.Px(26)) };
            SizeChanged += delegate { Fit(); };
        }

        /// <summary>Numbers line up on the right, words on the left: for columns that aren't what the constructor assumes
        /// (the last right, the others left).</summary>
        public SimpleList Align(HorizontalAlignment side, params int[] cols)
        {
            foreach (int c in cols) Columns[c].TextAlign = side;
            return this;
        }

        /// <summary>A button that works on the selected row is off while there is none.</summary>
        public void NeedsRow(Button b)
        {
            Action set = delegate { b.Enabled = SelectedIndices.Count > 0; };
            SelectedIndexChanged += delegate { set(); };
            RowsSet += set;
            set();
        }
        event Action RowsSet;

        HeaderFiller _filler;

        /// <summary>The header's empty end that HeaderFiller paints (for tests).</summary>
        public Rectangle HeaderStrip { get { return _filler != null ? _filler.EmptyStrip : Rectangle.Empty; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkControl(this);
            SlimScroll.Attach(this);
            _filler = HeaderFiller.Attach(this);
            Fit();
        }

        void Fit()
        {
            if (Columns.Count < 2) return;
            int others = 0;
            for (int i = 1; i < Columns.Count; i++) others += Columns[i].Width;
            int w = Width - others - SystemInformation.VerticalScrollBarWidth;   // Windows' own width: the list decides on a horizontal bar by it
            if (w > 60 && Columns[0].Width != w) Columns[0].Width = w;
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            using (var br = new SolidBrush(Theme.Bg)) e.Graphics.FillRectangle(br, e.Bounds);
            using (var pen = new Pen(Theme.Grid)) e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
                        | (e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.SmallBold, Rectangle.Inflate(e.Bounds, -Theme.Px(8), 0), Theme.Muted, flags);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e) { }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            Rectangle b = e.Bounds;
            Color back = e.Item.Selected ? Theme.Blend(Theme.Accent, Theme.Bg, 0.22) : Theme.Bg;
            using (var br = new SolidBrush(back)) e.Graphics.FillRectangle(br, b);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                        | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding
                        | (Columns[e.ColumnIndex].TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
            var tr = new Rectangle(b.Left + Theme.Px(8), b.Top, b.Width - Theme.Px(16), b.Height);
            if (e.ColumnIndex == 0 && IconFor != null)
            {
                int icon = Theme.Px(18);
                string key = e.Item.Tag as string;
                Bitmap bmp = key != null ? IconFor(key, e.SubItem.Text) : null;
                if (bmp != null)
                {
                    e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    e.Graphics.DrawImage(bmp, new Rectangle(tr.Left, b.Top + (b.Height - icon) / 2, icon, icon));
                }
                tr = new Rectangle(tr.Left + icon + Theme.Px(8), tr.Top, tr.Width - icon - Theme.Px(8), tr.Height);
            }
            bool pepper = e.ColumnIndex == 0 && Pepper != null && Pepper(e.Item);
            if (pepper) tr.Width -= AppList.PepperRoom(true);
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, Theme.Base, tr, Theme.Fg, flags);
            if (pepper) AppList.DrawPepperAfter(e.Graphics, true, e.SubItem.Text, tr);
        }

        public void SetRows(List<string[]> rows, List<string> keys)
        {
            BeginUpdate();
            try
            {
                Items.Clear();
                for (int i = 0; i < rows.Count; i++)
                {
                    var it = new ListViewItem(rows[i][0]) { Tag = keys != null ? keys[i] : null };
                    for (int c = 1; c < Columns.Count; c++) it.SubItems.Add(c < rows[i].Length ? rows[i][c] : "");
                    Items.Add(it);
                }
            }
            finally { EndUpdate(); }
            if (RowsSet != null) RowsSet();
        }
    }

    /// <summary>A list of tick boxes in the theme's colours (a plain CheckedListBox draws white boxes in dark mode).</summary>
    public sealed class ThemedCheckList : CheckedListBox
    {
        public ThemedCheckList()
        {
            BorderStyle = BorderStyle.None; BackColor = Theme.Bg; ForeColor = Theme.Fg; Font = Theme.Base;
            CheckOnClick = true; IntegralHeight = false;
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = Theme.Px(26);
        }

        public override int ItemHeight { get { return Theme.Px(26); } set { } }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            Graphics g = e.Graphics;
            Rectangle b = e.Bounds;
            bool on = GetItemChecked(e.Index);
            bool focus = Focused && (e.State & DrawItemState.Selected) != 0;
            using (var back = new SolidBrush(focus ? Theme.Hover : Theme.Bg)) g.FillRectangle(back, b);
            int d = Theme.Px(16);
            var box = new RectangleF(b.Left + Theme.Px(2), b.Top + (b.Height - d) / 2f, d, d);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (System.Drawing.Drawing2D.GraphicsPath p = HeroPanel.Rounded(box, Theme.Px(3)))
            {
                using (var fill = new SolidBrush(on ? Theme.Accent : Theme.Input)) g.FillPath(fill, p);
                if (!on) using (var pen = new Pen(Theme.Blend(Theme.Fg, Theme.Bg, 0.45), Math.Max(1f, Theme.S))) g.DrawPath(pen, p);
            }
            if (on)
                using (var pen = new Pen(Theme.AccentText, Math.Max(1.5f, 1.6f * Theme.S)))
                    g.DrawLines(pen, new[]
                    {
                        new PointF(box.Left + d * 0.24f, box.Top + d * 0.52f), new PointF(box.Left + d * 0.43f, box.Top + d * 0.70f),
                        new PointF(box.Left + d * 0.77f, box.Top + d * 0.31f)
                    });
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
            var tr = new Rectangle((int)box.Right + Theme.Px(8), b.Top, b.Right - (int)box.Right - Theme.Px(8), b.Height);
            TextRenderer.DrawText(g, GetItemText(Items[e.Index]), Theme.Base, tr, Theme.Fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

}
