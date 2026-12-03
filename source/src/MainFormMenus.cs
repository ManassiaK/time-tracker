using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>The main window, part 3: list actions, the category menu and the Open* dialogs.</summary>
    public sealed partial class MainForm
    {
        // ------------------------------------------------------------ list actions
        void OnListMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            ListViewItem it = _list.GetItemAt(e.X, e.Y);
            if (it == null) return;
            it.Selected = true;
            var row = (AppRow)it.Tag;
            if (row.IsDetail) return;   // a website / document row has no app menu
            if (Categories.IsKey(row.Exe)) { ShowCategoryMenu(row.Exe, e.Location); return; }
            _menuIgnore.Text = row.Ignored ? "Track again" : "Stop tracking";
            _menu.Show(_list, e.Location);
        }

        void OpenSelected()
        {
            AppRow r = _list.SelectedRow;
            if (r == null) return;
            if (r.IsDetail) { if (!r.MoreRow) OpenSites(); return; }   // (the "+N more" row opened it on the first click)
            string exe = r.Exe;
            // a double-click on an expandable app: undo the expand/collapse its first click did, then open the details
            if (r.Expandable && _lastToggle == exe && (DateTime.Now - _lastToggleAt).TotalMilliseconds <= SystemInformation.DoubleClickTime + 100)
            {
                _lastToggle = null;
                if (!_expanded.Remove(exe)) _expanded.Add(exe);
                RenderList();
            }
            if (Categories.IsKey(exe)) ShowCategoryMenu(exe, _list.PointToClient(Cursor.Position));
            else OpenApp(exe);
        }

        ContextMenuStrip _catMenu;

        /// <summary>The apps in a category (for the range on screen), each with "Move to" another category.</summary>
        public ContextMenuStrip BuildCategoryMenu(string catKey)
        {
            string cat = Categories.NameOf(catKey);
            string start, end;
            GetRange(out start, out end);
            List<CategoryApp> apps = _svc.AppsInCategory(cat, start, end);
            List<string> all = _svc.AllCategories();

            var menu = new ContextMenuStrip { ShowImageMargin = false, Font = Theme.Base };
            var head = new ToolStripMenuItem("Apps in " + cat + (DayMode ? "" : " (" + _period.Text + ")")) { Enabled = false, Font = new Font(Theme.Base, FontStyle.Bold) };
            menu.Items.Add(head);
            menu.Items.Add(new ToolStripSeparator());
            if (apps.Count == 0) menu.Items.Add(new ToolStripMenuItem("No apps in this period") { Enabled = false });
            foreach (CategoryApp a in apps)
            {
                CategoryApp app = a;
                // (Windows hides shortcut-style right-aligned text on items with a submenu, so the time goes in the text)
                var mi = new ToolStripMenuItem(Fmt.Clip(app.Name, 32) + "  ·  " + Fmt.Dur(app.Seconds));
                var sub = (ToolStripDropDownMenu)mi.DropDown;
                sub.ShowImageMargin = false;
                sub.Font = Theme.Base;
                if (app.OnlyByRule)
                {
                    mi.Text += "  (title rule)";
                    mi.DropDownItems.Add(new ToolStripMenuItem("Counted here by a title rule (" + app.Category + " otherwise)") { Enabled = false });
                    var rules = new ToolStripMenuItem("Title rules…");
                    rules.Click += delegate { OpenRules(); };
                    mi.DropDownItems.Add(rules);
                }
                else
                {
                    var head2 = new ToolStripMenuItem("Move to") { Enabled = false };
                    mi.DropDownItems.Add(head2);
                    foreach (string c in all)
                    {
                        if (string.Equals(c, app.Category, StringComparison.OrdinalIgnoreCase)) continue;
                        string target = c;
                        var mv = new ToolStripMenuItem(c);
                        mv.Click += delegate { Guard(delegate { _svc.SetCategory(app.Exe, target); RefreshAll(true, false); }); };
                        mi.DropDownItems.Add(mv);
                    }
                    mi.DropDownItems.Add(new ToolStripSeparator());
                    AppInfo info;
                    string guess = Categories.Guess(app.Exe, _meta.TryGetValue(app.Exe, out info) ? info.Path : null);
                    var auto = new ToolStripMenuItem("Automatic (" + guess + ")");
                    auto.Click += delegate { Guard(delegate { _svc.SetCategory(app.Exe, ""); RefreshAll(true, false); }); };
                    mi.DropDownItems.Add(auto);
                    var other = new ToolStripMenuItem("New category…");
                    other.Click += delegate { OpenApp(app.Exe); };   // its details window has a category box you can type into
                    mi.DropDownItems.Add(other);
                    if (app.RuleSeconds > 0.5)
                        mi.DropDownItems.Add(new ToolStripMenuItem(Fmt.Dur(app.RuleSeconds) + " of this is from a title rule and stays") { Enabled = false });
                }
                var details = new ToolStripMenuItem("Details…");
                details.Click += delegate { OpenApp(app.Exe); };
                mi.DropDownItems.Add(new ToolStripSeparator());
                mi.DropDownItems.Add(details);
                menu.Items.Add(mi);
            }
            return menu;
        }

        void ShowCategoryMenu(string catKey, Point at)
        {
            if (_catMenu != null) _catMenu.Dispose();
            _catMenu = BuildCategoryMenu(catKey);
            _catMenu.Show(_list, at);
        }

        void ToggleIgnoreSelected()
        {
            AppRow r = _list.SelectedRow;
            if (r == null || r.IsDetail) return;
            Guard(delegate { _svc.SetIgnored(r.Exe, !r.Ignored); RefreshAll(false, false); });
        }

        void DeleteSelected()
        {
            AppRow r = _list.SelectedRow;
            if (r == null || r.IsDetail) return;
            if (MessageBox.Show(this, "Permanently delete ALL recorded time for " + r.Name + "?", "Delete data",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Guard(delegate { _svc.DeleteUsage(r.Exe, null); RefreshAll(true, false); });
        }

        public void Guard(Action a)
        {
            try { a(); }
            catch (UserException ex) { MessageBox.Show(this, ex.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information); }
            catch (Exception ex)
            {
                Log.Error("action failed", ex);
                MessageBox.Show(this, "Something went wrong:\n" + ex.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public Service Svc { get { return _svc; } }

        public void OpenApp(string exe)
        {
            Form d;
            if (_dialogs.TryGetValue(exe, out d) && !d.IsDisposed) { d.Activate(); return; }
            var dlg = new AppDialog(this, exe);
            RegisterDialog(exe, dlg);
            dlg.Show(this);
        }

        public void OpenFocus() { OpenSingle("__focus__", () => new FocusDialog(this)); }
        public void OpenGames() { OpenSingle("__games__", () => new GamesDialog(this)); }
        public void OpenSites() { OpenSingle("__sites__", () => new SitesDialog(this)); }
        public void OpenScreens() { OpenSingle("__screens__", () => new ScreensDialog(this)); }
        public void OpenBreaks() { OpenSingle("__breaks__", () => new BreaksDialog(this)); }
        public void OpenInput() { OpenSingle("__input__", () => new InputDialog(this)); }
        public void OpenSearch() { OpenSingle("__search__", () => new SearchDialog(this)); }
        public void OpenRules() { OpenSingle("__rules__", () => new RulesDialog(this)); }
        public void OpenReports() { OpenSingle("__reports__", () => new ReportDialog(this)); }

        /// <summary>Write an HTML page to the data folder's reports subfolder and open it in the default browser.</summary>
        public void OpenHtml(string fileName, string html)
        {
            try
            {
                string dir = System.IO.Path.Combine(_svc.Store.Dir, "reports");
                System.IO.Directory.CreateDirectory(dir);
                string path = System.IO.Path.Combine(dir, fileName);
                System.IO.File.WriteAllText(path, html, new UTF8Encoding(false));
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log.Error("open report failed", ex);
                MessageBox.Show(this, "Couldn't open the report:\n" + ex.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public void OpenYearInReview(int year)
        {
            Guard(delegate { OpenHtml("year-in-review-" + year + ".html", Report.Year(_svc, year)); });
        }

        public void OpenLimits() { OpenSingle("__limits__", () => new LimitsDialog(this)); }
        public void OpenRecords() { OpenSingle("__records__", () => new RecordsDialog(this)); }
        public void OpenCalendar() { OpenSingle("__calendar__", () => new CalendarDialog(this)); }
        public void OpenTrends() { OpenSingle("__trends__", () => new TrendsDialog(this)); }
        public void OpenProgress() { OpenSingle("__progress__", () => new ProgressDialog(this)); }
        public void OpenRewards() { OpenSingle("__rewards__", () => new RewardsDialog(this)); }
        /// <summary>Redraw the game strip after a look changed (the colour), without a full refresh.</summary>
        public void RefreshGame() { try { RenderGame(); } catch (Exception ex) { Log.Error("game refresh failed", ex); } }
        public void OpenRecap(Recap r) { OpenSingle("__recap__", () => new RecapDialog(this, r)); }
        public void OpenBackups() { OpenSingle("__backups__", () => new BackupsDialog(this)); }

        void OpenSingle(string key, Func<Form> make)
        {
            Form d;
            if (_dialogs.TryGetValue(key, out d) && !d.IsDisposed) { d.Activate(); return; }
            Form f = make();
            RegisterDialog(key, f);
            f.Show(this);
        }

        public void OpenSettings()
        {
            Form d;
            if (_dialogs.TryGetValue("__settings__", out d) && !d.IsDisposed) { d.Activate(); return; }
            var dlg = new SettingsDialog(this);
            RegisterDialog("__settings__", dlg);
            dlg.Show(this);
        }

        void RegisterDialog(string key, Form f)
        {
            _dialogs[key] = f;
            f.FormClosed += delegate { Form cur; if (_dialogs.TryGetValue(key, out cur) && cur == f) _dialogs.Remove(key); };
        }

        public void CloseOtherDialogs(Form keep)
        {
            foreach (Form f in new List<Form>(_dialogs.Values)) if (f != keep) { try { f.Close(); } catch { } }
        }

        public void CloseDialogs()
        {
            foreach (Form f in new List<Form>(_dialogs.Values)) { try { f.Close(); } catch { } }
            _dialogs.Clear();
        }

        public void ExportCsv(IWin32Window owner)
        {
            using (var dlg = new SaveFileDialog
            {
                Title = "Export usage", DefaultExt = "csv", FileName = "time-usage.csv", AddExtension = true,
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*", OverwritePrompt = true
            })
            {
                if (dlg.ShowDialog(owner) != DialogResult.OK) return;
                try { File.WriteAllText(dlg.FileName, _svc.ExportCsv(), new UTF8Encoding(true)); }
                catch (Exception ex)
                {
                    MessageBox.Show(owner, ex.Message, "Export failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
