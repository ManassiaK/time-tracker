using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>One app in the quick glance.</summary>
    public sealed class GlanceRow
    {
        public string Name;
        public double Seconds, Share;
        public Color Color;
        public Bitmap Icon;   // owned by the main window's icon cache: never dispose it here
    }

    /// <summary>
    /// The quick glance's content, drawn by hand: today's total, the change vs yesterday (same chip and colours as
    /// the main window's hero), the split by category, and the top apps with share bars.
    /// </summary>
    public sealed class GlancePanel : Control
    {
        public string Caption = "Today", Total = "0m", Status = "", Chip;
        public Color StatusColor = Color.Gray;
        public int ChipTone;
        public List<SplitPart> Parts = new List<SplitPart>();
        public List<GlanceRow> Rows = new List<GlanceRow>();
        public int More;   // apps used today that aren't listed
        public GameState Game;      // streak, level and today's quests (null = not shown)
        public string Nudge;        // the evening "finish a quest to keep your streak" line, or null

        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        public GlancePanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        static int H(Font f) { return TextRenderer.MeasureText("Ag", f, Size.Empty, Flags).Height; }
        static int RowH() { return H(Theme.Base) + Theme.Px(16); }

        /// <summary>The height the current content needs.</summary>
        public int PreferredHeightNow()
        {
            int sh = H(Theme.Small);
            int h = H(Theme.Base) - Theme.Px(2) + H(Theme.Hero) - Theme.Px(2);
            if (!string.IsNullOrEmpty(Chip)) h += Theme.Px(4) + sh + Theme.Px(8);
            h += Theme.Px(14) + Theme.Px(8);                    // the split bar
            if (Game != null) h += GameHeight();
            h += Theme.Px(18) + sh + Theme.Px(8);               // "Top apps today"
            h += Rows.Count == 0 ? sh : Rows.Count * RowH();
            if (More > 0) h += sh + Theme.Px(2);
            return h;
        }

        static int GameLineH() { return Math.Max(H(Theme.BaseBold) + Theme.Px(4), Theme.Px(20)); }

        int GameHeight()
        {
            int h = Theme.Px(18) + GameLineH() + Theme.Px(8);
            if (!string.IsNullOrEmpty(Nudge)) h += H(Theme.Small) + Theme.Px(6);
            return h + Math.Max(1, Game.MainQuestCount) * QuestList.RowHeight();
        }

        /// <summary>The quests the pop-up lists: the main three (the bonus quest stays in Progress, to keep this small).</summary>
        static List<Quest> MainQuests(GameState s) { return s.Quests.FindAll(q => !q.Bonus); }

        /// <summary>Streak and level on one line, the evening nudge, then today's quests. Returns the y below it.</summary>
        int PaintGame(Graphics g, int y, int W)
        {
            GameState s = Game;
            int sh = H(Theme.Small), lh = GameLineH();
            y += Theme.Px(18);
            Color outer, inner;
            int tier = TimeTracker.Game.FlameTier(Math.Max(s.Streak, s.TodayCounts ? 1 : 0));
            GamePaint.FlameColors(tier, s.TodayCounts, out outer, out inner);
            float fw = Theme.Px(14), fh = Theme.Px(17);
            GamePaint.DrawFlame(g, new RectangleF(0, y + (lh - fh) / 2f, fw, fh), outer, inner);
            string streak = s.Streak == 0 && !s.TodayCounts ? "No streak yet" : s.Streak + "-day streak";
            int bh = H(Theme.BaseBold);
            TextRenderer.DrawText(g, streak, Theme.BaseBold, new Point(Theme.Px(20), y + (lh - bh) / 2), s.TodayCounts ? Theme.Fg : Theme.Muted, Flags);
            int barW = Theme.Px(56), bht = Theme.Px(5);
            GamePaint.BarXp(g, new RectangleF(W - barW, y + (lh - bht) / 2f, barW, bht), s.LevelFraction);
            Size pill = GamePaint.PillSize(g, s.Level);
            GamePaint.Pill(g, new Rectangle(W - barW - Theme.Px(8) - pill.Width, y + (lh - pill.Height) / 2, pill.Width, pill.Height), s.Level, 0);
            y += lh + Theme.Px(8);
            if (!string.IsNullOrEmpty(Nudge))
            {
                TextRenderer.DrawText(g, Nudge, Theme.Small, new Rectangle(0, y, W, sh), Theme.Warn, Flags | TextFormatFlags.EndEllipsis);
                y += sh + Theme.Px(6);
            }
            List<Quest> main = MainQuests(s);
            int qh = Math.Max(1, main.Count) * QuestList.RowHeight();
            QuestList.PaintRows(g, new Rectangle(0, y, W, qh), main, Theme.Bg);
            return y + qh;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            int W = ClientSize.Width;
            if (W < 60) return;
            int sh = H(Theme.Small);

            // caption on the left, tracking status on the right
            Size cap = TextRenderer.MeasureText(g, Caption, Theme.Base, Size.Empty, Flags);
            TextRenderer.DrawText(g, Caption, Theme.Base, new Point(0, 0), Theme.Muted, Flags);
            if (!string.IsNullOrEmpty(Status))
            {
                int dot = Theme.Px(7), gap = Theme.Px(6);
                int maxW = Math.Max(0, W - cap.Width - Theme.Px(20) - dot - gap);
                int sw = Math.Min(TextRenderer.MeasureText(g, Status, Theme.Small, Size.Empty, Flags).Width, maxW);
                int sx = W - sw, sy = (cap.Height - sh) / 2;
                TextRenderer.DrawText(g, Status, Theme.Small, new Rectangle(sx, sy, sw, sh), Theme.Muted, Flags | TextFormatFlags.EndEllipsis);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var br = new SolidBrush(StatusColor)) g.FillEllipse(br, sx - gap - dot, sy + (sh - dot) / 2f, dot, dot);
                g.SmoothingMode = SmoothingMode.Default;
            }

            // the total in large type
            int y = cap.Height - Theme.Px(2);
            Size big = TextRenderer.MeasureText(g, Total, Theme.Hero, Size.Empty, Flags);
            TextRenderer.DrawText(g, Total, Theme.Hero, new Point(-Theme.Px(2), y), Theme.Fg, Flags);
            y += big.Height - Theme.Px(2);

            // "vs yesterday" chip
            if (!string.IsNullOrEmpty(Chip))
            {
                // the main window's chip: Material's green, red or grey container, an arrow icon for the way it went
                y += Theme.Px(4);
                int ph = sh + Theme.Px(8);
                string text = Chip;
                int dir = text.StartsWith("\u25B2 ", StringComparison.Ordinal) ? 1 : text.StartsWith("\u25BC ", StringComparison.Ordinal) ? -1 : 0;
                if (dir != 0) text = text.Substring(2);
                int icon = dir != 0 ? Theme.Px(14) + Theme.Px(4) : 0;
                int tw = TextRenderer.MeasureText(g, text, Theme.SmallBold, Size.Empty, Flags).Width;
                int pw = Math.Min(W, tw + icon + Theme.Px(dir != 0 ? 16 : 20));
                Color bg, ink;
                HeroPanel.ChipColors(ChipTone, out bg, out ink);
                UI.FillRound(g, 0, y, pw, ph, 8, bg);
                int x = Theme.Px(dir != 0 ? 6 : 10);
                if (dir != 0) { Icons.DrawCentred(g, dir > 0 ? "arrow_upward" : "arrow_downward", x + Theme.Px(7), y + ph / 2f, Theme.Px(14), ink); x += icon; }
                TextRenderer.DrawText(g, text, Theme.SmallBold, new Rectangle(x, y + Theme.Px(4), pw - x - Theme.Px(8), sh), ink, Flags | TextFormatFlags.EndEllipsis);
                y += ph;
            }

            // the split by category
            y += Theme.Px(14);
            int bh = Theme.Px(8);
            double total = 0;
            foreach (SplitPart p in Parts) total += p.Seconds;
            if (total <= 0) UI.FillRound(g, 0, y, W, bh, 4, Theme.Surface2);
            else
            {
                float x = 0, gap = Math.Max(2f, 3 * Theme.S);
                for (int i = 0; i < Parts.Count; i++)
                {
                    float w = (float)(Parts[i].Seconds / total * W), pw = w - (i < Parts.Count - 1 ? gap : 0);
                    if (pw > 0.5f) UI.FillRound(g, x, y, pw, bh, Math.Min(4f, pw / 2f / Theme.S), Parts[i].Color);
                    x += w;
                }
            }
            y += bh;
            if (Game != null) y = PaintGame(g, y, W);

            // top apps
            y += Theme.Px(18);
            TextRenderer.DrawText(g, "Top apps today", Theme.Small, new Point(0, y), Theme.Muted, Flags);
            y += sh + Theme.Px(8);
            if (Rows.Count == 0)
            {
                TextRenderer.DrawText(g, "No usage recorded today yet", Theme.Small, new Point(0, y), Theme.Muted, Flags);
                return;
            }
            int ic = Theme.Px(20), tx = ic + Theme.Px(10), rh = RowH(), nameH = H(Theme.Base);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            foreach (GlanceRow r in Rows)
            {
                if (r.Icon != null) { try { g.DrawImage(r.Icon, new Rectangle(0, y + (nameH - ic) / 2 + Theme.Px(2), ic, ic)); } catch (ArgumentException) { } }
                string time = Fmt.Dur(r.Seconds);
                int tw = TextRenderer.MeasureText(g, time, Theme.BaseBold, Size.Empty, Flags).Width;
                TextRenderer.DrawText(g, time, Theme.BaseBold, new Point(W - tw, y), Theme.Fg, Flags);
                TextRenderer.DrawText(g, r.Name, Theme.Base, new Rectangle(tx, y, Math.Max(0, W - tw - Theme.Px(12) - tx), nameH),
                                      Theme.Fg, Flags | TextFormatFlags.EndEllipsis);
                int by = y + nameH + Theme.Px(4), bw = W - tx, bht = Theme.Px(4);
                UI.FillRound(g, tx, by, bw, bht, 2, Theme.Surface2);
                UI.FillRound(g, tx, by, (float)Math.Max(bht, Math.Min(1, r.Share) * bw), bht, 2, r.Color);
                y += rh;
            }
            if (More > 0)
                TextRenderer.DrawText(g, "+" + More + (More == 1 ? " more app" : " more apps"), Theme.Small, new Point(tx, y + Theme.Px(2)), Theme.Muted, Flags);
        }
    }

    /// <summary>
    /// The tray icon's quick glance: a small borderless pop-up near the tray with today's numbers, so a look doesn't
    /// need the whole window. It closes when you click anywhere else or press Esc; double-click the tray icon for the window.
    /// </summary>
    public sealed class GlanceForm : Form
    {
        public const int TopApps = 5;
        readonly Service _svc;
        readonly Tracker _tracker;
        readonly MainForm _main;       // null while the window is closed and freed: then the pop-up has its own colours and icons
        readonly Dictionary<string, int> _customCats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Bitmap> _icons = new Dictionary<string, Bitmap>();
        readonly Action _open;
        readonly GlancePanel _panel;
        readonly Button _openBtn, _pauseBtn, _focusBtn;
        readonly ContextMenuStrip _pauseMenu;
        readonly Action _askPause;
        public ContextMenuStrip PauseChoices { get { return _pauseMenu; } }   // for tests
        readonly FlowLayoutPanel _buttons;
        readonly Timer _timer;
        public GlancePanel Panel { get { return _panel; } }   // for tests
        public Button FocusButton { get { return _focusBtn; } }

        public GlanceForm(Service svc, Tracker tracker, MainForm main, Action open)
        {
            _svc = svc; _tracker = tracker; _main = main; _open = open;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            Text = "Time Tracker";
            Font = Theme.Base;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            DoubleBuffered = true;

            _panel = new GlancePanel();
            _openBtn = UI.MakeButton("Open Time Tracker", delegate { Close(); if (_open != null) _open(); }, true);
            _openBtn.Margin = new Padding(0);
            _pauseBtn = UI.MakeButton("Pause", delegate { if (_tracker.Paused) { _tracker.Paused = false; PauseChanged(); } else _askPause(); }, false);
            _pauseMenu = UI.PauseMenu(_tracker, PauseChanged);   // for how long, as in the window and the tray
            _askPause = UI.Opener(_pauseMenu, _pauseBtn);
            _focusBtn = UI.MakeButton("Focus " + Service.QuickFocusMinutes + " min", delegate { ToggleFocus(); }, false);
            _buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0), BackColor = Theme.Bg };
            _buttons.Controls.Add(_openBtn); _buttons.Controls.Add(_pauseBtn); _buttons.Controls.Add(_focusBtn);
            Controls.Add(_panel);
            Controls.Add(_buttons);

            _timer = new Timer { Interval = 2000 };
            _timer.Tick += delegate { Fill(); };
            Fill();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;   // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.RoundCorners(Handle);
        }

        void PauseChanged()
        {
            try { if (_main != null) _main.RefreshAll(false, false); } catch (Exception ex) { Log.Error("refresh after pause failed", ex); }
            Fill();
        }

        Color ColorOf(string category)
        {
            if (_main != null) return _main.ColorOfCategory(category);
            return Theme.SlotColor(Theme.CategorySlot(category, _customCats));
        }

        Bitmap IconOf(string exe, string name)
        {
            if (_main != null) return _main.IconFor(exe, name);
            Bitmap bmp;
            if (!_icons.TryGetValue(exe, out bmp)) _icons[exe] = bmp = MainForm.LoadAppIcon(_svc, exe, name);
            return bmp;
        }

        /// <summary>One click starts the default focus session (the Focus page has the choices); another stops it early.</summary>
        void ToggleFocus()
        {
            try
            {
                if (_svc.Focus != null) _svc.StopFocus(DateTime.Now);
                else _svc.StartFocus(Service.QuickFocusMinutes, Service.DefaultDistractions, DateTime.Now);
                try { if (_main != null) _main.RefreshAll(false, true); } catch (Exception ex) { Log.Error("refresh after focus failed", ex); }
            }
            catch (Exception ex) { Log.Error("focus from the quick glance failed", ex); }
            Fill();
        }

        /// <summary>Read today's numbers and lay the pop-up out for them.</summary>
        public void Fill()
        {
            if (IsDisposed) return;
            try
            {
                string today = Fmt.Iso(_svc.Today);
                Summary apps = _svc.GetSummary(today, today, false);
                Summary cats = _svc.GetSummary(today, today, true);
                Comparison cmp = _svc.GetComparison(today, today, DateTime.Now);
                Status st = _svc.GetStatus();
                Dictionary<string, AppInfo> meta = _svc.Store.GetApps();

                _panel.Total = Fmt.Dur(apps.Total);
                int tone;
                _panel.Chip = MainForm.ChipFor(cmp, cats, out tone);
                _panel.ChipTone = tone;
                switch (st.State)
                {
                    case "active": _panel.Status = "Tracking · " + Fmt.Clip(st.Name ?? "", 28); break;
                    case "idle": _panel.Status = "Paused · you're away"; break;
                    case "paused": _panel.Status = _tracker.PausedText(DateTime.Now); break;
                    case "ignored": _panel.Status = "Not tracking · ignored app"; break;
                    default: _panel.Status = "Waiting for a window"; break;
                }
                _panel.StatusColor = st.State == "active" ? Theme.Good : (st.State == "idle" || st.State == "paused") ? Theme.Warn : Theme.Muted;
                FocusSession focus = _svc.Focus;
                if (focus != null) _panel.Status = focus.LeftText(DateTime.Now);   // focusing is the state, as in the header
                _focusBtn.Text = focus != null ? "Stop focus" : "Focus " + Service.QuickFocusMinutes + " min";
                _timer.Interval = focus != null ? 1000 : 2000;   // the countdown ticks by the second

                var parts = new List<SplitPart>();
                foreach (AppTotal a in cats.Apps)
                    if (a.Seconds >= 1) parts.Add(new SplitPart { Name = Categories.NameOf(a.Exe), Seconds = a.Seconds, Color = ColorOf(Categories.NameOf(a.Exe)) });
                _panel.Parts = parts;

                var rows = new List<GlanceRow>();
                int shown = 0, more = 0;
                double total = apps.Total > 0 ? apps.Total : 1;
                foreach (AppTotal a in apps.Apps)
                {
                    if (a.Ignored || a.Seconds < 30) continue;
                    if (shown >= TopApps) { more++; continue; }
                    shown++;
                    rows.Add(new GlanceRow
                    {
                        Name = a.Name, Seconds = a.Seconds, Share = a.Seconds / total,
                        Color = ColorOf(Service.CategoryOf(meta, a.Exe)),
                        Icon = IconOf(a.Exe, a.Name)
                    });
                }
                _panel.Rows = rows;
                _panel.More = more;
                _panel.Game = _svc.GetGame();
                _panel.Nudge = GamePaint.Nudge(_panel.Game, DateTime.Now);
                _pauseBtn.Text = _tracker.Paused ? "Resume" : "Pause";
                LayoutNow();
                _panel.Invalidate();
            }
            catch (Exception ex) { Log.Error("quick glance failed", ex); }
        }

        void LayoutNow()
        {
            Size bs = _buttons.PreferredSize;
            int pad = Theme.Px(18), w = Math.Max(Theme.Px(340), bs.Width + 2 * pad);   // the three buttons always fit on one line
            _panel.SetBounds(pad, pad, w - 2 * pad, _panel.PreferredHeightNow());
            int by = _panel.Bottom + Theme.Px(16);
            _buttons.SetBounds(w - pad - bs.Width, by, bs.Width, bs.Height);
            Size want = new Size(w, by + bs.Height + pad);
            if (ClientSize != want)
            {
                ClientSize = want;
                if (_anchored) Place();   // grew or shrank (an app joined the top 5): stay next to the tray
            }
        }

        Point _anchor;
        bool _anchored;

        /// <summary>Show next to a point (where the tray icon was clicked), inside that screen's work area, so it sits
        /// above a bottom taskbar, below a top one, or beside a side one.</summary>
        public void ShowAt(Point anchor)
        {
            _anchor = anchor; _anchored = true;
            Place();
            Show();
            Activate();
            WinPlatform.BringToForeground(Handle);
            _timer.Start();
        }

        void Place()
        {
            Rectangle wa = Screen.FromPoint(_anchor).WorkingArea;
            int m = Theme.Px(12);
            int x = _anchor.X - Width / 2, y = _anchor.Y - Height - m;
            x = Math.Max(wa.Left + m, Math.Min(x, wa.Right - Width - m));
            y = Math.Max(wa.Top + m, Math.Min(y, wa.Bottom - Height - m));
            Location = new Point(x, y);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (_anchored) Close();   // clicked somewhere else
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.Border)) e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop(); _timer.Dispose();
                _pauseMenu.Dispose();
                foreach (Bitmap b in _icons.Values) if (b != null) b.Dispose();   // its own, from a time without the window
                _icons.Clear();
            }
            base.Dispose(disposing);
        }
    }
}
