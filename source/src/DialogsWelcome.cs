using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>Opens once, the first time the window shows on a PC with nothing tracked yet (Service.WelcomeDueAtStart):
    /// what the app does, where it lives, and that nothing leaves the PC.</summary>
    public sealed class WelcomeDialog : DialogBase
    {
        /// <summary>The numbered dot in front of each point.</summary>
        sealed class Dot : Control
        {
            readonly string _n;
            public Dot(int n)
            {
                _n = n.ToString();
                Size = new Size(Theme.Px(30), Theme.Px(30));
                Margin = new Padding(0, Theme.Px(2), Theme.Px(14), 0);
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Theme.BackOf(this));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(Theme.Blend(Theme.Accent, Theme.Bg, 0.22))) g.FillEllipse(b, 0, 0, Width - 1, Height - 1);
                TextRenderer.DrawText(g, _n, Theme.BaseBold, ClientRectangle, Theme.Accent,
                                      TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        /// <summary>The "Start with Windows" switch (for tests).</summary>
        public Toggle Autostart { get; private set; }

        public WelcomeDialog(MainForm app) : base(app, "Welcome")
        {
            var g = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(Theme.Px(22), Theme.Px(20), Theme.Px(22), Theme.Px(18)), BackColor = Theme.Bg };
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            int row = 0;

            var title = UI.MakeLabel("Welcome to Time Tracker", Theme.Title, Theme.Fg);
            g.Controls.Add(title, 0, row); g.SetColumnSpan(title, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            var sub = UI.MakeLabel("It's already counting. Here is all you need to know.", Theme.Base, Theme.Muted);
            sub.Margin = new Padding(Theme.Px(1), Theme.Px(4), 0, Theme.Px(16));
            g.Controls.Add(sub, 0, row); g.SetColumnSpan(sub, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;

            string[,] points =
            {
                { "It counts the window in front", "Only the app you are using, second by second. It pauses by itself when you step away from the PC." },
                { "It lives next to the clock", "Click the little clock icon for a quick look at today. Double-click it to open this window. Closing the window keeps it counting." },
                { "Everything stays on this PC", "No account and nothing uploaded. It only looks for a new version once a day, which you can turn off in Settings." }
            };
            for (int i = 0; i < points.GetLength(0); i++)
            {
                g.Controls.Add(new Dot(i + 1), 0, row);
                var box = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, Theme.Px(14)) };
                box.Controls.Add(UI.MakeLabel(points[i, 0], Theme.BaseBold, Theme.Fg));
                var d = UI.MakeLabel(points[i, 1], Theme.Small, Theme.Muted);
                d.MaximumSize = new Size(Theme.Px(390), 0);
                d.Margin = new Padding(0, Theme.Px(2), 0, 0);
                box.Controls.Add(d);
                g.Controls.Add(box, 1, row);
                g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            }

            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); row++;   // absorbs spare height
            var line = new Panel { Height = 1, Dock = DockStyle.Fill, BackColor = Theme.Grid, Margin = new Padding(0, Theme.Px(4), 0, Theme.Px(14)) };
            g.Controls.Add(line, 0, row); g.SetColumnSpan(line, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;

            bool on = false;
            try { on = app.Svc.GetSettings().Autostart; } catch (Exception ex) { Log.Error("welcome: autostart state", ex); }
            Autostart = new Toggle { Checked = on, BackColor = Theme.Bg, Margin = new Padding(0, 0, Theme.Px(10), 0) };
            Autostart.CheckedChanged += delegate
            {
                try { App.Svc.UpdateSettings(null, null, Autostart.Checked); } catch (Exception ex) { Fail(ex); }
            };
            var auto = UI.CentreRow(new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Left });
            auto.Controls.Add(Autostart);
            auto.Controls.Add(UI.MakeLabel("Start with Windows", Theme.Base, Theme.Fg));
            var ok = UI.MakeButton("Got it", delegate { Close(); }, true);
            var bottom = DialogUi.Buttons(auto, ok);
            bottom.Margin = new Padding(0);
            g.Controls.Add(bottom, 0, row); g.SetColumnSpan(bottom, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;

            Controls.Add(g);
            AcceptButton = ok;
            MaximizeBox = false; MinimizeBox = false;
            Place(500, 400);
            Shown += delegate { ok.Focus(); };
        }
    }
}
