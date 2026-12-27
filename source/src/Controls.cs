using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>An on/off switch, Material 3's: an outlined track with a small grey knob when off, a filled track with a
    /// big knob carrying a tick when on.</summary>
    public sealed class Toggle : Control
    {
        bool _checked, _over;
        public event EventHandler CheckedChanged;
        readonly Motion _at, _tint;   // the knob's way across, and the colours
        readonly Press _press;

        public Toggle()
        {
            _at = new Motion(this, Spring.FastSpatial);
            _tint = new Motion(this, Spring.FastEffects);
            _press = new Press(this, Spring.FastSpatial);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Size = new Size(Theme.Px(46), Theme.Px(26));
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
        }

        // screen readers: whether it is on, too
        sealed class Access : ControlAccessibleObject
        {
            readonly Toggle _t;
            public Access(Toggle t) : base(t) { _t = t; }
            public override AccessibleStates State { get { return base.State | (_t._checked ? AccessibleStates.Checked : 0); } }
            public override string DefaultAction { get { return _t._checked ? "Turn off" : "Turn on"; } }
            public override void DoDefaultAction() { if (_t.Enabled) _t.Flip(); }
        }
        protected override AccessibleObject CreateAccessibilityInstance() { return new Access(this); }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                SetSilently(value);
                EventHandler h = CheckedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        /// <summary>Set without raising CheckedChanged.</summary>
        public void SetSilently(bool v)
        {
            bool other = v != _checked;
            _checked = v; _at.To(v); _tint.To(v); Invalidate();
            if (other && IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
        }

        /// <summary>When set, turning the switch on calls this instead (for a menu of choices); turning it off stays a click.</summary>
        public Action AskOn;
        /// <summary>What a click on it does (also for its label).</summary>
        public void Flip() { if (!_checked && AskOn != null) AskOn(); else Checked = !Checked; }

        protected override void OnClick(EventArgs e)
        {
            if (!UI.LeftClick(e)) return;
            _press.Clicked(); base.OnClick(e); Flip(); Focus();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space) { _press.Tap(null); Flip(); e.Handled = true; }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _over = false; _press.Leave(); Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) _press.Down(e.Location); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _press.Up(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color behind = BackColor.A == 255 ? BackColor : Theme.BackOf(this);
            g.Clear(behind);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            // the outline and what lies around it in whole pixels, so its straight sides are sharp; r is the outline's middle
            float line = UI.RingLine, edge = Math.Max(1, Theme.Px(1));
            float h = Math.Min(Height, Theme.Px(26)) - 2 * edge - line, w = Math.Min(Width, Theme.Px(46)) - 2 * edge - line;
            var r = new RectangleF(edge + line / 2f, (Height - h) / 2f, w, h);
            double on = _tint.Part;
            bool cue = Focused && ShowFocusCues;
            using (GraphicsPath path = HeroPanel.Rounded(r, h / 2f))
            {
                using (var br = new SolidBrush(Theme.Blend(Theme.Accent, Theme.Dark ? Theme.Surface2 : Theme.Blend(Theme.Fg, behind, 0.10), on))) g.FillPath(br, path);
                // on too: without it the switch got narrower. The keyboard's focus is its colour when off, a ring inside when on
                using (var pen = new Pen(Theme.Blend(Theme.Accent, Theme.Outline, cue ? 1 : on), line)) g.DrawPath(pen, path);
            }
            if (cue && on > 0)
            {
                float inset = edge + 0.5f;   // half way to the knob
                RectangleF ring = RectangleF.Inflate(r, -inset, -inset);
                using (GraphicsPath path = HeroPanel.Rounded(ring, ring.Height / 2f))
                using (var pen = new Pen(Theme.Blend(Theme.AccentText, Theme.Accent, on), Math.Max(1, Theme.Px(1.5)))) g.DrawPath(pen, path);
            }
            // the knob: small and grey when off, big with a tick when on; under the mouse a soft halo around it. A pressed
            // one swells in a wave of its own, and it slides over
            float k = _at.Between(h * 0.5f, h - Theme.Px(6));
            k += (h - Theme.Px(3) - k) * (float)_press.Part;
            float kc = _at.Between(r.Left + h / 2f, r.Right - h / 2f), ky = r.Top + h / 2f, halo = Math.Min(Height, h + Theme.Px(4));
            var round = new RectangleF(kc - halo / 2f, ky - halo / 2f, halo, halo);
            Color glow = _checked ? Theme.Accent : Theme.Fg;
            if (_over && Enabled) using (var br = new SolidBrush(Color.FromArgb(20, glow))) g.FillEllipse(br, round);   // 8%, as on buttons
            using (GraphicsPath path = HeroPanel.Rounded(round, halo / 2f)) _press.Paint(g, path, round, glow);
            Color knob = Theme.Blend(Theme.AccentText, Theme.Outline, on);
            using (var br = new SolidBrush(knob)) g.FillEllipse(br, kc - k / 2f, ky - k / 2f, k, k);
            if (on > 0) Icons.DrawCentred(g, "check", kc, ky, k * 0.72f, Theme.Blend(Theme.Accent, knob, on));
        }
    }

    /// <summary>A menu with the room Google's have. Windows works out a menu's size from its texts alone and puts its own padding back
    /// at every layout, so both are said here (<see cref="ThemedMenuRenderer"/> places the texts).</summary>
    sealed class ThemedMenu : ContextMenuStrip
    {
        /// <summary>One item. Wider than its menu whatever the menu's room, or its highlight would end before the edge.</summary>
        public sealed class Entry : ToolStripMenuItem
        {
            public readonly bool Ticks;
            public Entry(string text, bool ticks) : base(text) { Ticks = ticks; Padding = new Padding(Theme.Px(4), Theme.Px(6), Theme.Px(60), Theme.Px(6)); }
        }

        public ThemedMenu() { Font = Theme.Base; ShowImageMargin = false; BackColor = ThemedMenuRenderer.Back; }

        // the strips that scroll a menu too long for the screen are labels of Windows' own, with a black arrow
        protected override void OnControlAdded(ControlEventArgs e)
        {
            base.OnControlAdded(e);
            Control c = e.Control;
            var strip = c as Label;
            if (strip != null) strip.Image = new Bitmap(1, Theme.Px(10));   // as high as its picture and a little: theirs is 5 px at any size
            c.Paint += (o, p) =>
            {
                p.Graphics.Clear(ThemedMenuRenderer.Back);
                p.Graphics.TranslateTransform(c.Width / 2f, c.Height / 2f);
                if (c.Top < Height / 2) p.Graphics.RotateTransform(180);
                UI.DrawChevron(p.Graphics, 0, 0, Theme.Px(4), Arrow.Down, c.Enabled ? Theme.Fg : Theme.Blend(Theme.Fg, ThemedMenuRenderer.Back, 0.38));
            };
        }

        protected override Padding DefaultPadding { get { Padding p = base.DefaultPadding; return new Padding(p.Left, Theme.Px(4), p.Right, Theme.Px(4)); } }

        public override Size GetPreferredSize(Size proposed)
        {
            Size s = base.GetPreferredSize(proposed);
            bool ticks = false;
            foreach (ToolStripItem it in Items) { var one = it as Entry; if (one != null && one.Ticks && one.Available) ticks = true; }
            return new Size(s.Width + Theme.Px(ticks ? 34 : 12), s.Height);
        }
    }

    /// <summary>Menus as Google draws them, in Theme colours (Windows draws them white, also in dark mode): a rounded highlight a
    /// little inside the menu's edge, the app's own arrow, a tick at the right end. Theme.Init installs it for every menu;
    /// <see cref="UI.MakeMenu"/> and the calls beside it make them.</summary>
    public sealed class ThemedMenuRenderer : ToolStripProfessionalRenderer
    {
        /// <summary>Material's menu surface.</summary>
        public static Color Back { get { return Theme.Dark ? Theme.Surface1 : Color.White; } }
        /// <summary>The item under the mouse or the keyboard, or whose own menu is open.</summary>
        public static Color Pick { get { return Theme.Blend(Theme.Fg, Back, Theme.Dark ? 0.12 : 0.08); } }

        sealed class Table : ProfessionalColorTable
        {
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
            // an item with its own colour keeps it; the rest follow the theme. Drawn here: Windows' way has a grey of its own for a
            // heading, too dark to read on a dark menu
            Color c = !e.Item.Enabled ? Theme.Muted : e.Item.ForeColor == SystemColors.ControlText ? Theme.Fg : e.Item.ForeColor;
            // in the middle of the item: Windows leaves out its padding above the text, so in a tall item the words sat too high
            var r = new Rectangle(Theme.Px(TextAt), 0, e.TextRectangle.Width, e.Item.Height);
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, r, c, e.TextFormat | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            var mi = e.Item as ToolStripMenuItem;
            if (mi != null && mi.Checked) Icons.DrawCentred(e.Graphics, "check", Right(mi) - Theme.Px(20), mi.Height / 2f, Theme.Px(18), c);
        }

        const int TextAt = 14;   // 10 px inside the highlight

        /// <summary>The menu's right edge as seen from an item: Windows makes items wider than their menu.</summary>
        static int Right(ToolStripItem it) { return it.Owner == null ? it.Width : it.Owner.ClientSize.Width - it.Bounds.X; }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }   // at the right end, with the text

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled || !(e.Item.Selected || e.Item.Pressed)) return;
            int side = Theme.Px(4), left = side - e.Item.Bounds.X;
            UI.FillRound(e.Graphics, left, 0, Right(e.Item) - side - left, e.Item.Height, 8, Pick);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int side = Theme.Px(TextAt), left = side - e.Item.Bounds.X;
            using (var b = new SolidBrush(Theme.Border)) e.Graphics.FillRectangle(b, left, e.Item.Height / 2, Right(e.Item) - side - left, 1);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            Rectangle r = e.ArrowRectangle;
            bool aside = e.Item is ToolStripMenuItem && e.Direction == ArrowDirection.Right;   // an item's own menu
            UI.DrawChevron(e.Graphics, aside ? Right(e.Item) - Theme.Px(18) : r.X + r.Width / 2f, aside ? e.Item.Height / 2f : r.Y + r.Height / 2f, Theme.Px(4),
                           e.Direction == ArrowDirection.Down ? Arrow.Down : e.Direction == ArrowDirection.Left ? Arrow.Left : Arrow.Right, Theme.Muted);
        }
    }

    /// <summary>The app's one arrow, a chevron drawn by <see cref="UI.DrawChevron"/> (a font's ‹ and ▾ come out thin,
    /// small and different from each other).</summary>
    public enum Arrow { None, Left, Right, Down }

    /// <summary>A Material 3 button, pill-shaped: outlined (the usual) or filled (UI.Style's selected). Colours come from the
    /// usual Button properties; a transparent BackColor is the colour behind it, and empty hover and press colours are
    /// Material's state layers, the text colour at 8% and 10% over it. Without text it is an icon button: a chevron or
    /// a Material icon (<see cref="Icon"/>) on a round hover.</summary>
    public sealed class RoundButton : Button
    {
        bool _over;
        readonly Press _press;

        public RoundButton() { _press = new Press(this); }

        Arrow _arrow;
        string _icon;

        /// <summary>A Material icon (Icons) drawn before the text, or alone without text; null for none.</summary>
        public string Icon
        {
            get { return _icon; }
            set { if (_icon == value) return; _icon = value; if (Parent != null) Parent.PerformLayout(this, "Icon"); Invalidate(); }
        }

        bool _busy;
        /// <summary>Turned off while what it started runs: its text says so ("Downloading..."), and stays easy to read.</summary>
        public bool Busy { get { return _busy; } set { _busy = value; Enabled = !value; Invalidate(); } }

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
        protected override void OnMouseLeave(EventArgs e) { _over = false; _press.Leave(); Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) _press.Down(e.Location); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _press.Up(); base.OnMouseUp(e); }
        protected override void OnClick(EventArgs e) { _press.Clicked(); base.OnClick(e); }
        protected override void OnEnabledChanged(EventArgs e) { _over = false; _press.Leave(); Invalidate(); base.OnEnabledChanged(e); }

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
            if (!Enabled && back != behind) back = Theme.Blend(Theme.Fg, behind, 0.12);   // filled: on the usual colour the faded text could not be read
            Color fill = Enabled && _over ? Theme.Blend(ForeColor, back, 0.08) : back;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            bool cue = Focused && ShowFocusCues;
            // the keyboard's focus ring, drawn inside the edge: a pen is centred on its line, and half of it outside the
            // button was cut off flat
            float ringW = UI.RingLine;
            if (IconOnly)
            {
                // an icon button: no edge, a round state layer under the mouse
                float d = Math.Min(Width, Height);
                var circle = new RectangleF((Width - d) / 2f, (Height - d) / 2f, d, d);
                using (GraphicsPath path = HeroPanel.Rounded(circle, _press.Corner(d / 2f, Theme.Px(8))))
                {
                    if (fill != back) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                    _press.Paint(g, path, circle, ForeColor);
                }
                if (cue) using (var pen = new Pen(Theme.Accent, ringW)) g.DrawEllipse(pen, RectangleF.Inflate(circle, -ringW / 2f, -ringW / 2f));
            }
            else
            {
                float edge = FlatAppearance.BorderSize > 0 ? 0.5f : 0;   // an outline's pen is centred on its line
                var box = new RectangleF(edge, edge, Width - 2 * edge, Height - 2 * edge);
                float round = _press.Corner(box.Height / 2f, Theme.Px(8));
                using (GraphicsPath path = HeroPanel.Rounded(box, round))
                {
                    using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                    _press.Paint(g, path, box, ForeColor);
                    if (cue && FlatAppearance.BorderSize == 0) UI.FocusRing(g, box, round, ForeColor);   // on the edge it was the filled button's own colour
                    else if (cue)
                    {
                        float inset = (ringW - 1) / 2f;   // the box is half a pixel in already
                        RectangleF rb = RectangleF.Inflate(box, -inset, -inset);
                        using (GraphicsPath ring = HeroPanel.Rounded(rb, Math.Min(round, rb.Height / 2f)))
                        using (var pen = new Pen(Theme.Accent, ringW)) g.DrawPath(pen, ring);
                    }
                    else if (FlatAppearance.BorderSize > 0)
                        using (var pen = new Pen(Enabled ? FlatAppearance.BorderColor : Theme.Blend(Theme.Fg, back, 0.12))) g.DrawPath(pen, path);
                }
            }
            g.SmoothingMode = SmoothingMode.Default;
            g.PixelOffsetMode = PixelOffsetMode.Default;
            Color ink = Enabled ? ForeColor : _busy ? Theme.Muted : Theme.Blend(Theme.Fg, fill, 0.38);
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
        readonly Motion _turn;   // the chevron turns: 0 right (folded), 1 down

        public FoldSwitch()
        {
            _turn = new Motion(this, Spring.DefaultSpatial, 1);   // with the chart it folds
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
            _turn.To(open);
            Text = open ? "" : caption;
            Fit();
            Invalidate();
        }

        void Fit()
        {
            int w = Theme.Px(14);
            if (Text.Length > 0) w += Theme.Px(6) + UI.Measure(Text, Font, Flags).Width;
            Size = new Size(w, Theme.Px(18));
        }

        protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _over = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Color c = _over ? Theme.Fg : Theme.Muted;
            if (_turn.Moving)
            {
                GraphicsState before = g.Save();
                g.TranslateTransform(Theme.Px(6), Height / 2f);
                g.RotateTransform(90 * _turn.F);
                UI.DrawChevron(g, 0, 0, Theme.Px(4), Arrow.Right, c);
                g.Restore(before);
            }
            else UI.DrawChevron(g, Theme.Px(6), Height / 2f, Theme.Px(4), _open ? Arrow.Down : Arrow.Right, c);
            if (Text.Length > 0) TextRenderer.DrawText(g, Text, Font, new Rectangle(Theme.Px(20), 0, Width - Theme.Px(20), Height), c, Flags);
        }
    }

    /// <summary>A one-line text box with rounded corners: Windows paints it square, this rounds the frame afterwards.</summary>
    public sealed class RoundTextBox : TextBox
    {
        const int WM_PAINT = 0x000F, WM_NCPAINT = 0x0085, WM_PRINT = 0x0317, WM_SETFOCUS = 0x0007, WM_KILLFOCUS = 0x0008, WM_NCCALCSIZE = 0x0083, WM_NCHITTEST = 0x0084;
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, int flags);
        [DllImport("user32.dll")] static extern bool HideCaret(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowCaret(IntPtr hwnd);

        string _hint;
        bool _wasEmpty = true;

        /// <summary>What goes in here ("2h or 45m"), in quiet letters while the box is empty, the cursor in it or not; screen
        /// readers say it too. Never part of Text.</summary>
        public string Hint
        {
            get { return _hint; }
            set
            {
                if (AccessibleName == null || AccessibleName == _hint) AccessibleName = value;
                else AccessibleDescription = value;
                _hint = value;
                Invalidate();
            }
        }

        // Windows draws the first letter by itself, without a repaint: over the hint
        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if (_wasEmpty == (TextLength == 0)) return;
            _wasEmpty = !_wasEmpty;
            if (!string.IsNullOrEmpty(_hint)) Invalidate();
        }

        // Windows puts the text of a one-line box at the top left of its client area, and has no way to centre it: so the
        // room around the text is made a border (the non-client area), which is painted here with the box
        int PadY { get { return Math.Max(0, (Height - LineHeight) / 2); } }
        int LineHeight { get { return Math.Max(Font.Height, TextRenderer.MeasureText("Ag", Font, Size.Empty, TextFormatFlags.NoPadding).Height); } }

        void Reframe() { if (IsHandleCreated) SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x37); }   // no size, move, z-order or activate: only WM_NCCALCSIZE again
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Reframe(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Reframe(); }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            try
            {
                if (m.Msg == WM_NCCALCSIZE && m.LParam != IntPtr.Zero)   // the rectangle comes first in either form of the message
                {
                    var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                    int line = LineHeight, padY = Math.Max(0, (r.Bottom - r.Top - line) / 2);
                    r.Left += Theme.FieldPad; r.Right = Math.Max(r.Left, r.Right - Theme.FieldPad);
                    r.Top += padY; r.Bottom = Math.Min(r.Bottom, r.Top + line);
                    Marshal.StructureToPtr(r, m.LParam, false);
                    return;
                }
                if (m.Msg == WM_NCHITTEST) m.Result = new IntPtr(1);   // a click beside the text is a click in the box
                if (m.Msg == WM_PAINT || m.Msg == WM_NCPAINT || m.Msg == WM_SETFOCUS || m.Msg == WM_KILLFOCUS) Theme.PaintWindow(this, Frame);
                else if (m.Msg == WM_PRINT && m.WParam != IntPtr.Zero)   // DrawToBitmap: the pictures
                    using (Graphics g = Graphics.FromHdc(m.WParam)) Frame(g);
            }
            catch (Exception) { }   // painting must never take the window down
        }

        void Frame(Graphics g)
        {
            var r = new Rectangle(0, 0, Width, Height);
            Region clip = g.Clip;
            var room = new Rectangle(Theme.FieldPad, PadY, Math.Max(0, Width - 2 * Theme.FieldPad), LineHeight);
            g.ExcludeClip(room);   // Windows draws the text
            using (var br = new SolidBrush(BackColor)) g.FillRectangle(br, r);
            Theme.RoundFrame(g, r, Theme.BackOf(this), Theme.Radius, Theme.Accent, Focused ? UI.RingLine : 0);
            g.Clip = clip;
            if (string.IsNullOrEmpty(_hint) || TextLength > 0) return;
            bool caret = Focused && HideCaret(Handle);
            // with its ground: painted again over itself, its edges would get heavier each time
            TextRenderer.DrawText(g, _hint, Font, room, Theme.Muted, BackColor, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine
                                  | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            if (caret) ShowCaret(Handle);
        }
    }

    /// <summary>Factory for consistently themed standard controls.</summary>
    public static class UI
    {
        /// <summary>A menu of the pause choices (Tracker.PauseChoices); <paramref name="after"/> runs once one is picked.</summary>
        public static ContextMenuStrip PauseMenu(Tracker tracker, Action after)
        {
            ContextMenuStrip menu = MakeMenu();
            AddPauseChoices(menu.Items, tracker, after);
            return menu;
        }

        /// <summary>An empty menu; every menu of the app is one of these, filled with <see cref="MenuItem"/>, <see cref="MenuHead"/> and
        /// <see cref="MenuLine"/>.</summary>
        public static ContextMenuStrip MakeMenu() { return new ThemedMenu(); }

        /// <summary>One item: every menu has the same tall rows (Google's are 48 dp, here a little less for a desktop window).
        /// <paramref name="ticks"/>: it can be Checked, so its menu has room for the tick.</summary>
        public static ToolStripMenuItem MenuItem(string text, Action click, bool ticks = false)
        {
            var mi = new ThemedMenu.Entry(text, ticks);
            if (click != null) mi.Click += delegate { click(); };
            return mi;
        }

        /// <summary>A name that isn't ours (an app, a category) as a menu's text takes it: a single & would vanish.</summary>
        public static string MenuName(string name) { return (name ?? "").Replace("&", "&&"); }

        /// <summary>A line of text in a menu that can't be picked; as a heading in the medium weight.</summary>
        public static ToolStripMenuItem MenuHead(string text, bool heading = true)
        {
            ToolStripMenuItem mi = MenuItem(text, null);
            mi.Enabled = false;
            if (heading) mi.Font = Theme.BaseBold;
            return mi;
        }

        public static ToolStripSeparator MenuLine() { return new ToolStripSeparator { Margin = new Padding(0, Theme.Px(3), 0, Theme.Px(3)) }; }

        /// <summary>The items of this item's own menu, which looks like the rest.</summary>
        public static ToolStripItemCollection Submenu(ToolStripMenuItem item)
        {
            var menu = new ThemedMenu();
            item.DropDown = menu;
            item.Disposed += delegate { menu.Dispose(); };   // Windows only does that for one it made itself
            return menu.Items;
        }

        /// <summary>The size of a text where there is no Graphics to paint on: TextRenderer.MeasureText without one ignores NoPadding
        /// and says a fixed bit too much (some 14 px).</summary>
        public static Size Measure(string text, Font font, TextFormatFlags flags)
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return TextRenderer.MeasureText(g, text, font, Size.Empty, flags);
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
                items.Add(MenuItem(c.Key, () => { tracker.PauseFor(minutes, DateTime.Now); after(); }));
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
                Padding = new Padding(Theme.Px(12), 0, Theme.Px(12), 0),
                MinimumSize = new Size(0, Theme.FieldHeight),   // as tall as the text box or drop-down beside it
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
            b.MinimumSize = Size.Empty;
            b.Padding = new Padding(0);
            b.Margin = new Padding(0);
            b.ForeColor = Theme.Muted;   // Material's standard icon button: the icon in the quiet text colour
            b.AccessibleName = forward ? "Next" : "Previous";
            b.Size = new Size(Theme.Px(34), Theme.Px(32));
            return b;
        }

        /// <summary>A round icon button with a Material icon (Icons), no edge (Material's standard icon button).</summary>
        public static Button MakeIconButton(string icon, string tip, EventHandler onClick)
        {
            Button b = MakeButton("", onClick, false);
            ((RoundButton)b).Icon = icon;
            b.AutoSize = false;
            b.MinimumSize = Size.Empty;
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

        /// <summary>A box whose corners each have their own radius (in pixels: top left, top right, bottom right, bottom left).</summary>
        public static GraphicsPath Corners(RectangleF r, float tl, float tr, float br, float bl)
        {
            var p = new GraphicsPath();
            float most = Math.Max(0.5f, Math.Min(r.Width, r.Height) / 2f);
            Func<float, float> d = v => 2 * Math.Max(0.5f, Math.Min(v, most));
            p.AddArc(r.X, r.Y, d(tl), d(tl), 180, 90);
            p.AddArc(r.Right - d(tr), r.Y, d(tr), d(tr), 270, 90);
            p.AddArc(r.Right - d(br), r.Bottom - d(br), d(br), d(br), 0, 90);
            p.AddArc(r.X, r.Bottom - d(bl), d(bl), d(bl), 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>One block of Google's segmented list: a list is a stack of tinted blocks 2 px apart, square-ish where they
        /// meet and round at the ends of the list; a <paramref name="picked"/> one is round all over.</summary>
        public static void FillBlock(Graphics g, RectangleF r, bool first, bool last, bool picked, Color c)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            float top = (first || picked ? 16 : 4) * Theme.S, bottom = (last || picked ? 16 : 4) * Theme.S;
            SmoothingMode sm = g.SmoothingMode; PixelOffsetMode po = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            using (GraphicsPath p = Corners(r, top, top, bottom, bottom))
            using (var br = new SolidBrush(c)) g.FillPath(br, p);
            g.SmoothingMode = sm; g.PixelOffsetMode = po;
        }

        /// <summary>One cell of a ListView's row, painted as its part of the row's block (<see cref="FillBlock"/>).</summary>
        public static void FillCell(Graphics g, Rectangle cell, ListViewItem item, Color c)
        {
            using (var br = new SolidBrush(Theme.Bg)) g.FillRectangle(br, cell);
            RectangleF row = item.Bounds;
            int gap = Theme.Px(1);
            Region clip = g.Clip;
            g.SetClip(cell, CombineMode.Intersect);
            FillBlock(g, new RectangleF(row.X, row.Y + gap, row.Width, row.Height - 2 * gap), item.Index == 0, item.Index == item.ListView.Items.Count - 1, item.Selected, c);
            g.Clip = clip;
        }

        /// <summary>The room a list keeps free on the right for its scrollbar: Windows' own, which decides on a sideways bar by
        /// that width, though the slim one is thinner. None while every row fits, so the blocks reach the edge.</summary>
        public static int ScrollRoom(ListView lv, int headerHeight)
        {
            // the row's height from the image list that sets it, not from Windows: while the list is being made or filled it has no rows to ask about
            int rows = lv.Items.Count * (lv.SmallImageList.ImageSize.Height + 1);
            return headerHeight + rows > lv.Height ? SystemInformation.VerticalScrollBarWidth : 0;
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

        /// <summary>How thick a focus ring is, and a switch's outline: whole pixels, or its straight sides are blurred.</summary>
        public static int RingLine { get { return Math.Max(2, Theme.Px(2)); } }

        /// <summary>The keyboard's focus ring of a filled button or a chosen pill: in its text's colour, a little inside its edge.</summary>
        public static void FocusRing(Graphics g, RectangleF r, float radius, Color ink)
        {
            float inset = 1.5f * RingLine;
            using (GraphicsPath p = HeroPanel.Rounded(RectangleF.Inflate(r, -inset, -inset), Math.Max(1, radius - inset)))
            using (var pen = new Pen(ink, RingLine)) g.DrawPath(pen, p);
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
        }

        /// <summary>A tonal button (Material's secondary container): quieter than a filled one, louder than an outlined one.</summary>
        public static void Tonal(Button b)
        {
            b.BackColor = Theme.AccentSoft;
            b.ForeColor = Theme.AccentSoftText;
            b.FlatAppearance.BorderSize = 0;
        }

        /// <summary>Whether a Click came from the left button, the keyboard or a screen reader: Windows Forms raises it for every button.</summary>
        public static bool LeftClick(EventArgs e) { var m = e as MouseEventArgs; return m == null || m.Button == MouseButtons.Left; }

        public static Label MakeLabel(string text, Font font, Color color)
        {
            return new Label
            {
                Text = text, Font = font, ForeColor = color, BackColor = Color.Transparent,
                AutoSize = true, Margin = new Padding(0), UseMnemonic = false
            };
        }

        /// <summary>A label that may get too little room: it ends in "…" then, and says the rest on hover.</summary>
        public static Label MakeClipLabel(string text, Font font, Color color)
        {
            return new ClipLabel { Text = text, Font = font, ForeColor = color, BackColor = Color.Transparent, AutoSize = true, Margin = new Padding(0) };
        }

        /// <summary>A one-line text box; <paramref name="hint"/>: what goes in, shown while it is empty.</summary>
        public static TextBox MakeTextBox(int widthPx, string hint = null)
        {
            return new RoundTextBox
            {
                Hint = hint,
                BorderStyle = BorderStyle.None,
                AutoSize = false,
                BackColor = Theme.Input,
                ForeColor = Theme.Fg,
                Font = Theme.Base,
                MinimumSize = new Size(0, Theme.FieldHeight),
                Size = new Size(widthPx, Theme.FieldHeight)
            };
        }

        /// <summary>The label left of a text box or drop-down, its text on one line with theirs (a label is taller than its
        /// text, and draws it at the top).</summary>
        public static Label FieldLabel(string text, int topMargin)
        {
            Label l = MakeLabel(text, Theme.Base, Theme.Fg);
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(0, topMargin, 0, 0);
            return l;
        }

        /// <summary>Keeps the controls of a one-line row (text boxes, drop-downs, buttons, labels) centred on each other:
        /// they have different heights, and a flow panel lines them up by their tops.</summary>
        public static FlowLayoutPanel CentreRow(FlowLayoutPanel row)
        {
            row.ControlAdded += (o, e) => { var l = e.Control as Label; if (l != null) l.TextAlign = ContentAlignment.MiddleLeft; };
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
    /// arrow itself. Use it for every combo box (UI3.Combo makes one). As tall as the buttons, filled like the text boxes;
    /// a <see cref="Tonal"/> one is a pill in the secondary container colour, for a choice that acts at once.
    /// </summary>
    public sealed class ThemedCombo : ComboBox
    {
        const int WM_PAINT = 0x000F, WM_PRINT = 0x0317, WM_PRINTCLIENT = 0x0318;
        bool _tonal, _over;
        readonly Press _press;   // the filled pill is a button too

        /// <summary>A pill in the secondary container colour (Settings, a page's filter) instead of a form's box.</summary>
        public bool Tonal
        {
            get { return _tonal; }
            set { _tonal = value; BackColor = value ? Theme.AccentSoft : Theme.Input; ForeColor = value ? Theme.AccentSoftText : Theme.Fg; }
        }

        Color FillNow
        {
            get
            {
                if (!Enabled) return Theme.Blend(BackColor, Theme.BackOf(this), 0.45);
                return _over && DropDownStyle == ComboBoxStyle.DropDownList ? Theme.Blend(ForeColor, BackColor, 0.08) : BackColor;
            }
        }
        Color InkNow { get { return Enabled ? ForeColor : Theme.Blend(ForeColor, FillNow, 0.45); } }
        /// <summary>The open list, in the menus' colours.</summary>
        static Color ListBack { get { return Theme.Dark ? Theme.Surface1 : Color.White; } }

        protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _over = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        // the open list has the mouse from here on, so nothing tells when it is let go
        protected override void OnMouseDown(MouseEventArgs e) { if (_tonal && e.Button == MouseButtons.Left) _press.Tap(e.Location); base.OnMouseDown(e); }

        /// <summary>One step of the wave, painted at once and in one go: an ordinary repaint lets Windows draw the box first, which
        /// would flicker.</summary>
        void PaintWave()
        {
            if (!IsHandleCreated || !_tonal || DropDownStyle != ComboBoxStyle.DropDownList || Width < 4 || Height < 4) return;
            using (Graphics g = Graphics.FromHwnd(Handle))
            using (BufferedGraphics b = BufferedGraphicsManager.Current.Allocate(g, ClientRectangle)) { PaintChrome(b.Graphics); b.Render(g); }
        }

        public ThemedCombo()
        {
            _press = new Press(this, null, PaintWave);
            FlatStyle = FlatStyle.Flat;
            BackColor = Theme.Input;
            ForeColor = Theme.Fg;
            FormattingEnabled = true;   // without it WinForms works out the height from the text and not from ItemHeight until the box has a window
            Font = Theme.Base;
            DrawMode = DrawMode.OwnerDrawFixed;   // after the font: an owner-drawn box makes its window to be told its item height
            Height = PreferredHeight;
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
            // owner-drawn items don't follow the font by themselves; the closed box is 6 px taller than an item
            ItemHeight = Math.Max(Font.Height + 1, Theme.FieldHeight - 6);
        }

        protected override void OnDropDownStyleChanged(EventArgs e)
        {
            base.OnDropDownStyleChanged(e);
            Cursor = DropDownStyle == ComboBoxStyle.DropDownList ? Cursors.Hand : Cursors.Default;   // as over a button; one you type in keeps Windows'
        }

        bool _open;
        int _chosen = -1;   // what was chosen when the list opened: while it is open Windows says the row under the mouse is

        protected override void OnDropDown(EventArgs e)
        {
            base.OnDropDown(e);
            _open = true;
            _chosen = SelectedIndex >= 0 || Text.Length == 0 ? SelectedIndex : FindStringExact(Text);
            // the list as wide as its longest row needs, with the tick
            int w = 0;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                foreach (object it in Items) w = Math.Max(w, TextRenderer.MeasureText(g, GetItemText(it), Font, Size.Empty, RowText).Width);
            w += Theme.FieldPad + TickRoom + (Items.Count > MaxDropDownItems ? SystemInformation.VerticalScrollBarWidth : 0) + Theme.Px(4);
            DropDownWidth = Math.Max(Width, Math.Min(w, Theme.Px(420)));
        }

        protected override void OnDropDownClosed(EventArgs e) { _open = false; base.OnDropDownClosed(e); }

        const TextFormatFlags RowText = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        static int TickRoom { get { return Theme.Px(36); } }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Bounds.Width <= 0 || e.Bounds.Height <= 0) return;
            if ((e.State & DrawItemState.ComboBoxEdit) != 0 || e.Index < 0 || e.Index >= Items.Count)   // the closed box, its text: PaintChrome
                using (var br = new SolidBrush((e.State & DrawItemState.ComboBoxEdit) != 0 ? FillNow : ListBack)) e.Graphics.FillRectangle(br, e.Bounds);
            else
                using (BufferedGraphics b = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) { PaintRow(b.Graphics, e.Bounds, e.Index, (e.State & DrawItemState.Selected) != 0); b.Render(); }
        }

        /// <summary>One row of the open list (public for tests and pictures: the list is a window of Windows' own). As in the menus: the row
        /// under the mouse or the keyboard a tone lighter, the chosen one in the softer accent with a tick.</summary>
        public void PaintRow(Graphics g, Rectangle b, int index, bool over)
        {
            bool chosen = index == (_open ? _chosen : SelectedIndex);
            Color back = chosen ? Theme.AccentSoft : ListBack;
            using (var br = new SolidBrush(ListBack)) g.FillRectangle(br, b);
            if (over) back = Theme.Over(back);
            int gap = Theme.Px(1), side = Theme.Px(4);
            if (over || chosen) UI.FillRound(g, b.X + side, b.Y + gap, b.Width - 2 * side, b.Height - 2 * gap, 8, back);
            Color ink = chosen ? Theme.AccentSoftText : Theme.Fg;
            if (chosen) Icons.DrawCentred(g, "check", b.Right - side - Theme.Px(16), b.Y + b.Height / 2f, Theme.Px(16), ink);
            var r = new Rectangle(b.Left + Theme.FieldPad, b.Top, b.Width - Theme.FieldPad - (chosen ? TickRoom : Theme.Px(8)), b.Height);
            TextRenderer.DrawText(g, GetItemText(Items[index]), Font, r, ink, RowText | TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsTranslateTransform);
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
            if (m.Msg == WM_PAINT && _fitting) FitText();   // not after the first picture of the box: the text would jump
            base.WndProc(ref m);
            try
            {
                if (m.Msg == WM_PAINT && IsHandleCreated)
                    using (Graphics g = Graphics.FromHwnd(Handle))
                    {
                        if (DropDownStyle != ComboBoxStyle.DropDownList || Width < 4 || Height < 4) PaintChrome(g);
                        else using (BufferedGraphics b = BufferedGraphicsManager.Current.Allocate(g, ClientRectangle)) { PaintChrome(b.Graphics); b.Render(g); }
                    }
                else if ((m.Msg == WM_PRINT || m.Msg == WM_PRINTCLIENT) && m.WParam != IntPtr.Zero)   // DrawToBitmap: the pictures
                    using (Graphics g = Graphics.FromHdc(m.WParam)) PaintChrome(g);
            }
            catch (Exception) { }   // painting must never take the window down
        }

        /// <summary>The box, its text and the arrow over what the flat style drew. An editable one keeps Windows' text field:
        /// only what lies around it is painted.</summary>
        void PaintChrome(Graphics g)
        {
            Rectangle r = ClientRectangle;
            if (r.Width < 4 || r.Height < 4) return;
            Color fill = FillNow, ink = InkNow;
            float half = 4f * Theme.S;
            using (var br = new SolidBrush(fill))
            {
                if (DropDownStyle == ComboBoxStyle.DropDownList)
                {
                    g.FillRectangle(br, r);
                    using (var box = new GraphicsPath()) { box.AddRectangle(r); _press.Paint(g, box, r, ForeColor); }
                    var tr = new Rectangle(r.X + Theme.FieldPad, r.Y, Math.Max(0, r.Width - 2 * Theme.FieldPad - (int)(2 * half)), r.Height);
                    if (SelectedIndex >= 0)
                        TextRenderer.DrawText(g, GetItemText(SelectedItem), Font, tr, ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                                              TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
                else
                {
                    int bw = SystemInformation.HorizontalScrollBarArrowWidth + 2;
                    half = Math.Min(half, bw / 2f - 2f * Theme.S);   // the button is as wide as Windows makes it: at 200% the arrow gives way
                    Region clip = g.Clip;
                    g.ExcludeClip(Theme.EditBounds(this));
                    g.FillRectangle(br, r);
                    g.Clip = clip;
                    UI.DrawChevron(g, r.Right - bw / 2f - 1, r.Top + r.Height / 2f, half, Arrow.Down, Theme.Blend(ink, fill, 0.75));
                }
            }
            if (DropDownStyle == ComboBoxStyle.DropDownList)
                UI.DrawChevron(g, r.Right - Theme.FieldPad - half, r.Top + r.Height / 2f, half, Arrow.Down, Theme.Blend(ink, fill, 0.75));
            bool ring = Focused && ShowFocusCues || DroppedDown || Focused && DropDownStyle == ComboBoxStyle.DropDown;
            Theme.RoundFrame(g, r, Theme.BackOf(this), _tonal ? r.Height / 2f : Theme.Radius, Theme.Accent, ring ? UI.RingLine : 0);
        }
    }

    /// <summary>Whether the mouse is over a block that is clicked as a whole: on it or on one of the controls in it. Going from one
    /// to the other stays on it, in whichever order Windows tells of the leaving and the coming.</summary>
    sealed class BlockHover
    {
        readonly Action<bool> _changed;
        object _at;

        public BlockHover(Action<bool> changed) { _changed = changed; }

        public void Watch(Control c) { c.MouseEnter += delegate { Enter(c); }; c.MouseLeave += delegate { Leave(c); }; }
        public void Enter(object at) { bool was = _at != null; _at = at; if (!was) _changed(true); }
        public void Leave(object at) { if (_at != at) return; _at = null; _changed(false); }
    }

    /// <summary>A setting as one block of a segmented list (<see cref="UI.FillBlock"/>): a title with a line under it on the
    /// left, its control on the right. It lays them out itself: the line wraps where the control begins, whatever the width.
    /// One that only tells something has no control, and may have an icon in front.</summary>
    public sealed class BlockRow : Panel
    {
        bool _first, _last;
        readonly Label _title, _text;
        readonly Control _widget;
        readonly string _icon;

        public BlockRow(string title, string text, Control widget, bool first, bool last, string icon = null)
        {
            _first = first; _last = last; _widget = widget; _icon = icon;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Theme.Surface1;   // what its controls take for the colour behind them
            Dock = DockStyle.Fill;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(Theme.Px(icon == null ? 16 : 54), Theme.Px(9), Theme.Px(16), Theme.Px(9));
            Margin = new Padding(0, 0, 0, last ? 0 : Theme.Px(2));
            _title = UI.MakeLabel(title, Theme.Base, Theme.Fg);
            _text = UI.MakeLabel(text, Theme.Small, Theme.Muted);
            _text.AutoSize = false;
            if (widget is Toggle || widget is FlowLayoutPanel) widget.BackColor = BackColor;
            if (widget is TextBox) widget.BackColor = Theme.Surface3;   // the usual tone hardly shows on a block
            Controls.Add(_title); Controls.Add(_text);
            if (widget == null) return;
            if (widget is Toggle) widget.AccessibleName = title;
            Controls.Add(widget);
        }

        Size WidgetSize { get { return _widget == null ? Size.Empty : _widget.AutoSize ? _widget.PreferredSize : _widget.Size; } }

        /// <summary>The control on its right, or null.</summary>
        public Control Widget { get { return _widget; } }

        /// <summary>Where it is in its group, when that is only known later: the ends are round.</summary>
        public void InGroup(bool first, bool last) { _first = first; _last = last; Invalidate(); }

        /// <summary>Less air above and below, when the blocks would not fit their page otherwise.</summary>
        public void Tight(bool on) { Padding = new Padding(Padding.Left, Theme.Px(on ? 5 : 9), Padding.Right, Theme.Px(on ? 5 : 9)); }

        /// <summary>Another line under the title; whoever placed the block gives it its new height.</summary>
        public void SetText(string text, Color color) { _text.Text = text; _text.ForeColor = color; PerformLayout(); }

        /// <summary>Its title and the line under it.</summary>
        public string Title { get { return _title.Text; } }
        public string Says { get { return _text.Text; } }

        /// <summary>A click anywhere on the block turns its switch, as in Google's own settings. Not while the switch is off limits.</summary>
        public void FlipAnywhere() { Opens(((Toggle)_widget).Flip); }

        Action _click;
        bool _over;

        /// <summary>A click anywhere on the block (but on its control, which has its own) does this: the hand, and a tone lighter under
        /// the mouse.</summary>
        public void Opens(Action click)
        {
            bool first = _click == null;
            _click = click;
            if (!first) return;
            var hover = new BlockHover(on => { _over = on; Tone(); });
            foreach (Control c in new Control[] { this, _title, _text }) { hover.Watch(c); c.Click += (o, e) => { if (Able && UI.LeftClick(e)) _click(); }; }
            if (_widget != null) { hover.Watch(_widget); _widget.EnabledChanged += delegate { Tone(); }; }
            Tone();
        }

        /// <summary>A block whose control is turned off can't be clicked either. (The mouse over that control is the block's then.)</summary>
        bool Able { get { return _widget == null || _widget.Enabled; } }

        void Tone()
        {
            Cursor = Able ? Cursors.Hand : Cursors.Default;   // its labels take it over
            BackColor = _over && Able ? Theme.Over(Theme.Surface1) : Theme.Surface1;
            if (_widget is Toggle || _widget is FlowLayoutPanel) _widget.BackColor = BackColor;
            Invalidate(true);   // the labels are see-through
        }

        /// <summary>The line's size when it wraps in a block this wide.</summary>
        Size TextSize(int width)
        {
            int room = width - Padding.Horizontal - (_widget == null ? 0 : WidgetSize.Width + Theme.Px(16));
            return _text.GetPreferredSize(new Size(Math.Max(Theme.Px(80), room), 0));
        }

        public override Size GetPreferredSize(Size proposed)
        {
            int w = proposed.Width > Theme.Px(200) ? proposed.Width : Math.Max(Width, Theme.Px(400));
            return new Size(w, Math.Max(WidgetSize.Height, _title.PreferredHeight + Theme.Px(1) + TextSize(w).Height) + Padding.Vertical);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);   // sizes the controls that size themselves
            if (_text == null || _text.Parent == null) return;   // still in the constructor
            Size text = TextSize(ClientSize.Width);
            int gap = Theme.Px(1), y = (ClientSize.Height - _title.PreferredHeight - gap - text.Height) / 2;
            _title.Location = new Point(Padding.Left, y);
            _text.Bounds = new Rectangle(Padding.Left, y + _title.PreferredHeight + gap, text.Width, text.Height);
            if (_widget == null) return;
            Size w = WidgetSize;
            _widget.Location = new Point(ClientSize.Width - Padding.Right - w.Width, (ClientSize.Height - w.Height) / 2);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.BackOf(this));
            UI.FillBlock(e.Graphics, new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), _first, _last, false, BackColor);
            if (_icon != null) Icons.DrawCentred(e.Graphics, _icon, Theme.Px(16 + 11), ClientSize.Height / 2f, Theme.Px(22), _icon == "warning" ? Theme.Warn : Theme.Muted);
        }
    }

    /// <summary>A grid whose rows of facts (<see cref="Blocks"/>) each lie on a block, like the rows of a segmented list.</summary>
    public sealed class BlockGrid : TableLayoutPanel
    {
        /// <summary>The rows that have one: next to each other they make one group.</summary>
        public readonly HashSet<int> Blocks = new HashSet<int>();

        public BlockGrid() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true); }

        sealed class Way { public Action Click; public BlockHover Hover; }
        readonly Dictionary<int, Way> _ways = new Dictionary<int, Way>();
        int _over = -1;

        /// <summary>The row under the mouse that a click opens, or -1.</summary>
        public int HotRow { get { return _over; } }

        /// <summary>A click anywhere on this row's block does this: the hand, and a tone lighter under the mouse. Call it once the row
        /// has its controls (after DialogUi.Fact: row - 1), and instead of DialogUi.Link, or one click opens twice. A grid that is
        /// emptied to be filled again forgets it.</summary>
        public void Opens(int row, Action click)
        {
            var w = new Way { Click = click };
            w.Hover = new BlockHover(on => { if (on) _over = row; else if (_over == row) _over = -1; Invalidate(RowBounds(row), true); });   // the next row may have said so already
            _ways[row] = w;
            foreach (Control c in Controls)
            {
                if (GetRow(c) != row) continue;
                c.Cursor = Cursors.Hand;
                w.Hover.Watch(c);
                c.Click += (o, e) => { if (UI.LeftClick(e)) click(); };
            }
        }

        protected override void OnControlRemoved(ControlEventArgs e)
        {
            base.OnControlRemoved(e);
            if (Controls.Count == 0 && _ways.Count > 0) { _ways.Clear(); _over = -1; Cursor = Cursors.Default; }
        }

        Rectangle RowBounds(int row)
        {
            int y = DisplayRectangle.Y;
            int[] h = GetRowHeights();
            for (int i = 0; i < row && i < h.Length; i++) y += h[i];
            return new Rectangle(0, y, Width, row < h.Length ? h[row] : 0);
        }

        /// <summary>The mouse on the grid itself, beside a row's controls: null once it is somewhere else.</summary>
        void At(Point? p)
        {
            Way on = null;
            foreach (KeyValuePair<int, Way> w in _ways)
                if (p != null && RowBounds(w.Key).Contains(p.Value)) on = w.Value;
                else w.Value.Hover.Leave(this);
            if (on != null) on.Hover.Enter(this);
            if (_ways.Count > 0) Cursor = on != null ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); At(e.Location); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); At(null); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            Way w;
            if (e.Button != MouseButtons.Left) return;
            foreach (int row in new List<int>(_ways.Keys)) if (RowBounds(row).Contains(e.Location) && _ways.TryGetValue(row, out w)) { w.Click(); return; }
        }

        protected override void OnCellPaint(TableLayoutCellPaintEventArgs e)
        {
            base.OnCellPaint(e);
            if (!Blocks.Contains(e.Row)) return;
            Rectangle all = DisplayRectangle;
            int gap = Theme.Px(1);
            Region clip = e.Graphics.Clip;
            e.Graphics.SetClip(e.CellBounds, CombineMode.Intersect);
            UI.FillBlock(e.Graphics, new RectangleF(all.X, e.CellBounds.Y + gap, all.Width, e.CellBounds.Height - 2 * gap), !Blocks.Contains(e.Row - 1), !Blocks.Contains(e.Row + 1), false, e.Row == _over ? Theme.Over(Theme.Surface1) : Theme.Surface1);
            e.Graphics.Clip = clip;
        }
    }

    /// <summary>Paints the part of a details list below its last row: Windows draws column lines down it, which look like
    /// stray marks under a short or empty list. An empty list can say why it's empty there.</summary>
    public static class ListTail
    {
        public const int WM_PAINT = 0x000F, WM_PRINT = 0x0317, WM_PRINTCLIENT = 0x0318;

        /// <summary>Call from the list's WndProc, after base.WndProc.</summary>
        public static void After(ListView lv, ref Message m, int headerHeight, string emptyText, string emptyIcon = null)
        {
            try
            {
                if (m.Msg == WM_PAINT && lv.IsHandleCreated)
                    using (Graphics g = Graphics.FromHwnd(lv.Handle)) Paint(lv, g, headerHeight, emptyText, emptyIcon);
                else if ((m.Msg == WM_PRINT || m.Msg == WM_PRINTCLIENT) && m.WParam != IntPtr.Zero)   // DrawToBitmap: the pictures
                    using (Graphics g = Graphics.FromHdc(m.WParam)) Paint(lv, g, headerHeight, emptyText, emptyIcon);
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

        static void Paint(ListView lv, Graphics g, int headerHeight, string emptyText, string emptyIcon)
        {
            Rectangle r = Area(lv, headerHeight);
            if (r.IsEmpty) return;
            using (var br = new SolidBrush(lv.BackColor)) g.FillRectangle(br, r);
            if (lv.Items.Count > 0 || string.IsNullOrEmpty(emptyText)) return;
            const TextFormatFlags flags = TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            var line = new Rectangle(r.Left + Theme.Px(12), r.Top, r.Width - Theme.Px(24), r.Height);   // where the rows' text would start
            if (emptyIcon == null || lv.ClientSize.Height < Theme.Px(200))
            {
                TextRenderer.DrawText(g, emptyText, Theme.Base, line, Theme.Muted, lv.BackColor, flags | TextFormatFlags.Left);
                return;
            }
            // an icon on a disc and the text under it, as one thing a third of the way down
            int disc = Theme.Px(56), gap = Theme.Px(12), w = Math.Min(line.Width, Theme.Px(360));
            int th = TextRenderer.MeasureText(g, emptyText, Theme.Base, new Size(w, int.MaxValue), flags).Height;
            int cx = lv.ClientSize.Width / 2, y = Math.Max(r.Top, (lv.ClientSize.Height - disc - gap - th) / 3);
            UI.FillRound(g, cx - disc / 2, y, disc, disc, 28, Theme.Surface1);
            Icons.DrawCentred(g, emptyIcon, cx - disc / 2 + disc / 2f, y + disc / 2f, Theme.Px(28), Theme.Muted);
            TextRenderer.DrawText(g, emptyText, Theme.Base, new Rectangle(cx - w / 2, y + disc + gap, w, th), Theme.Muted, lv.BackColor, flags | TextFormatFlags.HorizontalCenter);
        }
    }

    public sealed class SimpleList : ListView
    {
        string _emptyText;
        bool _bare;   // painted without its headings

        /// <summary>Shown in place of rows and column headings while the list is empty ("No limits yet.").</summary>
        public string EmptyText { get { return _emptyText; } set { if (_emptyText == value) return; _emptyText = value; ShowEmpty(); } }

        /// <summary>A Material icon (Icons) over the empty text, in the middle of the list: in one at least 200 px high.</summary>
        public string EmptyIcon;

        void ShowEmpty()
        {
            bool bare = Items.Count == 0 && !string.IsNullOrEmpty(_emptyText);
            if (bare || bare != _bare) Invalidate(true);   // the headings are a window of their own
            _bare = bare;
        }

        /// <summary>How high the list has to be to show this many rows under its headings without a scrollbar.</summary>
        public int HeightFor(int rows) { return HeaderHeight + Math.Max(1, rows) * RowHeight; }
        int RowHeight { get { return SmallImageList.ImageSize.Height + 1; } }   // Windows' own rule for a list with an image list

        bool _clickable;
        int _hot = -1;

        /// <summary>For a list whose rows open something: the hand, and the row under the mouse a tone lighter.</summary>
        public bool Clickable { get { return _clickable; } set { _clickable = value; Hot(-1); } }

        /// <summary>The row under the mouse, -1 for none or in a list that is not <see cref="Clickable"/>.</summary>
        public int HotRow { get { return _hot; } }

        void Hot(int row)
        {
            if (row == _hot) return;
            int was = _hot;
            _hot = row;
            Cursor = row >= 0 ? Cursors.Hand : Cursors.Default;
            if (!IsHandleCreated) return;
            foreach (int i in new[] { was, row }) if (i >= 0 && i < Items.Count) Invalidate(GetItemRect(i));   // only these two: a whole list would flicker
        }

        int RowAt(Point p) { ListViewItem it = GetItemAt(p.X, p.Y); return it == null ? -1 : it.Index; }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hot(-1); }

        /// <summary>The height of the column header row. Windows makes it a line of the system font (HeaderFiller) and 4 px at 100%:
        /// before the list has a window that is worked out: up to 2 px too much, or 3 px too little on a screen at 100%.</summary>
        public int HeaderHeight { get { int h = _filler != null ? _filler.Height : 0; return h > 0 ? h : (int)Math.Ceiling((Font.SizeInPoints * 96 / 72 * 1.33f + 4) * Theme.S / Theme.Zoom) + 1; } }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F || m.Msg == 0x0317 || m.Msg == 0x0318) ListTail.After(this, ref m, HeaderHeight, _emptyText, EmptyIcon);
            else if (m.Msg == 0x020A && _hot >= 0) Hot(RowAt(PointToClient(Cursor.Position)));   // the wheel moved another row under the mouse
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
                Columns.Add(cols[i], Theme.Px((i - 1 < widths.Length ? widths[i - 1] : 100) + (i == cols.Length - 1 ? 6 : 0)), i == cols.Length - 1 ? HorizontalAlignment.Right : HorizontalAlignment.Left);
            SmallImageList = new ImageList { ImageSize = new Size(1, Theme.Px(30)) };
            SizeChanged += delegate { BeginUpdate(); try { Fit(); } finally { EndUpdate(); } };   // or a sideways scrollbar stays: see AppList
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
            // Windows gets the rows here, one by one, and works out its scrollbar after each: a long list of sessions took a fifth of a second
            Theme.Redraw(this, false);
            try { base.OnHandleCreated(e); }
            finally { Theme.Redraw(this, true); }
            Theme.DarkControl(this);
            SlimScroll.Attach(this);
            _filler = HeaderFiller.Attach(this);
            HoverTip.NoWindowsTips(this);
            Fit();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HoverTip.Set(this, TipAt(e.Location));
            if (_clickable) Hot(RowAt(e.Location));
        }

        /// <summary>All of a text that is cut off in its cell, or null.</summary>
        public string TipAt(Point p)
        {
            ListViewItem it = GetItemAt(p.X, p.Y);
            if (it == null) return null;
            int c = 0, x = it.Bounds.Left;
            while (c < Columns.Count - 1 && p.X >= x + Columns[c].Width) x += Columns[c++].Width;
            if (c >= it.SubItems.Count) return null;
            string text = it.SubItems[c].Text;
            Rectangle room = TextRoom(new Rectangle(x, it.Bounds.Top, Columns[c].Width, it.Bounds.Height), c, it);
            return UI.Measure(text, Theme.Base, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width > room.Width ? text : null;
        }

        /// <summary>The part of a cell its text has: after the icon, before the pepper.</summary>
        Rectangle TextRoom(Rectangle cell, int column, ListViewItem it)
        {
            Rectangle r = TextArea(cell, column);
            if (column != 0) return r;
            int icon = IconFor != null ? Theme.Px(18) + Theme.Px(8) : 0;
            return new Rectangle(r.Left + icon, r.Top, r.Width - icon - (Pepper != null && Pepper(it) ? AppList.PepperRoom(true) : 0), r.Height);
        }

        void Fit()
        {
            if (Columns.Count < 2) return;
            int others = 0;
            for (int i = 1; i < Columns.Count; i++) others += Columns[i].Width;
            int w = Width - others - UI.ScrollRoom(this, HeaderHeight);
            if (w > 60 && Columns[0].Width != w) Columns[0].Width = w;
        }

        /// <summary>A cell's text area: a little more room at the two ends of the row's block.</summary>
        Rectangle TextArea(Rectangle b, int column)
        {
            int left = Theme.Px(column == 0 ? 12 : 8), right = Theme.Px(column == Columns.Count - 1 ? 14 : 8);
            return new Rectangle(b.Left + left, b.Top, Math.Max(0, b.Width - left - right), b.Height);
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            using (var br = new SolidBrush(Theme.Bg)) e.Graphics.FillRectangle(br, e.Bounds);
            if (Items.Count == 0 && !string.IsNullOrEmpty(_emptyText)) return;   // headings over a line of text would head nothing
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
                        | (e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.SmallBold, TextArea(e.Bounds, e.ColumnIndex), Theme.Muted, flags);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e) { }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            Rectangle b = e.Bounds;
            Color back = e.Item.Selected ? Theme.AccentSoft : Theme.Surface1;
            UI.FillCell(e.Graphics, b, e.Item, e.ItemIndex == _hot ? Theme.Over(back) : back);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                        | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding
                        | (Columns[e.ColumnIndex].TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
            Rectangle tr = TextArea(b, e.ColumnIndex);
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
            }
            bool pepper = e.ColumnIndex == 0 && Pepper != null && Pepper(e.Item);
            tr = TextRoom(b, e.ColumnIndex, e.Item);
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, Theme.Base, tr, e.Item.Selected ? Theme.AccentSoftText : Theme.Fg, flags);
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
            Fit();
            if (_hot >= Items.Count) Hot(-1);
            ShowEmpty();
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
            ItemHeight = Theme.Px(36);
        }

        public override int ItemHeight { get { return Theme.Px(36); } set { } }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count || e.Bounds.Width <= 0) return;
            using (BufferedGraphics buf = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) { PaintItem(buf.Graphics, e); buf.Render(); }
        }

        void PaintItem(Graphics g, DrawItemEventArgs e)
        {
            Rectangle b = e.Bounds;
            bool on = GetItemChecked(e.Index);
            bool focus = Focused && (e.State & DrawItemState.Selected) != 0;
            using (var back = new SolidBrush(Theme.Bg)) g.FillRectangle(back, b);
            int gap = Theme.Px(1);
            UI.FillBlock(g, new RectangleF(b.X, b.Y + gap, b.Width, b.Height - 2 * gap), e.Index == 0, e.Index == Items.Count - 1, false,
                         focus ? Theme.Blend(Theme.Fg, Theme.Surface1, 0.08) : Theme.Surface1);
            int d = Theme.Px(18);
            var box = new RectangleF(b.Left + Theme.Px(12), b.Top + (b.Height - d) / 2f, d, d);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (System.Drawing.Drawing2D.GraphicsPath p = HeroPanel.Rounded(box, Theme.Px(2)))
            {
                if (on) using (var fill = new SolidBrush(Theme.Accent)) g.FillPath(fill, p);
                else using (var pen = new Pen(Theme.Muted, Math.Max(1.5f, 1.6f * Theme.S))) g.DrawPath(pen, p);   // Material's: an outline, nothing in it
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
                TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

}
