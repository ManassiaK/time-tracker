using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>
    /// The main window's side rail (Material 3's navigation rail): the app's mark on top, then Home, Insights, Tools and
    /// Progress, and at the bottom Update (only while a newer version waits) and Settings. The item for what is showing
    /// has the pill behind its icon. The buttons are added in order by MainForm.Build; the rail stacks them.
    /// </summary>
    public sealed class NavRail : Panel
    {
        readonly List<RailButton> _top = new List<RailButton>(), _bottom = new List<RailButton>();

        public NavRail()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Dock = DockStyle.Left;
            Width = Theme.Px(88);
            BackColor = Theme.Window;
            Padding = new Padding(0, Theme.Px(12), 0, Theme.Px(16));
        }

        static int Mark { get { return Theme.Px(48); } }
        static int Gap { get { return Theme.Px(10); } }

        /// <summary>An item under the mark (<paramref name="bottom"/>: in the group at the bottom, from the top down).</summary>
        public RailButton Add(string icon, string text, EventHandler onClick, bool bottom = false)
        {
            var b = new RailButton(icon, text);
            if (onClick != null) b.Click += onClick;
            (bottom ? _bottom : _top).Add(b);
            Controls.Add(b);
            PerformLayout();
            return b;
        }

        /// <summary>Light the item for what is showing (null: none).</summary>
        public void SetActive(RailButton active)
        {
            foreach (RailButton b in _top) b.Active = b == active;
            foreach (RailButton b in _bottom) b.Active = b == active;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int y = Padding.Top + Mark + Theme.Px(20);
            foreach (RailButton b in _top)
            {
                if (!b.Visible) continue;
                b.Bounds = new Rectangle((Width - b.Width) / 2, y, b.Width, b.Height);
                y += b.Height + Gap;
            }
            int top = y;
            y = ClientSize.Height - Padding.Bottom;
            for (int i = _bottom.Count - 1; i >= 0; i--)
            {
                RailButton b = _bottom[i];
                if (!b.Visible) continue;
                y = Math.Max(top, y - b.Height);
                b.Bounds = new Rectangle((Width - b.Width) / 2, y, b.Width, b.Height);
                y -= Gap;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            // the app's mark: the clock on a rounded square in the secondary container colour
            int m = Mark, x = (Width - m) / 2, y = Padding.Top;
            UI.FillRound(g, x, y, m, m, 16, Theme.AccentSoft);
            Icons.DrawCentred(g, "schedule", x + m / 2f, y + m / 2f, m * 0.56f, Theme.AccentSoftText);
        }
    }

    /// <summary>One item of the side rail: an outlined icon over a short label. The active one has its icon filled in, on a
    /// pill (the secondary container colour); the mouse lays a faint one. A Button, so PerformClick and the keyboard work.</summary>
    public sealed class RailButton : Button
    {
        readonly string _icon;
        bool _active, _over, _tonal;
        readonly Motion _wide, _tint;   // the pill opens from its middle while its colour comes
        readonly Press _press;          // its wave stays in the pill, which keeps its shape

        public RailButton(string icon, string text)
        {
            _wide = new Motion(this, Spring.FastSpatial);
            _tint = new Motion(this, Spring.DefaultEffects);
            _press = new Press(this);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _icon = icon;
            Text = text;
            AccessibleName = text;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseMnemonic = false;
            Font = Theme.Small;
            Cursor = Cursors.Hand;
            Size = new Size(Theme.Px(80), Pill.Height + Theme.Px(4) + TextRenderer.MeasureText("Ag", Theme.Small).Height);
        }

        static Size Pill { get { return new Size(Theme.Px(56), Theme.Px(32)); } }

        public string Icon { get { return _icon; } }

        /// <summary>Lit: the item for what is showing.</summary>
        public bool Active { get { return _active; } set { if (_active != value) { _active = value; Light(); } } }

        /// <summary>Always on its pill, in the secondary container colour: an item that asks to be clicked (Update).</summary>
        public bool Tonal { get { return _tonal; } set { _tonal = value; Light(); } }

        void Light() { _wide.To(_active || _tonal); _tint.To(_active || _tonal); Invalidate(); }

        protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _over = false; _press.Leave(); Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) _press.Down(e.Location); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _press.Up(); base.OnMouseUp(e); }
        protected override void OnClick(EventArgs e) { _press.Clicked(); base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color back = Theme.BackOf(this);
            g.Clear(back);
            Size pill = Pill;
            float px = (Width - pill.Width) / 2f;
            bool lit = _active || _tonal;
            double tint = _tint.Part, state = _over ? 0.08 : 0;
            Color ink = Theme.Blend(Theme.AccentSoftText, Theme.Muted, tint);
            if (tint < 1 && state > 0) UI.FillRound(g, px, 0, pill.Width, pill.Height, pill.Height / 2f / Theme.S, Theme.Blend(Theme.Fg, back, state));
            if (tint > 0)
            {
                float w = pill.Width * _wide.F;
                UI.FillRound(g, (Width - w) / 2f, 0, w, pill.Height, pill.Height / 2f / Theme.S,
                             Theme.Blend(Theme.Blend(Theme.AccentSoftText, Theme.AccentSoft, state), Theme.Blend(Theme.Fg, back, state), tint));
            }
            var box = new RectangleF(px, 0, pill.Width, pill.Height);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            using (GraphicsPath p = HeroPanel.Rounded(box, pill.Height / 2f)) _press.Paint(g, p, box, lit ? Theme.AccentSoftText : Theme.Fg);
            g.SmoothingMode = SmoothingMode.Default; g.PixelOffsetMode = PixelOffsetMode.Default;
            // Google's menus: only the item that is showing has its icon filled in
            string icon = !lit && Icons.Has(_icon + "_outline") ? _icon + "_outline" : _icon;
            Icons.DrawCentred(g, icon, Width / 2f, pill.Height / 2f, Theme.Px(24), ink);
            if (Focused && ShowFocusCues)
            {
                float line = UI.RingLine;   // inside the pill: as thick below as above
                g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
                using (var pen = new Pen(Theme.Accent, line))
                using (GraphicsPath p = HeroPanel.Rounded(new RectangleF(px + line / 2, line / 2, pill.Width - line, pill.Height - line), (pill.Height - line) / 2f))
                    g.DrawPath(pen, p);
                g.SmoothingMode = SmoothingMode.Default; g.PixelOffsetMode = PixelOffsetMode.Default;
            }
            Font f = _active ? Theme.SmallBold : Theme.Small;
            TextRenderer.DrawText(g, Text, f, new Rectangle(0, pill.Height + Theme.Px(4), Width, Height - pill.Height - Theme.Px(4)),
                                  Theme.Blend(Theme.Fg, Theme.Muted, _tonal && !_active ? 0 : tint), TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>
    /// A TableLayoutPanel that paints Material's cards behind groups of its rows: rounded, in the surface colour, on the
    /// window's tinted ground (its own BackColor). The controls in those rows keep their margins inside the card.
    /// </summary>
    public sealed class CardTable : TableLayoutPanel
    {
        readonly List<int[]> _cards = new List<int[]>();

        public CardTable() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true); }

        /// <summary>Called with every new size, before anything is laid out for it: what it changes costs no second layout.</summary>
        public Action Fitting;

        protected override void OnResize(EventArgs e)
        {
            if (Fitting != null)
            {
                SuspendLayout();
                try { Fitting(); } finally { ResumeLayout(false); }
            }
            base.OnResize(e);
        }

        /// <summary>A card behind rows <paramref name="first"/> to <paramref name="last"/>.</summary>
        public void AddCard(int first, int last) { _cards.Add(new[] { first, last }); Invalidate(); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (_cards.Count == 0) return;
            int[] h;
            try { h = GetRowHeights(); } catch { return; }
            Graphics g = e.Graphics;
            foreach (int[] c in _cards)
            {
                if (c[1] >= h.Length) continue;
                int y = Padding.Top, ch = 0;
                for (int i = 0; i < c[0]; i++) y += h[i];
                for (int i = c[0]; i <= c[1]; i++) ch += h[i];
                if (ch <= 0) continue;
                PaintCard(g, new RectangleF(Padding.Left, y, ClientSize.Width - Padding.Horizontal, ch));
            }
        }

        /// <summary>One card: the surface colour, Theme.CardRadius corners.</summary>
        public static void PaintCard(Graphics g, RectangleF r)
        {
            if (r.Width <= 2 || r.Height <= 2) return;
            SmoothingMode sm = g.SmoothingMode; PixelOffsetMode po = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            using (GraphicsPath p = HeroPanel.Rounded(r, Theme.CardRadius))
            using (var br = new SolidBrush(Theme.Bg)) g.FillPath(br, p);
            g.SmoothingMode = sm; g.PixelOffsetMode = po;
        }
    }

    /// <summary>A panel drawn as a card on the window's ground: its BackColor (the surface) inside rounded corners, the
    /// colour behind it outside them. The main window's pages sit in one.</summary>
    public sealed class CardPanel : Panel
    {
        public CardPanel() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Theme.BackOf(this) : Theme.Window);
            CardTable.PaintCard(g, new RectangleF(0, 0, ClientSize.Width, ClientSize.Height));
        }
    }

    /// <summary>A flow of controls on a rounded, tinted pill (the day stepper: previous, the date, next), as tall as the button
    /// group beside it.</summary>
    public sealed class PillRow : FlowLayoutPanel
    {
        public PillRow() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true); }

        /// <summary>What stands in it fills its height: sizes of their own, each rounded to whole pixels, came out a pixel off.</summary>
        protected override void OnControlAdded(ControlEventArgs e)
        {
            e.Control.Height = Theme.FieldHeight - Padding.Vertical;
            base.OnControlAdded(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Theme.BackOf(this) : Theme.Window);
            UI.FillRound(g, 0, 0, ClientSize.Width, ClientSize.Height, ClientSize.Height / 2f / Theme.S, BackColor);
        }
    }
}
