using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using TimeTracker;

/// <summary>The main window and every dialog (the rest of the UI tests is in UiTests.cs).</summary>
static partial class UiTests
{
    // ------------------------------------------------------------------ main window and dialogs
    // data from a newer build: the window says nothing is saved
    static void TestReadOnlyWindow()
    {
        string dir = NewDir();
        File.WriteAllText(Path.Combine(dir, "settings.ini"), "data_version=" + (UsageStore.DataVersion + 1) + "\n");
        var store = new UsageStore(dir);
        var tracker = new Tracker(store, () => new Sample("code.exe", null, "x", 0), null, 1.0);
        var svc = new Service(store, tracker, () => new DateTime(2026, 12, 3));
        using (var form = new MainForm(svc, tracker))
        {
            form.RefreshAll(false, true);
            Check(form.StatusText.StartsWith("Read-only"), "a read-only window says so in the header: " + form.StatusText);
        }
        var normal = new UsageStore(NewDir());
        var t2 = new Tracker(normal, () => new Sample("code.exe", null, "x", 0), null, 1.0);
        using (var form = new MainForm(new Service(normal, t2, () => new DateTime(2026, 12, 3)), t2))
        {
            form.RefreshAll(false, true);
            Check(!form.StatusText.StartsWith("Read-only"), "a normal window doesn't: " + form.StatusText);
        }
    }

    // a newer version found by the daily check: the rail says so, and a click leads to "Update now" in Settings
    static void TestUpdateButton()
    {
        var store = new UsageStore(NewDir());
        var tracker = new Tracker(store, () => new Sample("code.exe", null, "x", 0), null, 1.0);
        var svc = new Service(store, tracker, () => new DateTime(2026, 12, 3));
        string shipped = Updates.PublicKey;
        using (var key = new System.Security.Cryptography.RSACryptoServiceProvider(2048))
        using (var form = new MainForm(svc, tracker))
        try
        {
            key.PersistKeyInCsp = false;
            Updates.PublicKey = key.ToXmlString(false);
            StopPolling(form);
            form.ShowInTaskbar = false; form.Location = new Point(-30000, -30000); form.Show(); Application.DoEvents();
            form.RefreshAll(false, true); Application.DoEvents();
            Check(!form.UpdateShown && !form.UpdateButton.Visible, "no update: no button in the rail");
            string m = Updates.Manifest("2999.1.1", new string('a', 64));
            string sig = Convert.ToBase64String(key.SignHash(Updates.SignedHash(Updates.Parse(m)), System.Security.Cryptography.CryptoConfig.MapNameToOID("SHA256")));
            Check(svc.TakeManifest(m, sig) != null, "the test's update is taken");
            form.RefreshAll(false, true); Application.DoEvents();
            Check(form.UpdateShown && form.UpdateButton.Visible, "a newer version shows \"Update\" in the rail");
            Button ub = form.UpdateButton;
            using (Bitmap b = new Bitmap(ub.Width, ub.Height))
            {
                ub.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                Check(HasColour(b, Theme.AccentSoft), "and it is drawn in the tonal accent colour");
            }
            Eq(null, form.RootLayoutProblem(), "the rows are as before with the button showing");
            form.UpdateButton.PerformClick(); Application.DoEvents();
            var sd = form.TopDialog as SettingsDialog;
            Check(sd != null && sd.UpdateButton != null && sd.UpdateButton.Visible, "a click opens Settings on the tab where \"Update now\" is");
            Check(form.UpdateButton.Visible, "it stays while a page is up");
            sd.ShowTab(0); Application.DoEvents();
            Check(!sd.UpdateButton.Visible, "(another tab hides \"Update now\")");
            form.UpdateButton.PerformClick(); Application.DoEvents();
            Check(form.TopDialog == sd && sd.UpdateButton.Visible, "with Settings up on another tab, a click turns it to \"Update now\"");
            // Settings opened before the check found the version has no "Update now": a click builds it again, on the
            // tab with "Update now" although the tab used last is another one
            form.ClosePages(); svc.TakeManifest("", null);
            form.OpenSettings(); Application.DoEvents();
            var before = form.TopDialog as SettingsDialog;
            Check(before != null && before.UpdateButton == null, "no update: Settings has no \"Update now\"");
            Check(svc.TakeManifest(m, sig) != null, "the update is found while Settings is open");
            form.RefreshAll(false, true); Application.DoEvents();
            form.UpdateButton.PerformClick(); Application.DoEvents();
            sd = form.TopDialog as SettingsDialog;
            Check(sd != null && sd != before && sd.UpdateButton != null && sd.UpdateButton.Visible, "Settings opened before the version was found gets \"Update now\" on a click");
            svc.SetUpdateCheck(false);
            form.RefreshAll(false, true); Application.DoEvents();
            Check(!form.UpdateShown && !form.UpdateButton.Visible, "with the check turned off it goes away");
        }
        finally { Updates.PublicKey = shipped; }
    }

    static void Near(double want, double got, string what) { Check(Math.Abs(want - got) < 0.01, what + ": " + got + " (want " + want + ")"); }

    static double Secs(UsageStore st, string a, string b)
    {
        double t = 0;
        foreach (var r in st.Rows(a, b)) t += r.Seconds;
        return t;
    }

    // at start the window doesn't wait for the game: the strip is empty until the replay is in, then fills
    static void TestWindowBeforeTheGame()
    {
        var store = new UsageStore(NewDir());
        DateTime today = new DateTime(2026, 12, 3);
        for (int i = 400; i >= 0; i--)
        {
            string d = Fmt.Iso(today.AddDays(-i));
            store.AddUsage(d, 10, "code.exe", "", 3 * 3600);
            store.AddUsage(d, 14, "chrome.exe", "", 1800);
            store.AddSegment(d, "code.exe", 10 * 3600, 13 * 3600);
        }
        var tracker = new Tracker(store, () => new Sample("code.exe", null, "x", 0), null, 1.0);
        var svc = new Service(store, tracker, () => today) { ReplayInBackground = true, FirstReplayWaitMs = 0 };
        using (var form = new MainForm(svc, tracker))
        {
            StopPolling(form);
            form.ShowInTaskbar = false; form.Location = new Point(-30000, -30000); form.Show(); Application.DoEvents();
            // (on a fast machine the worker may be done already: then the game is simply there)
            if (form.LastGame == null)
            {
                Check(form.GameStrip.State == null, "before the game: the strip shows nothing");
                Check(form.StatusText.Length > 0 && form.RootLayoutProblem() == null, "before the game: the window is up without it: " + form.RootLayoutProblem());
            }
            Check(svc.WaitForGameReplay(30000), "before the game: the replay finishes");
            form.GameArrived();
            Check(form.LastGame != null && form.LastGame.Level > 1, "the game arrived: the window has it");
            Check(form.GameStrip.State != null && form.GameStrip.Width > Theme.Px(60), "the game arrived: the strip is in the header (" + form.GameStrip.Width + " px)");
            form.AllowClose = true;
        }
    }

    // a stretch chosen on Today's timeline: the menu removes it, the list hint offers Undo, Ctrl+Z undoes
    static void TestRemoveTimeWindow()
    {
        var store = new UsageStore(NewDir());
        DateTime today = DateTime.Today;
        string d = Fmt.Iso(today);
        store.AddUsage(d, 10, "code.exe", "", 3600);
        store.AddSegment(d, "code.exe", 10 * 3600, 11 * 3600);
        var tracker = new Tracker(store, () => new Sample("code.exe", null, "x", 0), null, 1.0);
        var svc = new Service(store, tracker, () => today);
        using (var form = new MainForm(svc, tracker))
        {
            StopPolling(form);
            form.ShowInTaskbar = false; form.Location = new Point(-30000, -30000); form.Show(); Application.DoEvents();
            form.PickRange("today"); Application.DoEvents();
            TimelineControl tl = form.TimelineStrip;
            double origin = tl.Origin;
            float x10 = 0;
            for (int x = 0; x < tl.Width; x++) if (tl.SecondsAt(x) >= 10 * 3600) { x10 = x; break; }
            Check(Math.Abs(tl.SecondsAt(x10) - 10 * 3600) <= 15 * 60, "the timeline turns x back into the time under it: " + tl.SecondsAt(x10));
            Check(tl.SecondsAt(-100) == origin && tl.SecondsAt(tl.Width + 100) == origin + 86400, "outside the strip: its ends");
            Check(Math.Abs(tl.SecondsAt(x10 + 1) % 60) < 1e-6, "rounded to the minute");

            Check(!form.ListHintText.Contains("Undo"), "no undo offered before an edit");
            using (ContextMenuStrip m = form.RangeMenu(10 * 3600, 10.5 * 3600))
            {
                Check(m.Items[0].Text.StartsWith("Remove ") && m.Items[0].Text.Contains("30m"), "the menu says what it removes: " + m.Items[0].Text);
                m.Items[0].PerformClick();
            }
            Application.DoEvents();
            Near(1800, Secs(store, d, d), "half an hour removed");
            Check(!tl.HasSelection, "the shading goes once it's done");
            Check(form.ListHintText.StartsWith("Removed ") && form.ListHintText.Contains("Undo"), "the list hint offers undo: " + form.ListHintText);
            Check(form.Shortcut(Keys.Control | Keys.Z), "Ctrl+Z undoes");
            Near(3600, Secs(store, d, d), "the time is back");
            Check(!form.ListHintText.Contains("Undo"), "nothing left to undo: " + form.ListHintText);
            Check(!form.Shortcut(Keys.Control | Keys.Z), "Ctrl+Z with nothing to undo does nothing");
        }
    }

    /// <summary>The main window's layout at the size set now (TestScale: 90% and 200%).</summary>
    static void CheckWindowLayout()
    {
        using (var window = new SampleWindow())
        {
            CheckRows(window.Form);
            CheckHeaderFits(window.Form);
        }
    }

    /// <summary>Every row of the window keeps its place in every period, view and fold, and the list its room.</summary>
    static void CheckRows(MainForm form)
    {
        foreach (string range in new[] { "today", "7", "30", "all" })
            foreach (bool cats in new[] { false, true })
                foreach (bool folded in new[] { false, true })
                {
                    form.PickRange(range); form.SetGrouping(cats); form.SetChartFolded(folded); Application.DoEvents();
                    string p = form.RootLayoutProblem();
                    Check(p == null, "every row of the window keeps its control (" + range + (cats ? ", categories" : ", apps") + (folded ? ", chart folded" : "") + "): " + p);
                }
        form.SetGrouping(false); form.SetChartFolded(false);
        form.PickRange("today"); Application.DoEvents();
        int bottom = form.ListControl.Bottom, height = form.ListControl.Height;
        foreach (string range in new[] { "7", "all" })
        {
            form.PickRange(range); Application.DoEvents();
            Check(Math.Abs(form.ListControl.Bottom - bottom) <= 1, "list keeps its place at the bottom in range " + range + ": " + form.ListControl.Bottom + " vs " + bottom);
            Check(form.ListControl.Height >= height - Theme.Px(30), "list isn't squeezed in range " + range + ": " + form.ListControl.Height + " vs " + height);
        }
        form.PickRange("today");
    }

    /// <summary>The header's three parts sit side by side, at the window's normal size and its smallest.</summary>
    static void CheckHeaderFits(MainForm form)
    {
        if (form.MinimumSize.Width < Theme.Px(720))   // the window's least width, cut to the screen: too narrow for any header
        {
            Skip("the header doesn't overlap at " + Theme.ScalePercent + "%", "the screen is narrower than the window's smallest size");
            return;
        }
        GameStrip gs = form.GameStrip;
        Func<bool> fits = () =>
        {
            var hp = (TableLayoutPanel)gs.Parent; Control left = hp.GetControlFromPosition(0, 0), right = hp.GetControlFromPosition(2, 0);
            return left.Right <= gs.Left + 1 && gs.Right <= right.Left + 1;
        };
        Check(fits(), "the header doesn't overlap at the normal size");
        Size before = form.Size;
        form.Size = form.MinimumSize; Application.DoEvents(); form.RefreshAll(false, false); Application.DoEvents();
        Check(fits(), "the header doesn't overlap at the smallest size");
        Check(gs.Width < gs.WidthFor(gs.State, false), "the strip drops its XP bar when space is tight");
        form.Size = before; Application.DoEvents(); form.RefreshAll(false, false);
    }

    /// <summary>A main window on made-up data (today: Code, Chrome with ten websites and its limit reached; yesterday: a
    /// game), shown far off-screen: child controls only lay out once the form is shown. The sampler is a fake and the
    /// tracker thread never starts.</summary>
    sealed class SampleWindow : IDisposable
    {
        public readonly MainForm Form;
        public readonly Service Svc;
        public readonly Tracker Tracker;
        public readonly DateTime Today = DateTime.Today;
        public readonly string D, Y;   // today and yesterday

        public SampleWindow()
        {
            var store = new UsageStore(NewDir());
            string d = D = Fmt.Iso(Today), y = Y = Fmt.Iso(Today.AddDays(-1));
            store.AddUsage(d, 10, "code.exe", "Program.cs - TimeTracker - Visual Studio Code", 3600);
            store.AddUsage(d, 11, "chrome.exe", "", 1200);
            store.AddUsage(y, 20, "eldenring.exe", "", 5400);
            store.SetCategory("eldenring.exe", "Games");
            store.AddSegment(d, "code.exe", 10 * 3600, 11 * 3600);
            store.AddSegment(y, "eldenring.exe", 20 * 3600, 21.5 * 3600);
            store.AddSegment(d, "chrome.exe", 11.5 * 3600, 12 * 3600);   // a 30-minute break after Code
            store.AddStat(d, StatKeys.Prefix(StatKeys.Screen) + "discord.exe", 1800);
            store.AddStat(d, StatKeys.Of(StatKeys.Call, "discord.exe"), 900); store.AddStat(d, StatKeys.Of(StatKeys.Sound, "spotify.exe"), 600);
            store.SetLimit("chrome.exe", 600);
            for (int s = 0; s < 10; s++) store.AddStat(d, "site" + UsageStore.Sep + "chrome.exe" + UsageStore.Sep + "Site " + s, 60 + s * 10);
            store.AddStat(d, StatKeys.Of(StatKeys.Project, "code.exe", "TimeTracker"), 2400); store.AddStat(d, StatKeys.Of(StatKeys.Project, "rider64.exe", "TimeTracker"), 600);
            Tracker = new Tracker(store, () => new Sample("code.exe", null, "x", 0), null, 1.0);
            DateTime today = Today;   // not the field: the Service would hold this object, and so the window (TestPages frees it)
            Svc = new Service(store, Tracker, () => today);
            Form = new MainForm(Svc, Tracker) { ShowInTaskbar = false, Location = new Point(-30000, -30000) };
            StopPolling(Form);
            Form.Show(); Application.DoEvents();
        }

        public void Dispose() { Form.AllowClose = true; Form.Dispose(); }
    }

