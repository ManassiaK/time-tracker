using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>A small on/off switch.</summary>
    public sealed class Toggle : Control
    {
        bool _checked;
        public event EventHandler CheckedChanged;

        public Toggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Size = new Size(Theme.Px(42), Theme.Px(22));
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
        void Flip() { if (!_checked && AskOn != null) AskOn(); else Checked = !Checked; }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Flip(); Focus(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space) { Flip(); e.Handled = true; }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int h = Math.Min(Height - 2, Theme.Px(20)), w = Math.Min(Width - 2, Theme.Px(40));
            var r = new Rectangle(1, (Height - h) / 2, w, h);
            using (GraphicsPath path = Pill(r))
            {
                if (_checked) { using (var br = new SolidBrush(Theme.Accent)) g.FillPath(br, path); }
                else using (var pen = new Pen(Theme.Muted, 1.5f)) g.DrawPath(pen, path);
            }
            int k = h - Theme.Px(8);
            int kx = _checked ? r.Right - k - Theme.Px(4) : r.Left + Theme.Px(4);
            using (var br = new SolidBrush(_checked ? Theme.AccentText : Theme.Muted))
                g.FillEllipse(br, kx, r.Top + (h - k) / 2, k, k);
            if (Focused)
            {
                using (var pen = new Pen(Theme.Border) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        static GraphicsPath Pill(Rectangle r)
        {
            var p = new GraphicsPath();
            int d = r.Height;
            p.AddArc(r.Left, r.Top, d, d, 90, 180);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 180);
            p.CloseFigure();
            return p;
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
            var b = new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                Font = Theme.Base,
                Padding = new Padding(Theme.Px(8), Theme.Px(2), Theme.Px(8), Theme.Px(2)),
                Margin = new Padding(0, 0, Theme.Px(6), 0),
                Cursor = Cursors.Hand
            };
            if (onClick != null) b.Click += onClick;
            Style(b, selected);
            return b;
        }

        public static void Style(Button b, bool selected)
        {
            b.BackColor = selected ? Theme.Accent : Theme.Button;
            b.ForeColor = selected ? Theme.AccentText : Theme.Fg;
            b.FlatAppearance.BorderColor = selected ? Theme.Accent : Theme.Border;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.MouseOverBackColor = selected ? Theme.Accent : Theme.ButtonHover;
            b.FlatAppearance.MouseDownBackColor = selected ? Theme.Accent : Theme.Border;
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
            return new TextBox
            {
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Theme.Input,
                ForeColor = Theme.Fg,
                Font = Theme.Base,
                Width = widthPx
            };
        }

        public static Panel MakeLine()
        {
            return new Panel { Height = 1, Dock = DockStyle.Top, BackColor = Theme.Grid, Margin = new Padding(0, Theme.Px(8), 0, Theme.Px(8)) };
        }
    }

    /// <summary>A ListView-based table for the dialogs (days and titles), themed to match.</summary>
    public sealed class SimpleList : ListView
    {
        /// <summary>An icon before the first column: (row key, text) -> picture, or null for none (the space is kept, so names line
        /// up). The app list's cache: MainForm.IconFor.</summary>
        public Func<string, string, Bitmap> IconFor;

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

        HeaderFiller _filler;

        /// <summary>The header's empty end that HeaderFiller paints (for tests).</summary>
        public Rectangle HeaderStrip { get { return _filler != null ? _filler.EmptyStrip : Rectangle.Empty; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkControl(this);
            _filler = HeaderFiller.Attach(this);
            Fit();
        }

        void Fit()
        {
            if (Columns.Count < 2) return;
            int others = 0;
            for (int i = 1; i < Columns.Count; i++) others += Columns[i].Width;
            int w = ClientSize.Width - others - SystemInformation.VerticalScrollBarWidth;
            if (w > 60 && Columns[0].Width != w) Columns[0].Width = w;
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            using (var br = new SolidBrush(Theme.Bg)) e.Graphics.FillRectangle(br, e.Bounds);
            using (var pen = new Pen(Theme.Grid)) e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
                        | (e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.Small, Rectangle.Inflate(e.Bounds, -Theme.Px(8), 0), Theme.Muted, flags);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e) { }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            Rectangle b = e.Bounds;
            Color back = e.Item.Selected ? Theme.Blend(Theme.Accent, Theme.Bg, 0.22) : Theme.Bg;
            using (var br = new SolidBrush(back)) e.Graphics.FillRectangle(br, b);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                        | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding
                        | (e.ColumnIndex == Columns.Count - 1 && e.ColumnIndex > 0 ? TextFormatFlags.Right : TextFormatFlags.Left);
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
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, Theme.Base, tr, Theme.Fg, flags);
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
        }
    }

}
