using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>One row of Settings: its tab, the title, the line under it and the control on the right.</summary>
    public sealed class SettingRow
    {
        public string Group, Title, Text;
        public Control Control;
    }

    public sealed class SettingsDialog : DialogBase
    {
        /// <summary>Every row, in the order built (shown grouped by tab): tests and tools read it.</summary>
        public readonly List<SettingRow> Rows = new List<SettingRow>();
        TextBox _idle;
        Toggle _titles, _auto;
        /// <summary>"Time Tracker 2026.12.3" at the bottom.</summary>
        public Label VersionLabel { get; private set; }
        /// <summary>"Update now", only there when the daily check found a newer version.</summary>
        public Button UpdateButton { get; private set; }
        /// <summary>"Uninstall...", only in the copy the setup installed.</summary>
        public Button UninstallButton { get; private set; }
        /// <summary>"Export CSV...", on the Data tab.</summary>
        public Button ExportButton { get; private set; }

        // The download outlives the page: leaving Settings (or closing the window) while it runs must not lose it, and
        // coming back must not start a second one. So its state is the program's, and each page shows it.
        static string _updateState = UpdateNow;
        const string UpdateNow = "Update now", Downloading = "Downloading...", SetupOpen = "Setup is open";
        static SettingsDialog _latest;   // the page to show it on, if it is still there
        /// <summary>What asks for the newest version once more, what fetches the setup and what opens it (the tests put their own here).</summary>
        public static Action<Service> CheckAgain = Updater.Check;
        public static Func<UpdateInfo, string> GetSetup = Updater.Download;
        public static Action<string> OpenSetup = Updater.RunSetup;

        void ShowUpdateState()
        {
            UpdateButton.Text = _updateState;
            UpdateButton.Enabled = _updateState != Downloading;
        }

        static void SetUpdateState(string state)
        {
            _updateState = state;
            if (_latest != null && !_latest.IsDisposed && _latest.UpdateButton != null) _latest.ShowUpdateState();
        }

        /// <summary>Downloads the new setup on a worker thread, then opens it (it closes this copy and replaces it).</summary>
        static void StartUpdate(Service svc, UpdateInfo u)
        {
            if (_updateState == Downloading) return;
            SetUpdateState(Downloading);
            System.Threading.SynchronizationContext ui = System.Threading.SynchronizationContext.Current;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Exception problem = null;
                string path = null;
                // the version on the button can be a day old: a release since then is the one to get (and the only one still online)
                try { CheckAgain(svc); } catch (Exception ex) { Log.Info("looking for the newest version failed: " + ex.Message); }
                try { path = GetSetup(svc.AvailableUpdate ?? u); } catch (Exception ex) { problem = ex; }
                try
                {
                    ui.Post(delegate
                    {
                        try
                        {
                            if (problem != null) throw problem;
                            OpenSetup(path);
                            SetUpdateState(SetupOpen);
                        }
                        catch (Exception ex)
                        {
                            SetUpdateState(UpdateNow);
                            Form over = _latest != null && !_latest.IsDisposed ? _latest : null;
                            if (!(ex is UserException)) Log.Error("the update failed", ex);
                            Msg.Show(over, ex is UserException ? ex.Message : "The update didn't work:\n" + ex.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                    }, null);
                }
                catch (Exception ex) { Log.Error("could not reach the UI thread", ex); }
            });
        }
        int _idleSaved;
        /// <summary>The headings, in order.</summary>
        public static readonly string[] Groups = { "Tracking", "Display", "Notifications", "General", "Data" };
        /// <summary>The tab switch at the top: one tab per group.</summary>
        public Segmented Tabs { get; private set; }
        Action<int> _show;
        /// <summary>Switches to a tab (0 = Tracking ... 4 = Data), as a click on it does.</summary>
        public void ShowTab(int tab) { Tabs.Selected = tab; _show(tab); }
        /// <summary>The tab "Update now" is on.</summary>
        const string UpdateGroup = "General";
        /// <summary>Switches to the tab with "Update now" (MainForm.OpenUpdate).</summary>
        public void ShowUpdate() { ShowTab(Array.IndexOf(Groups, UpdateGroup)); }
        static int _lastTab;   // Settings reopens on the tab used last (for this run of the app)

        public SettingsDialog(MainForm app) : base(app, "Settings")
        {
            SettingsView s = app.Svc.GetSettings();
            _idleSaved = s.IdleMinutes;
            var g = Grid(1);
            g.SuspendLayout();   // lay out once, when every row is in
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            int row = 0;
            // a choice that acts at once: a tonal pill
            Func<int, ThemedCombo> pick = w => new ThemedCombo { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Font = Theme.Base, Width = Theme.Px(w), Margin = new Padding(0), Tonal = true };
            // one add() per row, in any order; each tab shows its group's rows (the Rows list is the data)
            Action<string, string, string, Control> add = (grp, title, desc, w) => Rows.Add(new SettingRow { Group = grp, Title = title, Text = desc, Control = w });

            _idle = UI.MakeTextBox(Theme.Px(56));
            _idle.Text = s.IdleMinutes.ToString(Fmt.Inv);
            _idle.TextAlign = HorizontalAlignment.Right;
            _idle.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveIdle(); } };
            _idle.Leave += delegate { SaveIdle(); };
            add("Tracking", "Pause when away (minutes)",
                "Stops counting when you aren't at the PC. 0 = never.", _idle);

            _titles = new Toggle { Checked = s.TrackTitles };
            _titles.CheckedChanged += delegate { Save(null, _titles.Checked, null); };
            add("Tracking", "Track window titles", "Also saves the names of tabs and documents, from now on.", _titles);

            _auto = new Toggle { Checked = s.Autostart };
            _auto.CheckedChanged += delegate { Save(null, null, _auto.Checked); };
            add("General", "Start with Windows", "Starts quietly in the tray when you sign in.", _auto);

            Settings s2 = app.Svc.Store.GetSettings();
            var size = pick(96);
            int[] scales = Service.UiScales;
            int cur = Array.IndexOf(scales, s2.UiScale);
            foreach (int p in scales) size.Items.Add(p + "%");
            if (cur < 0) { size.Items.Add(s2.UiScale + "%"); cur = size.Items.Count - 1; }   // a value typed into settings.ini by hand
            size.SelectedIndex = cur;
            size.SelectedIndexChanged += delegate
            {
                if (size.SelectedIndex < scales.Length) Save2(delegate { App.Svc.SetUiScale(scales[size.SelectedIndex]); });
            };
            add("Display", "Window size", "Makes text and controls bigger or smaller.", size);

            var dayStart = pick(96);
            for (int h = 0; h <= 6; h++) dayStart.Items.Add(Fmt.HourLabel(h, false));
            dayStart.SelectedIndex = Math.Max(0, Math.Min(6, s2.DayStartHour));
            dayStart.SelectedIndexChanged += delegate { Save2(delegate { App.Svc.UpdateSettings2(dayStart.SelectedIndex, null, null, null, null, null); }); };
            add("Tracking", "New day starts at", "Late nights count toward the day before, from now on.", dayStart);

            // night hours: [Off | 12 AM..11 PM] to [12 AM..11 PM]
            ComboBox nFrom = pick(92), nTo = pick(92);
            nFrom.Items.Add("Off");
            for (int h = 0; h < 24; h++) { nFrom.Items.Add(Fmt.HourLabel(h, false)); nTo.Items.Add(Fmt.HourLabel(h, false)); }
            nFrom.SelectedIndex = s2.NightStart < 0 ? 0 : s2.NightStart + 1;
            nTo.SelectedIndex = Math.Max(0, Math.Min(23, s2.NightEnd));
            nTo.Enabled = s2.NightStart >= 0;
            var toLabel = UI.MakeLabel("to", Theme.Base, Theme.Muted);
            toLabel.Margin = new Padding(Theme.Px(6), 0, Theme.Px(6), 0);
            toLabel.Paint += (o, e) =>   // Windows draws a disabled label embossed
            {
                if (toLabel.Enabled) return;
                e.Graphics.Clear(Theme.Surface1);
                TextRenderer.DrawText(e.Graphics, toLabel.Text, toLabel.Font, toLabel.ClientRectangle, Theme.Blend(Theme.Muted, Theme.Surface1, 0.45), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            var night = UI.CentreRow(new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) });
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
            var fit = new Toggle { Checked = s2.FitHours };
            night.Enabled = !s2.FitHours;
            fit.CheckedChanged += delegate { Save2(delegate { App.Svc.SetFitHours(fit.Checked); }); night.Enabled = !App.Svc.Store.GetSettings().FitHours; };
            add("Display", "Fit the chart to your hours", "Gives the room to the hours you used and folds up the rest.", fit);
            add("Display", "Night hours on the chart", "Shown narrower while the chart isn't fitted.", night);

            var media = new Toggle { Checked = s2.MediaActive };
            media.CheckedChanged += delegate { Save2(delegate { App.Svc.UpdateSettings2(null, media.Checked, null, null, null, null); }); };
            Rows.Insert(1, new SettingRow { Group = "Tracking", Title = "Media keeps me active", Text = "Doesn't pause during videos and full-screen games.", Control = media });   // right under "Pause when away"

            var sites = new Toggle { Checked = s2.TrackSites };
            sites.CheckedChanged += delegate { Save2(delegate { App.Svc.UpdateSettings2(null, null, sites.Checked, null, null, null); }); };
            add("Tracking", "Track websites", "Time per site, like YouTube. Full addresses are not kept.", sites);

            var docs = new Toggle { Checked = s2.TrackDocs };
            docs.CheckedChanged += delegate { Save2(delegate { App.Svc.UpdateSettings2(null, null, null, docs.Checked, null, null); }); };
            add("Tracking", "Track documents", "Files you work on in Word, Excel, VS Code and similar.", docs);

            var input = new Toggle { Checked = s2.InputStats };
            input.CheckedChanged += delegate { Save2(delegate { App.Svc.UpdateSettings2(null, null, null, null, input.Checked, null); }); };
            add("Tracking", "Keyboard & mouse stats", "Counts keys, clicks and mouse distance, never what you type.", input);

            var summary = pick(96);
            int[] hours = { -1, 18, 19, 20, 21, 22, 23 };
            foreach (int h in hours) summary.Items.Add(h < 0 ? "Off" : Fmt.HourLabel(h, false));
            summary.SelectedIndex = Math.Max(0, Array.IndexOf(hours, s2.SummaryHour));
            summary.SelectedIndexChanged += delegate { Save2(delegate { App.Svc.UpdateSettings2(null, null, null, null, null, hours[summary.SelectedIndex]); }); };
            add("Notifications", "End-of-day summary", "Today's total, top apps and limits.", summary);

            var brk = pick(96);
            int[] brkMins = Service.BreakReminderChoices;
            foreach (int m in brkMins) brk.Items.Add(m == 0 ? "Off" : Fmt.Dur(m * 60));
            brk.SelectedIndex = Math.Max(0, Array.IndexOf(brkMins, App.Svc.BreakReminder));
            brk.SelectedIndexChanged += delegate { Save2(delegate { App.Svc.SetBreakReminder(brkMins[brk.SelectedIndex]); }); };
            add("Notifications", "Break reminder", "One quiet notification after this long without a break.", brk);

            Action<string, bool, string, string> notify = (key, on, title, text) =>
            {
                var t = new Toggle { Checked = on };
                t.CheckedChanged += delegate { Save2(delegate { App.Svc.SetNotify(key, t.Checked); }); };
                add("Notifications", title, text, t);
            };
            notify("recap", s2.NotifyRecap, "Weekly recap", "Last week on Monday mornings, and your year once a year.");
            notify("milestones", s2.NotifyMilestones, "App milestones", "When an app passes 10, 20, 50, 100… hours in all.");
            notify("game", s2.NotifyGame, "Levels and badges", "When you level up or earn a badge.");

            var party = new Toggle { Checked = App.Svc.Celebrate };
            party.CheckedChanged += delegate { Save2(delegate { App.Svc.SetCelebrate(party.Checked); }); };
            add("Display", "Celebrations", "Confetti when you level up or earn a badge.", party);


            // your data: everything you do with the files is on this tab, and only here (title rules are in Tools, with limits)
            var backups = UI.MakeButton("Backups", delegate { App.Open("backups", true); }, false);
            add("Data", "Backups", "Copied once a day. Restore one, or keep an extra copy elsewhere.", backups);
            ExportButton = UI.MakeButton("Export CSV…", delegate { App.ExportCsv(this); }, false);
            add("Data", "Export to CSV", "Every app's time per day, for a spreadsheet.", ExportButton);
            var folder = UI.MakeButton("Open folder", delegate { App.OpenDataFolder(); }, false);
            add("Data", "Data folder", "Your time and settings, as plain text files on this PC.", folder);
            var titles = pick(110);
            int[] titleMonths = Service.TitleMonthsChoices;
            foreach (int m in titleMonths) titles.Items.Add(m == 0 ? "Always" : m == 1 ? "1 month" : m + " months");
            titles.SelectedIndex = Math.Max(0, Array.IndexOf(titleMonths, App.Svc.TitleMonths));
            titles.SelectedIndexChanged += delegate
            {
                int now = Math.Max(0, Array.IndexOf(titleMonths, App.Svc.TitleMonths)), months = titleMonths[titles.SelectedIndex];
                if (titles.SelectedIndex == now) return;
                if (App.Svc.ForgetsTitles(months) && Msg.Show(this, "Forget the window titles older than " + titles.Text + "?\n\n" + DialogUi.BeforeDeleteNote, "Keep window titles",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    titles.SelectedIndex = now;
                    return;
                }
                Save2(delegate { App.Svc.SetTitleMonths(months); });
                titles.SelectedIndex = Math.Max(0, Array.IndexOf(titleMonths, App.Svc.TitleMonths));   // refused (no safety copy): as it was
            };
            add("Data", "Keep window titles", "Older ones are forgotten; time per app and website stays.", titles);
            var share = new Toggle { Checked = App.Svc.ShareSummary };
            share.CheckedChanged += delegate { Save2(delegate { App.Svc.SetShareSummary(share.Checked); }); };
            add("Data", "Summary for other apps", "Saves your totals to summary.tsv on this PC. Nothing is sent.", share);
            _size = UI.MakeLabel(SizeNow(), Theme.Base, Theme.Fg);
            add("Data", "Data size", "What your time, settings and backups take on this PC.", _size);
            var wipe = UI.MakeButton("Delete all data…", delegate { ClearAll(); }, false);
            add("Data", "Delete all data", "Every recorded minute. It asks first and keeps a backup.", wipe);

            var upd = new Toggle { Checked = App.Svc.UpdateCheck };
            upd.CheckedChanged += delegate { Save2(delegate { App.Svc.SetUpdateCheck(upd.Checked); }); };
            add("General", "Check for updates", "Once a day. Nothing about you or this PC is sent.", upd);

            var hotkey = new Toggle { Checked = App.Svc.GlanceHotkey };
            hotkey.CheckedChanged += delegate
            {
                bool on = hotkey.Checked;
                Save2(delegate { App.Svc.SetGlanceHotkey(on); });
                if (!on || App.Svc.GlanceHotkey) return;
                hotkey.SetSilently(false);   // Program turned it off again: the key is another program's
                Msg.Show(this, WinPlatform.GlanceHotkeyText + " is already used by another program, so it can't open the quick look.", "Shortcut key", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            add("General", "Shortcut key", WinPlatform.GlanceHotkeyText + " opens the quick look at today from any app.", hotkey);
            UpdateInfo newer = App.Svc.AvailableUpdate;
            if (newer != null)
            {
                UpdateButton = UI.MakeButton(UpdateNow, delegate { StartUpdate(App.Svc, newer); }, true);
                _latest = this;
                ShowUpdateState();
                add(UpdateGroup, "Version " + newer.Version + " is available", "Downloads it, and Time Tracker opens again as the new version. Your data is kept.", UpdateButton);
            }

            // only the installed copy can remove itself; one run from a folder is removed by deleting it
            SetupPaths setup = SetupPaths.ForThisPc();
            bool installed = Installer.IsInstalledCopy(Application.ExecutablePath, setup);
            if (installed)
            {
                UninstallButton = UI.MakeButton("Uninstall…", delegate
                {
                    try { Installer.OpenUninstall(setup); } catch (Exception ex) { Fail(ex); }
                }, false);
                add("General", "Uninstall Time Tracker", "It asks first, and keeps your tracked time if you want it.", UninstallButton);
            }

            // spicy content (CoreSpicy.cs): off unless turned on, and kept out of the way on purpose (the user asked), the last row
            var spicy = new Toggle { Checked = App.Svc.SpicyOn };
            spicy.CheckedChanged += delegate { Save2(delegate { App.Svc.SetSpicyOn(spicy.Checked); }); };
            add("General", "Spicy content", "A pepper next to adult games, sites and videos, and a few badges.", spicy);

            // one tab per group: every row is in the grid, and only the chosen group's rows are visible (a hidden row
            // takes no height), so the window never needs to scroll
            Action<Control> put = c => { g.Controls.Add(c, 0, row++); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); };
            Tabs = new Segmented(Groups) { Margin = new Padding(0, 0, 0, Theme.Px(14)) };
            put(Tabs);
            var perGroup = new List<Control>[Groups.Length];
            int mostRows = 0, trackRows = 0;
            for (int gi = 0; gi < Groups.Length; gi++)
            {
                perGroup[gi] = new List<Control>();
                List<SettingRow> mine = Rows.FindAll(x => x.Group == Groups[gi]);
                for (int i = 0; i < mine.Count; i++)
                {
                    var block = new BlockRow(mine[i].Title, mine[i].Text, mine[i].Control, i == 0, i == mine.Count - 1);
                    put(block);
                    perGroup[gi].Add(block);
                }
                mostRows = Math.Max(mostRows, mine.Count);
                if (gi == 0) trackRows = mine.Count;
            }
            var tracking = perGroup[0];   // the "Not tracked" list below belongs to Tracking

            var ignored = new List<AppTotal>();
            foreach (AppTotal a in s.IgnoredApps)
                if (a.Exe != "lockapp.exe" && a.Exe != "logonui.exe") ignored.Add(a);
            if (ignored.Count > 0)
            {
                Label nt = Ui3.Head("Not tracked");
                nt.Margin = new Padding(0, Theme.Px(16), 0, Theme.Px(8));
                put(nt);
                tracking.Add(nt);
                for (int i = 0; i < ignored.Count; i++)
                {
                    string exe = ignored[i].Exe;
                    var block = new BlockRow(Fmt.Clip(ignored[i].Name, 30), exe, UI.MakeButton("Track again", delegate { Untrack(exe); }, false), i == 0, i == ignored.Count - 1);
                    put(block);
                    tracking.Add(block);
                }
            }

            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); row++;   // absorbs spare height, so the bottom rows stay put on every tab

            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var close = UI.MakeButton("Close", delegate { Close(); }, false);
            close.Margin = new Padding(0);
            bottom.Controls.Add(new Label { AutoSize = true, Margin = new Padding(0) }, 0, 0); bottom.Controls.Add(close, 1, 0);
            put(bottom);

            VersionLabel = UI.MakeLabel("Time Tracker " + Release.Version, Theme.Small, Theme.Muted);
            VersionLabel.Margin = new Padding(0, Theme.Px(12), 0, 0);
            put(VersionLabel);

            Action<int> show = tab =>
            {
                g.SuspendLayout();
                for (int gi = 0; gi < perGroup.Length; gi++)
                    foreach (Control c in perGroup[gi]) c.Visible = gi == tab;
                g.ResumeLayout(true);
                _lastTab = tab;
            };
            g.ResumeLayout(false);
            _show = show;
            Tabs.Picked += show;
            Tabs.Selected = Math.Max(0, Math.Min(_lastTab, Groups.Length - 1));
            show(Tabs.Selected);
            // the rows scroll in a panel when the window is shorter than the tab (a scrolling TableLayoutPanel squeezes its
            // rows over each other instead); at least as tall as the panel, so the spare height goes to the 100% row and the
            // bottom rows stay at the bottom
            var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = g.Padding, BackColor = Theme.Bg };
            g.Padding = new Padding(0);
            g.Dock = DockStyle.Top;
            g.AutoSize = true;
            g.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            scroller.Resize += delegate { g.MinimumSize = new Size(0, Math.Max(0, scroller.ClientSize.Height - scroller.Padding.Vertical)); };
            scroller.Controls.Add(g);
            Controls.Add(scroller);
            Rectangle wa = Screen.FromControl(app).WorkingArea;
            Shown += delegate { ActiveControl = null; };   // not the first box with its text selected
            Place(620, Math.Min((int)(wa.Height / Theme.S) - 40, 180 + Math.Max(58 * mostRows, 58 * (trackRows + ignored.Count) + (ignored.Count > 0 ? 50 : 0))));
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
                Msg.Show(this, "Enter a whole number of minutes (0 to 240).", "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
            if (Msg.Show(this, "Delete ALL recorded usage?\n\n" + DialogUi.BeforeDeleteNote, "Delete all data",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                App.Svc.ClearAll(); App.RefreshAll(true, false);
                _size.Text = SizeNow();
                Msg.Show(this, "All recorded usage is deleted.", "Delete all data", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { Fail(ex); }
        }

        Label _size;
        string SizeNow()
        {
            long backups, data = App.Svc.DataBytes(out backups);
            return Fmt.Bytes(data) + (backups > 0 ? ", backups " + Fmt.Bytes(backups) : "");
        }
        public override void Again() { _size.Text = SizeNow(); }   // back from Backups
    }

}
