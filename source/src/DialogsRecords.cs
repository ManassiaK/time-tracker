using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>A key/text pair for combo boxes.</summary>
    sealed class Choice
    {
        public string Key, Text;
        public override string ToString() { return Text; }
    }

    // ===================================================================== daily limits
    public sealed class LimitsDialog : DialogBase
    {
        readonly SimpleList _list;
        readonly ComboBox _target;
        readonly TextBox _dur;

        public LimitsDialog(MainForm app) : base(app, "Daily limits")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Note("Get a Windows notification when an app or a category reaches its limit for the day. " +
                                         "Limits also show next to the time in the main window.", Theme.Px(460)), 0, 0);

            _list = new SimpleList("Limit for", "Today") { EmptyText = "No limits yet.", Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            _list.IconFor = (k, t) => Categories.IsKey(k) ? null : app.IconFor(k, t);   // a category limit has no app icon
            _list.Columns[1].Width = Theme.Px(230);
            _list.SelectedIndexChanged += delegate { PickRow(); };
            g.Controls.Add(_list, 0, 1);

            var add = UI.CentreRow(new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(10), 0, 0) });
            _target = new ThemedCombo
            {
                DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Input, ForeColor = Theme.Fg,
                Font = Theme.Base, Width = Theme.Px(230), Margin = new Padding(0, Theme.Px(1), Theme.Px(8), 0), MaxDropDownItems = 16
            };
            _dur = UI.MakeTextBox(Theme.Px(70));
            _dur.Margin = new Padding(0, Theme.Px(1), Theme.Px(8), 0);
            _dur.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Save(); } };
            add.Controls.Add(_target); add.Controls.Add(_dur);
            add.Controls.Add(UI.MakeButton("Set limit", delegate { Save(); }, false));
            g.Controls.Add(add, 0, 2);
            g.Controls.Add(DialogUi.Note("Pick an app or category, type a time like 2h or 45m, then Set limit.", Theme.Px(460)), 0, 3);

            var remove = UI.MakeButton("Remove selected", delegate { Remove(); }, false);
            g.Controls.Add(DialogUi.Buttons(remove, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 4);

            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
            Reload();
            Place(500, 440);
        }

        void Reload()
        {
            var rows = new List<string[]>(); var keys = new List<string>();
            foreach (LimitStatus st in App.Svc.GetLimitStatuses(App.Svc.Today))
            {
                rows.Add(new[] { st.Name, Fmt.Dur(st.UsedSeconds) + " of " + Fmt.Dur(st.LimitSeconds) + (st.Over ? " · reached" : "") });
                keys.Add(st.Key);
            }
            _list.SetRows(rows, keys);

            object keep = _target.SelectedItem;
            string keepKey = keep is Choice ? ((Choice)keep).Key : null;
            _target.Items.Clear();
            foreach (string c in App.Svc.AllCategories())
                _target.Items.Add(new Choice { Key = Categories.KeyOf(c), Text = "Category: " + c });
            foreach (AppTotal a in App.Svc.GetSummary(null, null).Apps)
                if (!a.Ignored) _target.Items.Add(new Choice { Key = a.Exe, Text = a.Name });
            Select(keepKey);
        }

        void Select(string key)
        {
            for (int i = 0; i < _target.Items.Count; i++)
                if (((Choice)_target.Items[i]).Key == key) { _target.SelectedIndex = i; return; }
            if (_target.Items.Count > 0 && _target.SelectedIndex < 0) _target.SelectedIndex = 0;
        }

        void PickRow()
        {
            if (_list.SelectedItems.Count == 0) return;
            string key = (string)_list.SelectedItems[0].Tag;
            Select(key);
            double lim;
            if (App.Svc.Store.GetLimits().TryGetValue(key, out lim)) _dur.Text = Fmt.Dur(lim);
        }

        void Save()
        {
            var c = _target.SelectedItem as Choice;
            if (c == null) { MessageBox.Show(this, "Pick an app or category first.", "Time Tracker"); return; }
            if (_dur.Text.Trim().Length == 0) { MessageBox.Show(this, "Type a time, for example 2h or 45m.", "Time Tracker"); return; }
            try { App.Svc.SetLimit(c.Key, _dur.Text.Trim()); Reload(); App.RefreshAll(false, false); }
            catch (Exception ex) { Fail(ex); }
        }

        void Remove()
        {
            if (_list.SelectedItems.Count == 0) return;
            try { App.Svc.SetLimit((string)_list.SelectedItems[0].Tag, ""); _dur.Text = ""; Reload(); App.RefreshAll(false, false); }
            catch (Exception ex) { Fail(ex); }
        }
    }

    // ===================================================================== records & streaks
    public sealed class RecordsDialog : DialogBase
    {
        public RecordsDialog(MainForm app) : base(app, "Records")
        {
            Records r = app.Svc.GetRecords(app.Svc.Today);
            var g = Grid(2);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            int row = 0;
            var head = UI.MakeLabel("Records", Theme.Head, Theme.Fg);
            head.Margin = new Padding(0, 0, 0, Theme.Px(6));
            g.Controls.Add(head, 0, row); g.SetColumnSpan(head, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;

            DialogUi.Fact(g, ref row, "Total time tracked", Fmt.Dur(r.AllTime) + " over " + r.DaysTracked + (r.DaysTracked == 1 ? " day" : " days"));
            DialogUi.Fact(g, ref row, "Most used app", r.MostUsedApp == null ? "—" : r.MostUsedApp.Name + " · " + Fmt.Dur(r.MostUsedApp.Seconds));
            Label longest = DialogUi.Fact(g, ref row, "Longest session", r.LongestSession == null ? "Not enough data yet"
                : r.LongestSessionName + " · " + Fmt.Dur(r.LongestSession.Length) + " on " + Fmt.ShortDay(Fmt.ParseDay(r.LongestSessionDay)));
            if (r.LongestSession != null) DayLink(longest, Fmt.ParseDay(r.LongestSessionDay));

            var td = UI.MakeLabel("Top 5 days", Theme.Head, Theme.Fg);
            td.Margin = new Padding(0, Theme.Px(14), 0, Theme.Px(6));
            g.Controls.Add(td, 0, row); g.SetColumnSpan(td, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            if (r.TopDays.Count == 0) DialogUi.Fact(g, ref row, "", "Not enough data yet");
            for (int i = 0; i < r.TopDays.Count; i++)
            {
                DayRecord d = r.TopDays[i];
                DateTime dd = Fmt.ParseDay(d.Day);
                DayLink(DialogUi.Fact(g, ref row, "#" + (i + 1), Fmt.DayLabel(dd, dd.Year != App.Svc.Today.Year) + " · " + Fmt.Dur(d.Seconds)
                    + (d.TopApp != null ? " · mostly " + Fmt.Clip(d.TopApp, 20) : "")), dd);
            }

            var sh = UI.MakeLabel("Streaks", Theme.Head, Theme.Fg);
            sh.Margin = new Padding(0, Theme.Px(14), 0, Theme.Px(6));
            g.Controls.Add(sh, 0, row); g.SetColumnSpan(sh, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            DialogUi.Fact(g, ref row, "Within your daily limits", r.HasLimits
                ? Days(r.CurrentStreak) + " in a row (best " + Days(r.BestStreak) + ")"
                : "Set a daily limit to start this streak");
            DialogUi.Fact(g, ref row, "Using your PC", Days(r.ActiveStreak) + " in a row (best " + Days(r.BestActiveStreak) + ")");
            GameState game = app.Svc.GetGame();
            DialogUi.Fact(g, ref row, "Finishing a daily quest", Days(game.Streak) + " in a row (best " + Days(game.BestStreak) + ")"
                + (game.Freezes > 0 ? " · " + game.Freezes + (game.Freezes == 1 ? " freeze" : " freezes") + " saved" : ""));

            var mh = UI.MakeLabel("App milestones", Theme.Head, Theme.Fg);
            mh.Margin = new Padding(0, Theme.Px(14), 0, Theme.Px(6));
            g.Controls.Add(mh, 0, row); g.SetColumnSpan(mh, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            if (game.Milestones.Count == 0) DialogUi.Fact(g, ref row, "", "The first comes at " + Service.MilestoneHours[0] + " hours in one app");
            for (int i = 0; i < game.Milestones.Count && i < 3; i++)
            {
                MilestoneHit m = game.Milestones[i];
                DateTime md = Fmt.ParseDay(m.Day);
                DialogUi.Fact(g, ref row, Fmt.DayLabel(md, md.Year != App.Svc.Today.Year), Game.Num(m.Hours) + " hours in " + Fmt.Clip(m.Name, 28));
            }
            if (game.Milestones.Count > 3) DialogUi.Fact(g, ref row, "", "+" + (game.Milestones.Count - 3) + " earlier");
            var note = DialogUi.Note("Longest session = the longest unbroken stretch in one app. Click a day to open it.", Theme.Px(440));
            note.Margin = new Padding(0, Theme.Px(10), 0, 0);
            g.Controls.Add(note, 0, row); g.SetColumnSpan(note, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;

            var recap = UI.MakeButton("Last week's recap…", delegate
            {
                try { App.OpenRecap(App.Svc.GetRecap(App.Svc.Today.AddDays(-7))); }
                catch (Exception ex) { Fail(ex); }
            }, false);
            var b = DialogUi.Buttons(recap, UI.MakeButton("Close", delegate { Close(); }, false));
            g.Controls.Add(b, 0, row); g.SetColumnSpan(b, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(g);
            Rectangle wa = Screen.FromControl(app).WorkingArea;
            // as tall as its rows, so no empty band under the buttons
            int need = (int)Math.Ceiling(g.GetPreferredSize(new Size(Theme.Px(580), 0)).Height / Theme.S) + 2;
            Place(580, Math.Min((int)(wa.Height / Theme.S) - 40, Math.Max(400, Math.Min(800, need))));
            g.AutoScroll = true;
            Shown += delegate { g.AutoScrollPosition = Point.Empty; };
        }

        static string Days(int n) { return n + (n == 1 ? " day" : " days"); }

        /// <summary>The days that open in the main window, in order (tests click them).</summary>
        public readonly List<KeyValuePair<Label, DateTime>> DayLinks = new List<KeyValuePair<Label, DateTime>>();

        void DayLink(Label l, DateTime day)
        {
            DayLinks.Add(new KeyValuePair<Label, DateTime>(l, day));
            DialogUi.Link(l, delegate { App.ShowDay(day); });
        }
    }

    // ===================================================================== weekly recap
    public sealed class RecapDialog : DialogBase
    {
        public RecapDialog(MainForm app, Recap r) : base(app, "Weekly recap")
        {
            var g = Grid(2);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            int row = 0;
            DateTime a = Fmt.ParseDay(r.WeekStart), b = Fmt.ParseDay(r.WeekEnd);
            var head = UI.MakeLabel("Your week · " + Fmt.ShortDay(a) + " – " + Fmt.ShortDay(b), Theme.Head, Theme.Fg);
            g.Controls.Add(head, 0, row); g.SetColumnSpan(head, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            var big = UI.MakeLabel(Fmt.Dur(r.Total), Theme.Big, Theme.Fg);
            big.Margin = new Padding(0, Theme.Px(8), 0, 0);
            g.Controls.Add(big, 0, row); g.SetColumnSpan(big, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            var delta = UI.MakeLabel(Fmt.Delta(r.Total, r.PrevTotal, "vs the week before"), Theme.Small, Theme.Muted);
            delta.Margin = new Padding(Theme.Px(1), 0, 0, Theme.Px(8));
            g.Controls.Add(delta, 0, row); g.SetColumnSpan(delta, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;

            DialogUi.Fact(g, ref row, "Daily average", Fmt.Dur(r.DailyAvg));
            DialogUi.Fact(g, ref row, "Busiest day", r.BusiestDay == null ? "—"
                : Fmt.DayLabel(Fmt.ParseDay(r.BusiestDay.Day), false) + " · " + Fmt.Dur(r.BusiestDay.Seconds));
            DialogUi.Fact(g, ref row, "Longest session", r.LongestSession == null ? "—"
                : r.LongestSessionName + " · " + Fmt.Dur(r.LongestSession.Length));
            var cats = new List<string>();
            foreach (AppTotal c in r.TopCategories) cats.Add((c.Name + " " + Fmt.Dur(c.Seconds)).Replace(' ', '\u00A0'));   // a line never breaks inside "Work 2h 05m"
            DialogUi.Fact(g, ref row, "Top categories", cats.Count == 0 ? "—" : string.Join("  ·  ", cats.ToArray()));

            var th = UI.MakeLabel("Top apps", Theme.Head, Theme.Fg);
            th.Margin = new Padding(0, Theme.Px(12), 0, Theme.Px(4));
            g.Controls.Add(th, 0, row); g.SetColumnSpan(th, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            var list = new SimpleList("App", "Time") { Dock = DockStyle.Fill, Margin = new Padding(0) };
            var rows = new List<string[]>();
            foreach (AppTotal t in r.TopApps) rows.Add(new[] { t.Name, Fmt.Dur(t.Seconds) });
            list.SetRows(rows, null);
            g.Controls.Add(list, 0, row); g.SetColumnSpan(list, 2); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); row++;

            var bt = DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false));
            g.Controls.Add(bt, 0, row); g.SetColumnSpan(bt, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            Controls.Add(g);
            Place(470, 520);
        }
    }

    // ===================================================================== backups
    public sealed class BackupsDialog : DialogBase
    {
        readonly SimpleList _list;

        public BackupsDialog(MainForm app) : base(app, "Backups")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Note("A copy of your data is saved automatically once a day. The last " + UsageStore.KeepBackups +
                                         " days are kept. Restoring replaces everything with that day's copy; your current data is " +
                                         "saved as a \"before restore\" copy first.", Theme.Px(440)), 0, 0);
            _list = new SimpleList("Backup", "Size") { EmptyText = "No backups yet.", Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            _list.ItemActivate += delegate { Restore(); };
            g.Controls.Add(_list, 0, 1);

            // the extra copy in a second place (OneDrive, a USB drive...)
            var box = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, Theme.Px(16), 0, 0) };
            box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            box.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            box.Controls.Add(UI.MakeLabel("Extra copy", Theme.BaseBold, Theme.Fg), 0, 0);
            _copyState = UI.MakeLabel("Off", Theme.BaseBold, Theme.Muted);
            _copyState.Anchor = AnchorStyles.Right;
            box.Controls.Add(_copyState, 1, 0);
            _copyText = UI.MakeLabel("", Theme.Small, Theme.Muted);
            _copyText.MaximumSize = new Size(Theme.Px(440), 0);
            _copyText.Margin = new Padding(0, Theme.Px(4), 0, 0);
            box.Controls.Add(_copyText, 0, 1); box.SetColumnSpan(_copyText, 2);
            _copyButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(8), 0, 0) };
            box.Controls.Add(_copyButtons, 0, 2); box.SetColumnSpan(_copyButtons, 2);
            g.Controls.Add(box, 0, 2);

            var left = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            left.Controls.Add(UI.MakeButton("Restore…", delegate { Restore(); }, false));
            left.Controls.Add(UI.MakeButton("Back up now", delegate { BackupNow(); }, false));
            left.Controls.Add(UI.MakeButton("Open folder", delegate { OpenFolder(App.Svc.Store.BackupRoot); }, false));
            g.Controls.Add(DialogUi.Buttons(left, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 3);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
            Reload();
            Place(480, 560);
        }

        readonly Label _copyState, _copyText;
        readonly FlowLayoutPanel _copyButtons;

        /// <summary>The extra copy's state line (for tests).</summary>
        public string CopyStateText { get { return _copyState.Text + " | " + _copyText.Text; } }

        void ReloadCopy()
        {
            string folder = App.Svc.BackupCopy;
            _copyButtons.Controls.Clear();
            if (folder.Length == 0)
            {
                _copyState.Text = "Off"; _copyState.ForeColor = Theme.Muted;
                _copyText.ForeColor = Theme.Muted;
                _copyText.Text = "Also copy every backup to a folder you choose, so a broken drive or a new PC doesn't cost you " +
                                 "your history. A OneDrive folder is a good pick: it's saved online too.";
                _copyButtons.Controls.Add(UI.MakeButton("Choose a folder…", delegate { ChooseCopy(); }, false));
                return;
            }
            string err = App.Svc.BackupCopyError;
            List<string> copies = App.Svc.ListBackupCopies();
            string newest = "no copy there yet";
            if (copies.Count > 0)
            {
                DateTime when = DateTime.MinValue;
                try { when = Directory.GetLastWriteTime(Path.Combine(App.Svc.BackupCopyRoot, copies[0])); } catch { }
                newest = "newest copy there: " + Fmt.DayLabel(Fmt.ParseDay(copies[0]), false) +
                         (when > DateTime.MinValue ? " (copied " + when.ToString("t") + ")" : "");
            }
            _copyState.Text = err != null ? "Problem" : "On";
            _copyState.ForeColor = err != null ? Theme.Warn : Theme.Good;
            _copyText.ForeColor = Theme.Fg;
            _copyText.Text = "Every backup is also copied to:\n" + App.Svc.BackupCopyRoot + "\n" +
                             (err != null ? "The last copy failed: " + err + " It's tried again with the next backup."
                                          : char.ToUpper(newest[0]) + newest.Substring(1) + ". The last " + UsageStore.KeepBackups + " are kept.");
            _copyButtons.Controls.Add(UI.MakeButton("Change folder…", delegate { ChooseCopy(); }, false));
            _copyButtons.Controls.Add(UI.MakeButton("Open it", delegate { OpenFolder(App.Svc.BackupCopyRoot); }, false));
            _copyButtons.Controls.Add(UI.MakeButton("Turn off", delegate
            {
                try { App.Svc.SetBackupCopy(""); } catch (Exception ex) { Fail(ex); }
                ReloadCopy();
            }, false));
        }

        void ChooseCopy()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Pick a folder for an extra copy of your backups. A \"" + UsageStore.CopyFolderName + "\" folder is made inside it.";
                string start = App.Svc.BackupCopy;
                if (start.Length == 0) start = Environment.GetEnvironmentVariable("OneDrive") ?? "";
                if (start.Length > 0 && Directory.Exists(start)) dlg.SelectedPath = start;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                Cursor = Cursors.WaitCursor;
                try { App.Svc.SetBackupCopy(dlg.SelectedPath); }
                catch (Exception ex) { Fail(ex); }
                finally { Cursor = Cursors.Default; }
            }
            Reload();
        }

        void Reload()
        {
            var rows = new List<string[]>(); var keys = new List<string>();
            foreach (string name in App.Svc.ListBackups())
            {
                long bytes = 0;
                try { foreach (string f in Directory.GetFiles(Path.Combine(App.Svc.Store.BackupRoot, name))) bytes += new FileInfo(f).Length; }
                catch { }
                rows.Add(new[] { Fmt.DayLabel(Fmt.ParseDay(name), true), Math.Max(1, (bytes + 1023) / 1024).ToString(Fmt.Inv) + " KB" });
                keys.Add(name);
            }
            _list.SetRows(rows, keys);
            ReloadCopy();
        }

        void BackupNow()
        {
            try { App.Svc.BackupNow(App.Svc.Today); Reload(); }
            catch (Exception ex) { Fail(ex); }
        }

        void Restore()
        {
            if (_list.SelectedItems.Count == 0) { MessageBox.Show(this, "Pick a backup first.", "Time Tracker"); return; }
            string name = (string)_list.SelectedItems[0].Tag;
            if (MessageBox.Show(this, "Replace ALL current data with the backup from " + Fmt.DayLabel(Fmt.ParseDay(name), true) + "?\n\n" +
                                      "Your current data will be saved as a \"before restore\" copy first.", "Restore backup",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                App.CloseOtherDialogs(this);
                App.Svc.RestoreBackup(name);
                App.RefreshAll(true, false);
                MessageBox.Show(this, "Restored.", "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { Fail(ex); }
        }

        void OpenFolder(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return;
                if (path == App.Svc.Store.BackupRoot) Directory.CreateDirectory(path);
                else if (!Directory.Exists(path)) throw new UserException("That folder isn't there right now.");
                Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch (Exception ex) { Fail(ex); }
        }
    }

    // ===================================================================== Tools > What's new
    /// <summary>What each update brought, a sentence or two per version, newest first (the text is WhatsNew in core).
    /// A click on the "was updated" notification opens it.</summary>
    public sealed class WhatsNewDialog : DialogBase
    {
        public const int Newest = 6;   // the newest versions; older ones are in CHANGELOG.md
        public List<WhatsNewEntry> Data { get; private set; }

        public WhatsNewDialog(MainForm app) : base(app, "What's new")
        {
            Data = app.Svc.WhatsNewList();
            if (Data.Count > Newest) Data = Data.GetRange(0, Newest);
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            int row = 0;
            g.Controls.Add(DialogUi.Note("The short version of each update, newest first. Every detail is in CHANGELOG.md on the website.",
                                         Theme.Px(500)), 0, row++);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (Data.Count == 0)
            {
                Label none = UI.MakeLabel("Nothing to tell yet.", Theme.Base, Theme.Muted);
                none.Margin = new Padding(0, Theme.Px(10), 0, 0);
                g.Controls.Add(none, 0, row++);
                g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }
            foreach (WhatsNewEntry e in Data)
            {
                bool current = e.Version == app.Svc.CurrentVersion;
                Label head = UI.MakeLabel(e.Version + (current ? "  (this version)" : ""), Theme.BaseBold, Theme.Fg);
                head.Margin = new Padding(0, Theme.Px(14), 0, Theme.Px(2));
                g.Controls.Add(head, 0, row++);
                g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                Label text = UI.MakeLabel(e.Summary, Theme.Base, Theme.Fg);
                text.MaximumSize = new Size(Theme.Px(500), 0);
                g.Controls.Add(text, 0, row++);
                g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }
            g.Controls.Add(new Label { AutoSize = false, Height = 0, Margin = new Padding(0) }, 0, row++);   // takes the spare height
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false)), 0, row);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
            Place(540, 560);
        }
    }
}
