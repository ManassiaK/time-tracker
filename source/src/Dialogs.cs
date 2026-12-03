using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>Shared look and behaviour for the small windows opened from the main one.</summary>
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
            _name.Margin = new Padding(Theme.Px(8), 0, Theme.Px(8), 0);
            _name.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveName(); } };
            g.Controls.Add(_name, 1, 0);
            var save = UI.MakeButton("Save", delegate { SaveName(); }, false);
            save.Margin = new Padding(0);
            g.Controls.Add(save, 2, 0);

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
            _cat = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown, FlatStyle = FlatStyle.Flat, BackColor = Theme.Input, ForeColor = Theme.Fg,
                Font = Theme.Base, Dock = DockStyle.Fill, Margin = new Padding(Theme.Px(8), Theme.Px(10), Theme.Px(8), 0), MaxLength = 30
            };
            _cat.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveCategory(); } };
            g.Controls.Add(_cat, 1, 2);
            var saveCat = UI.MakeButton("Save", delegate { SaveCategory(); }, false);
            saveCat.Margin = new Padding(0, Theme.Px(10), 0, 0);
            g.Controls.Add(saveCat, 2, 2);

            // daily limit row
            var ll = UI.MakeLabel("Daily limit", Theme.Base, Theme.Fg);
            ll.Margin = new Padding(0, Theme.Px(10), 0, 0);
            g.Controls.Add(ll, 0, 3);
            var limBox = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(Theme.Px(8), Theme.Px(8), 0, 0) };
            _limit = UI.MakeTextBox(Theme.Px(84));
            _limit.Margin = new Padding(0, 0, Theme.Px(8), 0);
            _limit.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveLimit(); } };
            var limHint = UI.MakeLabel("e.g. 2h. Leave empty for no limit.", Theme.Small, Theme.Muted);
            limHint.Margin = new Padding(0, Theme.Px(4), 0, 0);
            limBox.Controls.Add(_limit); limBox.Controls.Add(limHint);
            g.Controls.Add(limBox, 1, 3);
            var saveLim = UI.MakeButton("Set", delegate { SaveLimit(); }, false);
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
            var edit = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(10), 0, 0), Dock = DockStyle.Fill };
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

        void SaveCategory()
        {
            string c = _cat.Text.Trim();
            try { App.Svc.SetCategory(_exe, c.StartsWith(AutoCat, StringComparison.OrdinalIgnoreCase) ? "" : c); Changed(); }
            catch (Exception ex) { Fail(ex); }
        }

        void SaveLimit()
        {
            try { App.Svc.SetLimit(_exe, _limit.Text.Trim()); Changed(); }
            catch (Exception ex) { Fail(ex); }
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

        void SaveName()
        {
            try { App.Svc.Rename(_exe, _name.Text); Changed(); }
            catch (Exception ex) { Fail(ex); }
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

    public sealed class SettingsDialog : DialogBase
    {
        TextBox _idle;
        Toggle _titles, _auto;
        /// <summary>"Time Tracker 2026.12.3" at the bottom.</summary>
        public Label VersionLabel { get; private set; }
        int _idleSaved;

        public SettingsDialog(MainForm app) : base(app, "Settings")
        {
            SettingsView s = app.Svc.GetSettings();
            _idleSaved = s.IdleMinutes;
            var g = Grid(2);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            int row = 0;

            _idle = UI.MakeTextBox(Theme.Px(56));
            _idle.Text = s.IdleMinutes.ToString(Fmt.Inv);
            _idle.TextAlign = HorizontalAlignment.Right;
            _idle.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveIdle(); } };
            _idle.Leave += delegate { SaveIdle(); };
            AddSetting(g, ref row, "Pause when away (minutes)",
                "Stop counting after this many minutes without keyboard, mouse or controller input. 0 = never.", _idle);

            _titles = new Toggle { Checked = s.TrackTitles, BackColor = Theme.Bg };
            _titles.CheckedChanged += delegate { Save(null, _titles.Checked, null); };
            AddSetting(g, ref row, "Track window titles", "Also record tab / document titles. Applies from now on.", _titles);

            _auto = new Toggle { Checked = s.Autostart, BackColor = Theme.Bg };
            _auto.CheckedChanged += delegate { Save(null, null, _auto.Checked); };
            AddSetting(g, ref row, "Start with Windows", "Launch quietly in the tray when you sign in.", _auto);

            Settings s2 = app.Svc.Store.GetSettings();
            var size = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Input, ForeColor = Theme.Fg, Font = Theme.Base, Width = Theme.Px(96) };
            int[] scales = Service.UiScales;
            int cur = Array.IndexOf(scales, s2.UiScale);
            foreach (int p in scales) size.Items.Add(p + "%");
            if (cur < 0) { size.Items.Add(s2.UiScale + "%"); cur = size.Items.Count - 1; }   // a value typed into settings.ini by hand
            size.SelectedIndex = cur;
            size.SelectedIndexChanged += delegate
            {
                if (size.SelectedIndex < scales.Length) Save2(delegate { App.Svc.SetUiScale(scales[size.SelectedIndex]); });
            };
            AddSetting(g, ref row, "Window size", "Make text and controls bigger or smaller (on top of Windows' display scaling). The window redraws at the new size.", size);

            var dayStart = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Input, ForeColor = Theme.Fg, Font = Theme.Base, Width = Theme.Px(96) };
            for (int h = 0; h <= 6; h++) dayStart.Items.Add(Fmt.HourLabel(h, false));
            dayStart.SelectedIndex = Math.Max(0, Math.Min(6, s2.DayStartHour));
            dayStart.SelectedIndexChanged += delegate { Save2(delegate { App.Svc.UpdateSettings2(dayStart.SelectedIndex, null, null, null, null, null); }); };
            AddSetting(g, ref row, "New day starts at", "Late nights count toward the day before, until this time. Applies from now on.", dayStart);

            // night hours: [Off | 12 AM..11 PM] to [12 AM..11 PM]
            Func<ComboBox> hourCombo = () => new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Input, ForeColor = Theme.Fg, Font = Theme.Base, Width = Theme.Px(86), Margin = new Padding(0) };
            ComboBox nFrom = hourCombo(), nTo = hourCombo();
            nFrom.Items.Add("Off");
            for (int h = 0; h < 24; h++) { nFrom.Items.Add(Fmt.HourLabel(h, false)); nTo.Items.Add(Fmt.HourLabel(h, false)); }
            nFrom.SelectedIndex = s2.NightStart < 0 ? 0 : s2.NightStart + 1;
            nTo.SelectedIndex = Math.Max(0, Math.Min(23, s2.NightEnd));
            nTo.Enabled = s2.NightStart >= 0;
            var toLabel = UI.MakeLabel("to", Theme.Base, Theme.Muted);
            toLabel.Margin = new Padding(Theme.Px(6), Theme.Px(4), Theme.Px(6), 0);
            var night = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), BackColor = Theme.Bg };
            night.Controls.Add(nFrom); night.Controls.Add(toLabel); night.Controls.Add(nTo);
            bool settingNight = false;
            EventHandler nightChanged = delegate
            {
                if (settingNight) return;
                int from = nFrom.SelectedIndex - 1, to = nTo.SelectedIndex;
                nTo.Enabled = from >= 0;
                if (from >= 0 && from == to)
                {
                    settingNight = true; nTo.SelectedIndex = (to + 8) % 24; settingNight = false;   // keep start and end apart
                    to = nTo.SelectedIndex;
                }
                Save2(delegate { App.Svc.SetNightHours(from, to); });
            };
            nFrom.SelectedIndexChanged += nightChanged;
            nTo.SelectedIndexChanged += nightChanged;
            AddSetting(g, ref row, "Night hours on the chart", "Shown narrower on today's chart and timeline, so the rest of the day gets more room. Time you use in them still shows.", night);

            var media = new Toggle { Checked = s2.MediaActive, BackColor = Theme.Bg };
            media.CheckedChanged += delegate { Save2(delegate { App.Svc.UpdateSettings2(null, media.Checked, null, null, null, null); }); };
            AddSetting(g, ref row, "Media keeps me active", "Don't pause while the app in front is playing sound or is full-screen (videos, games).", media);

            var sites = new Toggle { Checked = s2.TrackSites, BackColor = Theme.Bg };
            sites.CheckedChanged += delegate { Save2(delegate { App.Svc.UpdateSettings2(null, null, sites.Checked, null, null, null); }); };
            AddSetting(g, ref row, "Track websites", "Time per site (YouTube, Reddit…), read from browser tab titles.", sites);

            var docs = new Toggle { Checked = s2.TrackDocs, BackColor = Theme.Bg };
            docs.CheckedChanged += delegate { Save2(delegate { App.Svc.UpdateSettings2(null, null, null, docs.Checked, null, null); }); };
            AddSetting(g, ref row, "Track documents", "Which files you work on in Word, Excel, VS Code and similar.", docs);

            var input = new Toggle { Checked = s2.InputStats, BackColor = Theme.Bg };
            input.CheckedChanged += delegate { Save2(delegate { App.Svc.UpdateSettings2(null, null, null, null, input.Checked, null); }); };
            AddSetting(g, ref row, "Keyboard & mouse stats", "Count keys, clicks, scrolls and mouse distance (never what you type). Some antivirus tools flag this kind of counting.", input);

            var summary = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Input, ForeColor = Theme.Fg, Font = Theme.Base, Width = Theme.Px(96) };
            int[] hours = { -1, 18, 19, 20, 21, 22, 23 };
            foreach (int h in hours) summary.Items.Add(h < 0 ? "Off" : Fmt.HourLabel(h, false));
            summary.SelectedIndex = Math.Max(0, Array.IndexOf(hours, s2.SummaryHour));
            summary.SelectedIndexChanged += delegate { Save2(delegate { App.Svc.UpdateSettings2(null, null, null, null, null, hours[summary.SelectedIndex]); }); };
            AddSetting(g, ref row, "End-of-day summary", "A notification with today's total, top apps and limits.", summary);

            var party = new Toggle { Checked = App.Svc.Celebrate, BackColor = Theme.Bg };
            party.CheckedChanged += delegate { Save2(delegate { App.Svc.SetCelebrate(party.Checked); }); };
            AddSetting(g, ref row, "Celebrations", "A burst of confetti in the window when you level up or earn a badge.", party);

            var rules = UI.MakeButton("Title rules…", delegate { App.OpenRules(); }, false);
            AddSetting(g, ref row, "Title rules", "Count time by window title, e.g. YouTube in Chrome as Entertainment.", rules);

            var backups = UI.MakeButton("Backups…", delegate { App.OpenBackups(); }, false);
            AddSetting(g, ref row, "Backups", "Your data is copied automatically once a day; the last " + UsageStore.KeepBackups + " days are kept.", backups);

            var ignored = new List<AppTotal>();
            foreach (AppTotal a in s.IgnoredApps)
                if (a.Exe != "lockapp.exe" && a.Exe != "logonui.exe") ignored.Add(a);
            if (ignored.Count > 0)
            {
                var sep = new Panel { Height = 1, Dock = DockStyle.Fill, BackColor = Theme.Grid, Margin = new Padding(0, Theme.Px(10), 0, Theme.Px(10)) };
                g.Controls.Add(sep, 0, row); g.SetColumnSpan(sep, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
                var nt = UI.MakeLabel("Not tracked", Theme.Head, Theme.Fg);
                g.Controls.Add(nt, 0, row); g.SetColumnSpan(nt, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
                foreach (AppTotal a in ignored)
                {
                    string exe = a.Exe;
                    var l = UI.MakeLabel(Fmt.Clip(a.Name, 30) + "  (" + a.Exe + ")", Theme.Base, Theme.Fg);
                    l.Anchor = AnchorStyles.Left;
                    var b = UI.MakeButton("Track again", delegate { Untrack(exe); }, false);
                    b.Margin = new Padding(0, Theme.Px(2), 0, Theme.Px(2));
                    g.Controls.Add(l, 0, row); g.Controls.Add(b, 1, row);
                    g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
                }
            }

            var line = new Panel { Height = 1, Dock = DockStyle.Fill, BackColor = Theme.Grid, Margin = new Padding(0, Theme.Px(12), 0, Theme.Px(12)) };
            g.Controls.Add(line, 0, row); g.SetColumnSpan(line, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;

            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var bl = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            bl.Controls.Add(UI.MakeButton("Export CSV…", delegate { App.ExportCsv(this); }, false));
            bl.Controls.Add(UI.MakeButton("Delete all data…", delegate { ClearAll(); }, false));
            var close = UI.MakeButton("Close", delegate { Close(); }, false);
            close.Margin = new Padding(0);
            bottom.Controls.Add(bl, 0, 0); bottom.Controls.Add(close, 1, 0);
            g.Controls.Add(bottom, 0, row); g.SetColumnSpan(bottom, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;

            VersionLabel = UI.MakeLabel("Time Tracker " + Release.Version, Theme.Small, Theme.Muted);
            VersionLabel.Margin = new Padding(0, Theme.Px(10), 0, 0);
            g.Controls.Add(VersionLabel, 0, row); g.SetColumnSpan(VersionLabel, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;

            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // absorbs spare height
            Controls.Add(g);
            g.AutoScroll = true;
            Rectangle wa = Screen.FromControl(app).WorkingArea;
            Place(620, Math.Min((int)(wa.Height / Theme.S) - 40, 950 + 34 * ignored.Count + (ignored.Count > 0 ? 50 : 0)));
        }

        static void AddSetting(TableLayoutPanel g, ref int row, string title, string desc, Control widget)
        {
            var box = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(6), 0, Theme.Px(6)) };
            box.Controls.Add(UI.MakeLabel(title, Theme.Base, Theme.Fg));
            var d = UI.MakeLabel(desc, Theme.Small, Theme.Muted);
            d.AutoSize = true;
            d.MaximumSize = new Size(Theme.Px(370), 0);
            box.Controls.Add(d);
            g.Controls.Add(box, 0, row);
            widget.Anchor = AnchorStyles.Right;
            widget.Margin = new Padding(Theme.Px(12), 0, 0, 0);
            g.Controls.Add(widget, 1, row);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            row++;
        }

        void Save2(Action a)
        {
            try { a(); App.RefreshAll(true, false); }
            catch (Exception ex) { Fail(ex); }
        }

        void Save(int? idle, bool? titles, bool? autostart)
        {
            try
            {
                App.Svc.UpdateSettings(idle, titles, autostart);
                if (idle.HasValue) _idleSaved = idle.Value;
                App.RefreshAll(false, false);
            }
            catch (Exception ex)
            {
                Fail(ex);
                SettingsView s = App.Svc.GetSettings();   // show what is really stored
                _titles.SetSilently(s.TrackTitles);
                _auto.SetSilently(s.Autostart);
                _idle.Text = s.IdleMinutes.ToString(Fmt.Inv);
                _idleSaved = s.IdleMinutes;
            }
        }

        void SaveIdle()
        {
            if (IsDisposed) return;
            int v;
            if (!int.TryParse(_idle.Text.Trim(), System.Globalization.NumberStyles.Integer, Fmt.Inv, out v) || v < 0 || v > 240)
            {
                _idle.Text = _idleSaved.ToString(Fmt.Inv);
                MessageBox.Show(this, "Enter a whole number of minutes (0 to 240).", "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (v != _idleSaved) Save(v, null, null);
        }

        void Untrack(string exe)
        {
            try
            {
                App.Svc.SetIgnored(exe, false);
                App.RefreshAll(false, false);
                Close();
                App.OpenSettings();
            }
            catch (Exception ex) { Fail(ex); }
        }

        void ClearAll()
        {
            if (MessageBox.Show(this, "Permanently delete ALL recorded usage? This cannot be undone.", "Delete all data",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try { App.Svc.ClearAll(); App.RefreshAll(true, false); }
            catch (Exception ex) { Fail(ex); }
        }
    }
}
