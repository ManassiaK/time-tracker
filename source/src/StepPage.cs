using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>A page of the setup, and the first-run welcome, laid out as Google's own wide set-up pages: on the left a tile with
    /// an icon, a large heading and a line under it; on the right its blocks (<see cref="BlockRow"/>); the buttons in the lower right
    /// corner, a small note in the left one. It lies on a <see cref="CardPanel"/> that fills the window (<see cref="Card"/>).</summary>
    public sealed class StepPage : Panel
    {
        /// <summary>The window's inside in 96-DPI pixels, the same for every page.</summary>
        public const int WidthPx = 760, HeightPx = 440;
        const int EdgePx = 16, TopPx = 4, PadPx = 32, LeftPx = 256, GapPx = 32, ButtonPx = 38;

        public readonly List<BlockRow> Rows = new List<BlockRow>();
        /// <summary>The filled button, and the one beside it; either can be null.</summary>
        public Button Primary, Other;
        /// <summary>A control that takes the blocks' place (the setup's progress).</summary>
        public Control Instead;
        readonly Label _heading;
        Label _foot;

        /// <summary>The card the pages lie on, for a window with <see cref="ClientSizePx"/>.</summary>
        public static CardPanel Card()
        {
            int edge = Theme.Px(EdgePx), top = Theme.Px(TopPx);
            Size inside = ClientSizePx;
            return new CardPanel { BackColor = Theme.Bg, Bounds = new Rectangle(edge, top, inside.Width - 2 * edge, inside.Height - top - edge) };
        }

        public static Size ClientSizePx { get { return new Size(Theme.Px(WidthPx), Theme.Px(HeightPx)); } }

        public StepPage(CardPanel on, string icon, string heading, string text)
        {
            int pad = Theme.Px(PadPx), left = Theme.Px(LeftPx);
            BackColor = Theme.Bg;
            Bounds = new Rectangle(pad, pad, on.Width - 2 * pad, on.Height - 2 * pad);
            SuspendLayout();
            var tile = new Tile(icon);
            _heading = new Heading(heading, left + Theme.Px(8));
            _heading.Location = new Point(-Theme.Px(10), tile.Height + Theme.Px(18));   // large letters stand further in: level with the line under it
            Label sub = UI.MakeLabel(text, Theme.Base, Theme.Muted);
            sub.MaximumSize = new Size(left, 0);
            Controls.Add(tile);
            Controls.Add(_heading);
            Controls.Add(sub);
            sub.Location = new Point(-Theme.Px(1), _heading.Bottom + Theme.Px(10));
        }

        /// <summary>One more block. It may have a control on its right, and an icon in front.</summary>
        public BlockRow Row(string title, string text, Control widget, string icon = null)
        {
            var r = new BlockRow(title, text, widget, true, true, icon) { Dock = DockStyle.None, AutoSize = false };
            if (widget is Toggle) r.FlipAnywhere();
            Rows.Add(r);
            return r;
        }

        /// <summary>A small line in the lower left corner, with more on hover.</summary>
        public void Foot(string text, string tip)
        {
            _foot = UI.MakeLabel(text, Theme.Small, Theme.Muted);
            if (tip != null) HoverTip.Attach(_foot, () => tip);
        }

        /// <summary>Everything is in: put it in its place.</summary>
        public void Done()
        {
            for (int i = 0; i < Rows.Count; i++) { Rows[i].InGroup(i == 0, i == Rows.Count - 1); Controls.Add(Rows[i]); }
            if (Instead != null) Controls.Add(Instead);
            int right = Width;
            foreach (Button b in new[] { Primary, Other })
            {
                if (b == null) continue;
                b.Margin = new Padding(0);
                b.MinimumSize = new Size(Theme.Px(88), Theme.Px(ButtonPx));
                Controls.Add(b);
                Size s = b.GetPreferredSize(Size.Empty);
                right -= s.Width;
                b.Location = new Point(right, Height - s.Height);
                right -= Theme.Px(8);
            }
            if (_foot != null)
            {
                Controls.Add(_foot);
                _foot.Location = new Point(-Theme.Px(1), Height - (Theme.Px(ButtonPx) + _foot.PreferredHeight) / 2);
            }
            Stack();
            int tab = 0;   // Tab goes through the blocks, then the buttons
            foreach (BlockRow r in Rows) r.TabIndex = tab++;
            if (Other != null) Other.TabIndex = tab++;
            if (Primary != null) Primary.TabIndex = tab;
            ResumeLayout(true);
        }

        /// <summary>The blocks one under the other, level with the heading, or higher up when they need the room, and closer
        /// together when even that is not enough. Again when a block's text has changed.</summary>
        public void Stack()
        {
            int x = Theme.Px(LeftPx + GapPx), w = Width - x, gap = Theme.Px(2), total = Measure(w, gap, false);
            int top = _heading.Top + Theme.Px(6), room = Height - Theme.Px(ButtonPx + 20);
            if (total > room) total = Measure(w, gap, true);
            int y = Math.Max(0, Math.Min(top, room - total));
            foreach (BlockRow r in Rows) { r.Location = new Point(x, y); y += r.Height + gap; }
            if (Instead != null) Instead.Bounds = new Rectangle(x, top, w, Instead.Height);
        }

        /// <summary>Gives every block its size; how high they are together.</summary>
        int Measure(int width, int gap, bool tight)
        {
            int total = -gap;
            foreach (BlockRow r in Rows)
            {
                r.Tight(tight);
                r.Size = new Size(width, r.GetPreferredSize(new Size(width, 0)).Height);
                total += r.Height + gap;
            }
            return total;
        }

        /// <summary>The large text. Its lines stand closer together than a label's, which are so far apart that two of them read as
        /// two headings.</summary>
        sealed class Heading : Label
        {
            const TextFormatFlags Flags = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            readonly List<string> _lines = new List<string>();
            readonly int _step = (int)Math.Round(1.2 * Theme.Hero.SizeInPoints * 96 / 72 * Theme.ScreenScale());

            public Heading(string text, int width)
            {
                Text = text; Font = Theme.Hero; ForeColor = Theme.Fg; BackColor = Color.Transparent;
                UseMnemonic = false; AutoSize = false; Margin = new Padding(0);
                foreach (string word in text.Split(' '))
                {
                    int last = _lines.Count - 1;
                    if (last >= 0 && TextRenderer.MeasureText(_lines[last] + " " + word, Font, Size.Empty, Flags).Width <= width) _lines[last] += " " + word;
                    else _lines.Add(word);
                }
                Size = new Size(width, TextRenderer.MeasureText(text, Font, Size.Empty, Flags).Height + (_lines.Count - 1) * _step);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                for (int i = 0; i < _lines.Count; i++) TextRenderer.DrawText(e.Graphics, _lines[i], Font, new Point(0, i * _step), ForeColor, Flags);
            }
        }

        /// <summary>The app's mark, or what the page is about, on the same rounded square: green when it worked, red when it didn't.</summary>
        sealed class Tile : Control
        {
            readonly string _icon;
            public Tile(string icon)
            {
                _icon = icon;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
                SetStyle(ControlStyles.Selectable, false);
                Size = new Size(Theme.Px(48), Theme.Px(48));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                bool good = _icon == "check", bad = _icon == "error";
                e.Graphics.Clear(Theme.BackOf(this));
                UI.FillRound(e.Graphics, 0, 0, Width, Height, 16, good ? Theme.GoodSoft : bad ? Theme.Blend(Theme.Bad, Theme.Bg, 0.24) : Theme.AccentSoft);
                Icons.DrawCentred(e.Graphics, _icon, Width / 2f, Height / 2f, Width * 0.56f, good ? Theme.GoodSoftText : bad ? Theme.Bad : Theme.AccentSoftText);
            }
        }
    }
}
