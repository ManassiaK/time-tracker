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
            if (!it.Selected) { _list.SelectedItems.Clear(); it.Selected = true; }   // right-clicking inside a selection keeps it
            List<AppRow> apps = SelectedApps();
            if (apps.Count > 1) { ShowManyMenu(apps, e.Location); return; }
            var row = (AppRow)it.Tag;
            if (row.IsDetail)   // a website / document row has no app menu: only the spicy tick
            {
                if (row.MoreRow || !_svc.SpicyOn) return;
                _detailSpicy.Checked = IsSpicyRow(row);
                _detailMenu.Show(_list, e.Location);
                return;
            }
            if (Categories.IsKey(row.Exe)) { ShowCategoryMenu(row.Exe, e.Location); return; }
            _menuIgnore.Text = row.Ignored ? "Track again" : "Stop tracking";
            _menuSpicy.Visible = _svc.SpicyOn;   // only while spicy content is on (Settings > General)
            _menuSpicy.Checked = _menuSpicy.Visible && IsSpicyRow(row);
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
            if (Categories.IsKey(exe)) OpenCategory(exe);   // a category's hub, like an app's details
            else OpenApp(exe);
        }

        /// <summary>"Set daily limit…": the app's details, with the cursor in the limit box.</summary>
        void SetLimitSelected()
        {
            AppRow r = _list.SelectedRow;
            if (r == null || r.IsDetail || r.MoreRow || Categories.IsKey(r.Exe)) return;
            OpenApp(r.Exe);
            var ad = TopDialog as AppDialog;
            if (ad != null) ad.FocusLimit();
        }

        /// <summary>The selected rows that are apps (no site, document or category rows).</summary>
        List<AppRow> SelectedApps()
        {
            var apps = new List<AppRow>();
            foreach (AppRow r in _list.SelectedRows) if (!r.IsDetail && !r.MoreRow && !Categories.IsKey(r.Exe)) apps.Add(r);
            return apps;
        }

        ContextMenuStrip _manyMenu;

        /// <summary>The right-click menu for several selected apps: set their category, or stop / resume tracking them.</summary>
        public ContextMenuStrip BuildManyMenu(List<AppRow> apps)
        {
            var exes = new List<string>();
            bool anyTracked = false, anyIgnored = false;
            foreach (AppRow a in apps) { exes.Add(a.Exe); if (a.Ignored) anyIgnored = true; else anyTracked = true; }
            var menu = new ContextMenuStrip { ShowImageMargin = false, Font = Theme.Base };
            menu.Items.Add(new ToolStripMenuItem(apps.Count + " apps selected") { Enabled = false, Font = new Font(Theme.Base, FontStyle.Bold) });
            menu.Items.Add(new ToolStripSeparator());
            var cat = new ToolStripMenuItem("Set category");
            var sub = (ToolStripDropDownMenu)cat.DropDown;
            sub.ShowImageMargin = false;
            sub.Font = Theme.Base;
            foreach (string c in _svc.AllCategories())
            {
                string target = c;
                var mi = new ToolStripMenuItem(c);
                mi.Click += delegate { Guard(delegate { _svc.SetCategory(exes, target); RefreshAll(true, false); }); };
                cat.DropDownItems.Add(mi);
            }
            cat.DropDownItems.Add(new ToolStripSeparator());
            var auto = new ToolStripMenuItem("Automatic");
            auto.Click += delegate { Guard(delegate { _svc.SetCategory(exes, ""); RefreshAll(true, false); }); };
            cat.DropDownItems.Add(auto);
            menu.Items.Add(cat);
            if (anyTracked)
            {
                var stop = new ToolStripMenuItem("Stop tracking them");
                stop.Click += delegate { Guard(delegate { _svc.SetIgnored(exes, true); RefreshAll(false, false); }); };
                menu.Items.Add(stop);
            }
            if (anyIgnored)
            {
                var again = new ToolStripMenuItem("Track them again");
                again.Click += delegate { Guard(delegate { _svc.SetIgnored(exes, false); RefreshAll(false, false); }); };
                menu.Items.Add(again);
            }
            return menu;
        }

        void ShowManyMenu(List<AppRow> apps, Point at)
        {
            if (_manyMenu != null) _manyMenu.Dispose();
            _manyMenu = BuildManyMenu(apps);
            _manyMenu.Show(_list, at);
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
                    var rules = new ToolStripMenuItem("Title rules");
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
                    bool has = _meta.TryGetValue(app.Exe, out info);
                    string guess = Categories.Guess(app.Exe, has ? info.Path : null, has ? info.Name : null);
                    var auto = new ToolStripMenuItem("Automatic (" + guess + ")");
                    auto.Click += delegate { Guard(delegate { _svc.SetCategory(app.Exe, ""); RefreshAll(true, false); }); };
                    mi.DropDownItems.Add(auto);
                    var other = new ToolStripMenuItem("New category…");
                    other.Click += delegate { OpenApp(app.Exe); };   // its details window has a category box you can type into
                    mi.DropDownItems.Add(other);
                    if (app.RuleSeconds > 0.5)
                        mi.DropDownItems.Add(new ToolStripMenuItem(Fmt.Dur(app.RuleSeconds) + " of this is from a title rule and stays") { Enabled = false });
                }
                var details = new ToolStripMenuItem("Details");
                details.Click += delegate { OpenApp(app.Exe); };
                mi.DropDownItems.Add(new ToolStripSeparator());
                mi.DropDownItems.Add(details);
                menu.Items.Add(mi);
            }
            // the category's own page, where it has one
            CatalogEntry page = DialogCatalog.Find(string.Equals(cat, "Games", StringComparison.OrdinalIgnoreCase) ? "games"
                                                 : string.Equals(cat, "Browsing", StringComparison.OrdinalIgnoreCase) ? "sites" : "");
            if (page != null)
            {
                menu.Items.Add(new ToolStripSeparator());
                var open = new ToolStripMenuItem("Open " + page.Text);
                open.Click += delegate { Open(page.Id); };
                menu.Items.Add(open);
            }
            menu.Items.Add(new ToolStripSeparator());
            var hub = new ToolStripMenuItem("Details");   // the category's hub (its double-click too)
            hub.Click += delegate { OpenCategory(catKey); };
            menu.Items.Add(hub);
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

        /// <summary>Your spicy mark's key for a row: the app's key, or "site:Name" / "doc:Name"; null for any other row.</summary>
        static string SpicyKey(AppRow r)
        {
            if (r.MoreRow || Categories.IsKey(r.Exe)) return null;
            if (!r.IsDetail) return r.Exe;
            string[] p = r.Exe.Split(UsageStore.Sep);   // parent, kind, name
            return p.Length >= 3 ? SpicyMarks.NameKey(p[1], p[2]) : null;
        }

        /// <summary>Whether a row is spicy now (your mark, else the guess), whether or not the pepper is shown.</summary>
        bool IsSpicyRow(AppRow r)
        {
            string key = SpicyKey(r);
            if (key == null) return false;
            Dictionary<string, bool> marks = _svc.SpicyMarksNow();
            if (!r.IsDetail) { AppInfo a; _meta.TryGetValue(r.Exe, out a); return Service.IsSpicyApp(marks, r.Exe, a); }
            int colon = key.IndexOf(':');
            return Service.IsSpicyName(marks, key.Substring(0, colon), key.Substring(colon + 1));
        }

        /// <summary>The "Spicy" tick on a row's menu: marks the app, website or document the other way (CoreSpicy.cs).</summary>
        void ToggleSpicySelected()
        {
            AppRow r = _list.SelectedRow;
            string key = r != null ? SpicyKey(r) : null;
            if (key == null) return;
            bool now = IsSpicyRow(r);
            Guard(delegate { _svc.MarkSpicy(key, !now); RefreshAll(false, false); });
        }

        void DeleteSelected()
        {
            AppRow r = _list.SelectedRow;
            if (r == null || r.IsDetail) return;
            if (Msg.Show(this, "Delete ALL recorded time for " + r.Name + "?\n\n" + DialogUi.BeforeDeleteNote, "Delete data",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Guard(delegate { _svc.DeleteUsage(r.Exe, null); RefreshAll(true, false); });
        }

        public void Guard(Action a)
        {
            try { a(); }
            catch (UserException ex) { Msg.Show(this, ex.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information); }
            catch (Exception ex)
            {
                Log.Error("action failed", ex);
                Msg.Show(this, "Something went wrong:\n" + ex.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public Service Svc { get { return _svc; } }

        public void OpenApp(string exe)
        {
            Form d;
            if (_dialogs.TryGetValue(exe, out d) && !d.IsDisposed) { ShowDialogPage(d); return; }
            var dlg = new AppDialog(this, exe);
            RegisterDialog(exe, dlg);
            ShowDialogPage(dlg);
        }

        /// <summary>A category's hub page (<see cref="CategoryDialog"/>), one per category ("cat:Name").</summary>
        public void OpenCategory(string catKey)
        {
            Form d;
            if (_dialogs.TryGetValue(catKey, out d) && !d.IsDisposed) { ShowDialogPage(d); return; }
            var dlg = new CategoryDialog(this, catKey);
            RegisterDialog(catKey, dlg);
            ShowDialogPage(dlg);
        }

        /// <summary>Open a dialog of <see cref="DialogCatalog"/> by id, as a page of this window. From a menu, a shortcut
        /// or a notification it replaces the pages that are up; <paramref name="over"/> puts it on top of them instead
        /// (Customize from Progress), so Back returns there.</summary>
        public void Open(string id, bool over = false)
        {
            CatalogEntry e = DialogCatalog.Find(id);
            if (e == null) throw new ArgumentException("no dialog " + id);
            Open(e, over);
        }

        void Open(CatalogEntry e, bool over = false)
        {
            if (e.Make == null) { e.Run(this); return; }
            string key = "__" + e.Id + "__";
            ChangePage(over ? Way.Forward : Way.Top, delegate
            {
                Form d;
                if (!over) ClosePages(_dialogs.TryGetValue(key, out d) && !d.IsDisposed ? DialogPage.Of(d) : null);
                OpenSingle(key, () => e.Make(this));
            });
        }

        // shortcuts for the dialogs opened from other places (tray, settings, the app list, Progress)
        public void OpenFocus() { Open("focus"); }
        public void OpenSites() { Open("sites"); }
        public void OpenRules() { Open("rules"); }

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
                Msg.Show(this, "Couldn't open the report:\n" + ex.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public void OpenYearInReview(int year)
        {
            Guard(delegate { OpenHtml("year-in-review-" + year + ".html", Report.Year(_svc, year)); });
        }

        public void OpenLimits() { Open("limits"); }
        public void OpenProgress() { ShowProgress(); }

        // ------------------------------------------------------------ pages
        // Progress and every dialog open as a page of this window: there is no second window to close. A page takes the
        // place of everything between the header and the footer. Those rows are hidden while a page is up (they keep
        // their numbered cells, so the footer stays put) and the page host takes their cells: two controls laid over
        // each other come out wrong in DrawToBitmap, which the pictures and tests use. Pages stack (Customize over
        // Progress, an app's details over Search): only the top one is visible, and Back or Esc returns to the one below.
        Panel _pageHost;
        readonly List<Control> _pages = new List<Control>();
        ProgressPage _progress;

        /// <summary>The Progress page, once it has been opened (null before).</summary>
        public ProgressPage ProgressView { get { return _progress; } }
        public bool ProgressShowing { get { return _progress != null && TopPage == _progress; } }
        /// <summary>True while a page covers the tracked time.</summary>
        public bool PageShowing { get { return _pages.Count > 0; } }
        public Control TopPage { get { return _pages.Count > 0 ? _pages[_pages.Count - 1] : null; } }
        /// <summary>The dialog shown as the top page; null for none or for Progress.</summary>
        public Form TopDialog { get { DialogPage p = TopPage as DialogPage; return p != null ? p.Dialog : null; } }

        int _changing;
        Way _where;                                              // how the change that is on goes
        readonly List<Control> _deeper = new List<Control>();    // the pages that were one step deeper: closing one is a step back

        /// <summary>Change what lies under the header, with a transition from the one to the other (<see cref="PageFade"/>): another part of the app
        /// (the rail and its menus), one step deeper (a row, a button on a page) or back. Changes inside each other are one, and
        /// the outer one says which.</summary>
        void ChangePage(Way where, Action change)
        {
            if (_changing > 0) { change(); return; }
            _where = where;
            Control before = TopPage;
            Rectangle body = RectangleToClient(_root.RectangleToScreen(new Rectangle(0, _hdr.Bottom, _root.Width, _root.Height - _hdr.Bottom)));
            bool fading = PageFade.Current != null;   // the page is still coming: a second click on the same thing lets it
            PageFade fade = PageFade.Begin(this, body, where);
            _changing++;
            bool done = false;
            try { change(); done = true; }
            finally
            {
                _changing--;
                if (fade != null && (!done || TopPage == before && !fading)) fade.Dispose();   // the same page as before
            }
            if (fade != null && !fade.IsDisposed)
                fade.Go(before != null && PageShowing ? RectangleToClient(_pageHost.RectangleToScreen(_pageHost.ClientRectangle)) : Rectangle.Empty, _root);
        }

        void PushPage(Control page) { ChangePage(Way.Forward, delegate { Push(page); }); }

        void Push(Control page)
        {
            if (_pageHost == null)
            {
                // a card on the window's ground, like the main view's, the page inside its rounded corners
                _pageHost = new CardPanel { Visible = false, Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(14), 0, 0), BackColor = Theme.Bg,
                                            Padding = new Padding(Theme.Px(CardPad), Theme.Px(6), Theme.Px(CardPad - 6), Theme.Px(14)) };
                _root.Controls.Add(_pageHost, 0, 1);
                _root.SetRowSpan(_pageHost, _root.RowCount - 1);   // every row but the header
            }
            _root.SuspendLayout();
            ShowBody(false);
            foreach (Control p in _pages) if (p != page) p.Visible = false;
            _pages.Remove(page);
            _pages.Add(page);
            _deeper.Remove(page);
            if (_where == Way.Forward) _deeper.Add(page);
            if (page.Parent != _pageHost) { page.Dock = DockStyle.Fill; _pageHost.Controls.Add(page); }
            page.Visible = true;
            _pageHost.Visible = true;
            _root.ResumeLayout(true);
            UpdateRail();
        }

        /// <summary>Take a page away (wherever it is in the stack) and show what was under it. <paramref name="first"/> is what the
        /// page itself has to do then: not before, or the picture of it that fades out is an empty one.</summary>
        public void PopPage(Control page, Action first = null)
        {
            if (!_pages.Contains(page)) { if (first != null) first(); return; }
            ChangePage(_deeper.Contains(page) ? Way.Back : Way.Top, delegate { if (first != null) first(); Pop(page); });
        }

        void Pop(Control page)
        {
            if (!_pages.Remove(page)) return;
            _deeper.Remove(page);
            _root.SuspendLayout();
            page.Visible = false;
            if (page != _progress) { _pageHost.Controls.Remove(page); page.Dispose(); }
            Control top = TopPage;
            if (top != null) top.Visible = true;
            else { _pageHost.Visible = false; ShowBody(true); }
            _root.ResumeLayout(true);
            UpdateRail();
            if (top == null) _list.Select();
            else if (top == _progress) { _progress.Fill(); _progress.BackButton.Select(); }
            else
            {
                var under = top is DialogPage ? ((DialogPage)top).Dialog as DialogBase : null;
                if (under != null) under.Again();
                top.Select();
            }
        }

        /// <summary>Back one page (the Back button, Esc).</summary>
        public void ClosePage(Control page)
        {
            DialogPage d = page as DialogPage;
            if (d != null) { try { d.Dialog.Close(); } catch { } }   // its FormClosed pops the page
            else PopPage(page);
        }

        /// <summary>Put another page of the same group in the place of <paramref name="page"/> (its pill switch).</summary>
        public void SwitchPage(DialogPage page, string id)
        {
            if (!_pages.Contains(page)) return;
            bool deeper = _deeper.Contains(page);
            ChangePage(Way.Top, delegate
            {
                Open(id, true);
                if (TopPage != page) ClosePage(page);
            });
            if (deeper && TopPage != page && !_deeper.Contains(TopPage)) _deeper.Add(TopPage);   // it is as deep as the one it replaced
        }

        /// <summary>Back to the tracked time, or down to one page that should stay.</summary>
        public void ClosePages(Control keep = null)
        {
            if (_pages.Exists(p => p != keep)) ChangePage(Way.Top, delegate { foreach (Control p in new List<Control>(_pages)) if (p != keep) ClosePage(p); });
        }

        /// <summary>Show a dialog as a page, one step deeper than what is showing; one that is already open comes to the top.</summary>
        public void ShowDialogPage(Form f, Way where = Way.Forward)
        {
            ChangePage(where, delegate
            {
                DialogPage page = DialogPage.Of(f);
                if (page == null) page = new DialogPage(this, f);
                PushPage(page);
                page.Start();
            });
        }

        public void ShowProgress()
        {
            ChangePage(Way.Top, delegate
            {
                if (_progress == null) _progress = new ProgressPage(this) { Visible = false };
                bool again = _pages.Contains(_progress);
                ClosePages(_progress);
                _progress.Fill();
                PushPage(_progress);
                if (!again) { _progress.ToTop(); _progress.GrowIn(); }   // it opens on the quests, wherever the badges were left
                _progress.BackButton.Select();
            });
        }

        public void HideProgress() { if (_progress != null) PopPage(_progress); }

        public void ToggleProgress() { if (ProgressShowing) HideProgress(); else ShowProgress(); }

        /// <summary>Redraw the Progress page after something it shows changed (a look picked in Customize).</summary>
        public void RefreshProgress() { if (_progress != null && _pages.Contains(_progress)) _progress.Fill(); }

        /// <summary>Show or hide the rows between the header and the footer.</summary>
        void ShowBody(bool show)
        {
            foreach (Control c in _root.Controls) if (c != _hdr && c != _pageHost) c.Visible = show;
        }
        public void OpenRewards() { Open("rewards", true); }
        /// <summary>Redraw the game strip after a look changed (the colour), without a full refresh.</summary>
        public void RefreshGame() { try { RenderGame(); } catch (Exception ex) { Log.Error("game refresh failed", ex); } }
        /// <summary>Open Reports on the day, week, month or year that has <paramref name="day"/> in it (the notices, Records).</summary>
        public void OpenReport(string kind, DateTime day, bool over = false)
        {
            Open("reports", over);
            var r = TopDialog as ReportDialog;
            if (r != null) r.ShowPeriod(kind, day);
        }
        public void OpenBackups() { Open("backups"); }

        // (no message about what was typed there: see DialogBase.OnFormClosing)
        void OpenSingle(string key, Func<Form> make)
        {
            Form d;
            if (_dialogs.TryGetValue(key, out d) && !d.IsDisposed) { ShowDialogPage(d); return; }
            Form f = make();
            RegisterDialog(key, f);
            ShowDialogPage(f);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Shortcut(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>The main window's shortcuts (README, "Keyboard"): 1-4 the period, Left/Right a day back or on, C apps or
        /// categories, Ctrl+F search, Ctrl+, settings. Esc: back, or show everything again when the list is narrowed. Text boxes keep their keys, the pill switches
        /// their arrows, and the list its arrows on a row that opens or closes.</summary>
        public bool Shortcut(Keys k)
        {
            if (k == (Keys.Control | Keys.F)) { Open("search"); return true; }
            if (k == (Keys.Control | Keys.Oemcomma)) { OpenSettings(); return true; }
            if (PageShowing)   // the keys below act on the view under the page
            {
                if (k == Keys.Escape && !UI.DropDownOpen(TopPage)) { ClosePage(TopPage); return true; }
                return false;
            }
            if (k == Keys.Escape && Filtering) { ClearFilters(); return true; }
            Control f = FocusedControl();
            if (f is TextBoxBase || f is ComboBox || f is UpDownBase) return false;
            if (k == (Keys.Control | Keys.Z)) return Undo();
            if (k >= Keys.D1 && k <= Keys.D4) { PickRange(Period.All[k - Keys.D1].Key); return true; }
            if (k == Keys.C) { SetGrouping(!_byCategory); return true; }
            if ((k == Keys.Left || k == Keys.Right) && DayMode && !(f is AppList && ListTakes(k)) && !(f is Segmented))
            {
                Step(k == Keys.Left ? -1 : 1);
                return true;
            }
            return false;
        }

        /// <summary>The control that has the keyboard, inside nested containers; null when none.</summary>
        Control FocusedControl()
        {
            Control c = ActiveControl;
            while (c is ContainerControl && ((ContainerControl)c).ActiveControl != null) c = ((ContainerControl)c).ActiveControl;
            return c;
        }

        /// <summary>The period shown: today, day (a past day), 7, 30 or all.</summary>
        public string Mode { get { return _mode; } }
        /// <summary>The day shown while <see cref="Mode"/> is today or day.</summary>
        public DateTime Day { get { return _mode == "today" ? _svc.Today : _day; } }

        public void OpenSettings()
        {
            Form d;
            if (_dialogs.TryGetValue("__settings__", out d) && !d.IsDisposed) { ShowDialogPage(d, Way.Top); return; }
            var dlg = new SettingsDialog(this);
            RegisterDialog("__settings__", dlg);
            ShowDialogPage(dlg, Way.Top);
        }

        /// <summary>Settings on the tab that has "Update now": the footer's "Update available" and a click on the update
        /// notice. Settings reopens on the tab used last, and one that is already up stays as it is, so without this a
        /// click showed some other tab, or changed nothing. One opened before the check found the version has no
        /// "Update now" at all: it is built again.</summary>
        public void OpenUpdate()
        {
            Form d;
            SettingsDialog old = _dialogs.TryGetValue("__settings__", out d) ? d as SettingsDialog : null;
            if (old != null && !old.IsDisposed && old.UpdateButton == null && _svc.AvailableUpdate != null) old.Close();
            OpenSettings();
            var sd = TopDialog as SettingsDialog;
            if (sd != null) sd.ShowUpdate();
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

        /// <summary>True while the window is going away with its pages: they save what was typed without asking.</summary>
        public bool Leaving { get; private set; }

        public void CloseDialogs()
        {
            Leaving = true;
            foreach (Form f in new List<Form>(_dialogs.Values)) { try { f.Close(); } catch { } }
            _dialogs.Clear();
            Leaving = false;
        }

        /// <summary>The window that replaces this one (another size or theme) shows the same: the day or period, what the
        /// list is narrowed to, the open rows. Returns what opens the same pages in it, for once it is on the screen.</summary>
        public Action HandOverView(MainForm next)
        {
            next._mode = _mode; next._day = _day; next._followToday = _followToday;
            next._filterBucket = _filterBucket; next._filterCat = _filterCat;
            foreach (string exe in _expanded) next._expanded.Add(exe);
            next.PaintRange();
            next.RefreshAll(true, false);
            var open = new List<Action>();
            foreach (Control page in _pages)
            {
                if (page == _progress) { open.Add(next.ShowProgress); continue; }
                Form f = page is DialogPage ? ((DialogPage)page).Dialog : null;
                string key = null;
                foreach (var kv in _dialogs) if (kv.Value == f) key = kv.Key;
                if (f == null || key == null) continue;
                string k = key;
                var app = f as AppDialog;
                var report = f as ReportDialog;
                if (app != null) { int tab = app.Tab; open.Add(delegate { next.OpenApp(k); ((AppDialog)next.TopDialog).ShowTab(tab); }); }
                else if (f is CategoryDialog) open.Add(delegate { next.OpenCategory(k); });
                else if (f is SettingsDialog) open.Add(next.OpenSettings);
                else if (report != null) { string kind = report.Data.Kind; DateTime day = Fmt.ParseDay(report.Data.Start); open.Add(delegate { next.OpenReport(kind, day, true); }); }
                else open.Add(delegate { next.Open(k.Trim('_'), true); });
            }
            return delegate { foreach (Action a in open) Guard(a); };
        }

        /// <summary>Tools > Open data folder: the usage files, settings.ini and tracker.log, in Explorer.</summary>
        public void OpenDataFolder()
        {
            try { Process.Start("explorer.exe", "\"" + _svc.Store.Dir + "\""); }
            catch (Exception ex) { Log.Error("open data folder failed", ex); }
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
                try { File.WriteAllText(dlg.FileName, _svc.ExportCsv(), new UTF8Encoding(true)); _svc.NoteExported(); }
                catch (Exception ex)
                {
                    Msg.Show(owner, ex.Message, "Export failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