    /// <summary>Stops the window's own refresh every 2 seconds: it would land in the middle of a check on a busy PC, and put
    /// the real rows back where a test had set its own. The tests refresh it themselves.</summary>
    static void StopPolling(MainForm form)
    {
        var timer = (System.Windows.Forms.Timer)typeof(MainForm).GetField("_timer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(form);
        timer.Stop();
    }

    /// <summary>The main window itself: periods, the list, the chart, the header and the game. The pages: TestPages.</summary>
    static void TestMainWindow()
    {
        using (var window = new SampleWindow())
        {
            MainForm form = window.Form; Service svc = window.Svc; Tracker tracker = window.Tracker;
            DateTime today = window.Today; string d = window.D, y = window.Y;
            foreach (string range in new[] { "7", "30", "all", "today" })
            {
                string r = range;
                NoThrow(() => form.PickRange(r), "range " + r);
            }
            NoThrow(() => form.SetGrouping(true), "group by category");
            NoThrow(() => form.SetGrouping(false), "group by app");

            // keyboard shortcuts: 2 = 7 days, 1 = today, Left = yesterday, Right = back to today, C = categories and back
            Check(form.Shortcut(Keys.D2) && form.Mode == "7", "key 2 picks 7 days");
            Check(form.Shortcut(Keys.D1) && form.Mode == "today", "key 1 picks today");
            Check(form.Shortcut(Keys.Left) && form.Mode == "day", "Left goes a day back");
            Check(form.Shortcut(Keys.Right) && form.Mode == "today", "Right comes back to today");
            Check(form.Shortcut(Keys.C) && form.Shortcut(Keys.C), "C switches apps and categories");
            Check(!form.Shortcut(Keys.X), "other keys are left alone");

            // the timeline row folds to 0 outside Today; hiding the control instead would give up its cell in _root and
            // shift every row below it up (the list shrank to two rows and the footer floated mid-window in All time)
            NoThrow(() => CheckRows(form), "layout holds across ranges");

            // right-click menu of a category: its apps, each with "Move to" the other categories
            NoThrow(() =>
            {
                using (ContextMenuStrip m = form.BuildCategoryMenu("cat:Work"))
                {
                    Check(m.Items[0].Text == "Apps in Work", "category menu heading");
                    ToolStripMenuItem code = null;
                    foreach (ToolStripItem it in m.Items) if (it.Text.StartsWith("Visual Studio Code") || it.Text.StartsWith("Code")) code = it as ToolStripMenuItem;
                    Check(code != null, "category menu lists its app");
                    if (code != null)
                    {
                        Check(code.Text.EndsWith("1h 00m"), "app time shown in the menu: " + code.Text);
                        bool hasGames = false, hasWork = false;
                        foreach (ToolStripItem it in code.DropDownItems) { if (it.Text == "Games") hasGames = true; if (it.Text == "Work") hasWork = true; }
                        Check(hasGames && !hasWork, "Move to lists the other categories, not its own");
                    }
                }
                using (ContextMenuStrip m = form.BuildCategoryMenu("cat:Social"))
                    Check(m.Items[2].Text == "No apps in this period", "empty category says so");
            }, "category menu builds");

            // a daily limit on the row, and "Set daily limit…" in the right-click menu
            NoThrow(() =>
            {
                form.PickRange("today");
                AppList l = form.ListControl;
                ListViewItem chrome = null;
                foreach (ListViewItem it in l.Items) if (((AppRow)it.Tag).Exe == "chrome.exe") chrome = it;
                Check(chrome != null, "chrome is listed");
                if (chrome == null) return;
                var row = (AppRow)chrome.Tag;
                Check(row.HasLimit && row.Over && row.LimitText == "20m / 10m", "chrome's 10-minute limit is on its row and reached: " + row.LimitText);
                Eq("20m", chrome.SubItems[1].Text, "the Time column stays the plain time");
                ToolStripItem set = null;
                foreach (ToolStripItem it in form.RowMenu.Items) if (it.Text == "Set daily limit…") set = it;
                Check(set != null, "the row menu offers Set daily limit…");
                if (set == null) return;
                l.SelectedItems.Clear(); chrome.Selected = true;
                set.PerformClick(); Application.DoEvents();
                var ad = form.TopDialog as AppDialog;
                for (int w = 0; w < 20 && (ad == null || ad.LimitBox.Text != "10m"); w++) { Application.DoEvents(); System.Threading.Thread.Sleep(20); ad = form.TopDialog as AppDialog; }   // the page fills in after it is shown
                Check(ad != null && ad.LimitBox.Text == "10m", "it opens the app's details with its limit in the box");
                Check(ad == null || ad.LimitBox.Focused || !form.ContainsFocus, "and the cursor in the limit box");
                Check(ad == null || ad.SitesList.Items.Count == 10, "and its overview lists Chrome's websites");
                form.ClosePages(); Application.DoEvents();
            }, "limits in the app list");

            // click-to-expand: chrome has websites, so it gets a chevron and its sites appear under it
            NoThrow(() =>
            {
                form.PickRange("today");
                AppList l = form.ListControl;
                Func<string, int> idx = exe => { for (int i = 0; i < l.Items.Count; i++) if (((AppRow)l.Items[i].Tag).Exe == exe) return i; return -1; };
                int ci = idx("chrome.exe");
                Check(ci >= 0, "chrome is listed");
                if (ci < 0) return;
                AppRow c = (AppRow)l.Items[ci].Tag;
                Check(c.Expandable && !c.Expanded, "chrome is expandable, closed at first");
                Eq("10 sites", c.DetailHint, "hint counts its sites");
                Check(!((AppRow)l.Items[idx("code.exe")].Tag).Expandable, "an app without sites/documents is not expandable");
                int n = l.Items.Count;
                form.ToggleExpand("chrome.exe");
                Eq(n + MainForm.DetailRows + 1, l.Items.Count, "expanding adds the top sites and a +N more row");
                AppRow first = (AppRow)l.Items[ci + 1].Tag;
                Check(first.IsDetail && first.Name == "Site 9", "biggest site first, right under chrome: " + first.Name);
                Check(((AppRow)l.Items[ci + MainForm.DetailRows + 1].Tag).MoreRow, "then +N more");
                form.RefreshAll(false, false);
                Eq(n + MainForm.DetailRows + 1, l.Items.Count, "stays open across refreshes");
                using (Bitmap b = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                    Check(HasColour(b, AppList.DetailBack), "expanded rows are painted");
                    Check(!HasPepper(b, AppList.PepperSize), "no pepper on rows that aren't spicy");
                }
                // spicy (CoreSpicy.cs): a mark puts the pepper on an app and on a website, and the row menus tick it
                svc.MarkSpicy("code.exe", true);
                svc.MarkSpicy(SpicyMarks.NameKey(StatKeys.Site, "Site 9"), true);
                form.RefreshAll(false, false);
                Check(!((AppRow)l.Items[idx("code.exe")].Tag).Spicy, "spicy content is off unless you turn it on: no pepper");
                svc.SetSpicyOn(true);
                form.RefreshAll(false, false);
                ci = idx("chrome.exe");
                Check(((AppRow)l.Items[idx("code.exe")].Tag).Spicy && ((AppRow)l.Items[ci + 1].Tag).Spicy && !((AppRow)l.Items[ci + 2].Tag).Spicy
                      && !((AppRow)l.Items[ci].Tag).Spicy, "the pepper on the marked app and website only");
                Check(l.Items[idx("code.exe")].ToolTipText.Contains("Spicy"), "its hover text says so");
                using (Bitmap b = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                    Check(HasPepper(b, AppList.PepperSize), "the pepper is painted, pixel for pixel");
                }
                Check(PepperIcon.Built, "the pepper's picture is built into the exe");
                using (Bitmap b = new Bitmap(40, 40))
                {
                    using (Graphics g = Graphics.FromImage(b)) PepperIcon.DrawMask(g, new RectangleF(0, 0, 40, 40), Color.FromArgb(255, 0, 0), Color.FromArgb(0, 0, 255));
                    Check(HasColour(b, Color.FromArgb(255, 0, 0)) && HasColour(b, Color.FromArgb(0, 0, 255)), "a medal's pepper: its body and its cap tinted");
                }

                ToolStripMenuItem tick = null;
                foreach (ToolStripItem it in form.RowMenu.Items) if (it.Text == "Spicy") tick = it as ToolStripMenuItem;
                Check(tick != null && form.DetailMenu.Items[0].Text == "Spicy", "both row menus have the Spicy tick");
                l.SelectedItems.Clear(); l.Items[idx("code.exe")].Selected = true;
                if (tick != null) tick.PerformClick();
                l.SelectedItems.Clear(); l.Items[ci + 1].Selected = true;
                form.DetailMenu.Items[0].PerformClick();
                Eq("", svc.Store.GetSettings().SpicyMarks, "a click on the tick takes each mark away");
                Check(!((AppRow)l.Items[idx("code.exe")].Tag).Spicy, "and the pepper with it");
                svc.SetSpicyOn(false);
                l.SelectedItems.Clear();
                form.ToggleExpand("chrome.exe");
                Eq(n, l.Items.Count, "collapsing removes them");
                form.SetGrouping(true);
                foreach (ListViewItem it in l.Items) Check(!((AppRow)it.Tag).Expandable, "categories don't expand");
                form.SetGrouping(false);
            }, "expandable app rows");

            // several apps at once: the selection survives a refresh, and the menu sets their category in one go
            NoThrow(() =>
            {
                form.PickRange("today");
                AppList l = form.ListControl;
                Func<string, ListViewItem> item = exe => { foreach (ListViewItem it in l.Items) if (((AppRow)it.Tag).Exe == exe) return it; return null; };
                ListViewItem code = item("code.exe"), chrome = item("chrome.exe");
                Check(code != null && chrome != null, "code and chrome listed");
                if (code == null || chrome == null) return;
                l.SelectedItems.Clear(); code.Selected = true; chrome.Selected = true;
                Eq(2, l.SelectedRows.Count, "two apps selected");
                form.RefreshAll(true, false);
                Eq(2, l.SelectedRows.Count, "still two after a refresh");
                using (ContextMenuStrip m = form.BuildManyMenu(l.SelectedRows))
                {
                    Eq("2 apps selected", m.Items[0].Text, "menu header");
                    var cat = (ToolStripMenuItem)m.Items[2];
                    Eq("Set category", cat.Text, "set category item");
                    ToolStripItem social = null;
                    foreach (ToolStripItem ti in cat.DropDownItems) if (ti.Text == "Social") social = ti;
                    Check(social != null, "Social is offered");
                    if (social != null) social.PerformClick();
                    Check(m.Items.Count == 4 && m.Items[3].Text == "Stop tracking them", "stop tracking item (none is ignored yet)");
                }
                var apps = svc.Store.GetApps();
                Check(apps["code.exe"].Category == "Social" && apps["chrome.exe"].Category == "Social", "both moved to Social");
                svc.SetCategory(new[] { "code.exe", "chrome.exe" }, "");
                Check(svc.Store.GetApps()["code.exe"].Category == null, "back to automatic");
                l.SelectedItems.Clear();
            }, "several apps at once");

            // hero and change column on the real window
            NoThrow(() =>
            {
                form.PickRange("today");
                Check(form.Hero.Parts.Count >= 2, "hero splits the day by category");
                Check(form.Hero.Facts.Count >= 2, "hero lists facts");
                Check(form.Hero.Total != "0m", "hero shows the total");
                AppRow first = (AppRow)form.ListControl.Items[0].Tag;
                Check(first.HasChange, "app rows carry a change vs yesterday");
                form.PickRange("all");
                Check(!((AppRow)form.ListControl.Items[0].Tag).HasChange && form.Hero.Chip == null, "All time has nothing to compare with");
                form.PickRange("today");
            }, "hero and change column");

            // when apps swap places the list is rebuilt: the scroll position must survive it
            NoThrow(() =>
            {
                AppList l = form.ListControl;
                var many = new List<AppRow>();
                for (int i = 0; i < 60; i++) many.Add(new AppRow { Exe = "a" + i + ".exe", Name = "App " + i, Seconds = 6000 - i, Share = 0.01 });
                l.SetRows(many);
                Application.DoEvents();
                l.TopItem = l.Items[30];
                Application.DoEvents();
                int before = l.TopItem.Index;
                var swapped = new List<AppRow>(many);
                AppRow t0 = swapped[0]; swapped[0] = swapped[1]; swapped[1] = t0;
                l.SetRows(swapped);
                Application.DoEvents();
                Check(before > 0 && l.TopItem != null && l.TopItem.Index == before, "scroll kept after a reorder: " + before + " -> " + (l.TopItem != null ? l.TopItem.Index : -1));
                form.RefreshAll(true, false);
            }, "list keeps its scroll position");

            // folding the hourly chart gives the app list its room; the timeline and the rows below must stay in place
            NoThrow(() =>
            {
                Func<Type, Control> find = null;
                find = t => { var q = new Queue<Control>(); q.Enqueue(form); while (q.Count > 0) { Control c = q.Dequeue(); if (c.GetType() == t) return c; foreach (Control k in c.Controls) q.Enqueue(k); } return null; };
                Control chart = find(typeof(ChartControl)), timeline = find(typeof(TimelineControl));
                AppList l = form.ListControl;
                bool was = form.ChartFolded;
                form.SetChartFolded(false); Application.DoEvents();
                int listOpen = l.Height, tlTop = timeline.Top, chartOpen = chart.Height;
                Check(chart.Height > Theme.Px(60), "unfolded: the chart has height");
                form.SetChartFolded(true); Application.DoEvents();
                Check(form.ChartFolded, "folded");
                Check(chart.Height <= 1, "folded: the chart takes no height (" + chart.Height + ")");
                Check(timeline.Height > 0 && timeline.Top < tlTop, "folded: the timeline stays and moves up");
                // the list takes the room the chart gave up (on a short screen the chart is small, so that can be under 100 px)
                Check(l.Height - listOpen >= Math.Min(Theme.Px(100), chartOpen * 3 / 4), "folded: the list grows (" + listOpen + " -> " + l.Height + ", chart was " + chartOpen + ")");
                Check(l.Top > timeline.Bottom, "folded: the list stays below the timeline (rows did not shift)");
                // the list's scrollbar is the app's slim one: it scrolls the list, and Windows' own is gone
                using (var lf = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ClientSize = new Size(300, 200), ShowInTaskbar = false })
                {
                    var lv = new ListView { View = View.Details, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
                    lv.Columns.Add("x", 100);
                    for (int i = 0; i < 60; i++) lv.Items.Add("row " + i);
                    lf.Controls.Add(lv);
                    SlimScroll slim = SlimScroll.Attach(lv);
                    lf.Show(form); Application.DoEvents();
                    Check(slim.Shown && slim.MaxPosition > 0, "slim scrollbar: shown when the rows don't fit");
                    Check(lv.ClientSize.Width == lv.Width - SlimLook.Gutter, "slim scrollbar: takes its strip from the list, no more (" + lv.ClientSize.Width + " of " + lv.Width + ")");
                    slim.ScrollTo(slim.MaxPosition); Application.DoEvents();
                    Check(slim.Position == slim.MaxPosition && lv.TopItem != null && lv.TopItem.Index > 0, "slim scrollbar: scrolls the list to its end (" + slim.Position + " of " + slim.MaxPosition + ")");
                    slim.ScrollTo(0); Application.DoEvents();
                    Check(slim.Position == 0 && lv.TopItem.Index == 0, "slim scrollbar: and back to the top");
                    while (lv.Items.Count > 2) lv.Items.RemoveAt(2);
                    for (int w = 0; w < 50 && (slim.Shown || w == 0); w++) { lv.Refresh(); Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                    Check(!slim.Shown && lv.ClientSize.Width == lv.Width, "slim scrollbar: gone when the rows fit again");
                    lf.Close();
                }
                var sb = new SlimBar { Minimum = 0, Maximum = 99, LargeChange = 20 };
                int changes = 0;
                sb.ValueChanged += delegate { changes++; };
                sb.Value = 500;
                Check(sb.Value == 80 && changes == 1, "SlimBar: the value stops at Maximum - LargeChange + 1 (" + sb.Value + ")");
                sb.Dispose();
                form.SetChartFolded(false); Application.DoEvents();
                Check(Math.Abs(l.Height - listOpen) <= 2 && chart.Height > Theme.Px(60), "unfolding restores the layout (" + listOpen + " -> " + l.Height + ", chart " + chartOpen + " -> " + chart.Height + ")");
                form.SetChartFolded(was); Application.DoEvents();
            }, "fold the hourly chart");

            // drill down: an hour bar narrows the list, a category in the hero narrows it, a day bar opens that day
            NoThrow(() =>
            {
                form.PickRange("today"); Application.DoEvents();
                List<Bucket> hours = svc.GetSummary(d, d, false).Buckets;
                int at10 = hours.FindIndex(b => b.Key == "10"), at5 = hours.FindIndex(b => b.Key == "5");
                form.ClickBar(at5);
                Check(!form.Filtering, "an empty hour does nothing");
                form.ClickBar(at10); Application.DoEvents();
                Eq("10", form.FilterBucket, "clicking 10 AM narrows the list to it");
                AppList l = form.ListControl;
                Check(l.Items.Count == 1 && ((AppRow)l.Items[0].Tag).Exe == "code.exe", "only 10 AM's app is listed");
                Check(Math.Abs(((AppRow)l.Items[0].Tag).Share - 1) < 0.01 && !((AppRow)l.Items[0].Tag).HasChange, "share of that hour, no change column");
                form.ClickBar(at10); Application.DoEvents();
                Check(!form.Filtering && l.Items.Count >= 2, "clicking it again shows everything");

                int browsing = form.Hero.Parts.FindIndex(p => p.Name == "Browsing");
                Check(browsing >= 0, "the hero has a Browsing part");
                form.ClickCategory(browsing); Application.DoEvents();
                Eq("cat:Browsing", form.FilterCategory, "clicking a category in the hero narrows to it");
                Check(l.Items.Count == 1 && ((AppRow)l.Items[0].Tag).Exe == "chrome.exe", "only Browsing apps are listed");
                Eq(browsing, form.Hero.Selected, "the hero marks the picked category");
                Check(form.Hero.Total == Fmt.Dur(4800), "the hero keeps the whole day's total");
                form.ClickBar(hours.FindIndex(b => b.Key == "11")); Application.DoEvents();
                Check(form.FilterCategory != null && form.FilterBucket == "11" && l.Items.Count == 1, "category and hour combine (Browsing at 11 AM)");
                form.ClearFilters(); Application.DoEvents();
                Check(!form.Filtering && l.Items.Count >= 2 && form.Hero.Selected == -1, "Show all clears both");

                form.SetGrouping(true); Application.DoEvents();
                form.ClickCategory(browsing); Application.DoEvents();
                Check(form.FilterCategory != null && l.Items.Count == 1 && !((AppRow)l.Items[0].Tag).Exe.StartsWith("cat:"),
                      "from the Categories view, a hero category switches to its apps");
                form.ClearFilters();

                form.PickRange("7"); Application.DoEvents();
                List<Bucket> days = svc.GetSummary(Fmt.Iso(today.AddDays(-6)), d, false).Buckets;
                form.ClickBar(days.FindIndex(b => b.Key == y)); Application.DoEvents();
                Check(!form.Filtering && l.Items.Count == 1 && ((AppRow)l.Items[0].Tag).Exe == "eldenring.exe", "clicking a day bar opens that day");
                form.PickRange("today"); Application.DoEvents();
            }, "click to drill down");

            // the rail's two menus hold everything the old buttons did
            NoThrow(() =>
            {
                var all = new List<string>();
                foreach (ToolStripItem it in form.InsightsMenu.Items) all.Add(it.Text);
                foreach (ToolStripItem it in form.ToolsMenu.Items) all.Add(it.Text);
                var insights = new List<string>();
                foreach (ToolStripItem it in form.InsightsMenu.Items) if (!(it is ToolStripSeparator)) insights.Add(it.Text);
                Eq("Over time: calendar, trends, rhythm | Where it goes: sites, games, screens, calls | Habits: records, breaks, keyboard | Search titles | Reports",
                   string.Join(" | ", insights.ToArray()), "Insights: three groups of pages, no side menu");
                foreach (ToolStripItem it in form.InsightsMenu.Items)
                    Check(!(it is ToolStripMenuItem) || ((ToolStripMenuItem)it).DropDownItems.Count == 0, "no side menus in Insights: " + it.Text);
                foreach (string want in new[] { "Over time", "Where it goes", "Habits", "Reports", "Daily limits", "Focus session", "Title rules", "What's new", "Search titles" })
                    Check(all.Exists(t => t.StartsWith(want, StringComparison.Ordinal)), "rail menus have " + want);
                foreach (string gone in new[] { "Export CSV", "Backups", "Open data folder", "Progress" })
                    Check(!all.Exists(t => t.StartsWith(gone, StringComparison.Ordinal)), "one home for each action: " + gone + " has its own place, not in the menus");
                Check(form.InsightsMenu.Font.Equals(Theme.Base) && form.ToolsMenu.Font.Equals(Theme.Base), "rail menus use the theme font");
                Eq(MainForm.QuitText, form.ToolsMenu.Items[form.ToolsMenu.Items.Count - 1].Text, "Quit is the last item of Tools");
            }, "rail menus");

            // the tray's quick glance
            NoThrow(() =>
            {
                using (var g = new GlanceForm(svc, tracker, form, null))
                {
                    g.Location = new Point(-30000, -30000); g.Show(); Application.DoEvents();
                    Eq(2, g.Panel.Rows.Count, "quick glance lists today's apps");
                    Eq("Code", g.Panel.Rows[0].Name, "biggest first");
                    Eq(Fmt.Dur(4800), g.Panel.Total, "quick glance shows today's total");
                    Check(g.Height > Theme.Px(250) && g.Height < Screen.PrimaryScreen.WorkingArea.Height, "quick glance has a sensible height");
                    using (Bitmap b = new Bitmap(g.Width, g.Height))
                    {
                        g.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        Check(HasColour(b, Theme.Series[0]), "quick glance draws Work in its blue");
                    }
                    // focus as a state: one click starts the default session, the pop-up and the header lead with it
                    Eq("Focus 25 min", g.FocusButton.Text, "the quick glance offers a focus session");
                    g.FocusButton.PerformClick(); Application.DoEvents();
                    Check(svc.Focus != null && svc.Focus.Minutes == Service.QuickFocusMinutes && svc.Focus.Distracting.Contains("Social"),
                          "a click starts the default session");
                    Eq("Stop focus", g.FocusButton.Text, "and the button now stops it");
                    Check(g.Panel.Status.StartsWith("Focus · ", StringComparison.Ordinal) && g.Panel.Status.EndsWith(" left", StringComparison.Ordinal),
                          "the pop-up shows the time left: " + g.Panel.Status);
                    Check(g.Width >= g.FocusButton.Right, "the buttons fit the pop-up");
                    form.RefreshAll(false, true); Application.DoEvents();
                    Check(form.StatusText.StartsWith("Focus · ", StringComparison.Ordinal), "the header leads with the focus state: " + form.StatusText);
                    g.FocusButton.PerformClick(); Application.DoEvents();
                    Check(svc.Focus == null && g.FocusButton.Text == "Focus 25 min", "a second click stops it early");
                    form.RefreshAll(false, true); Application.DoEvents();
                    Check(!form.StatusText.StartsWith("Focus", StringComparison.Ordinal), "and the header is back to tracking");
                    g.Close();
                }
                // with the window closed and freed (Program.FreeWindow) the pop-up has colours and icons of its own
                using (var g = new GlanceForm(svc, tracker, null, null))
                {
                    g.Location = new Point(-30000, -30000); g.Show(); Application.DoEvents();
                    Check(g.Panel.Rows.Count == 2 && g.Panel.Rows[0].Icon != null, "without the window the quick glance lists today's apps, with icons");
                    using (Bitmap b = new Bitmap(g.Width, g.Height))
                    {
                        g.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        Check(HasColour(b, Theme.Series[0]), "and draws Work in its blue");
                    }
                    g.FocusButton.PerformClick(); g.FocusButton.PerformClick(); Application.DoEvents();
                    Check(svc.Focus == null, "and starts and stops a focus session with no window to refresh");
                    g.Close();
                }
            }, "quick glance");

            // the game: header strip, Progress window, milestone bar, confetti
            NoThrow(() =>
            {
                form.RefreshAll(true, false); Application.DoEvents();
                GameStrip gs = form.GameStrip;
                Check(gs.State != null && gs.Width > 0 && gs.Height > 0, "the header shows the game strip");
                Check(gs.FlameZone.Right <= gs.LevelZone.Left && gs.LevelZone.Right <= gs.QuestZone.Left, "flame, level and quests sit side by side");
                Check(gs.TipAt(new Point(gs.FlameZone.Left + 2, 5)).Contains("Freezes"), "the flame's hover text has the freezes");
                Check(gs.TipAt(new Point(gs.LevelZone.Left + 2, 5)).StartsWith("Level "), "the level's hover text");
                Check(gs.TipAt(new Point(gs.QuestZone.Left + 2, 5)).StartsWith("Today's quests"), "the quests' hover text");
                using (Bitmap b = new Bitmap(gs.Width, gs.Height))
                {
                    gs.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                    Check(HasColour(b, Theme.Accent), "the level pill is drawn in the accent colour");
                }
                CheckHeaderFits(form);
                gs.Pop(true, false);
                Check(gs.Animating, "today counting pops the flame");

                // the day pill's ‹ paints the pill under it, its round end too: a see-through button gets no background
                // from WinForms, and the pictures can't tell (DrawToBitmap draws the parent first)
                {
                    RoundButton prev = null;
                    var walk = new Stack<Control>(); walk.Push(form);
                    while (walk.Count > 0)
                    {
                        Control c = walk.Pop();
                        // the first one (‹): its corner lies outside the pill's round left end, however wide the pill
                        if (c is RoundButton && c.Parent is PillRow && (prev == null || c.Left < prev.Left)) prev = (RoundButton)c;
                        foreach (Control k in c.Controls) walk.Push(k);
                    }
                    Check(prev != null, "the day pill has its buttons");
                    if (prev != null)
                        using (var b = new Bitmap(prev.Width, prev.Height))
                        {
                            using (Graphics g = Graphics.FromImage(b)) g.Clear(Color.Magenta);
                            prev.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                            Color corner = b.GetPixel(0, 0), side = b.GetPixel(1, b.Height / 2);
                            Check(!HasColour(b, Color.Magenta) && corner.ToArgb() == Theme.BackOf(prev.Parent).ToArgb() && side.ToArgb() == Theme.Surface1.ToArgb(),
                                  "a day button paints the pill behind it, round end and all (corner " + corner + " for " + Theme.BackOf(prev.Parent)
                                  + ", side " + side + " for " + Theme.Surface1 + ", at " + prev.Bounds + ")");
                        }
                    CheckSeeThrough(form, "main window");
                }

                // Progress is a page of this window, not a second window to close
                {
                    int windows = Application.OpenForms.Count;
                    Check(!form.ProgressShowing, "Progress is closed to begin with");
                    form.ShowProgress(); Application.DoEvents();
                    ProgressPage pp = form.ProgressView;
                    Check(form.ProgressShowing && Application.OpenForms.Count == windows, "Progress opens inside the main window");
                    CheckSeeThrough(pp, "Progress");
                    Rectangle pr = form.RectangleToClient(pp.RectangleToScreen(pp.ClientRectangle)), gr = form.RectangleToClient(gs.RectangleToScreen(gs.ClientRectangle));
                    Check(pr.Top >= gr.Bottom && pr.Bottom <= form.ClientSize.Height && pr.Width > form.ClientSize.Width * 3 / 4 && pr.Height > form.ClientSize.Height / 2,
                          "it fills the window under the header (" + pr + ")");
                    Size was = form.Size;
                    int cw = form.ClientSize.Width;
                    form.Size = new Size(was.Width + Theme.Px(60), was.Height); Application.DoEvents();
                    Rectangle pr2 = form.RectangleToClient(pp.RectangleToScreen(pp.ClientRectangle));
                    Check(pr2.Width - pr.Width == form.ClientSize.Width - cw, "and follows the window's size");
                    form.Size = was; Application.DoEvents();
                    string mode = form.Mode;
                    Check(!form.Shortcut(Keys.D2) && !form.Shortcut(Keys.C) && form.Mode == mode, "the main view's keys don't act under the page");
                    Check(form.Shortcut(Keys.Escape) && !form.ProgressShowing, "Esc goes back to the tracked time");
                    Check(!form.Shortcut(Keys.Escape), "Esc does nothing more once it is closed");
                    Eq(null, form.RootLayoutProblem(), "closing Progress brings every row of the main view back");
                    form.ToggleProgress(); Check(form.ProgressShowing, "the level pill opens it");
                    form.ToggleProgress(); Check(!form.ProgressShowing, "and closes it again");
                    form.ToggleProgress();
                    pp.BackButton.PerformClick(); Check(!form.ProgressShowing, "Back closes it");
                    using (Bitmap whole = new Bitmap(form.Width, form.Height))
                    {
                        form.ShowProgress(); Application.DoEvents();
                        form.DrawToBitmap(whole, new Rectangle(0, 0, whole.Width, whole.Height));
                        Check(HasColour(whole, Theme.Fg), "the page draws");
                        form.HideProgress();
                    }
                }
                using (var up = new ProgressUp(form))
                {
                    ProgressPage pd = up.Page;
                    Eq(3, pd.QuestControl.Quests.Count, "Progress lists today's three quests");
                    QuestList ql = pd.QuestControl;
                    Rectangle q0 = ql.BoxRect(0), q1 = ql.BoxRect(1), q2 = ql.BoxRect(2);
                    Check(ql.Height == QuestList.PreferredHeight() && ql.Height < Theme.Px(60), "the quests are one small row");
                    Check(q0.Left == 0 && q0.Right < q1.Left && q1.Right < q2.Left && q2.Right <= ql.Width && q2.Right > ql.Width - 5 && q0.Width == q2.Width, "a box each, side by side, across the page");
                    string qt = ql.TipAt(new Point(q1.Left + 3, 3));
                    Check(qt != null && qt.StartsWith(ql.Quests[1].Text) && qt.Contains(ql.Quests[1].ProgressText) && qt.Contains(" XP"), "a box's hover text has the whole quest: " + qt);
                    Eq(null, ql.TipAt(new Point(q0.Right + 2, 3)), "nothing between the boxes");
                    if (form.ClientSize.Height >= Theme.Px(870)) Check(pd.BadgeControl.Height >= Theme.Px(200), "the badges have room for a few lines (" + pd.BadgeControl.Height + ")");
                    // a quest's box turns green once it is done; its picture's ring fills clockwise from the top as it gets done
                    using (var lone = new QuestList { Width = Theme.Px(700) })
                    {
                        Func<double, Quest> part = p => new Quest { Id = "keys", Icon = "keyboard", Text = "Type 2,000 keys", Short = "Type 2,000 keys", Target = 2000, Progress = p, Xp = 50 };
                        lone.SetQuests(new List<Quest> { part(0), part(1000), part(2000) });
                        using (Bitmap b = new Bitmap(lone.Width, lone.Height))
                        {
                            lone.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                            Func<int, Color> box = i => b.GetPixel(lone.BoxRect(i).Left + lone.BoxRect(i).Width * 4 / 5, Theme.Px(3));
                            Check(box(0) == box(1) && box(2) != box(0), "a quest's box turns green once it is done");
                        }
                    }
                    using (Bitmap b = new Bitmap(64, 64))
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        Func<Color, Color, bool> near = (c1, c2) => Math.Abs(c1.R - c2.R) + Math.Abs(c1.G - c2.G) + Math.Abs(c1.B - c2.B) < 40;
                        Func<Quest, Color[]> ring = q =>
                        {
                            g.Clear(Theme.Bg);
                            GamePaint.QuestBadge(g, new RectangleF(0, 0, 64, 64), q, Theme.Bg);
                            return new[] { b.GetPixel(61, 32), b.GetPixel(2, 32) };   // the ring at 3 and at 9 o'clock
                        };
                        Color[] none = ring(new Quest { Icon = "work", Target = 4, Progress = 0 }), half = ring(new Quest { Icon = "work", Target = 4, Progress = 2 });
                        Color[] done = ring(new Quest { Icon = "work", Target = 4, Progress = 4 }), missed = ring(new Quest { Icon = "work", Target = 4, Progress = 2, Missed = true });
                        Check(!near(none[0], Theme.Accent) && near(half[0], Theme.Accent) && !near(half[1], Theme.Accent), "half done: the ring is filled down the right side");
                        Check(near(done[0], Theme.Good) && near(done[1], Theme.Good), "done: the whole ring is green");
                        Check(!near(missed[0], Theme.Accent) && missed[0] == missed[1], "missed: the ring is grey all round");
                    }
                    bool icons = true;
                    foreach (string icon in Game.QuestIcons()) if (!Icons.Has(icon)) { icons = false; Console.WriteLine("no icon: " + icon); }
                    Check(icons, "every quest has its icon");
                    Check(pd.QuestNote.Text.Contains(" XP each") || pd.QuestNote.Text.StartsWith("All three done"), "the quests' heading says what they bring: " + pd.QuestNote.Text);
                    Check(pd.XpDetails.Contains("a minute") && pd.XpDetails.Contains("Badges"), "the XP note keeps its numbers in the hover text");
                    BadgeGrid bg = pd.BadgeControl;
                    Check(bg.Families.Count > 100, "Progress has a card per achievement (" + bg.Families.Count + ")");
                    Check(bg.TipFor(0).Contains("Bronze") && bg.TipFor(0).Contains("Gold"), "a card's hover text lists its tiers");
                    Check(bg.Height < 32000 && bg.ContentHeight == bg.HeightFor(bg.CardsWidth), "the grid is only as tall as its view and scrolls the cards");
                    Check(bg.ContentHeight <= bg.ClientSize.Height || bg.CardsWidth < bg.ClientSize.Width, "a scroll bar when the cards don't fit");
                    {
                        string last = Game.Sections[Game.Sections.Length - 1];
                        bg.ScrollOffset = int.MaxValue;
                        Check(bg.ScrollOffset == bg.MaxScroll && bg.ContentHeight - bg.ScrollOffset <= bg.ClientSize.Height, "scrolls to the very end (" + bg.ContentHeight + " px of cards)");
                        bg.ScrollOffset = bg.SectionTop(last);
                        int top = bg.SectionTop(last) - bg.ScrollOffset;
                        Check(bg.SectionTop(last) > 0 && top >= 0 && top < bg.ClientSize.Height, "the last section can be reached");
                        Eq(last, bg.SectionAt(new Point(Theme.Px(30), top + Theme.Px(5))), "clicks find the heading where it's scrolled to");
                        bg.ScrollOffset = -5;
                        Eq(0, bg.ScrollOffset, "and back to the top");
                    }
                    int secret = bg.Families.FindIndex(f => f.Secret && f.Best == null);
                    Check(secret >= 0 && bg.TipFor(secret).StartsWith("Secret badge"), "a secret badge hides its name until earned");
                    Check(bg.Closest.Count > 0 && bg.Closest.Count <= 4, "a 'closest to unlocking' row");
                    if (bg.Closest.Count > 1)
                        Check(bg.Families[bg.Closest[0]].Next.Fraction >= bg.Families[bg.Closest[1]].Next.Fraction, "closest first");
                    // the badges earned last come first, then the closest ones
                    Eq(BadgeGrid.RecentSection, bg.SectionAt(new Point(Theme.Px(30), Theme.Px(5))), "the first heading is the recently earned row");
                    Check(bg.SectionTop(BadgeGrid.ClosestSection) > bg.SectionTop(BadgeGrid.RecentSection) && bg.SectionTop(BadgeGrid.ClosestSection) < bg.SectionTop("Time"), "then the closest row, then the sections");
                    Check(bg.Recent.Count > 0 && bg.RecentShown > 0 && bg.RecentShown <= bg.Recent.Count, "it has badges (" + bg.RecentShown + " of " + bg.Recent.Count + ")");
                    for (int i = 0; i < bg.Recent.Count; i++)
                    {
                        Badge b = bg.Families[bg.Recent[i]].Best;
                        Check(b != null && !b.NoDate && (i == 0 || string.CompareOrdinal(bg.Families[bg.Recent[i - 1]].Best.EarnedDay, b.EarnedDay) >= 0), "recently earned: newest first (" + i + ")");
                    }
                    Eq(bg.Recent[0], bg.CardAt(new Point(Theme.Px(30), bg.SectionTop(BadgeGrid.ClosestSection) - bg.ScrollOffset - Theme.Px(14) - (bg.RecentRows - 1) * Theme.Px(62) - Theme.Px(20))), "its cards answer the mouse");
                    int unfolded = bg.HeightFor(bg.Width);
                    bg.ToggleSection(BadgeGrid.RecentSection);
                    Check(bg.HeightFor(bg.Width) < unfolded, "the row folds away");
                    bg.ToggleSection(BadgeGrid.RecentSection);
                    int full = bg.HeightFor(bg.Width);
                    bg.ToggleSection("Time");
                    Check(bg.IsFolded("Time") && bg.HeightFor(bg.Width) < full, "folding a section makes the list shorter");
                    bg.ToggleSection("Time");
                    Check(!bg.IsFolded("Time") && bg.HeightFor(bg.Width) == full, "and unfolding brings it back");
                    using (Bitmap bb = new Bitmap(bg.Width, Math.Min(bg.Height, 4000)))
                    {
                        bg.DrawToBitmap(bb, new Rectangle(0, 0, bb.Width, bb.Height));
                        Check(HasColour(bb, Theme.Fg), "the badge grid draws its headings and cards");
                    }
                    Check(GamePaint.HasGlyph("mouse") && GamePaint.GlyphChar("nope") == "", "badge icons, with a star for an unknown one");
                    var noIcon = bg.Families.FindAll(f => !GamePaint.HasGlyph(f.Glyph)).ConvertAll(f => f.Family);
                    Eq("", string.Join(", ", noIcon.ToArray()), "every badge family has an icon");
                    // the badges' own pictures (BadgeArt.cs, drawn in assets\badges): each belongs to a family, its prank, or is an extra
                    Check(BadgeArt.Count >= 20, "badge pictures: the pack is built in: " + BadgeArt.Count);
                    var famIds = new HashSet<string>();
                    foreach (string[] fr in Game.FamilyRows) famIds.Add(fr[0]);
                    var stray = BadgeArt.Names.FindAll(n => n != "many" && n != "question" && !famIds.Contains(n.EndsWith(".decoy") ? n.Substring(0, n.Length - 6) : n));
                    Eq("", string.Join(", ", stray.ToArray()), "every badge picture belongs to a family");
                    Bitmap art = BadgeArt.Get("dedicated", 40, false), grey = BadgeArt.Get("dedicated", 40, true);
                    Check(art != null && art.Width == 40 && BadgeArt.Get("dedicated", 40, false) == art, "a picture at the size asked, kept for the next paint");
                    Func<Bitmap, bool> colourful = bm => Array.Exists(Pixels(bm), p => ((p >> 24) & 255) > 128 && Math.Abs(((p >> 16) & 255) - (p & 255)) > 40);
                    Check(grey != null && colourful(art) && !colourful(grey), "a locked badge's picture is grey");
                    Check(BadgeArt.Get("no-such-family", 40, false) == null, "no picture: the medal shows the family's symbol");
                    var fv = bg.Families.Find(f => f.Family == "dedicated");
                    Check(fv != null && fv.Art == "dedicated", "the badge grid knows each family's picture");
                    using (var m1 = new Bitmap(60, 60))
                    using (var m2 = new Bitmap(60, 60))
                    {
                        using (Graphics g1 = Graphics.FromImage(m1)) GamePaint.DrawMedal(g1, new RectangleF(0, 0, 60, 60), "clock", 3, false, "dedicated");
                        using (Graphics g2 = Graphics.FromImage(m2)) GamePaint.DrawMedal(g2, new RectangleF(0, 0, 60, 60), "clock", 3);
                        int[] p1 = Pixels(m1), p2 = Pixels(m2);
                        int differ = 0;
                        for (int i = 0; i < p1.Length; i++) if (p1[i] != p2[i]) differ++;
                        Color gold = GamePaint.TierColor(3);
                        Check(differ > 300 && Array.Exists(p1, p => Math.Abs(((p >> 16) & 255) - gold.R) + Math.Abs(((p >> 8) & 255) - gold.G) + Math.Abs((p & 255) - gold.B) < 12), "a medal with its picture in a gold rim: " + differ + " pixels differ");
                    }
                    Check(pd.CardPanel.Card != null && pd.CardPanel.Card.TopApp == "Eldenring", "the player card knows the all-time top app");
                    using (Bitmap c = pd.CardPanel.Render())
                        Check(c.Width > Theme.Px(400) && HasColour(c, Theme.Accent), "the player card renders as an image with its XP ring");
                    // hovering a part of the card tells about it; a medal says what its card in the badge list says
                    using (Bitmap cb = new Bitmap(pd.CardPanel.Width, pd.CardPanel.Height)) pd.CardPanel.DrawToBitmap(cb, new Rectangle(0, 0, cb.Width, cb.Height));
                    var zones = pd.CardPanel.Zones;
                    Func<string, string> tipOf = key =>
                    {
                        foreach (var z in zones) if (z.Value == key) return pd.CardPanel.TipAt(new Point(z.Key.Left + 2, z.Key.Top + 2)) ?? "";
                        return "(no " + key + ")";
                    };
                    Check(tipOf("level").StartsWith("Level "), "the card's level ring has the level's hover text");
                    Check(tipOf("streak").Contains("Freezes"), "the card's streak has the streak's hover text");
                    Check(tipOf("top").Contains("Eldenring"), "the card's top app has hover text: " + tipOf("top"));
                    Check(tipOf("tracked").Contains(" tracked in all"), "the card's hours have hover text");
                    Check(tipOf("badges").Contains(" badges earned"), "the card's badge count has hover text");
                    Check(tipOf("title").StartsWith("Your title: "), "the card's title has hover text");
                    var medal = zones.Find(z => z.Value.StartsWith("badge|"));
                    Check(medal.Value != null, "the card's medals have hover zones");
                    if (medal.Value != null)
                    {
                        int fi = bg.Families.FindIndex(f => "badge|" + f.Family == medal.Value);
                        Eq(bg.TipFor(fi), pd.CardPanel.TipAt(new Point(medal.Key.Left + 2, medal.Key.Top + 2)), "a medal on the card says what its card below says");
                    }
                    Eq(null, pd.CardPanel.TipAt(new Point(1, 1)), "no hover text in the card's corner");
                    // the newest badges have a row of their own on the card, under the highest
                    PlayerCard pcard = pd.CardPanel.Card;
                    Func<int, Badge> made = tier => new Badge { Name = "Made", Text = "x", Glyph = "star", Tier = tier, EarnedDay = "2026-11-20" };
                    var withNew = new PlayerCard { Title = "x", Today = new DateTime(2026, 11, 20) };
                    for (int i = 0; i < 3; i++) withNew.Showcase.Add(made(3));
                    pd.CardPanel.SetCard(withNew, svc.GetGame());
                    using (Bitmap c = pd.CardPanel.Render()) Check(!HasColour(c, GamePaint.TierColor(Game.SpecialTier)), "a card without newest badges");
                    withNew.Recent.Add(made(Game.SpecialTier));
                    pd.CardPanel.SetCard(withNew, svc.GetGame());
                    using (Bitmap c = pd.CardPanel.Render()) Check(HasColour(c, GamePaint.TierColor(Game.SpecialTier)), "the newest badge is on the card");
                    pd.CardPanel.SetCard(pcard, svc.GetGame());
                    if (form.ClientSize.Height < Theme.Px(870)) Skip("Progress fits the window", "the screen is too short for the window's normal size");
                    else Check(!pd.ScrollsWhole && pd.BadgeControl.Height >= BadgeGrid.LeastHeight(), "Progress fits the window at its normal size, with a line of badges");
                    // a click on a quest offers to swap it for another, once a day (last here: it changes today's quests)
                    Func<string, bool> offers = what => { foreach (ToolStripItem it in pd.QuestMenuStrip.Items) if (it.Text.StartsWith(what)) return true; return false; };
                    GameState before = svc.GetGame();
                    int sw = before.Quests.FindIndex(q => q.Swappable && !q.Done);
                    Check(sw >= 0 && !before.SwapUsed, "today has a quest that can be swapped");
                    if (sw >= 0)
                    {
                        Check(pd.FillQuestMenu(sw) && offers("Swap"), "a click on a quest offers to swap it");
                        string was = before.Quests[sw].Id;
                        foreach (ToolStripItem it in pd.QuestMenuStrip.Items) if (it.Text.StartsWith("Swap")) { it.PerformClick(); break; }
                        GameState after = svc.GetGame();
                        Check(after.SwapUsed && after.Quests[sw].Swapped && after.Quests[sw].Id != was && pd.QuestControl.Quests[sw].Id == after.Quests[sw].Id, "the swap gives a new quest, on the page too");
                        bool again = false;
                        for (int i = 0; i < after.Quests.Count; i++) if (pd.FillQuestMenu(i) && offers("Swap")) again = true;
                        Check(!again, "one swap a day");
                    }
                }

                TestProgressScroll(form);

                using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, 400, 300), 1))
                {
                    Eq(150, cf.Pieces, "confetti pieces");
                    Check(cf.Step(), "confetti runs");
                    int steps = 0;
                    while (cf.Step() && steps < 1000) steps++;
                    Check(steps > 50 && steps < 1000, "confetti ends by itself");
                }

                // the burst names what you earned, in a card that stays a little longer than the pieces
                var news = new List<GameEvent>
                {
                    new GameEvent { Kind = "badge", Tier = 3, Title = "Badge unlocked: Night Owl (Gold)", Text = "Use the PC after midnight 25 times. +100 XP" },
                    new GameEvent { Kind = "badge", Tier = 1, Title = "Badge unlocked: Early Bird (Bronze)", Text = "x" },
                    new GameEvent { Kind = "badge", Tier = 1, Title = "Badge unlocked: Marathon (Bronze)", Text = "x" },
                    new GameEvent { Kind = "badge", Tier = 2, Title = "Badge unlocked: Explorer (Silver)", Text = "x" },
                    new GameEvent { Kind = "badge", Tier = 2, Title = "Badge unlocked: Regular (Silver)", Text = "x" },
                };
                using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, Theme.Px(700), Theme.Px(500)), 2))
                {
                    cf.SetNews(news);
                    List<string> lines = cf.NewsLines;
                    Eq(7, lines.Count, "news card: title and text of three events, and +N more");
                    Check(lines[0].Contains("Night Owl") && lines[6] == "+2 more", "news card lines: " + string.Join(" | ", lines.ToArray()));
                    Rectangle nr = cf.NewsRect;
                    Check(nr.Left >= 0 && nr.Right <= cf.Width && nr.Top >= 0 && nr.Bottom < cf.Height, "the news card fits in the window (" + nr + ")");
                    cf.Show(); Application.DoEvents();
                    using (Bitmap b = new Bitmap(cf.Width, cf.Height))
                    {
                        cf.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        Check(HasColour(b, GamePaint.TierColor(3)), "the card is edged in the badge's tier colour");
                    }
                    cf.SetNews(null);
                    Eq(0, cf.NewsLines.Count, "no news, no card");
                }
                // a real badge next to a level-up brings its story; a window too short for it all drops lines from the end
                GameState gst = svc.GetGame();
                GameEvent real = Game.BadgeEvent(gst.Badges.Find(b => b.Id == "marathon|2"), gst.Badges);
                var withLevel = new List<GameEvent> { new GameEvent { Kind = "level", Level = 9, Title = "Level up! You're level 9", Text = "x" }, real };
                using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, Theme.Px(700), Theme.Px(500)), 2))
                {
                    cf.SetNews(withLevel);
                    Check(real.Details.Count >= 3 && cf.NewsLines.Count == 4 + real.Details.Count && cf.NewsLines.Contains(real.Details[0]), "the card tells the badge's story: " + string.Join(" | ", cf.NewsLines.ToArray()));
                    using (Bitmap b = new Bitmap(cf.Width, cf.Height))
                    {
                        cf.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        Check(HasColour(b, GamePaint.TierColor(2)) && HasColour(b, GamePaint.Xp), "with the badge's medal and the level's pill");
                    }
                }
                using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, Theme.Px(700), Theme.Px(150)), 2))
                {
                    cf.SetNews(withLevel);
                    Check(cf.NewsRect.Height <= cf.Height && cf.NewsLines[0] != "" && cf.NewsLines.Exists(l => l == real.Title), "a short window keeps the badge's title: " + string.Join(" | ", cf.NewsLines.ToArray()));
                }
                var longNews = new List<GameEvent> { new GameEvent { Kind = "level", Level = 9, Title = "Level up! You're level 9", Text = new string('x', 400) } };
                using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, Theme.Px(400), Theme.Px(300)), 3))
                {
                    cf.SetNews(longNews);
                    Check(cf.NewsRect.Width <= cf.Width, "a long line is cut to fit the window");
                    int steps = 0;
                    while (cf.Step() && steps < 2000) steps++;
                    Check(steps * 0.016 >= ConfettiForm.NewsSeconds - 0.1 && steps < 2000, "the news card stays up for a few seconds, then it ends");
                }
                // news waits for the window to be in front, and celebrations off drops it
                form.Celebrate(news.GetRange(0, 1));
                Check(form.PendingNews == 0 || form.PendingNews == 1, "news is shown now or kept for later");
                svc.SetCelebrate(false);
                form.Celebrate(news.GetRange(0, 1));
                Eq(0, form.PendingNews, "celebrations off: nothing waits");
                svc.SetCelebrate(true);

                // level rewards: the track in Progress, the game colour, card frames, confetti styles, Customize
                using (var up = new ProgressUp(form))
                {
                    ProgressPage pd = up.Page;
                    RewardTrack rt = pd.RewardControl;
                    Eq(RewardTrack.Shown, rt.Levels.Count, "the reward track shows 4 reward levels");
                    // on a short screen at a big size the track folds away so the badges keep some room
                    Check(!pd.TrackShown || rt.Height >= RewardTrack.PreferredHeight() - 1, "the reward track has room, or is folded away");
                    Check(pd.TrackShown || Theme.ScalePercent > 120, "the track is shown at normal sizes");
                    Rectangle n0 = rt.NodeRect(0), n3 = rt.NodeRect(3);
                    Check(n0.Left >= 0 && n3.Right <= rt.Width && n0.Right < n3.Left, "its nodes fit side by side");
                    string tip = rt.TipAt(new Point(n0.Left + n0.Width / 2, n0.Top + n0.Height / 2));
                    Check(tip != null && tip.StartsWith("Level " + rt.Levels[0]) && (tip.Contains("XP to go") || tip.Contains("Unlocked")), "a node's hover text: " + tip);
                    Check(pd.RewardHead.Text.StartsWith("Rewards · next:"), "the rewards heading names the next one");
                    using (var lone = new RewardTrack { Size = new Size(Theme.Px(500), RewardTrack.PreferredHeight()) })   // full size even when folded
                    using (Bitmap b = new Bitmap(lone.Width, lone.Height))
                    {
                        lone.SetState(form.Svc.GetGame());
                        lone.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        Check(HasColour(b, Theme.Fg) || HasColour(b, Theme.Muted), "the track draws its level labels");
                    }
                    pd.CardPanel.Frame = "gold";
                    using (Bitmap c = pd.CardPanel.Render())
                        Check(HasColour(c, GamePaint.TierColor(3)), "a gold frame on the player card");
                    pd.CardPanel.Frame = "plain";
                }
                Check(gs.TipAt(new Point(gs.LevelZone.Left + 2, 5)).Contains("\nNext reward: "), "the level's hover text names the next reward");
                foreach (Reward r in Game.RewardsOf("color")) Check(GamePaint.HasColor(r.Key), "a palette entry for " + r.Key);
                foreach (Reward r in Game.RewardsOf("frame")) Check(r.Key == "plain" || GamePaint.FrameTier(r.Key) > 0, "a frame drawing for " + r.Key);
                foreach (Reward r in Game.RewardsOf("confetti")) Check(Array.IndexOf(ConfettiForm.Styles, r.Key) >= 0, "a confetti style for " + r.Key);
                GamePaint.ColorKey = "rose";
                using (Bitmap b = new Bitmap(gs.Width, gs.Height))
                {
                    gs.Invalidate();
                    gs.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                    Check(HasColour(b, GamePaint.Stops("rose")[0]) && !HasColour(b, Theme.Accent), "the level pill takes the chosen colour");
                }
                GamePaint.ColorKey = "prism";
                Check(GamePaint.Stops("prism").Length == 3 && GamePaint.Xp == GamePaint.Stops("prism")[1], "a gradient colour's middle stop");
                GamePaint.ColorKey = "default";
                Check(GamePaint.Xp == Theme.Accent && GamePaint.XpText == Theme.AccentText, "the default colour is the accent");
                foreach (string style in ConfettiForm.Styles)
                    using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, 400, 300), 3, style, Color.FromArgb(255, 0, 255)))
                    {
                        Check(cf.Style == style && cf.Pieces > 0 && cf.Pieces <= 150, style + " confetti has pieces");
                        Check(!cf.Colors.Exists(c => c.ToArgb() == Color.FromArgb(255, 0, 255).ToArgb()), style + " confetti never uses the see-through colour");
                        int steps = 0;
                        while (cf.Step() && steps < 1000) steps++;
                        Check(steps > 50 && steps < 1000, style + " confetti ends by itself");
                    }
                svc.SetCelebrate(false);
                form.Celebrate();   // off: does nothing
                svc.SetCelebrate(true);
            }, "game strip, progress, milestones, confetti");

            // remembered window: a saved spot is fitted to the monitors, scaled by the size setting
            NoThrow(() =>
            {
                var areas = new List<Rectangle> { new Rectangle(0, 0, 1920, 1040), new Rectangle(1920, -400, 1440, 2520) };
                Size min = new Size(600, 500);
                Rectangle r;
                Check(MainForm.FitPlacement(new Rectangle(100, 50, 900, 800), 1f, areas, min, out r) && r == new Rectangle(100, 50, 900, 800), "a spot that fits is kept");
                Check(MainForm.FitPlacement(new Rectangle(100, 50, 900, 800), 1.5f, areas, min, out r) && r.Width == 1350 && r.Height == 1040 && r.Top == 0, "a bigger size setting scales it, capped at the screen height");
                Check(MainForm.FitPlacement(new Rectangle(2000, 100, 1000, 1500), 1f, areas, min, out r) && r.Left >= 1920 && r.Right <= 3360, "a spot on the portrait monitor stays there");
                Check(!MainForm.FitPlacement(new Rectangle(5000, 5000, 900, 800), 1f, areas, min, out r), "a monitor that's gone: use the default");
                Check(!MainForm.FitPlacement(new Rectangle(100, 50, 50, 40), 1f, areas, min, out r), "a tiny saved size isn't trusted");
                Check(MainForm.FitPlacement(new Rectangle(100, 600, 900, 800), 1f, areas, min, out r) && r.Left == 100 && r.Bottom == 1040, "a window hanging off the bottom is pulled back in");
                Check(MainForm.FitPlacement(new Rectangle(1700, 900, 900, 800), 1f, areas, min, out r) && r.Left >= 1920, "a window mostly on the portrait monitor moves onto it");

                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                int w = Math.Min(wa.Width, Theme.Px(800)), h = Math.Min(wa.Height, Theme.Px(700));
                svc.SetWindowPlacement(string.Format(Fmt.Inv, "{0},{1},{2},{3},{4},0", wa.Left + 10, wa.Top + 10, w, h, Theme.S));
                svc.SetLastView("30,categories");
                using (var f2 = new MainForm(svc, tracker))
                {
                    if (w < Theme.Px(800) || h < Theme.Px(700) || f2.MinimumSize.Width > wa.Width - 10 || f2.MinimumSize.Height > wa.Height - 10)
                        Skip("a new window opens where the last one was", "the window needs more than the " + wa.Width + "x" + wa.Height + " screen");
                    else
                        Check(Math.Abs(f2.Width - w) <= 2 && Math.Abs(f2.Left - (wa.Left + 10)) <= 2, "a new window opens where the last one was (" + f2.Bounds + ")");
                    Eq("Last 30 days", f2.Hero.Caption, "and on the last range");
                    Check(f2.ListControl.Items.Count > 0 && ((AppRow)f2.ListControl.Items[0].Tag).Exe.StartsWith("cat:"), "and on the last grouping");
                    // a hidden window keeps news for later, and a rebuilt window (size change) takes it over
                    f2.Celebrate(new List<GameEvent> { new GameEvent { Kind = "level", Level = 3, Title = "Level up! You're level 3", Text = "x" } });
                    Eq(1, f2.PendingNews, "a hidden window keeps the news for later");
                    using (var f3 = new MainForm(svc, tracker))
                    {
                        f2.HandOverNews(f3);
                        Check(f2.PendingNews == 0 && f3.PendingNews == 1, "a rebuilt window takes over waiting news");
                        List<GameEvent> taken = f3.TakeNews();   // Program keeps it while the window is freed
                        Check(taken != null && taken.Count == 1 && f3.PendingNews == 0 && f3.TakeNews() == null, "a freed window hands its waiting news to Program");
                        f3.AllowClose = true;
                    }
                    f2.AllowClose = true;
                }
                // minimized while maximized, then opened from the tray; and a new look that waited for the window to be back
                using (var f4 = new MainForm(svc, tracker))
                {
                    int came = 0;
                    f4.ShowWindow();
                    f4.WindowState = FormWindowState.Maximized;
                    f4.WindowState = FormWindowState.Minimized;
                    f4.Unminimized = () => came++;
                    Eq(0, came, "nothing while it is minimized");
                    f4.ShowWindow();
                    Eq(FormWindowState.Maximized, f4.WindowState, "a maximized window comes back maximized");
                    Eq(1, came, "and says it is back");
                    f4.WindowState = FormWindowState.Minimized;
                    f4.ShowWindow();
                    Eq(1, came, "once");
                    f4.AllowClose = true;
                    f4.Close();
                }
                svc.SetWindowPlacement(null); svc.SetLastView(null);
            }, "remembered window");
            NoThrow(() => form.ShowDay(today.AddDays(-1)), "show yesterday");
            NoThrow(() => form.RefreshAll(true, false), "full refresh");
            using (Bitmap b = new Bitmap(form.Width, form.Height))
            {
                NoThrow(() => form.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)), "main window paints");
                Check(HasColour(b, Theme.SlotColor(form.CategorySlot("Games"))), "main window shows its chart (yesterday's top app, a game, in the Games colour)");
            }

            // another period's bars grow in, where Windows' animations are on; the refresh every few seconds moves nothing
            NoThrow(() =>
            {
                form.PickRange("today"); Application.DoEvents();
                Check(!form.Chart.Growing, "no animation unless it is turned on");
                Theme.Animate = true;
                try
                {
                    form.RefreshAll(true, false);
                    Check(!form.Chart.Growing, "a refresh of the same day doesn't animate");
                    form.PickRange("7");
                    Check(form.Chart.Growing, "another period's bars grow in");
                    DateTime until = DateTime.Now.AddSeconds(5);
                    while (form.Chart.Growing && DateTime.Now < until) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
                    Check(!form.Chart.Growing, "and settle");
                }
                finally { Theme.Animate = false; }
                form.PickRange("today"); Application.DoEvents();
            }, "chart animation");

            // the gaps in the timeline say what they were
            NoThrow(() =>
            {
                form.PickRange("today"); Application.DoEvents();
                TimelineControl tl = form.TimelineStrip;
                tl.HoverAt((int)tl.XOf(11.25 * 3600)); Application.DoEvents();
                Check(tl.HoverGap != null && Math.Abs(tl.HoverGap.Length - 1800) < 1, "the 30 minutes between Code and Chrome are a gap");
                Check(form.InfoText.Contains("Break") && form.InfoText.EndsWith(Fmt.Dur(1800)), "and the info line calls it a break: " + form.InfoText);
                tl.HoverAt((int)tl.XOf(10.5 * 3600)); Application.DoEvents();
                Check(tl.HoverGap == null && tl.HoverSegment != null && tl.HoverSegment.Exe == "code.exe", "over Code: the stretch, not a gap");
                Check(!form.InfoText.Contains("Break"), "and the info line names the app: " + form.InfoText);
                tl.HoverAt((int)tl.XOf(8 * 3600)); Application.DoEvents();
                Check(tl.HoverGap == null && tl.HoverSegment == null, "before the first stretch: no gap");
                Check(!form.InfoText.Contains("Break") && !form.InfoText.Contains(" PM"), "and the info line is back to its hint: " + form.InfoText);
            }, "timeline gaps");
        }
    }

    /// <summary>Dialogs opened by TestPages so far: at the end it opens the ones that are left.</summary>
    static readonly HashSet<Type> opened = new HashSet<Type>();

    /// <summary>Opens a dialog the way the app does, as a page of the main window, with the checks every page must pass.
    /// What a page looks like is the pictures' job (tools\look.cs).</summary>
    static void OpenPage(MainForm form, Form p)
    {
        form.ShowDialogPage(p); Application.DoEvents();
        CheckPage(form, p);
    }

    /// <summary>The same checks for a page that is up already (opened from a menu, say).</summary>
    static void CheckPage(MainForm form, Form p)
    {
        string name = p.GetType().Name;
        opened.Add(p.GetType());
        Check(form.TopDialog == p && !p.TopLevel && p.Visible, name + " opens as a page of the main window");
        Check(p.Width > 0 && p.Width <= form.ClientSize.Width, name + " is no wider than the window");
        CheckCombos(p);
        Control host = p;   // the page around the dialog, with its Back button
        while (host.Parent != null && !(host is DialogPage)) host = host.Parent;
        CheckSeeThrough(host, name);
    }

    /// <summary>Every see-through round button shown under c paints all of its box itself. WinForms paints no background for
    /// a button (ButtonBase is Opaque), so one that left it to WinForms showed on screen what the paint buffer held last;
    /// the pictures never show that, as DrawToBitmap draws the parent first. Drawn alone here, onto magenta.</summary>
    static void CheckSeeThrough(Control c, string where)
    {
        var bad = new List<string>();
        int n = 0;
        var stack = new Stack<Control>(); stack.Push(c);
        while (stack.Count > 0)
        {
            Control k = stack.Pop();
            foreach (Control ch in k.Controls) stack.Push(ch);
            var rb = k as RoundButton;
            if (rb == null || rb.BackColor.A == 255 || !rb.Visible || rb.Width < 2 || rb.Height < 2) continue;
            n++;
            using (var b = new Bitmap(rb.Width, rb.Height))
            {
                using (Graphics g = Graphics.FromImage(b)) g.Clear(Color.Magenta);
                rb.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                if (HasColour(b, Color.Magenta)) bad.Add(rb.Text.Length > 0 ? rb.Text : rb.AccessibleName ?? "an icon button");
            }
        }
        Check(bad.Count == 0, where + ": its " + n + " see-through buttons paint what is behind them" + (bad.Count > 0 ? " (not: " + string.Join(", ", bad) + ")" : ""));
    }

    static void ClosePage(MainForm form, Form p)
    {
        string name = p.GetType().Name;
        Check(form.Shortcut(Keys.Escape) && !form.PageShowing && p.IsDisposed, name + ": Esc closes the page");
        Eq(null, form.RootLayoutProblem(), name + ": the main view is back after the page");
    }

    /// <summary>A plain ComboBox draws a white border and button in dark mode: every one must be a ThemedCombo.</summary>
    static void CheckCombos(Form p)
    {
        var stack = new Stack<Control>(); stack.Push(p);
        while (stack.Count > 0)
        {
            Control c = stack.Pop();
            if (c is ComboBox) Check(c is ThemedCombo, p.GetType().Name + ": " + c.Name + " is a ThemedCombo");
            foreach (Control ch in c.Controls) stack.Push(ch);
        }
    }

    /// <summary>Every dialog, opened once, with the checks on its content; then how pages stack and lead to each other.</summary>
    static void TestPages()
    {
        Service svc; Tracker tracker;
        WeakReference weak = AllPages(out svc, out tracker);
        // Program frees the window two minutes after it is closed: once every page has been open in it, nothing may still
        // hold it (an event of the Service, which lives on, or anything static), or its memory never goes back
        for (int i = 0; i < 5 && weak.IsAlive; i++) { Application.DoEvents(); GC.Collect(); GC.WaitForPendingFinalizers(); }
        Check(!weak.IsAlive, "a freed window is let go of, after every page was open in it");
        GC.KeepAlive(svc); GC.KeepAlive(tracker);
    }

    /// <summary>Opens every page once on a sample window, then frees that window as Program.FreeWindow does.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static WeakReference AllPages(out Service service, out Tracker tracker)
    {
        WeakReference weak;
        using (var window = new SampleWindow())
        {
            MainForm form = window.Form; Service svc = window.Svc;
            DateTime today = window.Today; string d = window.D, y = window.Y;
            service = svc; tracker = window.Tracker; weak = new WeakReference(form);

            // the Limits page offers the websites seen so far, and lists a website limit with its name
            NoThrow(() =>
            {
                form.Svc.SetLimit("site:Site 3", "1h");
                form.Svc.SetLimit("site:Site 3", "2h", LimitScope.Weekends);
                form.Open("limits"); Application.DoEvents();
                Form dlg = form.TopDialog;
                Check(dlg is LimitsDialog, "the Limits page is up");
                CheckPage(form, dlg);
                ComboBox pick = null; SimpleList list = null; Segmented days = null;
                var queue = new Queue<Control>(); queue.Enqueue(dlg);
                while (queue.Count > 0)
                {
                    Control c = queue.Dequeue();
                    if (c is ComboBox) pick = (ComboBox)c;
                    if (c is SimpleList) list = (SimpleList)c;
                    if (c is Segmented) days = (Segmented)c;
                    foreach (Control k in c.Controls) queue.Enqueue(k);
                }
                int sites = 0;
                if (pick != null) foreach (object o in pick.Items) if (o.ToString().StartsWith("Website: ", StringComparison.Ordinal)) sites++;
                Check(sites >= 10, "the picker offers the websites of the data: " + sites);
                bool listed = false, weekend = false;
                if (list != null) foreach (ListViewItem it in list.Items)
                {
                    if (it.Text == "Site 3 (website)") listed = true;
                    if (it.Text == "Site 3 (website) · weekends") weekend = true;
                }
                Check(listed, "the website limit is listed by its name");
                Check(weekend, "the weekend limit is listed with its days");
                Check(days != null && days.Count == 3, "a pill picks every day / weekdays / weekends");
                form.ClosePages(); Application.DoEvents();
                form.Svc.SetLimit("site:Site 3", "");
                form.Svc.SetLimit("site:Site 3", "", LimitScope.Weekends);
            }, "website limits on the Limits page");

            // a group's pages switch between themselves with the pill switch on top; the menu item goes back to the last one
            NoThrow(() =>
            {
                form.Open("calendar"); form.ClosePages(); Application.DoEvents();   // the last page used in the group (an earlier run may have left another)
                ToolStripItem time = null;
                foreach (ToolStripItem it in form.InsightsMenu.Items) if (it.Text.StartsWith("Over time", StringComparison.Ordinal)) time = it;
                time.PerformClick(); Application.DoEvents();
                DialogPage page = form.TopPage as DialogPage;
                Check(page != null && page.Dialog is CalendarDialog, "Over time opens the page last used there (Calendar)");
                Check(page.Tabs != null && page.Tabs.Selected == 0, "with the group's switch on top, on Calendar");
                page.Tabs.Pick(2); Application.DoEvents();
                DialogPage now = form.TopPage as DialogPage;
                Check(now != null && now.Dialog is RhythmDialog && now.Tabs.Selected == 2, "Rhythm from the switch takes the Calendar's place");
                Check(page.IsDisposed, "the Calendar page is gone, not under it");
                Check(form.Shortcut(Keys.Escape) && !form.PageShowing, "so Back goes straight to the tracked time");
                time.PerformClick(); Application.DoEvents();
                Check(form.TopDialog is RhythmDialog, "the menu item opens the page last used in the group");
                form.Open("games"); Application.DoEvents();
                DialogPage gp = form.TopPage as DialogPage;
                Check(gp.Tabs != null && gp.Tabs.Selected == 1 && gp.Tabs.Count == 4, "Games is the second of four in Where it goes");
                form.Open("search"); Application.DoEvents();
                Check(((DialogPage)form.TopPage).Tabs == null, "a page of no group keeps its title");
                form.ClosePages(); Application.DoEvents();
                Eq(null, form.RootLayoutProblem(), "the main view is back after the group pages");
            }, "grouped Insights pages");

            NoThrow(() =>
            {
                using (var sd = new SettingsDialog(form))
                {
                    Check(System.Text.RegularExpressions.Regex.IsMatch(Release.Version, @"^20\d\d\.\d{1,2}\.\d{1,2}(\.\d+)?$"), "the version is a date (" + Release.Version + ")");
                    Eq("Time Tracker " + Release.Version, sd.VersionLabel.Text, "Settings shows the version");
                    Check(Array.IndexOf(SettingsDialog.Groups, "Data") >= 0 && sd.ExportButton != null, "Settings has a Data tab with Export CSV");
                    // the rows as data: every row sits on one of the tabs, reads well, and shows only on its own tab
                    Check(sd.Rows.Count >= 18, "Settings has its rows (" + sd.Rows.Count + ")");
                    var titles = new HashSet<string>();
                    foreach (SettingRow r in sd.Rows)
                    {
                        Check(Array.IndexOf(SettingsDialog.Groups, r.Group) >= 0, "a row's group is a tab: " + r.Title + " / " + r.Group);
                        Check(titles.Add(r.Title), "row titles are unique: " + r.Title);
                        Check(r.Text.Length > 20 && r.Text.EndsWith(".") && r.Control != null, "a row has a sentence under it and a control: " + r.Title);
                    }
                    foreach (string grp in SettingsDialog.Groups)
                        Check(sd.Rows.Exists(r => r.Group == grp), "no empty tab: " + grp);
                    OpenPage(form, sd);
                    for (int tab = 0; tab < SettingsDialog.Groups.Length; tab++)
                    {
                        sd.ShowTab(tab); Application.DoEvents();
                        foreach (SettingRow r in sd.Rows)
                            Check(r.Control.Visible == (r.Group == SettingsDialog.Groups[tab]), "a row shows only on its tab: " + r.Title + " on " + SettingsDialog.Groups[tab]);
                    }
                    ClosePage(form, sd);
                }
            }, "settings");

            NoThrow(() =>
            {
                using (var ad = new AppDialog(form, "code.exe"))
                {
                    OpenPage(form, ad);
                    Eq("Next milestone: 10 hours", ad.Milestone.Caption, "app details show the next milestone");
                    Check(Math.Abs(ad.Milestone.Fraction - 0.1) < 0.01, "an hour of 10 = 10%");
                    AppRow codeRow = null;
                    foreach (ListViewItem it in form.ListControl.Items) if (((AppRow)it.Tag).Exe == "code.exe") codeRow = (AppRow)it.Tag;
                    Check(codeRow != null && Math.Abs(codeRow.Lifetime - 3600) < 1 && codeRow.MsNext == 10, "the main list knows each app's all-time total");
                    // one Save for the name, category and limit
                    string oldName = ad.NameBox.Text;
                    ad.NameBox.Text = "Code X"; ad.LimitBox.Text = "2h"; ad.SaveAll();
                    AppDetail saved1 = form.Svc.GetAppDetail("code.exe", null, null);
                    Check(saved1.Name == "Code X" && saved1.LimitSeconds.HasValue && Math.Abs(saved1.LimitSeconds.Value - 7200) < 1, "Save stores the name and the limit together");
                    ad.NameBox.Text = oldName; ad.LimitBox.Text = ""; ad.SaveAll();
                    saved1 = form.Svc.GetAppDetail("code.exe", null, null);
                    Check(saved1.Name == oldName && !saved1.LimitSeconds.HasValue && saved1.CategoryIsAuto == ad.CategoryWasAuto, "and puts them back; the untouched category stays");
                    // the hub: Overview first, with this app's calendar, rhythm and records
                    Check(ad.Tab == 0 && ad.Calendar.Visible && !ad.DaysList.Visible, "app details open on the Overview");
                    Check(ad.Overview != null && Math.Abs(ad.Overview.Total - 3600) < 1 && ad.Overview.DaysUsed == 1, "the overview counts Code's hour on one day");
                    Check(ad.FactsText.StartsWith(Fmt.Dur(3600) + " since "), "facts: " + ad.FactsText);
                    Check(ad.BestDayLink.Cursor == Cursors.Hand && ad.Overview.BestDay.Day == d, "the best day is a link to today");
                    Check(ad.RhythmView.Data != null && ad.RhythmView.Data.Weeks == AppOverview.RhythmWeeks, "and the app's weekly rhythm");
                    Eq(0, ad.SitesList.Items.Count, "Code has no websites");
                    ad.ShowTab(1); Application.DoEvents();
                    Check(ad.DaysList.Visible && !ad.Calendar.Visible && ad.DaysList.Items.Count == 1, "Time per day lists its day");
                    ad.ShowTab(0); Application.DoEvents();
                    ClosePage(form, ad);
                }
                // a category's hub: the same overview, for every app in it
                form.OpenCategory("cat:Work"); Application.DoEvents();
                using (var cd = (CategoryDialog)form.TopDialog)
                {
                    CheckPage(form, cd);
                    Check(cd.Overview != null && cd.Overview.Total >= 3600 && cd.Panel.Calendar.Visible, "a category's hub has the overview: " + (cd.Overview == null ? "none" : Fmt.Dur(cd.Overview.Total)));
                    Check(cd.Text.StartsWith("Work", StringComparison.Ordinal) && cd.Key == "cat:Work", "titled by the category");
                    ClosePage(form, cd);
                }
                using (ContextMenuStrip m = form.BuildCategoryMenu("cat:Work"))
                    Check(m.Items[m.Items.Count - 1].Text == "Details", "the category menu ends with Details");
            }, "app details and a category's hub");

            NoThrow(() =>
            {
                using (var rd = new RewardsDialog(form))
                {
                    OpenPage(form, rd);
                    Eq(4, rd.Pickers.Count, "Customize has a row per kind of look");
                    int level = form.Svc.GetGame().Level;
                    foreach (RewardPicker p in rd.Pickers)
                    {
                        Eq(Game.RewardsOf(p.Kind).Count, p.Tiles, p.Kind + ": a tile per reward");
                        Rectangle lastTile = p.TileRect(p.Tiles - 1);
                        Check(lastTile.Right <= p.Width && lastTile.Bottom <= p.Height, p.Kind + ": every tile has room");
                    }
                    RewardPicker colors = rd.Pickers[0];
                    int locked = -1;
                    for (int i = 0; i < colors.Tiles; i++) if (colors.RewardAt(i).Level > level) { locked = i; break; }
                    Check(locked > 0 && !colors.Pick(locked) && form.Svc.Store.GetSettings().GameColor == "", "a locked tile can't be picked");
                    Check(colors.TipFor(locked).Contains("Reach level"), "a locked tile says the level it needs");
                    Check(colors.Pick(0) && colors.Selected == "default", "an unlocked tile can be picked");
                    using (Bitmap b = new Bitmap(colors.Width, colors.Height))
                    {
                        colors.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        Check(HasColour(b, Theme.Accent), "the colour tiles show their colour");
                    }
                    ClosePage(form, rd);
                }
            }, "customize");

            // the year calendar: a strip of squares that fits the window, hover text, click target, facts
            NoThrow(() =>
            {
                using (var cd = new CalendarDialog(form))
                {
                    OpenPage(form, cd);
                    CalendarStrip cs = cd.Strip;
                    Eq(today.Year, cd.Year, "the calendar opens on this year");
                    Rectangle first = cs.CellRect(new DateTime(today.Year, 1, 1)), last = cs.CellRect(new DateTime(today.Year, 12, 31));
                    Check(first.Left >= 0 && last.Right <= cs.Width && last.Bottom <= cs.Height, "a whole year fits the strip (" + last + " in " + cs.Size + ")");
                    Rectangle tr = cs.CellRect(today);
                    var mid = new Point(tr.Left + tr.Width / 2, tr.Top + tr.Height / 2);
                    Eq(Fmt.Iso(today), Fmt.Iso(cs.DayAt(mid)), "the square under the mouse is the right day");
                    Check(cs.DayAt(new Point(tr.Right + 1, tr.Top + 1)) == DateTime.MinValue || cs.DayAt(new Point(tr.Right + 1, tr.Top + 1)) != today, "the gap between squares isn't a day");
                    string tip = cs.TipAt(mid);
                    Check(tip != null && tip.Contains(today.Year.ToString()) && tip.Contains("Work"), "calendar hover text: " + tip);
                    Check(!cd.CanGoForward, "no years after this one");
                    Check(cd.FactsText.Contains("with the PC on"), "calendar facts: " + cd.FactsText);
                    int browsing = Array.IndexOf(cd.MetricLabels, "Browsing");
                    Check(cd.MetricLabels[0] == "All categories" && browsing > 0 && cd.MetricLabels.Length == 1 + svc.AllCategories().Count, "the metric drop-down lists the real categories: " + string.Join(" ", cd.MetricLabels));
                    cd.PickMetric(browsing); Application.DoEvents();
                    Check(cd.FactsText.Contains("with Browsing") && cd.FactsText.Contains("of Browsing"), "facts for one category: " + cd.FactsText);
                    cd.PickMetric(0); Application.DoEvents();
                    double secs = svc.GetCalendar(today.Year).At(today, 0);
                    using (Bitmap b = new Bitmap(cs.Width, cs.Height))
                    {
                        cs.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        Check(HasColour(b, cs.Shade(CalendarYear.Level(secs, 0))), "today's square is shaded by its hours");
                    }
                    ClosePage(form, cd);
                }
                svc.Store.CreateBackup(UsageStore.BeforeDelete);
                using (var bd = new BackupsDialog(form))
                {
                    OpenPage(form, bd);
                    Check(bd.CopyStateText.StartsWith("Off | Also copy"), "the extra backup copy starts off: " + bd.CopyStateText);
                    Check(bd.RowTexts.Count > 0 && bd.RowTexts[0].StartsWith("Before deleting data, "),
                          "the copy from before a delete is listed first, with its day: " + string.Join(" | ", bd.RowTexts.ToArray()));
                    ClosePage(form, bd);
                }
            }, "calendar and backups");

            NoThrow(() =>
            {
                form.Open("rules"); Application.DoEvents();
                Check(form.TopDialog is RulesDialog, "Tools > Title rules opens as a page");
                CheckPage(form, form.TopDialog);
                form.Open("focus"); Application.DoEvents();
                Check(form.TopDialog is FocusDialog, "another menu item takes the page's place");
                CheckPage(form, form.TopDialog);
                form.Shortcut(Keys.Escape); Application.DoEvents();
                Check(!form.PageShowing, "and one Back returns to the tracked time");
                form.ShowProgress(); form.OpenRewards(); Application.DoEvents();
                Check(form.TopDialog is RewardsDialog, "Customize opens over Progress");
                form.Shortcut(Keys.Escape); Application.DoEvents();
                Check(form.ProgressShowing, "Back from Customize returns to Progress");
                form.OpenSettings(); form.OpenSettings(); Application.DoEvents();
                Check(form.TopDialog is SettingsDialog, "Settings opens once, over Progress");
                DialogPage.Of(form.TopDialog).BackButton.PerformClick(); Application.DoEvents();
                Check(form.ProgressShowing, "its Back button returns to Progress");
                form.HideProgress();
                Eq(null, form.RootLayoutProblem(), "every row is back after the pages");
            }, "pages stack and replace");
            NoThrow(() =>
            {
                using (var bd = new BreaksDialog(form))
                {
                    OpenPage(form, bd);
                    Eq(1, bd.TodayList.Items.Count, "breaks: today's one break listed");
                    Eq(2, bd.DayList.Items.Count, "breaks: a row per day with use");
                    Check(bd.FactsText.StartsWith("1 break today (30m)"), "breaks: the facts line: " + bd.FactsText);
                    ClosePage(form, bd);
                }
                using (var wn = new WhatsNewDialog(form))
                {
                    OpenPage(form, wn);
                    Check(wn.Data.Count > 0 && wn.Data.Count <= WhatsNewDialog.Newest, "what's new: lists the newest versions: " + wn.Data.Count);
                    Check(wn.Data[0].Version.Length > 0, "what's new: only released versions");
                    ClosePage(form, wn);
                }
                form.PickRange("today"); Application.DoEvents();   // the pages open on the main window's period (it showed yesterday above)
                using (var sd = new SitesDialog(form))
                {
                    OpenPage(form, sd);
                    Eq(1, sd.ProjectsList.Items.Count, "sites & docs: the project across two editors is one row");
                    Eq("Code, Rider64", sd.ProjectsList.Items[0].SubItems[1].Text, "with its apps");
                    foreach (ListViewItem it in sd.SitesList.Items)
                        Eq(it.Text, it.Tag as string, "sites & docs: a website's row carries its name, for its icon");
                    ClosePage(form, sd);
                }
                // site icons: built into the exe, found by any spelling, drawn on a tile where they would vanish
                Check(SiteIcons.Count > 500, "site icons: the pack is built in: " + SiteIcons.Count);
                using (Bitmap yt = SiteIcons.Load("youtube.com"))
                    Check(yt != null && yt.Width >= 32 && yt.Tag == null, "site icons: YouTube's own, from its address");
                Check(SiteIcons.Load("kottke.org") == null, "site icons: none for a site not on the list");
                Bitmap letter = form.SiteIconFor("kottke.org");
                Eq("K", letter.Tag as string, "site icons: a letter for a site not on the list");
                Check(ReferenceEquals(letter, form.SiteIconFor("kottke.org")), "site icons: kept by the window");
                using (var black = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (Graphics bg = Graphics.FromImage(black)) bg.FillRectangle(Brushes.Black, 8, 8, 16, 16);
                    Bitmap onDark = SiteIcons.Backed((Bitmap)black.Clone(), true), onLight = SiteIcons.Backed((Bitmap)black.Clone(), false);
                    Check(onDark.GetPixel(2, 16).A == 255 && onDark.GetPixel(2, 16).R > 200, "site icons: a black logo on a pale tile in dark mode");
                    Eq(0, (int)onLight.GetPixel(2, 16).A, "site icons: and as it is in light mode");
                    onDark.Dispose(); onLight.Dispose();
                }
                using (var sd = new ScreensDialog(form))
                {
                    OpenPage(form, sd);
                    Eq(1, sd.List.Items.Count, "other screens: today's app listed");
                    Eq("", sd.EmptyText, "other screens: no empty note when there is data");
                    sd.Pick(3); Application.DoEvents();
                    Eq(1, sd.Data.Count, "other screens: all time");
                    ClosePage(form, sd);
                }
            }, "breaks and other screens dialogs");

            NoThrow(() =>
            {
                using (var cd = new CallsDialog(form))
                {
                    OpenPage(form, cd);
                    Eq(2, cd.List.Items.Count, "calls & sound: discord (calls) and spotify (sound)");
                    Check(cd.Data.Count == 2 && cd.Data[0].Calls > 0 && cd.Data[1].Sound > 0, "calls & sound: the columns");
                    ClosePage(form, cd);
                }
            }, "calls and sound dialog");

            // one period across the app: a page opens on the main window's period, and a pick there moves the main window
            NoThrow(() =>
            {
                form.PickRange("7"); Application.DoEvents();
                using (var cd = new CallsDialog(form))
                {
                    OpenPage(form, cd);
                    Eq("7", cd.Range.Mode, "a page opens on the main window's period");
                    cd.Range.Switch.Pick(3); Application.DoEvents();
                    Eq("all", form.Mode, "a pick on the page moves the main window too");
                    Eq(2, cd.Data.Count, "and the page shows the period picked");
                    ClosePage(form, cd);
                }
                form.ShowDay(today.AddDays(-1)); Application.DoEvents();
                using (var sd = new ScreensDialog(form))
                {
                    OpenPage(form, sd);
                    Check(sd.Range.Mode == "day" && sd.Range.Index == -1 && sd.Range.Start == y && sd.Range.End == y, "a past day in the main window: the page shows that day");
                    Eq(0, sd.Data.Count, "nothing on other screens that day");
                    sd.Range.Switch.Pick(0); Application.DoEvents();
                    Check(form.Mode == "today" && sd.Data.Count == 1, "Today from the page: both show today");
                    ClosePage(form, sd);
                }
                form.PickRange("today"); Application.DoEvents();
            }, "pages follow the main window's period");

            // numbers that have somewhere to go take you there with a click
            NoThrow(() =>
            {
                form.PickRange("today"); form.ClearFilters(); Application.DoEvents();
                HeroPanel hero = form.Hero;
                int busy = hero.Facts.FindIndex(f => f.Key == "Busiest hour");
                Check(busy >= 0 && hero.ClickFact(busy), "the busiest hour is clickable");
                Application.DoEvents();
                Eq("10", form.FilterBucket, "and narrows the list to that hour");
                hero.ClickFact(hero.Facts.FindIndex(f => f.Key == "Busiest hour")); Application.DoEvents();
                Check(!form.Filtering, "clicking it again shows everything");
                int first = hero.Facts.FindIndex(f => f.Key == "First – last");
                Check(first < 0 || !hero.ClickFact(first), "a fact with nowhere to go isn't clickable");
                int most = hero.Facts.FindIndex(f => f.Key == "Most used");
                Check(most >= 0 && hero.ClickFact(most), "the most used app is clickable");
                Application.DoEvents();
                Check(form.TopDialog is AppDialog, "and opens its details");
                form.ClosePages(); Application.DoEvents();

                form.PickRange("7"); Application.DoEvents();
                int busyDay = hero.Facts.FindIndex(f => f.Key == "Busiest day");
                Check(busyDay >= 0 && hero.ClickFact(busyDay), "the busiest day is clickable");
                Application.DoEvents();
                Check(form.Mode == "day" && form.Day == today.AddDays(-1), "and opens that day (yesterday's game)");
                form.PickRange("today"); Application.DoEvents();

                // a day picked on a page (records, the calendar, search) is shown: the pages close
                form.Open("records"); Application.DoEvents();
                var rd = form.TopDialog as RecordsDialog;
                Check(rd != null && rd.DayLinks.Count >= 2, "records: the top days are links");
                CheckPage(form, rd);
                Check(rd.DayLinks[0].Key.Cursor == Cursors.Hand, "with the hand cursor");
                form.ShowDay(rd.DayLinks[0].Value); Application.DoEvents();
                Check(!form.PageShowing && form.Mode == "day" && form.Day == today.AddDays(-1), "a day from a page closes the pages and shows it");
                form.PickRange("today"); Application.DoEvents();

                // a category's own page is one click from its menu
                Func<string, List<string>> texts = key =>
                {
                    var list = new List<string>();
                    using (ContextMenuStrip m = form.BuildCategoryMenu(key)) foreach (ToolStripItem it in m.Items) list.Add(it.Text);
                    return list;
                };
                Check(texts("cat:Games").Contains("Open Games"), "the Games menu opens the Games page");
                Check(texts("cat:Browsing").Exists(t => t.StartsWith("Open Sites", StringComparison.Ordinal)), "the Browsing menu opens Sites & docs");
                Check(!texts("cat:Work").Exists(t => t.StartsWith("Open ", StringComparison.Ordinal)), "Work has no page of its own");
            }, "click through to the details");

            NoThrow(() =>
            {
                using (var rd = new RhythmDialog(form))
                {
                    OpenPage(form, rd);
                    Check(rd.Data != null && rd.Data.Weeks == 12 && rd.FactsText.Length > 0, "rhythm: 12 weeks to start, with a facts line");
                    rd.PickWeeks(2); Application.DoEvents();
                    Eq(52, rd.Data.Weeks, "rhythm: 52 weeks");
                    Check(rd.PickCategory("") && !rd.PickCategory("No such category"), "rhythm: category choices");
                    Check(rd.View.TextOf(0, 0).StartsWith("Monday " + Fmt.HourLabel(rd.Data.FirstHour, false)), "rhythm: hover text " + rd.View.TextOf(0, 0));
                    ClosePage(form, rd);
                }
            }, "rhythm dialog");

            NoThrow(() =>
            {
                using (var td = new TrendsDialog(form))
                {
                    OpenPage(form, td);
                    Check(td.Data.Months.Count >= 1, "trends: at least the current month");
                    Eq(td.Data.Months.Count, td.Chart.BarCount, "trends: a bar per month");
                    Eq(td.Data.Categories.Count, td.List.Count, "trends: categories listed first");
                    Check(td.List.Count > 0 && td.List.Row(0).Key.StartsWith("cat:"), "trends: category rows");
                    td.Pick(true, 2); Application.DoEvents();
                    Eq(td.Data.Apps.Count, td.List.Count, "trends: the Apps switch lists apps");
                    Check(td.Chart.SeriesCount <= Theme.Slots + 1, "trends: the top apps and one grey 'other' in the chart");
                    using (Bitmap b = new Bitmap(td.Width, td.Height))
                    {
                        td.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        Check(HasColour(b, Theme.Series[0]), "trends: the top app's colour is drawn");
                    }
                    Eq("–", TrendList.ChangeTextFor(double.NaN, 3600, double.NaN), "trends: nothing to compare with");
                    Eq("new", TrendList.ChangeTextFor(double.NaN, 3600, 0), "trends: new");
                    Check(TrendList.ChangeTextFor(-0.5, 1800, 3600).EndsWith("50%"), "trends: a percentage");
                    Eq(Theme.Bad, TrendNotesView.ToneColor(-1, 1), "trends: less Work is red");
                    Eq(Theme.Good, TrendNotesView.ToneColor(-1, -1), "trends: less Social is green");
                    Eq(Theme.Muted, TrendNotesView.ToneColor(1, 0), "trends: Games are neutral");
                    Eq(3600.0, TrendChart.Step(4 * 3600), "trends: axis lines at round hours");
                    ClosePage(form, td);
                }
            }, "trends dialog");

            // one Reports page for every summary: a day, week, month or year, stepped with the arrows
            NoThrow(() =>
            {
                form.OpenReport("day", today); Application.DoEvents();
                var rp = form.TopDialog as ReportDialog;
                Check(rp != null && rp.Data.Kind == "day" && rp.Data.Start == d, "the day summary opens Reports on today");
                CheckPage(form, rp);
                Near(4800, rp.Data.Total, "today's total");
                Check(rp.TitleText.EndsWith("(today)"), "today is marked: " + rp.TitleText);
                Check(!rp.CanGoForward && rp.CanGoBack, "nothing after today, yesterday before it");
                Eq(2, rp.AppsList.Items.Count, "today's two apps");
                Eq("code.exe", rp.AppsList.Items[0].Tag as string, "rows carry the app, for its details");
                Check(rp.BusiestLink == null && !rp.FactsText.Exists(f => f.StartsWith("Busiest day")), "a day has no busiest day");
                rp.ShowPeriod("day", today.AddDays(-1)); Application.DoEvents();
                Check(rp.Data.Start == y && rp.CanGoForward && rp.DeltaText.Length > 0, "yesterday: forward again, and a change");
                Near(5400, rp.Data.Total, "yesterday's game");
                rp.ShowPeriod("year", today); Application.DoEvents();
                Check(rp.Data.Kind == "year" && rp.Data.Start == today.Year + "-01-01", "the year");
                Check(rp.FactsText.Exists(f => f.StartsWith("Daily average")) && rp.BusiestLink != null, "a year has a daily average and a busiest day");
                rp.ShowPeriod("week", today.AddYears(5)); Application.DoEvents();
                Check(rp.Data.Start.CompareTo(d) <= 0 && rp.Data.End.CompareTo(d) >= 0, "never past today");
                form.ShowDay(Fmt.ParseDay(rp.Data.BusiestDay.Day)); Application.DoEvents();
                // on a Monday the week is only today, so its busiest day is today
                Check(!form.PageShowing && form.Mode == (rp.Data.BusiestDay.Day == d ? "today" : "day"), "the busiest day opens in the main window");
                Eq(null, form.RootLayoutProblem(), "the main view is back after Reports");
                form.PickRange("today"); Application.DoEvents();
                form.Open("records"); Application.DoEvents();
                form.OpenReport("week", today.AddDays(-7), true); Application.DoEvents();
                rp = form.TopDialog as ReportDialog;
                Check(rp != null && rp.Data.Kind == "week" && rp.Data.End.CompareTo(d) < 0, "Records opens last week's report on top");
                form.Shortcut(Keys.Escape); Application.DoEvents();
                Check(form.TopDialog is RecordsDialog, "Back returns to Records");
                form.ClosePages(); Application.DoEvents();
            }, "reports");

            // the dialogs nothing above opened: each builds, opens as a page and closes again
            NoThrow(() => { var ad = new AppDialog(form, "never-seen.exe"); OpenPage(form, ad); ClosePage(form, ad); }, "details of an app with no time");
            foreach (CatalogEntry ce in DialogCatalog.All)
            {
                CatalogEntry e = ce;
                if (e.Make != null && !opened.Contains(e.Type)) NoThrow(() => { Form p = e.Make(form); OpenPage(form, p); ClosePage(form, p); }, "opens: " + e.Id);
            }
            NoThrow(() =>
            {
                using (var wd = new WelcomeDialog(form))   // the one dialog that is a window of its own
                {
                    opened.Add(wd.GetType());
                    wd.Location = new Point(-30000, -30000); wd.Show(form); Application.DoEvents();
                    CheckCombos(wd);
                    wd.Close();
                }
            }, "opens: welcome");
            foreach (Type t in typeof(DialogBase).Assembly.GetTypes())
                if (t.IsSubclassOf(typeof(DialogBase)) && !t.IsAbstract)
                    Check(opened.Contains(t), t.Name + " is in DialogCatalog (or opened by a check above)");

            // a menu that was ever shown (here only given its handle, so nothing appears on screen) holds the window
            // until the window disposes it
            Check(form.InsightsMenu.Handle != IntPtr.Zero && form.ToolsMenu.Handle != IntPtr.Zero && form.DetailMenu.Handle != IntPtr.Zero, "the rail menus were made");
            // the X hides it and tells Program, which frees it two minutes later (Windows raises no VisibleChanged then)
            bool toTray = false;
            form.ClosedToTray = () => toTray = true;
            form.Close(); Application.DoEvents();
            Check(toTray && !form.Visible && !form.IsDisposed, "closing the window hides it and says so");
            form.CloseDialogs(); form.AllowClose = true; form.Close();
        }
        return weak;
    }

    // ------------------------------------------------------------------ setup wizard (in temp folders: no registry, no real shortcuts)
    static SetupPaths TempSetup()
    {
        string d = NewDir();
        return new SetupPaths
        {
            Source = Application.ExecutablePath, AppDir = Path.Combine(d, "app"), Desktop = Path.Combine(d, "desktop"),
            StartMenu = Path.Combine(d, "start"), DataDir = Path.Combine(d, "data"), Real = false
        };
    }

    /// <summary>The main window with its Progress page up, for as long as the using block lasts.</summary>
    sealed class ProgressUp : IDisposable
    {
        public readonly ProgressPage Page;
        readonly MainForm _form;
        public ProgressUp(MainForm form) { _form = form; form.ShowProgress(); Application.DoEvents(); Page = form.ProgressView; }
        public void Dispose() { _form.HideProgress(); Application.DoEvents(); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr SendTo(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

    /// <summary>Progress: the rewards and quests slide away under the card as you scroll into the badges, and come back.</summary>
    static void TestProgressScroll(MainForm form)
    {
        const int WHEEL = 0x20A, DOWN = 0x201, MOVE = 0x200, UP = 0x202;
        using (var up = new ProgressUp(form))
        {
            ProgressPage pd = up.Page;
            BadgeGrid bg = pd.BadgeControl;
            Action<Control, int> wheel = (c, notches) => { SendTo(c.Handle, WHEEL, (IntPtr)(notches * 120 << 16), IntPtr.Zero); Application.DoEvents(); };
            // where a heading of the list is on the page: a scroll moves it, the sections going away must not
            Func<int> timeAt = () => bg.Parent.Top + bg.Top + bg.SectionTop("Time") - bg.ScrollOffset;
            bool roomy = !pd.ScrollsWhole;
            int full = pd.FoldHeight, tall = bg.Height, at = timeAt();
            Check(full > Theme.Px(80) && pd.FoldHidden == 0 && bg.ScrollOffset == 0, "Progress opens with the rewards and quests (" + full + " px)");
            Check(!pd.ScrollPage(-50) && pd.FoldHidden == 0, "nothing above the top");
            int bit = Theme.Px(30);
            Check(pd.ScrollPage(bit) && pd.FoldHidden == bit && bg.ScrollOffset == 0, "a little scroll slides them a little");
            if (roomy) Check(bg.Height == tall + bit && timeAt() == at - bit, "the badges move up by as much and take the room");
            pd.ScrollPage(full);
            Check(pd.FoldHidden == full && (!roomy || bg.ScrollOffset == bit), "further down they are gone and the badges scroll (" + bg.ScrollOffset + ")");
            if (roomy) Check(bg.Height == tall + full && timeAt() == at - bit - full, "all of their room is the badges'");
            pd.Fill(); Application.DoEvents();
            Check(pd.FoldHidden == full, "a refresh leaves them away");
            pd.ScrollPage(-int.MaxValue / 2);
            Check(pd.FoldHidden == 0 && bg.ScrollOffset == 0 && bg.Height == tall, "back at the top they are back");

            // the real wheel: over the badges, and over the rest of the page
            wheel(bg, -1);
            Check(pd.FoldHidden > 0 && pd.FoldHidden < full && bg.ScrollOffset == 0, "one notch over the badges starts it (" + pd.FoldHidden + " of " + full + ")");
            for (int i = 0; i < 12; i++) wheel(pd.CardPanel, -1);
            Check(pd.FoldHidden == full && bg.ScrollOffset > 0, "the wheel over the card does the same");
            for (int i = 0; i < 14; i++) wheel(pd.QuestControl, 1);
            Check(pd.FoldHidden == 0 && bg.ScrollOffset == 0, "and up again");

            // the scroll bar: nothing else moves while the thumb is held, and the cards stay put when it is let go
            Control bar = bg.Controls[0];
            Func<int, IntPtr> y = v => (IntPtr)((v << 16) | 3);
            SendTo(bar.Handle, DOWN, (IntPtr)1, y(3)); SendTo(bar.Handle, MOVE, (IntPtr)1, y(bar.Height / 3));
            int held = bg.ScrollOffset, was = timeAt();
            Check(held > full && pd.FoldHidden == 0, "dragging the thumb scrolls only the badges");
            SendTo(bar.Handle, UP, IntPtr.Zero, y(bar.Height / 3)); Application.DoEvents();
            Check(pd.FoldHidden == full && bg.ScrollOffset == held - full && (!roomy || timeAt() == was), "let go: the sections are away, the cards where they were");
            SendTo(bar.Handle, DOWN, (IntPtr)1, y(3)); SendTo(bar.Handle, MOVE, (IntPtr)1, y(-bar.Height)); SendTo(bar.Handle, UP, IntPtr.Zero, y(-bar.Height)); Application.DoEvents();
            Check(pd.FoldHidden == 0 && bg.ScrollOffset == 0, "dragged to the top: they are back");

            // too few badges to scroll: the sections come back into the empty space instead of staying lost
            pd.ScrollPage(full);
            var open = new List<string>();
            foreach (string s in new List<string>(Game.Sections) { BadgeGrid.RecentSection, BadgeGrid.ClosestSection }) if (bg.SectionTop(s) >= 0 && !bg.IsFolded(s)) { open.Add(s); bg.ToggleSection(s); }
            Check(pd.FoldHidden < full || bg.ContentHeight >= bg.Height, "with every section folded the quests don't stay away (" + pd.FoldHidden + ")");
            foreach (string s in open) bg.ToggleSection(s);

            // a window too short for the page scrolls as a whole until they are away, with no scroll bar left behind
            Size size = form.Size;
            pd.ToTop();
            form.Height = form.Height - form.ClientSize.Height + Theme.Px(640); Application.DoEvents();
            pd.ScrollPage(pd.FoldHeight); Application.DoEvents();
            Check(!pd.HorizontalScroll.Visible && pd.VerticalScroll.Visible == pd.ScrollsWhole, "a short window: no stray scroll bars");
            pd.ToTop(); Application.DoEvents();
            Check(!(pd.ScrollsWhole && bg.Controls[0].Visible), "a short window: one scrollbar, not the page's and the badges' side by side");
            form.Size = size; Application.DoEvents();

            pd.ScrollPage(full * 2);
        }
        using (var up = new ProgressUp(form)) Check(up.Page.FoldHidden == 0 && up.Page.BadgeControl.ScrollOffset == 0, "opened again, it starts at the top");
    }

    static void TestSetup()
    {
        // the installed exe deletes itself after the window closes: a hidden cmd tries once a second until the file is
        // free. It starts first and is looked at again at the end, so its waits cost nothing here.
        SetupPaths gone = TempSetup();
        Directory.CreateDirectory(gone.AppDir);
        File.WriteAllText(gone.Exe, "x");
        var inUse = new FileStream(gone.Exe, FileMode.Open, FileAccess.Read, FileShare.None);
        Installer.DeleteAfterExit(gone);
        var since = System.Diagnostics.Stopwatch.StartNew();

        // a fake dwmapi.dll or xinput1_4.dll next to a downloaded setup file must never be loaded
        object[] dll = typeof(Installer).Assembly.GetCustomAttributes(typeof(System.Runtime.InteropServices.DefaultDllImportSearchPathsAttribute), false);
        Check(dll.Length == 1 && ((System.Runtime.InteropServices.DefaultDllImportSearchPathsAttribute)dll[0]).Paths == System.Runtime.InteropServices.DllImportSearchPath.System32,
              "Windows libraries load from System32 only");

        Eq(null, Installer.Mode(@"C:\x\TimeTracker.exe", new string[0]), "the program itself starts as usual");
        Eq(null, Installer.Mode(@"C:\x\TimeTracker.exe", new[] { "--minimized" }), "start with Windows starts as usual");
        Eq("install", Installer.Mode(@"C:\x\TimeTrackerSetup.exe", new string[0]), "a file named Setup shows the setup");
        Eq("install", Installer.Mode(@"C:\Downloads\timetrackersetup (1).exe", new string[0]), "a renamed download is still the setup");
        Eq("uninstall", Installer.Mode(@"C:\x\TimeTracker.exe", new[] { "--uninstall" }), "--uninstall removes");

        SetupPaths p = TempSetup();
        Directory.CreateDirectory(p.Desktop);
        Eq(null, Installer.InstalledVersion(p), "nothing installed yet");
        Installer.Install(p, true, true);
        Check(File.Exists(p.Exe), "install copies the program");
        Eq(new FileInfo(p.Source).Length, new FileInfo(p.Exe).Length, "the copy is complete");
        Check(File.Exists(p.DesktopLink), "install makes the desktop shortcut");
        Check(File.Exists(p.StartLink), "install makes the Start menu shortcut");
        Check(Installer.InstalledVersion(p) != null, "the install is found afterwards");
        Check(Installer.IsInstalledCopy(p.Exe, p), "the installed exe knows it is the installed copy");
        Check(!Installer.IsInstalledCopy(p.Source, p), "a copy run from another folder is not");
        Installer.Install(p, false, false);
        Check(File.Exists(p.Exe) && !File.Exists(p.DesktopLink), "installing again without the desktop shortcut removes it");
        bool refused = false;
        try { Installer.Install(new SetupPaths { Source = p.Exe, AppDir = p.AppDir, Desktop = p.Desktop, StartMenu = p.StartMenu, DataDir = p.DataDir }, true, true); }
        catch (UserException) { refused = true; }
        Check(refused, "the installed copy can't install over itself");

        Directory.CreateDirectory(p.DataDir);
        File.WriteAllText(Path.Combine(p.DataDir, "settings.ini"), "x");
        string other = Path.Combine(p.AppDir, "keep.txt");
        File.WriteAllText(other, "not ours");
        Installer.Uninstall(p, false);
        Check(!File.Exists(p.Exe) && !File.Exists(p.StartLink), "uninstall removes the program and shortcuts");
        Check(File.Exists(other), "uninstall never deletes a file that isn't its own");
        Check(Directory.Exists(p.DataDir), "uninstall keeps the tracked time unless asked");
        Installer.Uninstall(p, true);
        Check(!Directory.Exists(p.DataDir), "uninstall deletes the tracked time when asked");

        using (var w = new SetupWizard(TempSetup(), true))
            Eq("missing", w.Page, "removing when nothing is installed only says so");

        // the update download is checked against this fingerprint ("abc" is the standard test input)
        string abc = Path.Combine(NewDir(), "abc.txt");
        File.WriteAllText(abc, "abc");
        Eq("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", Updater.Sha256(abc), "SHA-256 of a file");

        // the window: choices, install, ready, and the removal pages
        p = TempSetup();
        Directory.CreateDirectory(p.Desktop);
        string started = null;
        using (var w = new SetupWizard(p, false))
        {
            w.StartPosition = FormStartPosition.Manual;
            w.Location = new Point(-30000, -30000);
            w.Show(); Application.DoEvents();
            Eq("install", w.Page, "setup opens on the choices");
            Eq("Install", w.Primary.Text, "a first install says Install");
            Check(w.Desktop.Checked && w.Autostart.Checked, "shortcut and start with Windows are on for a first install");
            using (var bmp = new Bitmap(w.Width, w.Height)) { w.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height)); Check(HasColour(bmp, Theme.Accent), "the setup paints its Install button"); }
            w.Start = delegate(string exe) { started = exe; };
            w.Primary.PerformClick(); Application.DoEvents();
            Eq("ready", w.Page, "Install leads to the ready page");
            Check(File.Exists(p.Exe) && File.Exists(p.DesktopLink), "the window's Install installs");
            w.Primary.PerformClick(); Application.DoEvents();
            Eq(p.Exe, started, "Finish opens the installed program");
        }
        using (var w = new SetupWizard(p, false))
        {
            Eq("Update", w.Primary.Text, "setup over an install says Update");
            Check(!w.Autostart.Checked, "an update doesn't turn start with Windows on by itself");
        }
        using (var w = new SetupWizard(p, true))
        {
            w.StartPosition = FormStartPosition.Manual;
            w.Location = new Point(-30000, -30000);
            w.Show(); Application.DoEvents();
            Eq("remove", w.Page, "removal opens on its question");
            Check(!w.DeleteData.Checked, "deleting the tracked time is off by default");
            w.Primary.PerformClick(); Application.DoEvents();
            Eq("removed", w.Page, "Remove leads to the last page");
            Check(!File.Exists(p.Exe) && !File.Exists(p.DesktopLink), "the window's Remove removes");
        }

        while (since.ElapsedMilliseconds < 500) System.Threading.Thread.Sleep(20);   // time for its first try
        Check(File.Exists(gone.Exe), "a file still in use is not deleted yet");
        inUse.Dispose();
        for (int i = 0; i < 400 && Directory.Exists(gone.AppDir); i++) System.Threading.Thread.Sleep(25);
        Check(!File.Exists(gone.Exe) && !Directory.Exists(gone.AppDir), "once it is free, the exe and its empty folder go");
    }
}
