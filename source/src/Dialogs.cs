using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>Shared look and behaviour for the small windows opened from the main one.</summary>
    /// <summary>A dialog shown as a page of the main window (MainForm.PushPage): a Back button and the dialog's title on
    /// top, the dialog itself (borderless, no longer a window of its own) filling the rest. In a window smaller than
    /// the size the dialog was laid out for, the dialog keeps that size and the page scrolls.</summary>
    public sealed class DialogPage : Panel
    {
        public readonly Form Dialog;
        readonly Panel _body;
        Size _min;
        public Button BackButton { get; private set; }

        /// <summary>The page a dialog is shown in; null for one that is a window of its own.</summary>
        public static DialogPage Of(Form f) { return f.Parent != null ? f.Parent.Parent as DialogPage : null; }

        public DialogPage(MainForm app, Form f)
        {
            Dialog = f;
            Font = Theme.Base;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            // the smallest the dialog allowed itself as a window; never wider than the main window can be made narrow
            Size chrome = f.Size - f.ClientSize;
            _min = f.MinimumSize.IsEmpty ? f.ClientSize : f.MinimumSize - chrome;
            Trim(f);
            _min.Width = Math.Min(_min.Width, Theme.Px(660));
            f.MinimumSize = Size.Empty;
            f.TopLevel = false;
            f.FormBorderStyle = FormBorderStyle.None;
            f.Location = Point.Empty;

            _body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg };
            _body.HandleCreated += delegate { Theme.DarkControl(_body); };
            _body.Controls.Add(f);
            Controls.Add(_body);

            var top = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, Theme.Px(12), 0, 0), BackColor = Theme.Bg };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            BackButton = UI.MakeButton("‹  Back", delegate { app.ClosePage(this); }, false);
            BackButton.Anchor = AnchorStyles.Left;
            BackButton.Margin = new Padding(0);
            Label title = UI.MakeLabel(f.Text, Theme.Head, Theme.Fg);
            title.Anchor = AnchorStyles.Left;
            title.AutoEllipsis = true;
            title.Margin = new Padding(Theme.Px(14), 0, 0, 0);
            f.TextChanged += delegate { title.Text = f.Text; };
            top.Controls.Add(BackButton, 0, 0);
            top.Controls.Add(title, 1, 0);
            Controls.Add(top);

            _body.Resize += delegate { Fit(); };
            f.FormClosed += delegate
            {
                _body.Controls.Remove(f);   // the dialog disposes itself; the page goes without it
                app.PopPage(this);
            };
        }

        /// <summary>What a window needs and a page doesn't: the margin around the content (the main window has its
        /// own, and the content should line up with the header and footer) and the Close button (Back does that).</summary>
        void Trim(Form f)
        {
            int pad = Theme.Px(18);
            foreach (Control c in f.Controls)
            {
                if (c.Dock != DockStyle.Fill || c.Padding != new Padding(pad)) continue;
                c.Padding = new Padding(0, Theme.Px(10), 0, 0);
                _min = new Size(_min.Width - 2 * pad, _min.Height - 2 * pad + Theme.Px(10));
            }
            // a dialog whose content scrolls by itself (Settings, Records) fits any height
            foreach (Control c in f.Controls)
            {
                ScrollableControl sc = c as ScrollableControl;
                if (sc == null || !sc.AutoScroll) continue;
                _min.Height = Math.Min(_min.Height, Theme.Px(240));
                if (sc.IsHandleCreated) Theme.DarkControl(sc); else sc.HandleCreated += delegate { Theme.DarkControl(sc); };
            }
            Button close = FindClose(f);
            if (close == null) return;
            close.Visible = false;
            Control row = close.Parent;
            bool alone = row != null && row != f;
            if (alone) foreach (Control c in row.Controls) if (c != close) alone = false;
            if (alone) { _min.Height -= row.Height > 0 ? row.Height + row.Margin.Vertical : Theme.Px(48); row.Visible = false; }
        }

        static Button FindClose(Control c)
        {
            foreach (Control k in c.Controls)
            {
                Button b = k as Button;
                if (b != null && b.Text == "Close") return b;
                b = FindClose(k);
                if (b != null) return b;
            }
            return null;
        }

        /// <summary>Show the dialog in the page (first time) and give it the keyboard.</summary>
        public void Start()
        {
            Fit();
            if (!Dialog.Visible) Dialog.Show();
            Dialog.Select();
        }

        bool _fitting;
        void Fit()
        {
            if (_fitting || Dialog.IsDisposed || _body.Width <= 0 || _body.Height <= 0) return;
            _fitting = true;
            try
            {
                // worked out here, not read back: a scrollbar only comes or goes on the next layout
                int bar = SystemInformation.VerticalScrollBarWidth, hbar = SystemInformation.HorizontalScrollBarHeight;
                bool down = _body.Height < _min.Height, across = _body.Width - (down ? bar : 0) < _min.Width;
                if (across && !down) down = _body.Height - hbar < _min.Height;
                var want = new Size(Math.Max(_min.Width, _body.Width - (down ? bar : 0)), Math.Max(_min.Height, _body.Height - (across ? hbar : 0)));
                if (Dialog.Size != want) Dialog.Size = want;
            }
            finally { _fitting = false; }
        }
    }

    public abstract class DialogBase : Form
    {
        protected readonly MainForm App;

        protected DialogBase(MainForm app, string title)
        {
            App = app;
            AutoScaleMode = AutoScaleMode.None;
            Text = title;
            Font = Theme.Base;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            Icon = app.Icon;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
        }

        protected void Place(int w, int h)
        {
            ClientSize = new Size(Theme.Px(w), Theme.Px(h));
            MinimumSize = Size;
            Rectangle wa = Screen.FromControl(App).WorkingArea;
            int x = App.Left + Math.Max(0, (App.Width - Width) / 2);
            int y = App.Top + Math.Max(0, (App.Height - Height) / 3);
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height));
            Location = new Point(x, y);
        }

        /// <summary>Resize to a remembered client size ("w,h" in 96-DPI px, from <see cref="SizeText"/>), kept
        /// within the default minimum and the screen, then centre on the main window again. Bad text is ignored.</summary>
        protected void RestoreSize(string saved)
        {
            Size s;
            if (!ParseSize(saved, out s)) return;
            Rectangle wa = Screen.FromControl(App).WorkingArea;
            Size chrome = Size - ClientSize;
            int w = Math.Max(MinimumSize.Width, Math.Min(Theme.Px(s.Width) + chrome.Width, wa.Width));
            int h = Math.Max(MinimumSize.Height, Math.Min(Theme.Px(s.Height) + chrome.Height, wa.Height));
            Size = new Size(w, h);
            int x = App.Left + Math.Max(0, (App.Width - Width) / 2);
            int y = App.Top + Math.Max(0, (App.Height - Height) / 3);
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height));
            Location = new Point(x, y);
        }

        /// <summary>The current client size as "w,h" in 96-DPI px, or null when minimised or maximised.</summary>
        protected string SizeText()
        {
            if (WindowState != FormWindowState.Normal) return null;
            return string.Format(Fmt.Inv, "{0},{1}",
                (int)Math.Round(ClientSize.Width / Theme.S), (int)Math.Round(ClientSize.Height / Theme.S));
        }

        public static bool ParseSize(string text, out Size size)
        {
            size = Size.Empty;
            if (string.IsNullOrEmpty(text)) return false;
            string[] p = text.Split(',');
            int w, h;
            if (p.Length != 2 || !int.TryParse(p[0], System.Globalization.NumberStyles.Integer, Fmt.Inv, out w)
                || !int.TryParse(p[1], System.Globalization.NumberStyles.Integer, Fmt.Inv, out h)) return false;
            if (w < 100 || h < 100 || w > 20000 || h > 20000) return false;
            size = new Size(w, h);
            return true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitleBar(Handle);
        }

        protected void Fail(Exception ex)
        {
            UserException ue = ex as UserException;
            if (ue != null) { MessageBox.Show(this, ue.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            Log.Error("dialog action failed", ex);
            MessageBox.Show(this, "Something went wrong:\n" + ex.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        protected static TableLayoutPanel Grid(int cols)
        {
            var t = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = cols, Padding = new Padding(Theme.Px(18)), BackColor = Theme.Bg
            };
            return t;
        }
    }

    public sealed class AppDialog : DialogBase
    {
        readonly string _exe;
        AppDetail _detail;
        TextBox _name, _day, _dur, _limit;
        ComboBox _cat;
        Label _sub, _titlesHead, _hint;
        SimpleList _days, _titles;
        Button _ignore;
        MilestoneBar _milestone;
        public MilestoneBar Milestone { get { return _milestone; } }   // for tests
        public TextBox NameBox { get { return _name; } }
        public TextBox LimitBox { get { return _limit; } }
        public bool CategoryWasAuto { get { return _detail.CategoryIsAuto; } }

        public AppDialog(MainForm app, string exe) : base(app, "App details")
        {
            _exe = exe;
            var g = Grid(3);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            // name row
            g.Controls.Add(UI.MakeLabel("Name", Theme.Base, Theme.Fg), 0, 0);
            _name = UI.MakeTextBox(100);
            _name.Dock = DockStyle.Fill;
            _name.Margin = new Padding(Theme.Px(8), 0, 0, 0);
            _name.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveAll(); } };
            g.Controls.Add(_name, 1, 0);
            g.SetColumnSpan(_name, 2);

            _sub = UI.MakeLabel(exe, Theme.Small, Theme.Muted);
            _sub.Margin = new Padding(Theme.Px(8), Theme.Px(2), 0, 0);
            // the exe and total, with the progress to the next hour milestone under it
            var subBox = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Margin = new Padding(0) };
            subBox.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _milestone = new MilestoneBar { Dock = DockStyle.Fill, Margin = new Padding(Theme.Px(8), Theme.Px(8), Theme.Px(8), 0) };
            subBox.Controls.Add(_sub, 0, 0); subBox.Controls.Add(_milestone, 0, 1);
            g.Controls.Add(subBox, 1, 1);
            g.SetColumnSpan(subBox, 2);

            // category row
            var cl = UI.MakeLabel("Category", Theme.Base, Theme.Fg);
            cl.Margin = new Padding(0, Theme.Px(12), 0, 0);
            g.Controls.Add(cl, 0, 2);
            _cat = new ThemedCombo
            {
                DropDownStyle = ComboBoxStyle.DropDown, FlatStyle = FlatStyle.Flat, BackColor = Theme.Input, ForeColor = Theme.Fg,
                Font = Theme.Base, Dock = DockStyle.Fill, Margin = new Padding(Theme.Px(8), Theme.Px(10), 0, 0), MaxLength = 30
            };
            _cat.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveAll(); } };
            g.Controls.Add(_cat, 1, 2);
            g.SetColumnSpan(_cat, 2);

            // daily limit row
            var ll = UI.MakeLabel("Daily limit", Theme.Base, Theme.Fg);
            ll.Margin = new Padding(0, Theme.Px(8), 0, 0);
            ll.Anchor = AnchorStyles.Left;   // label, box and Save share one centre line
            g.Controls.Add(ll, 0, 3);
            var limBox = UI.CentreRow(new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(Theme.Px(8), Theme.Px(8), 0, 0), Anchor = AnchorStyles.Left });
            _limit = UI.MakeTextBox(Theme.Px(84));
            _limit.Margin = new Padding(0, 0, Theme.Px(8), 0);
            _limit.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveAll(); } };
            var limHint = UI.MakeLabel("e.g. 2h. Leave empty for no limit.", Theme.Small, Theme.Muted);
            limHint.Margin = new Padding(0, Theme.Px(4), 0, 0);
            limBox.Controls.Add(_limit); limBox.Controls.Add(limHint);
            g.Controls.Add(limBox, 1, 3);
            // one Save for the name, category and limit (Enter in any of them does the same)
            var saveLim = UI.MakeButton("Save", delegate { SaveAll(); }, false);
            saveLim.Margin = new Padding(0, Theme.Px(8), 0, 0);
            g.Controls.Add(saveLim, 2, 3);

            var head = UI.MakeLabel("Time per day", Theme.Head, Theme.Fg);
            head.Margin = new Padding(0, Theme.Px(16), 0, Theme.Px(4));
            g.Controls.Add(head, 0, 4);
            g.SetColumnSpan(head, 3);

            _days = new SimpleList("Day", "Time") { Dock = DockStyle.Fill, Margin = new Padding(0) };
            _days.SelectedIndexChanged += delegate { PickDay(); };
            g.Controls.Add(_days, 0, 5);
            g.SetColumnSpan(_days, 3);

            // edit row
            var edit = UI.CentreRow(new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(10), 0, 0), Dock = DockStyle.Fill });
            var l1 = UI.MakeLabel("Day", Theme.Base, Theme.Fg); l1.Margin = new Padding(0, Theme.Px(4), Theme.Px(6), 0);
            _day = UI.MakeTextBox(Theme.Px(100)); _day.Text = Fmt.Iso(app.Svc.Today); _day.Margin = new Padding(0, 0, Theme.Px(12), 0);
            var l2 = UI.MakeLabel("Time", Theme.Base, Theme.Fg); l2.Margin = new Padding(0, Theme.Px(4), Theme.Px(6), 0);
            _dur = UI.MakeTextBox(Theme.Px(84)); _dur.Margin = new Padding(0, 0, Theme.Px(8), 0);
            _dur.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SetTime(); } };
            var set = UI.MakeButton("Set", delegate { SetTime(); }, false);
            var delDay = UI.MakeButton("Delete day", delegate { DeleteDay(); }, false);
            edit.Controls.Add(l1); edit.Controls.Add(_day); edit.Controls.Add(l2); edit.Controls.Add(_dur);
            edit.Controls.Add(set); edit.Controls.Add(delDay);
            g.Controls.Add(edit, 0, 6);
            g.SetColumnSpan(edit, 3);

            _hint = UI.MakeLabel("Day as YYYY-MM-DD. Time like 1h 30m, 90m or 1:30. Pick a day above to fill these in.", Theme.Small, Theme.Muted);
            _hint.Margin = new Padding(0, Theme.Px(4), 0, 0);
            g.Controls.Add(_hint, 0, 7);
            g.SetColumnSpan(_hint, 3);

            _titlesHead = UI.MakeLabel("Top window titles", Theme.Head, Theme.Fg);
            _titlesHead.Margin = new Padding(0, Theme.Px(16), 0, Theme.Px(4));
            g.Controls.Add(_titlesHead, 0, 8);
            g.SetColumnSpan(_titlesHead, 3);
            _titles = new SimpleList("Title", "Time") { Dock = DockStyle.Fill, Margin = new Padding(0), Height = Theme.Px(112) };
            g.Controls.Add(_titles, 0, 9);
            g.SetColumnSpan(_titles, 3);

            // bottom row
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, Theme.Px(16), 0, 0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var bl = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            _ignore = UI.MakeButton("Stop tracking", delegate { ToggleIgnore(); }, false);
            bl.Controls.Add(_ignore);
            bl.Controls.Add(UI.MakeButton("Delete all its data…", delegate { DeleteAll(); }, false));
            var close = UI.MakeButton("Close", delegate { Close(); }, false);
            close.Margin = new Padding(0);
            bottom.Controls.Add(bl, 0, 0); bottom.Controls.Add(close, 1, 0);
            g.Controls.Add(bottom, 0, 10);
            g.SetColumnSpan(bottom, 3);

            for (int i = 0; i < 11; i++)
                g.RowStyles.Add(i == 5 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            Controls.Add(g);

            LoadDetail();
            Place(520, _detail.Titles.Count > 0 ? 720 : 600);
            Shown += delegate { _dur.Focus(); };
        }

        void LoadDetail()
        {
            _detail = App.Svc.GetAppDetail(_exe, null, null);
            Text = _detail.Name;
            _name.Text = _detail.Name;
            double total = 0;
            foreach (DayTotal d in _detail.Days) total += d.Seconds;
            _sub.Text = _exe + " · " + Fmt.Dur(total) + " in total" + (_detail.Ignored ? " · not tracked" : "");
            int prevMs, nextMs;
            double msTotal = App.Svc.AppMilestone(_exe, out prevMs, out nextMs);
            _milestone.Set(msTotal, prevMs, nextMs);

            string auto = AutoCat + " (" + _detail.AutoCategory + ")";
            _cat.Items.Clear();
            _cat.Items.Add(auto);
            foreach (string c in App.Svc.AllCategories()) _cat.Items.Add(c);
            _cat.Text = _detail.CategoryIsAuto ? auto : _detail.Category;
            _cat.Select(0, 0);   // setting the text selects it all
            _limit.Text = _detail.LimitSeconds.HasValue ? Fmt.Dur(_detail.LimitSeconds.Value) : "";

            var rows = new List<string[]>(); var keys = new List<string>();
            for (int i = 0; i < _detail.Days.Count && i < 730; i++)
            {
                DayTotal d = _detail.Days[i];
                rows.Add(new[] { Fmt.DayLabel(Fmt.ParseDay(d.Day), true), Fmt.Dur(d.Seconds) });
                keys.Add(d.Day);
            }
            _days.SetRows(rows, keys);

            bool has = _detail.Titles.Count > 0;
            _titlesHead.Visible = has; _titles.Visible = has;
            if (has)
            {
                var tr = new List<string[]>();
                for (int i = 0; i < _detail.Titles.Count && i < 20; i++)
                    tr.Add(new[] { Fmt.Clip(_detail.Titles[i].Title, 90), Fmt.Dur(_detail.Titles[i].Seconds) });
                _titles.SetRows(tr, null);
            }
            _ignore.Text = _detail.Ignored ? "Track again" : "Stop tracking";
        }

        const string AutoCat = "Automatic";

        /// <summary>Saves whichever of the name, category and limit differ from what is stored.</summary>
        public void SaveAll()
        {
            try
            {
                if (_name.Text.Trim() != _detail.Name) App.Svc.Rename(_exe, _name.Text);
                string c = _cat.Text.Trim();
                bool auto = c.Length == 0 || c.StartsWith(AutoCat, StringComparison.OrdinalIgnoreCase);
                if (auto != _detail.CategoryIsAuto || (!auto && c != _detail.Category)) App.Svc.SetCategory(_exe, auto ? "" : c);
                string lim = _limit.Text.Trim();
                if (lim != (_detail.LimitSeconds.HasValue ? Fmt.Dur(_detail.LimitSeconds.Value) : "")) App.Svc.SetLimit(_exe, lim);
                Changed();
            }
            catch (Exception ex)
            {
                Fail(ex);
                App.RefreshAll(true, false);   // an earlier field may have been saved; what was typed stays for a retry
            }
        }

        void PickDay()
        {
            if (_days.SelectedItems.Count == 0) return;
            ListViewItem it = _days.SelectedItems[0];
            _day.Text = (string)it.Tag;
            _dur.Text = it.SubItems[1].Text;
        }

        void Changed()
        {
            LoadDetail();
            App.RefreshAll(true, false);
        }

        void SetTime()
        {
            string day = _day.Text.Trim(), text = _dur.Text.Trim();
            if (text.Length == 0) { MessageBox.Show(this, "Enter a time, for example 1h 30m.", "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            try
            {
                App.Svc.SetUsage(_exe, day, text);
                Changed();
                foreach (ListViewItem it in _days.Items)
                    if ((string)it.Tag == day) { it.Selected = true; it.EnsureVisible(); break; }
            }
            catch (Exception ex) { Fail(ex); }
        }

        void DeleteDay()
        {
            string day = _day.Text.Trim();
            DateTime d;
            if (!Fmt.TryParseDay(day, out d))
            {
                MessageBox.Show(this, "Bad day \"" + day + "\". Use YYYY-MM-DD.", "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show(this, "Delete " + _detail.Name + " time on " + Fmt.DayLabel(d, true) + "?", "Delete day",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { App.Svc.DeleteUsage(_exe, day); _dur.Text = ""; Changed(); }
            catch (Exception ex) { Fail(ex); }
        }

        void ToggleIgnore()
        {
            try { App.Svc.SetIgnored(_exe, !_detail.Ignored); Changed(); }
            catch (Exception ex) { Fail(ex); }
        }

        void DeleteAll()
        {
            if (MessageBox.Show(this, "Permanently delete ALL recorded time for " + _detail.Name + "?", "Delete data",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try { App.Svc.DeleteUsage(_exe, null); App.RefreshAll(true, false); Close(); }
            catch (Exception ex) { Fail(ex); }
        }
    }

    static class DialogUi
    {
        public static Label Note(string text, int maxWidthPx)
        {
            var l = UI.MakeLabel(text, Theme.Small, Theme.Muted);
            l.MaximumSize = new Size(maxWidthPx, 0);
            return l;
        }

        public static TableLayoutPanel Buttons(Control left, Button close)
        {
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, Theme.Px(14), 0, 0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            if (left != null) bottom.Controls.Add(left, 0, 0);
            close.Margin = new Padding(0);
            bottom.Controls.Add(close, 1, 0);
            return bottom;
        }

        /// <summary>Label/value rows for the records and recap windows. Returns the value's label (to make it a <see cref="Link"/>).</summary>
        public static Label Fact(TableLayoutPanel g, ref int row, string label, string value)
        {
            var l = UI.MakeLabel(label, Theme.Base, Theme.Muted);
            l.Margin = new Padding(0, Theme.Px(5), Theme.Px(16), Theme.Px(5));
            var v = UI.MakeLabel(value, new Font(Theme.Base, FontStyle.Bold), Theme.Fg);
            v.Margin = new Padding(0, Theme.Px(5), 0, Theme.Px(5));
            v.MaximumSize = new Size(Theme.Px(380), 0);
            g.Controls.Add(l, 0, row); g.Controls.Add(v, 1, row);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            row++;
            return v;
        }

        /// <summary>Make a label act as a link (a day that opens in the main window): the hand cursor, the accent colour
        /// under the mouse, and a click.</summary>
        public static void Link(Label l, Action click)
        {
            Color normal = l.ForeColor;
            l.Cursor = Cursors.Hand;
            l.MouseEnter += delegate { l.ForeColor = Theme.Accent; };
            l.MouseLeave += delegate { l.ForeColor = normal; };
            l.Click += delegate { click(); };
        }

    }

    /// <summary>
    /// The shape of the small Insights lists: a note, an optional period switch (<see cref="RangePicker"/>: it opens on the
    /// main window's period), a list (or a line saying there's nothing yet) and Close. A subclass passes its columns and
    /// fills the list in <see cref="Fill"/>; it calls <see cref="Refill"/> and Place at the end of its constructor.
    /// </summary>
    public abstract class ListDialog : DialogBase
    {
        readonly RangePicker _range;   // null: no period switch
        readonly SimpleList _list;
        readonly Label _empty;

        public SimpleList List { get { return _list; } }
        public string EmptyText { get { return _empty.Visible ? _empty.Text : ""; } }

        protected ListDialog(MainForm app, string title, string note, bool periods, string[] columns, int[] widths, string emptyText)
            : base(app, title)
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Note(note, Theme.Px(560)), 0, 0);
            if (periods)
            {
                _range = new RangePicker(app) { Margin = new Padding(0, Theme.Px(10), 0, 0) };
                _range.Changed += Refill;
            }
            g.Controls.Add(_range != null ? (Control)_range : new Label { AutoSize = true, Margin = new Padding(0) }, 0, 1);   // keeps the rows in place
            _empty = UI.MakeLabel(emptyText, Theme.Base, Theme.Muted);
            _empty.Margin = new Padding(0, Theme.Px(10), 0, 0);
            g.Controls.Add(_empty, 0, 2);
            _list = new SimpleList(columns, widths) { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            g.Controls.Add(_list, 0, 3);
            g.Controls.Add(DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 4);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
        }

        /// <summary>Show the period at this index of <see cref="Period.All"/> (ignored without a switch). The main window
        /// stays as it is: only a click on the switch moves it.</summary>
        public void Pick(int range)
        {
            if (_range != null) _range.SetPeriod(Period.All[Math.Max(0, Math.Min(range, Period.All.Length - 1))].Key);
            Refill();
        }

        /// <summary>The period switch (null without one).</summary>
        public RangePicker Range { get { return _range; } }

        /// <summary>Fill the list again for the period shown.</summary>
        protected void Refill()
        {
            if (_range == null) Fill(null, null);
            else Fill(_range.Start, _range.End);
        }

        /// <summary>Fill the list for these days (start null: from the first day; both null without a switch), through
        /// <see cref="SetRows"/>.</summary>
        protected abstract void Fill(string start, string end);

        /// <summary>The rows (keys: one per row, or null); none shows the empty line instead.</summary>
        protected void SetRows(List<string[]> rows, List<string> keys)
        {
            _list.SetRows(rows, keys);
            _empty.Visible = rows.Count == 0;
        }
    }

    /// <summary>
    /// The Today / 7 days / 30 days / All time switch for the stats pages: the same pill as everywhere else. One period
    /// across the app: it opens on the main window's period (a past day the main window shows: no pill lit, the day
    /// beside it), and a click on it moves the main window too, so Back shows the same period.
    /// </summary>
    public sealed class RangePicker : FlowLayoutPanel
    {
        readonly MainForm _app;
        readonly Segmented _seg;
        readonly Label _dayLabel;
        DateTime _day;
        /// <summary>A <see cref="Period"/> key, or "day": the past day the main window showed when the page opened.</summary>
        public string Mode { get; private set; }
        /// <summary>Raised when the user picks a period (not when it is set in code).</summary>
        public event Action Changed;

        public RangePicker(MainForm app)
        {
            _app = app;
            AutoSize = true; WrapContents = false; Margin = new Padding(0, 0, 0, Theme.Px(10));
            _seg = new Segmented(Period.Labels()) { Margin = new Padding(0) };
            _dayLabel = UI.MakeLabel("", Theme.Base, Theme.Fg);
            _dayLabel.Visible = false;
            _seg.SizeChanged += delegate { PlaceDay(); };
            _seg.Picked += delegate(int i)
            {
                SetPeriod(Period.All[i].Key);
                _app.PickRange(Mode);
                var h = Changed; if (h != null) h();
            };
            Controls.Add(_seg);
            Controls.Add(_dayLabel);
            string m = app.Mode;
            _day = app.Day;
            Mode = m == "day" ? "day" : Period.IndexOf(m) >= 0 ? m : Period.All[0].Key;
            ShowMode();
        }

        /// <summary>Show this period (a <see cref="Period"/> key) without moving the main window.</summary>
        public void SetPeriod(string key)
        {
            if (Period.IndexOf(key) < 0) throw new ArgumentException("no period " + key);
            Mode = key;
            ShowMode();
        }

        /// <summary>The pill itself (tests click it with Pick).</summary>
        public Segmented Switch { get { return _seg; } }

        /// <summary>Where the period shown sits in <see cref="Period.All"/>; -1 for a past day.</summary>
        public int Index { get { return Period.IndexOf(Mode); } }

        // the day sits beside the pill, centred on it
        void PlaceDay() { _dayLabel.Margin = new Padding(Theme.Px(14), Math.Max(0, (_seg.Height - _dayLabel.PreferredHeight) / 2), 0, 0); }

        void ShowMode()
        {
            bool day = Mode == "day";
            _seg.Selected = day ? -1 : Period.IndexOf(Mode);
            _dayLabel.Text = day ? Fmt.DayLabel(_day, _day.Year != _app.Svc.Today.Year) : "";
            _dayLabel.Visible = day;
            PlaceDay();
        }

        public string Start { get { return Mode == "day" ? Fmt.Iso(_day) : Period.Find(Mode).Start(_app.Svc.Today); } }
        public string End { get { return Mode == "day" ? Fmt.Iso(_day) : Period.Find(Mode).End(_app.Svc.Today); } }
    }

    static class Ui3
    {
        public static Label Head(string text)
        {
            var l = UI.MakeLabel(text, Theme.Head, Theme.Fg);
            l.Margin = new Padding(0, Theme.Px(10), 0, Theme.Px(4));
            return l;
        }

        public static ComboBox Combo(bool editable, int widthPx)
        {
            return new ThemedCombo
            {
                DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Input, ForeColor = Theme.Fg, Font = Theme.Base, Width = widthPx, MaxDropDownItems = 16,
                Margin = new Padding(0, Theme.Px(1), Theme.Px(8), 0)
            };
        }

        public static string Count(double v) { return Math.Round(v).ToString("#,0", CultureInfo.CurrentCulture); }

        public static string Distance(double mm)
        {
            if (RegionInfo.CurrentRegion.IsMetric) return mm >= 1e6 ? (mm / 1e6).ToString("0.00", CultureInfo.CurrentCulture) + " km" : Count(mm / 1000) + " m";
            double ft = mm / 304.8;
            return ft >= 5280 ? (ft / 5280).ToString("0.00", CultureInfo.CurrentCulture) + " miles" : Count(ft) + " ft";
        }

        /// <summary>Sequential colour (one hue, light to dark) for heatmaps.</summary>
        public static Color Heat(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Theme.Blend(Theme.Accent, Theme.Bg, 0.10 + 0.90 * t);
        }
    }

}
