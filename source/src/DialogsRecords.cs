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

    /// <summary>A list as tall as its rows with the buttons that work on them right under it: at most the room there is, then the list
    /// scrolls. An empty one takes all of it, for its icon and text, and needs no buttons.</summary>
    sealed class ListWithButtons : Panel
    {
        readonly SimpleList _list;
        readonly Control _buttons;

        public ListWithButtons(SimpleList list, Control buttons)
        {
            _list = list; _buttons = buttons;
            Dock = DockStyle.Fill;
            _list.Dock = _buttons.Dock = DockStyle.None;
            Controls.Add(_list); Controls.Add(_buttons);
        }

        /// <summary>The list has other rows.</summary>
        public void RowsChanged() { _buttons.Visible = _list.Items.Count > 0; PerformLayout(); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_buttons == null || _buttons.Parent == null) return;   // still in the constructor
            int w = ClientSize.Width, h = ClientSize.Height, rows = _list.Items.Count;
            if (rows == 0) { _list.Bounds = new Rectangle(0, 0, w, h); return; }
            int under = _buttons.PreferredSize.Height, gap = _buttons.Margin.Top;
            _list.Bounds = new Rectangle(0, 0, w, Math.Min(_list.HeightFor(rows), Math.Max(0, h - under - gap)));
            _buttons.Bounds = new Rectangle(0, _list.Height + gap, w, under);
        }
    }

    // ===================================================================== daily limits
    public sealed class LimitsDialog : DialogBase
    {
        readonly SimpleList _list;
        readonly ComboBox _target;
        readonly TextBox _dur;
        readonly Segmented _scope;
        readonly ListWithButtons _rows;
        readonly Dictionary<string, Bitmap> _dots = new Dictionary<string, Bitmap>();   // a category's dot, by its key
        List<LimitStatus> _shown = new List<LimitStatus>();   // the list's rows

        public LimitsDialog(MainForm app) : base(app, "Daily limits")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Note("Get a notification when an app, a website or a category reaches its limit for the day.", DialogUi.PageWidth), 0, 0);

            _scope = new Segmented(LimitScope.Labels) { Anchor = AnchorStyles.Left, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            g.Controls.Add(_scope, 0, 1);

            var add = UI.CentreRow(new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(10), 0, 0) });
            _target = new ThemedCombo
            {
                DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Input, ForeColor = Theme.Fg,
                Font = Theme.Base, Width = Theme.Px(230), Margin = new Padding(0, Theme.Px(1), Theme.Px(8), 0), MaxDropDownItems = 16,
                AccessibleName = "Limit for"
            };
            _dur = UI.MakeTextBox(Theme.Px(100), "2h or 45m");
            _dur.AccessibleName = "Time a day";
            _dur.Margin = new Padding(0, Theme.Px(1), Theme.Px(8), 0);
            _dur.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Save(); } };
            add.Controls.Add(_target); add.Controls.Add(_dur);
            add.Controls.Add(UI.MakeButton("Set limit", delegate { Save(); }, true));
            g.Controls.Add(add, 0, 2);
            Label how = DialogUi.Note("A weekday or weekend limit replaces the every-day one on its days.", DialogUi.PageWidth);
            how.Margin = new Padding(0, Theme.Px(6), 0, 0);
            g.Controls.Add(how, 0, 3);

            _list = new SimpleList("Limit for", "Today") { EmptyText = "No limits yet.", EmptyIcon = "timer", Clickable = true };   // a click fills the boxes above
            // an app's limit has the app's icon, a website's the site's, a category's a dot in its colour
            _list.IconFor = (k, t) => Categories.IsKey(k) ? Dot(k) : SiteKey.Is(k) ? app.SiteIconFor(SiteKey.NameOf(k)) : app.IconFor(k, t);
            _list.Columns[1].Width = Theme.Px(230);
            _list.SelectedIndexChanged += delegate { PickRow(); };
            var remove = UI.MakeButton("Remove selected", delegate { Remove(); }, false);
            _list.NeedsRow(remove);
            _rows = new ListWithButtons(_list, DialogUi.Buttons(remove, UI.MakeButton("Close", delegate { Close(); }, false))) { Margin = new Padding(0, Theme.Px(16), 0, 0) };
            g.Controls.Add(_rows, 0, 4);

            for (int i = 0; i < 4; i++) g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(g);
            Reload();
            Place(500, 440);
        }

        Bitmap Dot(string key)
        {
            Bitmap b;
            if (_dots.TryGetValue(key, out b)) return b;
            int box = Theme.Px(18), d = Theme.Px(10);   // the size the list draws it at
            b = new Bitmap(box, box);
            using (Graphics g = Graphics.FromImage(b)) UI.FillRound(g, (box - d) / 2, (box - d) / 2, d, d, 5, App.CategoryColor(Categories.NameOf(key)));
            return _dots[key] = b;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { foreach (Bitmap b in _dots.Values) b.Dispose(); _dots.Clear(); }
        }

        void Reload()
        {
            var rows = new List<string[]>(); var keys = new List<string>();
            _shown = App.Svc.GetLimitStatuses(App.Svc.Today);
            foreach (LimitStatus st in _shown)
            {
                string when = st.Scope == LimitScope.All ? "" : " · " + LimitScope.Labels[LimitScope.IndexOf(st.Scope)].ToLowerInvariant();
                rows.Add(new[] { st.Name + when, Glance.LimitText(st) });
                keys.Add(st.Key);
            }
            _list.SetRows(rows, keys);
            _rows.RowsChanged();

            Choice keep = _target.SelectedItem as Choice;
            _target.Items.Clear();
            foreach (string c in App.Svc.AllCategories())
                _target.Items.Add(new Choice { Key = Categories.KeyOf(c), Text = "Category: " + c });
            foreach (AppTotal a in App.Svc.GetSummary(null, null).Apps)
                if (!a.Ignored) _target.Items.Add(new Choice { Key = a.Exe, Text = a.Name });
            List<NameTime> sites = App.Svc.GetSites(null, null);   // the websites seen so far, biggest first
            for (int i = 0; i < sites.Count && i < 40; i++)
                _target.Items.Add(new Choice { Key = SiteKey.Of(sites[i].Name), Text = "Website: " + sites[i].Name });
            if (keep != null) Select(keep.Key, keep.Text);
            else if (_target.Items.Count > 0) _target.SelectedIndex = 0;
        }

        /// <summary>Picks a target. One the box doesn't offer (an app no longer tracked, a website outside the biggest 40) but
        /// that has a limit joins it: leaving another one picked would put the limit on that.</summary>
        void Select(string key, string text)
        {
            int at = -1;
            for (int i = 0; i < _target.Items.Count; i++) if (((Choice)_target.Items[i]).Key == key) at = i;
            if (at < 0) at = _target.Items.Add(new Choice { Key = key, Text = text });
            _target.SelectedIndex = at;
        }

        void PickRow()
        {
            if (_list.SelectedItems.Count == 0) return;
            int i = _list.SelectedItems[0].Index;
            if (i < 0 || i >= _shown.Count) return;
            Select(_shown[i].Key, _shown[i].Name);
            _scope.Selected = LimitScope.IndexOf(_shown[i].Scope);
            _dur.Text = Fmt.Dur(_shown[i].LimitSeconds);
        }

        void Save()
        {
            var c = _target.SelectedItem as Choice;
            if (c == null) { Msg.Show(this, "Pick an app, website or category first.", "Time Tracker"); return; }
            if (_dur.Text.Trim().Length == 0) { Msg.Show(this, "Type a time, for example 2h or 45m.", "Time Tracker"); return; }
            try { App.Svc.SetLimit(c.Key, _dur.Text.Trim(), LimitScope.Each[Math.Max(0, _scope.Selected)]); Reload(); App.RefreshAll(false, false); }
            catch (Exception ex) { Fail(ex); }
        }

        void Remove()
        {
            if (_list.SelectedItems.Count == 0) return;
            int i = _list.SelectedItems[0].Index;
            if (i < 0 || i >= _shown.Count) return;
            try { App.Svc.SetLimit(_shown[i].Key, "", _shown[i].Scope); _dur.Text = ""; Reload(); App.RefreshAll(false, false); }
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
            g.SuspendLayout();   // lay out once, when every row is in
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            int row = 0;
            // note first, then the content, then the actions: the order of every page
            var note = DialogUi.Note("Click a day to open it. A session is one unbroken stretch in one app; the quest streak skips days the PC was off.", DialogUi.PageWidth);
            note.Margin = new Padding(0, 0, 0, Theme.Px(10));
            g.Controls.Add(note, 0, row); g.SetColumnSpan(note, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            var head = UI.MakeLabel("Records", Theme.Head, Theme.Fg);
            head.Margin = new Padding(0, 0, 0, Theme.Px(6));
            g.Controls.Add(head, 0, row); g.SetColumnSpan(head, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;

            DialogUi.Fact(g, ref row, "Total time tracked", Fmt.Dur(r.AllTime) + " over " + r.DaysTracked + (r.DaysTracked == 1 ? " day" : " days"));
            DialogUi.Fact(g, ref row, "Most used app", r.MostUsedApp == null ? "—" : r.MostUsedApp.Name + " · " + Fmt.Dur(r.MostUsedApp.Seconds));
            Label longest = DialogUi.Fact(g, ref row, "Longest session", r.LongestSession == null ? "Not enough data yet"
                : r.LongestSessionName + " · " + Fmt.Dur(r.LongestSession.Length) + " on " + Fmt.ShortDay(Fmt.ParseDay(r.LongestSessionDay), app.Svc.Today));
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

            var recap = UI.MakeButton("Last week's report", delegate
            {
                try { App.OpenReport("week", App.Svc.Today.AddDays(-7), true); }
                catch (Exception ex) { Fail(ex); }
            }, false);
            var b = DialogUi.Buttons(recap, UI.MakeButton("Close", delegate { Close(); }, false));
            g.Controls.Add(b, 0, row); g.SetColumnSpan(b, 2); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.ResumeLayout(false);
            Controls.Add(g);
            // as tall as its rows in the narrowest window, where the note and the long facts wrap: in a shorter one the page
            // scrolls (not this grid too: two scrollbars side by side, and the rows under them)
            int need = (int)Math.Ceiling(g.GetPreferredSize(new Size(Theme.Px(500), 0)).Height / Theme.S) + 2;
            Place(580, Math.Max(400, need));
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

    // ===================================================================== backups
    public sealed class BackupsDialog : DialogBase
    {
        readonly SimpleList _list;

        public BackupsDialog(MainForm app) : base(app, "Backups")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Note("Your data is copied once a day: " + UsageStore.KeptText +
                                         ". Deleting or restoring saves a copy of what you have now first.", DialogUi.PageWidth), 0, 0);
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
            _copyText.MaximumSize = new Size(DialogUi.PageWidth, 0);
            _copyText.Margin = new Padding(0, Theme.Px(4), 0, 0);
            box.Controls.Add(_copyText, 0, 1); box.SetColumnSpan(_copyText, 2);
            _copyButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(8), 0, 0) };
            box.Controls.Add(_copyButtons, 0, 2); box.SetColumnSpan(_copyButtons, 2);
            g.Controls.Add(box, 0, 2);

            var left = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var restore = UI.MakeButton("Restore…", delegate { Restore(); }, false);
            _list.NeedsRow(restore);
            left.Controls.Add(restore);
            left.Controls.Add(UI.MakeButton("Back up now", delegate { BackupNow(); }, true));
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
                _copyText.Text = "Also copy every backup to a folder you choose, in case this PC breaks. OneDrive is a good pick.";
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
                                          : char.ToUpper(newest[0]) + newest.Substring(1) + ". They're kept like the ones here.");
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

        /// <summary>A backup as the list and the question before restoring name it: its day, or what a safety copy is for.</summary>
        string Label(string name)
        {
            bool cut = UsageStore.IsCutRestore(name);
            if (name != UsageStore.BeforeDelete && name != UsageStore.BeforeRestore && !cut) return Fmt.DayLabel(Fmt.ParseDay(name), true);
            DateTime when = App.Svc.SafetyCopyTime(name);
            return (cut ? "Before a restore that was cut off" : name == UsageStore.BeforeDelete ? "Before deleting data" : "Before the last restore") +
                   (when > DateTime.MinValue ? ", " + Fmt.DayLabel(when, true) : "");
        }

        void Reload()
        {
            var rows = new List<string[]>(); var keys = new List<string>();
            var names = App.Svc.ListSafetyCopies();   // the copies from just before a delete or a restore come first
            names.AddRange(App.Svc.ListBackups());
            foreach (string name in names)
            {
                long bytes = 0;
                try { foreach (string f in Directory.GetFiles(Path.Combine(App.Svc.Store.BackupRoot, name))) bytes += new FileInfo(f).Length; }
                catch { }
                rows.Add(new[] { Label(name), Math.Max(1, (bytes + 1023) / 1024).ToString(Fmt.Inv) + " KB" });
                keys.Add(name);
            }
            _list.SetRows(rows, keys);
            ReloadCopy();
        }

        /// <summary>The backups in the list, as shown (for tests).</summary>
        public List<string> RowTexts
        {
            get { var l = new List<string>(); foreach (ListViewItem it in _list.Items) l.Add(it.Text); return l; }
        }

        void BackupNow()
        {
            try
            {
                App.Svc.BackupNow(App.Svc.Today); Reload();
                Msg.Show(this, "Today's backup is saved.", "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { Fail(ex); }
        }

        void Restore()
        {
            if (_list.SelectedItems.Count == 0) { Msg.Show(this, "Pick a backup first.", "Time Tracker"); return; }
            string name = (string)_list.SelectedItems[0].Tag;
            if (Msg.Show(this, "Replace ALL current data with this backup?\n\n" + Label(name) + "\n\n" +
                                      "Your current data will be saved as a \"before restore\" copy first.", "Restore backup",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                App.CloseOtherDialogs(this);
                App.Svc.RestoreBackup(name);
                App.RefreshAll(true, false);
                Reload();
                Msg.Show(this, "Restored.", "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information);
                App.Svc.SettingsRestored();   // last: another window size builds the window again
            }
            catch (Exception ex) { Fail(ex); Reload(); }   // the copy from just before may be listed now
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
            g.Controls.Add(DialogUi.Note("What each update brought, newest first. Every detail is in CHANGELOG.md on the website.",
                                         DialogUi.PageWidth), 0, row++);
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
