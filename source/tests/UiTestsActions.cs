using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using TimeTracker;

/// <summary>What the buttons, switches, menus and the mouse do: each is pressed as the user would, and the data checked.
/// That every page opens and what it shows is in UiTestsWindow.cs.</summary>
static partial class UiTests
{
    // ------------------------------------------------------------------ message boxes
    // the app's message boxes (Msg.cs) come here instead of waiting for a click: one nobody asked for with Boxes is a failure
    static DialogResult boxAnswer = DialogResult.None;
    static readonly List<string> boxes = new List<string>();
    static MessageBoxDefaultButton boxDefault;   // the last one's button that Enter presses

    static DialogResult AnswerBox(string text, MessageBoxButtons buttons, MessageBoxDefaultButton standard)
    {
        boxDefault = standard;
        if (boxAnswer == DialogResult.None) Check(false, "an unexpected message box: " + text);
        else boxes.Add(text);
        return buttons == MessageBoxButtons.OK ? DialogResult.OK : boxAnswer == DialogResult.Yes ? DialogResult.Yes : DialogResult.No;
    }

    /// <summary>Runs a and gives the texts of the message boxes it showed, " | " between them; a question gets this answer.</summary>
    static string Boxes(DialogResult answer, Action a)
    {
        boxes.Clear();
        boxAnswer = answer;
        try { a(); Application.DoEvents(); }
        finally { boxAnswer = DialogResult.None; }
        return string.Join(" | ", boxes.ToArray());
    }

    // ------------------------------------------------------------------ pressing things
    static List<C> Find<C>(Control root) where C : Control
    {
        var found = new List<C>();
        var queue = new Queue<Control>(); queue.Enqueue(root);
        while (queue.Count > 0)
        {
            Control c = queue.Dequeue();
            if (c is C) found.Add((C)c);
            foreach (Control k in c.Controls) queue.Enqueue(k);
        }
        return found;
    }

    /// <summary>Clicks the button with this text, which must be there, showing and enabled (PerformClick would do nothing).</summary>
    static void Press(Control root, string text)
    {
        Button b = Find<Button>(root).Find(x => x.Text == text && x.CanSelect);
        Check(b != null, "there is a \"" + text + "\" button to press");
        if (b != null) { b.PerformClick(); Application.DoEvents(); }
    }

    static void Press(ToolStripItemCollection items, string text)
    {
        foreach (ToolStripItem it in items)
            if (it.Text == text && it.Enabled) { it.PerformClick(); Application.DoEvents(); return; }
        Check(false, "there is a \"" + text + "\" menu item to press");
    }

    static ToolStripItemCollection Under(ToolStripItemCollection items, string start)
    {
        foreach (ToolStripItem it in items) if (it.Text.StartsWith(start, StringComparison.Ordinal)) return ((ToolStripMenuItem)it).DropDownItems;
        throw new InvalidOperationException("no menu item " + start);
    }

    /// <summary>Has the control handle a mouse or key event, as when Windows sends one ("MouseMove", "Click", "KeyDown"...).</summary>
    static void Raise(Control c, string what, EventArgs e)
    {
        MethodInfo m = null;
        for (Type t = c.GetType(); m == null; t = t.BaseType)
            m = t.GetMethod("On" + what, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new[] { e.GetType() }, null);
        try { m.Invoke(c, new object[] { e }); }
        catch (TargetInvocationException ex) { throw ex.InnerException; }
        Application.DoEvents();
    }

    static void Mouse(Control c, string what, float x, float y, MouseButtons b = MouseButtons.None) { Raise(c, "Mouse" + what, new MouseEventArgs(b, b == MouseButtons.None ? 0 : 1, (int)x, (int)y, 0)); }
    static void ClickAt(Control c, float x, float y) { Mouse(c, "Move", x, y); Mouse(c, "Click", x, y, MouseButtons.Left); }
    static void Leave(Control c) { Raise(c, "MouseLeave", EventArgs.Empty); }
    static void Key(Control c, Keys k) { Raise(c, "KeyDown", new KeyEventArgs(k)); }

    static void Pick(AppList l, params string[] exes)
    {
        l.SelectedItems.Clear();
        foreach (ListViewItem it in l.Items) if (Array.IndexOf(exes, ((AppRow)it.Tag).Exe) >= 0) it.Selected = true;
        Eq(exes.Length, l.SelectedItems.Count, "the rows to act on are listed: " + string.Join(", ", exes));
    }

    static AppInfo App(Service svc, string exe) { AppInfo a; return svc.Store.GetApps().TryGetValue(exe, out a) ? a : new AppInfo { Exe = exe }; }

    static double TimeOf(Service svc, string exe) { double t = 0; foreach (var r in svc.Store.Rows(null, null)) if (r.Exe == exe) t += r.Seconds; return t; }

    static double Limit(Service svc, string key) { double v; return svc.Store.GetLimits().TryGetValue(key, out v) ? v : 0; }

    // ------------------------------------------------------------------ the app list and its menus
    static void TestListActions()
    {
        using (var window = new SampleWindow())
        {
            MainForm form = window.Form; Service svc = window.Svc; AppList l = form.ListControl;

            Rectangle row = l.Items[0].Bounds;
            Mouse(l, "Move", row.Left + Theme.Px(60), row.Top + row.Height / 2);
            Check(l.RowAt(row.Left + Theme.Px(60), row.Top + row.Height / 2) != null && HoverTip.CardOn(l) == null, "hovering a row shows no card (the user asked)");
            foreach (ListViewItem it in l.Items)
            {
                Mouse(l, "Move", it.Bounds.Left + Theme.Px(60), it.Bounds.Top + it.Bounds.Height / 2);
                var r = (AppRow)it.Tag;
                Check(l.HotRow == it.Index && (l.Cursor == Cursors.Hand) == (r.Expandable || r.MoreRow), "every row lights up, and the hand is where one click does something: " + r.Name);
            }
            Leave(l);
            Eq(-1, l.HotRow, "and goes out again");

            // the keyboard opens a row's menu too, under the row
            Pick(l, "code.exe");
            foreach (Keys k in new[] { Keys.Apps, Keys.Shift | Keys.F10 })
            {
                Key(l, k);
                Check(form.RowMenu.Visible, k + " opens the menu of the selected row");
                form.RowMenu.Close(); Application.DoEvents();
            }
            l.SelectedItems.Clear(); Key(l, Keys.Apps);
            Check(!form.RowMenu.Visible, "and nothing when none is selected");

            // one app: its right-click menu
            Pick(l, "code.exe");
            Press(form.RowMenu.Items, "Stop tracking");
            Check(App(svc, "code.exe").Ignored, "Stop tracking on a row stops it");
            Pick(l, "code.exe");
            Press(form.RowMenu.Items, "Stop tracking");   // (the menu changes its text when it opens)
            Check(!App(svc, "code.exe").Ignored, "and on a stopped one starts it again");
            Pick(l, "code.exe");
            string box = Boxes(DialogResult.No, () => Press(form.RowMenu.Items, "Delete all its data…"));
            Check(box.StartsWith("Delete ALL recorded time for Code?") && boxDefault == MessageBoxDefaultButton.Button2, "deleting an app asks first, with No as the default: " + box);
            Near(3600, TimeOf(svc, "code.exe"), "No keeps its time");
            Boxes(DialogResult.Yes, () => Press(form.RowMenu.Items, "Delete all its data…"));
            Near(0, TimeOf(svc, "code.exe"), "Yes deletes it");
            Check(svc.ListSafetyCopies().Contains(UsageStore.BeforeDelete), "with a copy saved first");
            Near(1200, TimeOf(svc, "chrome.exe"), "and leaves the others");
            Check(form.Shortcut(Keys.Escape) == false && !form.PageShowing, "no page came up for it");
        }
        using (var window = new SampleWindow())
        {
            MainForm form = window.Form; Service svc = window.Svc; AppList l = form.ListControl;

            // several apps at once
            Pick(l, "code.exe", "chrome.exe");
            using (ContextMenuStrip m = form.BuildManyMenu(l.SelectedRows)) Press(m.Items, "Stop tracking them");
            Check(App(svc, "code.exe").Ignored && App(svc, "chrome.exe").Ignored, "Stop tracking them stops both");
            Pick(l, "code.exe", "chrome.exe");
            using (ContextMenuStrip m = form.BuildManyMenu(l.SelectedRows)) Press(m.Items, "Track them again");
            Check(!App(svc, "code.exe").Ignored && !App(svc, "chrome.exe").Ignored, "Track them again starts both");
            using (ContextMenuStrip m = form.BuildManyMenu(l.SelectedRows)) { Press(Under(m.Items, "Set category"), "Games"); Press(Under(m.Items, "Set category"), "Automatic"); }
            Check(App(svc, "code.exe").Category == null, "Automatic takes the category back");

            // a category's menu
            using (ContextMenuStrip m = form.BuildCategoryMenu("cat:Work")) Press(Under(m.Items, "Code"), "Social");
            Eq("Social", App(svc, "code.exe").Category, "Move to moves the app");
            using (ContextMenuStrip m = form.BuildCategoryMenu("cat:Social")) Press(Under(m.Items, "Code"), "Automatic (Work)");
            Eq(null, App(svc, "code.exe").Category, "Automatic puts it back");
            using (ContextMenuStrip m = form.BuildCategoryMenu("cat:Work")) Press(Under(m.Items, "Code"), "Details");
            Check(form.TopDialog is AppDialog, "Details opens the app");
            form.ClosePages();
            form.ShowDay(window.Today.AddDays(-1));
            using (ContextMenuStrip m = form.BuildCategoryMenu("cat:Games")) Press(m.Items, "Open Games");
            var games = (GamesDialog)form.TopDialog;
            Check(games.GamesList.SelectedItems.Count == 1 && games.SessionsList.Items.Count == 1 && games.SessionsList.Items[0].SubItems[2].Text == "1h 30m" && games.FactsText.EndsWith(" | 1 | 1h 30m | 1h 30m"), "with the first game's facts and sessions: " + games.FactsText);
            var inv = System.Globalization.CultureInfo.InvariantCulture; DateTime eight = window.Today.AddHours(20);
            Eq("8:00 \u2013 9:30 PM, 11:00 AM \u2013 1:00 PM, 1:00 AM \u2013 2:00 AM", GamesDialog.Hours(eight, eight.AddHours(1.5), inv) + ", " + GamesDialog.Hours(eight.AddHours(-9), eight.AddHours(-7), inv) + ", " + GamesDialog.Hours(eight.AddHours(-19), eight.AddHours(6), inv), "AM or PM once when both ends share it");
            form.PickRange("today");
            Raise(Find<Label>(games).Find(x => x.Text == "Last played"), "Click", EventArgs.Empty);
            Check(!form.PageShowing && form.Mode == "day" && Fmt.Iso(form.Day) == window.Y, "a click on the day last played opens it");
            using (ContextMenuStrip m = form.BuildCategoryMenu("cat:Games")) Press(m.Items, "Details");
            Check(form.TopDialog is CategoryDialog, "a category's Details opens its page");
            form.ClosePages();
            form.PickRange("today");

            // the keyboard on the list, and a double-click (Windows sends the first click too: it opens the row's websites)
            Pick(l, "chrome.exe");
            int n = l.Items.Count;
            Key(l, Keys.Right);
            Check(l.Items.Count > n, "Right opens the selected app's websites");
            Key(l, Keys.Left);
            Eq(n, l.Items.Count, "Left closes them");
            ListViewItem chrome = null;
            foreach (ListViewItem it in l.Items) if (((AppRow)it.Tag).Exe == "chrome.exe") chrome = it;
            chrome.EnsureVisible();   // (a small screen has a short list)
            var mid = new Point(chrome.Bounds.Left + Theme.Px(60), chrome.Bounds.Top + chrome.Bounds.Height / 2);
            Mouse(l, "Move", mid.X, mid.Y);
            Check(l.Cursor == Cursors.Hand, "a row that opens has the hand cursor");
            Mouse(l, "Click", mid.X, mid.Y, MouseButtons.Left);
            Check(l.Items.Count > n, "a click opens the websites");
            Raise(l, "ItemActivate", EventArgs.Empty);
            Check(form.TopDialog is AppDialog && l.Items.Count == n, "a double-click opens the details, with the list as it was before");
            form.ClosePages();
            Leave(l);
            Check(l.Cursor == Cursors.Default, "the hand goes with the mouse");
            form.ToggleExpand("chrome.exe");
            l.SelectedItems.Clear();
            foreach (ListViewItem it in l.Items) if (((AppRow)it.Tag).Name == "Site 9") it.Selected = true;
            Raise(l, "ItemActivate", EventArgs.Empty);
            Check(form.TopDialog is SitesDialog, "a double-click on a website opens Sites & docs");
            form.ClosePages();
            form.SetGrouping(true);
            Pick(l, "cat:Browsing");
            Raise(l, "ItemActivate", EventArgs.Empty);
            Check(form.TopDialog is CategoryDialog, "a double-click on a category opens its page");
            form.ClosePages();
            form.SetGrouping(false);

            // the header's buttons and the rail
            List<Button> days = Find<Button>(Find<PillRow>(form)[0]);
            days[0].PerformClick();
            Eq("day", form.Mode, "‹ goes to the day before");
            days[1].PerformClick();
            Eq("today", form.Mode, "› comes back to today");
            Press(form.Rail, "Settings");
            Check(form.TopDialog is SettingsDialog, "the rail opens Settings");
            Press(form.Rail, "Progress");
            Check(form.ProgressShowing, "and Progress");
            Press(form.Rail, "Home");
            Check(!form.PageShowing && !form.ProgressShowing, "Home closes what is up");
            FoldSwitch fold = Find<FoldSwitch>(form)[0];
            Raise(fold, "Click", EventArgs.Empty);
            Check(svc.ChartFolded, "the chart's arrow folds it away");
            Raise(fold, "Click", EventArgs.Empty);
            Check(!svc.ChartFolded, "and brings it back");
            form.ShowCategory("cat:Work");
            NoteChip chip = form.ListHint.Chip;
            Check(chip.Visible && form.ListHintText == "Only Work", "a chip says what the list is narrowed to: " + form.ListHintText);
            // however long that is, on one line in the smallest window: the list stays where it is
            Size size = form.Size;
            form.Size = form.MinimumSize; Application.DoEvents();
            int listTop = form.ListControl.Top;
            form.ListHint.Say("", "Only Three-dimensional modelling and drawing, and all that goes with it, at 6 AM", true, ""); Application.DoEvents();
            Check(form.ListControl.Top == listTop && chip.Left >= 0 && chip.Right <= form.ListHint.Width && chip.WideAs > chip.Width, "a long one is cut off, and the list stays put: " + chip.Bounds + " in " + form.ListHint.Width);
            form.Size = size; form.RefreshAll(false, false); Application.DoEvents();
            Raise(chip, "Click", EventArgs.Empty);
            Eq(null, form.FilterCategory, "a click on it shows everything again");
            Check(!form.ListHintText.Contains("Only"), "and it is gone: " + form.ListHintText);

            // Left and Right with the list focused: a row that opens takes Right, any other goes to the day beside it
            form.PickRange("today"); Application.DoEvents();
            form.ListControl.Select(); Pick(form.ListControl, "code.exe");
            Check(form.Shortcut(Keys.Left) && form.Day == window.Today.AddDays(-1), "Left on a closed row goes a day back");
            Check(!form.Shortcut(Keys.Left) || form.Day == window.Today.AddDays(-1), "and stops at the first day there is");
            form.PickRange("today"); Application.DoEvents();

            // shortcuts, and pausing
            Check(form.Shortcut(Keys.Control | Keys.F) && form.TopDialog is SearchDialog, "Ctrl+F opens the search");
            Check(form.Shortcut(Keys.Control | Keys.Oemcomma) && form.TopDialog is SettingsDialog, "Ctrl+, opens Settings");
            form.ClosePages();
            Toggle pause = Find<Toggle>(form).Find(t => t.AskOn != null);
            Check(pause != null, "the header has the pause switch");
            pause.Checked = true; Application.DoEvents();
            Check(window.Tracker.Paused && form.StatusText.StartsWith("Paused"), "switched on it pauses the tracking: " + form.StatusText);
            Raise(pause, "Click", EventArgs.Empty);
            Check(!window.Tracker.Paused && !form.StatusText.StartsWith("Paused"), "a click on it resumes: " + form.StatusText);
            Label words = Find<Label>(pause.Parent)[0];
            Raise(words, "Click", EventArgs.Empty);
            Check(!window.Tracker.Paused, "a click on its words asks for how long too, it doesn't pause for good");
        }
    }

    // ------------------------------------------------------------------ Settings
    /// <summary>Every switch and drop-down on Settings, changed as the user would: the setting follows, and Settings opened
    /// again shows it. A new row fails here until it is added to a table.</summary>
    static void TestSettingsPage()
    {
        using (var window = new SampleWindow())
        {
            MainForm form = window.Form; Service svc = window.Svc;
            bool autostart = false;
            svc.GetAutostart = () => autostart; svc.SetAutostart = v => autostart = v;   // never the real registry
            Func<Settings> now = () => svc.Store.GetSettings();
            Func<SettingsDialog> open = () => { form.ClosePages(); form.OpenSettings(); Application.DoEvents(); return (SettingsDialog)form.TopDialog; };
            Func<SettingsDialog, string, Control> row = (d, title) => { SettingRow r = d.Rows.Find(x => x.Title == title); d.ShowTab(Array.IndexOf(SettingsDialog.Groups, r.Group)); return r.Control; };

            var switches = new Dictionary<string, Func<bool>>
            {
                { "Track window titles", () => now().TrackTitles }, { "Media keeps me active", () => now().MediaActive },
                { "Track websites", () => now().TrackSites }, { "Track documents", () => now().TrackDocs },
                { "Fit the chart to your hours", () => now().FitHours },
                { "Keyboard & mouse stats", () => now().InputStats }, { "Celebrations", () => now().Celebrate },
                { "Weekly recap", () => now().NotifyRecap }, { "App milestones", () => now().NotifyMilestones }, { "Levels and badges", () => now().NotifyGame },
                { "Summary for other apps", () => now().ShareSummary }, { "Check for updates", () => now().UpdateCheck },
                { "Shortcut key", () => now().GlanceHotkey }, { "Spicy content", () => now().SpicyOn }, { "Start with Windows", () => autostart },
            };
            // which item to pick, and the setting it gives
            var choices = new Dictionary<string, KeyValuePair<int, Func<bool>>>
            {
                { "New day starts at", new KeyValuePair<int, Func<bool>>(2, () => now().DayStartHour == 2) },
                { "Window size", new KeyValuePair<int, Func<bool>>(0, () => now().UiScale == 90) },
                { "End-of-day summary", new KeyValuePair<int, Func<bool>>(3, () => now().SummaryHour == 20) },
                { "Break reminder", new KeyValuePair<int, Func<bool>>(1, () => now().BreakReminder == 45) },
                { "Keep window titles", new KeyValuePair<int, Func<bool>>(4, () => now().TitleMonths == 12) },
            };
            SettingsDialog sd = open();
            foreach (SettingRow r in sd.Rows)
            {
                if (r.Control is Toggle) Check(switches.ContainsKey(r.Title), "the switch \"" + r.Title + "\" is tried here");
                if (r.Control is ComboBox) Check(choices.ContainsKey(r.Title), "the drop-down \"" + r.Title + "\" is tried here");
            }
            foreach (var s in switches)
            {
                bool was = s.Value();
                var t = (Toggle)row(sd, s.Key);
                Eq(was, t.Checked, s.Key + ": the switch shows the setting");
                Raise(t, "Click", EventArgs.Empty);
                Check(s.Value() == !was && t.Checked == !was, s.Key + ": a click changes the setting");
            }
            // a click anywhere on a switch's block turns it, once, and not while the switch is off limits
            var docs = (Toggle)row(sd, "Track documents");
            BlockRow line = Find<BlockRow>(sd).Find(b => b.Widget == docs);
            bool on = docs.Checked;
            Raise(line.Controls[0], "Click", EventArgs.Empty);
            Check(docs.Checked == !on && now().TrackDocs == !on, "a click on a setting's title turns its switch");
            docs.Enabled = false; Raise(line, "Click", EventArgs.Empty); docs.Enabled = true;
            Check(docs.Checked == !on, "not while it can't be changed");
            Raise(line, "Click", EventArgs.Empty);
            Check(docs.Checked == on && now().TrackDocs == on, "and one beside the title turns it back");
            string asked = Boxes(DialogResult.No, () => ((ComboBox)row(sd, "Keep window titles")).SelectedIndex = 4);
            Check(asked.StartsWith("Forget the window titles older than") && now().TitleMonths == 0 && ((ComboBox)row(sd, "Keep window titles")).SelectedIndex == 0, "forgetting titles asks first, and No keeps them: " + asked);
            foreach (var c in choices)
            {
                Boxes(DialogResult.Yes, () => ((ComboBox)row(sd, c.Key)).SelectedIndex = c.Value.Key);
                Check(c.Value.Value(), c.Key + ": the choice is the setting");
            }
            var wheel = (ComboBox)row(sd, "Window size");
            int picked = wheel.SelectedIndex;
            SendTo(wheel.Handle, 0x020A, new IntPtr(-120 << 16), IntPtr.Zero); Application.DoEvents();
            Eq(picked, wheel.SelectedIndex, "the mouse wheel over a closed drop-down changes nothing");
            sd = open();
            foreach (var s in switches) Eq(s.Value(), ((Toggle)row(sd, s.Key)).Checked, s.Key + ": still so when Settings opens again");
            foreach (var c in choices) Eq(c.Value.Key, ((ComboBox)row(sd, c.Key)).SelectedIndex, c.Key + ": still picked when Settings opens again");

            // a switch that can't be saved goes back to what is stored
            svc.SetAutostart = v => { throw new UserException("not allowed"); };
            var auto = (Toggle)row(sd, "Start with Windows");
            Eq("not allowed", Boxes(DialogResult.OK, () => Raise(auto, "Click", EventArgs.Empty)), "a setting that can't be saved says why");
            Eq(autostart, auto.Checked, "and its switch goes back");

            // the shortcut key is another program's: Program turns the setting off again, and the switch says why
            var key = (Toggle)row(sd, "Shortcut key");
            if (key.Checked) Raise(key, "Click", EventArgs.Empty);
            Action taken = () => { if (svc.GlanceHotkey) svc.SetGlanceHotkey(false); };
            svc.SettingsChanged += taken;
            Check(Boxes(DialogResult.OK, () => Raise(key, "Click", EventArgs.Empty)).Contains("already used by another program") && !key.Checked && !now().GlanceHotkey, "a shortcut key that is taken goes off again and says so");
            svc.SettingsChanged -= taken;

            // the night hours only matter while the chart isn't fitted to the day
            var fit = (Toggle)row(sd, "Fit the chart to your hours");
            Control nights = row(sd, "Night hours on the chart");
            if (!fit.Checked) Raise(fit, "Click", EventArgs.Empty);
            Check(!nights.Enabled, "with the chart fitted, no night hours to pick");
            Raise(fit, "Click", EventArgs.Empty);
            Check(nights.Enabled, "without, they are back");

            // night hours: two drop-downs that are never the same hour, or off
            List<ThemedCombo> night = Find<ThemedCombo>(row(sd, "Night hours on the chart"));
            night[0].SelectedIndex = 1 + 22; night[1].SelectedIndex = 6; Application.DoEvents();
            Check(now().NightStart == 22 && now().NightEnd == 6, "night hours from 10 PM to 6 AM");
            night[1].SelectedIndex = 22; Application.DoEvents();
            Check(now().NightStart == 22 && now().NightEnd == 6, "the same hour twice: the end moves on");
            night[0].SelectedIndex = 0; Application.DoEvents();
            Check(now().NightStart < 0 && !night[1].Enabled, "Off turns them off, with no end to pick");

            // the minutes box: Enter or leaving it saves, nonsense is refused
            var idle = (TextBox)row(sd, "Pause when away (minutes)");
            idle.Text = "12"; Key(idle, Keys.Enter);
            Eq(12, now().IdleMinutes, "Enter saves the minutes");
            idle.Text = "7"; Raise(idle, "Leave", EventArgs.Empty);
            Eq(7, now().IdleMinutes, "so does leaving the box");
            foreach (string bad in new[] { "abc", "241", "-1", "" })
            {
                idle.Text = bad;
                Check(Boxes(DialogResult.OK, () => Key(idle, Keys.Enter)).StartsWith("Enter a whole number") && idle.Text == "7" && now().IdleMinutes == 7, "\"" + bad + "\" minutes is refused");
            }

            // an app that isn't tracked, back again
            svc.SetIgnored("code.exe", true);
            sd = open(); sd.ShowTab(0);
            Press(sd, "Track again");
            Check(!App(svc, "code.exe").Ignored && form.TopDialog is SettingsDialog && form.TopDialog != sd, "Track again does, and Settings is up without the row");

            // the Data tab: Backups opens over Settings; deleting everything asks first
            sd = open(); row(sd, "Backups");
            Press(sd, "Backups");
            Check(form.TopDialog is BackupsDialog && form.Shortcut(Keys.Escape) && form.TopDialog == sd, "Backups opens over Settings, and Back returns to it");
            string box = Boxes(DialogResult.No, () => Press(sd, "Delete all data…"));
            Check(box.StartsWith("Delete ALL recorded usage?") && boxDefault == MessageBoxDefaultButton.Button2 && TimeOf(svc, "code.exe") > 0, "Delete all data asks first, and No keeps it: " + box);
            box = Boxes(DialogResult.Yes, () => Press(sd, "Delete all data…"));
            Check(box.EndsWith("All recorded usage is deleted.") && form.ListControl.EmptyText.StartsWith("Nothing yet. Use your PC"), "Yes says when it is done: " + box);
            Check(svc.Store.Rows(null, null).Count == 0 && svc.ListSafetyCopies().Contains(UsageStore.BeforeDelete), "Yes deletes it, with a copy saved first");
            Eq(7, now().IdleMinutes, "the settings stay");
        }
    }

    // ------------------------------------------------------------------ the pages' buttons
    static void TestPageActions()
    {
        using (var window = new SampleWindow())
        {
            MainForm form = window.Form; Service svc = window.Svc;
            NoThrow(() => PressLimits(form, svc), "the Limits page's buttons");
            NoThrow(() => PressRules(form, svc), "the Title rules page's buttons");
            NoThrow(() => PressFocus(form, svc), "the Focus page's buttons");
            NoThrow(() => PressSearch(form, svc, window.Today), "the search");
            NoThrow(() => PressReports(form, window.Today), "the Reports page's arrows");
            NoThrow(() => PressCategoryPage(form, svc), "a category page's buttons");
            NoThrow(() => PressAppPage(form, svc, window.D, window.Y), "an app page's buttons");
            form.ClosePages();
        }
        using (var window = new SampleWindow()) NoThrow(() => PressBackups(window.Form, window.Svc), "the Backups page's buttons");
    }

    /// <summary>How far down the page a control is.</summary>
    static int Y(Control c, Control page) { return page.PointToClient(c.PointToScreen(Point.Empty)).Y; }

    static void PressLimits(MainForm form, Service svc)
    {
        svc.SetLimit("chrome.exe", "");   // the sample's own
        form.OpenLimits(); Application.DoEvents();
        Form p = form.TopDialog;
        SimpleList list = Find<SimpleList>(p)[0]; ComboBox target = Find<ThemedCombo>(p)[0]; TextBox time = Find<TextBox>(p)[0]; Segmented days = Find<Segmented>(p)[0];
        Action<string> pick = text => { for (int i = 0; i < target.Items.Count; i++) if (target.Items[i].ToString() == text) target.SelectedIndex = i; Eq(text, target.Text, "the target is offered"); };
        Button remove = Find<Button>(p).Find(b => b.Text == "Remove selected");
        Check(!remove.Enabled && !remove.Visible && list.Height == list.Parent.Height, "with no limits the list has all the room, and there is nothing to remove: " + list.Items.Count + " rows, " + list.Bounds + " in " + list.Parent.Size + ", " + remove.Visible);
        pick("Category: Games");
        Check(Boxes(DialogResult.OK, () => Press(p, "Set limit")).StartsWith("Type a time"), "a limit needs a time");
        time.Text = "2 bananas";
        Check(Boxes(DialogResult.OK, () => Press(p, "Set limit")).Length > 0 && Limit(svc, "cat:Games") == 0, "and one that makes sense");
        time.Text = "2h"; Key(time, Keys.Enter);
        Check(list.Height == list.HeightFor(1) && remove.Visible && !remove.Enabled && Y(remove, p) > Y(list, p) + list.Height && Y(remove, p) < Y(list, p) + list.Height + Theme.Px(30), "a row: the list is as tall as that, the button right under it: " + list.Items.Count + " rows, " + list.Bounds + ", needs " + list.HeightFor(1) + ", button at " + (Y(remove, p) - Y(list, p)) + ", " + remove.Visible + remove.Enabled);
        Check(Y(time, p) < Y(list, p), "and the form above it");
        Bitmap dot = list.IconFor("cat:Games", "Games");
        Check(dot.GetPixel(dot.Width / 2, dot.Height / 2).ToArgb() == form.CategoryColor("Games").ToArgb() && dot.GetPixel(0, 0).A == 0, "a category has a dot in its colour");
        Near(7200, Limit(svc, "cat:Games"), "Enter sets it");
        days.Pick(2); time.Text = "3h"; Press(p, "Set limit");
        Check(svc.GetLimitStatuses(svc.Today).Exists(s => s.Key == "cat:Games" && s.Scope == LimitScope.Weekends && s.LimitSeconds == 10800) && Limit(svc, "cat:Games") == 7200,
              "one for weekends stands beside it");
        ListViewItem row = null;
        foreach (ListViewItem it in list.Items) if (it.Text.EndsWith(" · weekends")) row = it;
        Check(row != null && row.Text.Contains("Games"), "listed under its days");
        pick("Category: Work"); days.Selected = 0;
        row.Selected = true; Application.DoEvents();
        Check(target.Text == "Category: Games" && days.Selected == 2 && time.Text == "3h 00m", "a row picked fills the boxes: " + target.Text + ", " + time.Text);
        Press(p, "Remove selected");
        Check(!svc.GetLimitStatuses(svc.Today).Exists(s => s.Scope == LimitScope.Weekends) && Limit(svc, "cat:Games") == 7200, "Remove takes only that one away");
        for (int i = 0; i < 40; i++) svc.SetLimit("app" + i + ".exe", "1h");
        form.ClosePages(); form.OpenLimits(); Application.DoEvents();
        p = form.TopDialog; list = Find<SimpleList>(p)[0]; remove = Find<Button>(p).Find(b => b.Text == "Remove selected");
        Check(list.Items.Count > 40 && list.Height < list.HeightFor(40) && Y(remove, p) + remove.Height <= p.Height, "more than fit: the list scrolls, and the button stays on the page: " + list.Items.Count + " rows, " + list.Bounds + ", button at " + Y(remove, p) + " of " + p.Height);
        for (int i = 0; i < 40; i++) svc.SetLimit("app" + i + ".exe", "");
        svc.SetLimit("chrome.exe", "10m");
    }

    static void PressRules(MainForm form, Service svc)
    {
        form.OpenRules(); Application.DoEvents();
        Form p = form.TopDialog;
        TextBox text = Find<TextBox>(p)[0]; SimpleList list = Find<SimpleList>(p)[0]; List<ThemedCombo> combos = Find<ThemedCombo>(p);
        Check(Boxes(DialogResult.OK, () => Press(p, "Add rule")).StartsWith("Type the text"), "a rule needs its text");
        text.Text = "YouTube"; Press(p, "Add rule");
        text.Text = "Jira"; combos[1].Text = "Work";
        for (int i = 0; i < combos[0].Items.Count; i++) if (combos[0].Items[i].ToString() == "Chrome") combos[0].SelectedIndex = i;
        Press(p, "Add rule");
        List<TitleRule> rules = svc.GetRules();
        Check(rules.Count == 2 && rules[0].Exe == "" && rules[0].Category == "Entertainment" && rules[1].Exe == "chrome.exe" && rules[1].Category == "Work", "Add rule adds it, for any app or one");
        Check(list.Items.Count == 2 && list.Items[0].SubItems[1].Text == "Any app" && text.Text == "", "both are listed, and the box is empty for the next");
        list.Items[0].Selected = true; Press(p, "Remove selected");
        Check(svc.GetRules().Count == 1 && svc.GetRules()[0].Contains == "Jira", "Remove takes the picked one away");
    }

    static void PressFocus(MainForm form, Service svc)
    {
        form.OpenFocus(); Application.DoEvents();
        Form p = form.TopDialog;
        ThemedCheckList cats = Find<ThemedCheckList>(p)[0];
        for (int i = 0; i < cats.Items.Count; i++) cats.SetItemChecked(i, (string)cats.Items[i] == "Games");
        Find<ThemedCombo>(p)[0].SelectedIndex = 2;
        Press(p, "Start focus");
        FocusSession f = svc.Focus;
        Check(f != null && f.Minutes == 45 && f.Distracting.Count == 1 && f.Distracting.Contains("Games"), "Start focus starts the length and the distractions picked");
        Check(!cats.Visible && Find<Label>(p).Exists(l => l.Text.StartsWith("45:0") || l.Text.StartsWith("44:")), "and the page counts down");
        string box = Boxes(DialogResult.OK, () => Press(p, "Stop early"));
        Check(box.StartsWith("Focus session stopped.") && svc.Focus == null && cats.Visible, "Stop early ends it, with a summary: " + box);
    }

    static void PressSearch(MainForm form, Service svc, DateTime today)
    {
        form.Open("search"); Application.DoEvents();
        Form p = form.TopDialog;
        TextBox q = Find<TextBox>(p)[0]; SimpleList list = Find<SimpleList>(p)[0];
        Check(((RoundTextBox)q).Hint == "Website or document", "the box says what is searched, without window titles while they are off");
        q.Text = "site 7"; Key(q, Keys.Enter);
        Check(list.Items.Count == 1 && list.Items[0].Text == "Site 7", "Enter searches");
        q.Text = "no such thing"; Press(p, "Search");
        Check(list.Items.Count == 0 && list.EmptyText.Contains("no such thing"), "nothing found says so");
        q.Text = "Site 7"; Press(p, "Search");
        list.Items[0].Selected = true;
        form.ShowDay(today.AddDays(-1)); Application.DoEvents(); form.Open("search"); Application.DoEvents();   // (another day in the main window, so the jump shows)
        p = form.TopDialog; list = Find<SimpleList>(p)[0];
        Check(Find<TextBox>(p)[0].Text == "Site 7" && list.Items.Count == 1, "opened again it still has the search and what it found");
        list.Items[0].Selected = true;
        Raise(list, "ItemActivate", EventArgs.Empty);
        Check(!form.PageShowing && form.Mode == "today", "a double-click on a result opens its day: " + form.Mode);
    }

    static void PressReports(MainForm form, DateTime today)
    {
        form.OpenReport("day", today); Application.DoEvents();
        var rp = (ReportDialog)form.TopDialog;
        List<RoundButton> arrows = Find<RoundButton>(rp).FindAll(b => b.Text == "");
        Eq(2, arrows.Count, "Reports has its two arrows");
        arrows[0].PerformClick(); Application.DoEvents();
        Check(rp.Data.Start == Fmt.Iso(today.AddDays(-1)), "‹ goes a day back");
        Check(!rp.CanGoBack, "to the first day there is, and no further");
        arrows[1].PerformClick(); Application.DoEvents();
        Eq(Fmt.Iso(today), rp.Data.Start, "› comes forward again");
        Find<Segmented>(rp)[0].Pick(3); Application.DoEvents();
        Eq("year", rp.Data.Kind, "the pill switches to the year");
        rp.AppsList.Items[0].Selected = true;
        Raise(rp.AppsList, "ItemActivate", EventArgs.Empty);
        string first = rp.AppsList.Items[0].Tag as string;
        form.Svc.Rename(first, "Renamed here");
        Check(form.TopDialog is AppDialog && form.Shortcut(Keys.Escape) && form.TopDialog == rp, "a double-click on an app opens it, and Back returns to the report");
        Eq("Renamed here", rp.AppsList.Items[0].Text, "which shows what changed there");
        form.Svc.Rename(first, "");
    }

    static void PressCategoryPage(MainForm form, Service svc)
    {
        form.PickRange("today");
        form.OpenCategory("cat:Browsing"); Application.DoEvents();
        var cd = (CategoryDialog)form.TopDialog;
        cd.LimitBox.Text = "1h"; Press(cd, "Save");
        Near(3600, Limit(svc, "cat:Browsing"), "a category's limit is saved");
        cd.LimitBox.Text = "soon";
        Check(Boxes(DialogResult.OK, () => Key(cd.LimitBox, Keys.Enter)).Length > 0 && Limit(svc, "cat:Browsing") == 3600, "nonsense is refused");
        cd.LimitBox.Text = ""; Key(cd.LimitBox, Keys.Enter);
        Near(0, Limit(svc, "cat:Browsing"), "an empty box takes it away");
        Press(cd, "Show its apps");
        Check(!form.PageShowing && form.FilterCategory == "cat:Browsing", "Show its apps narrows the main list to them");
        form.ClearFilters();
    }

    static void PressAppPage(MainForm form, Service svc, string today, string yesterday)
    {
        form.OpenApp("code.exe"); Application.DoEvents();
        var ad = (AppDialog)form.TopDialog;
        ThemedCombo cat = Find<ThemedCombo>(ad)[0];
        ad.NameBox.Text = "My editor"; Key(ad.NameBox, Keys.Enter);
        cat.Text = "Deep work"; Key(cat, Keys.Enter);
        Check(App(svc, "code.exe").DisplayName == "My editor" && App(svc, "code.exe").Category == "Deep work" && svc.AllCategories().Contains("Deep work"), "Enter saves the name and a category of your own");
        cat.SelectedIndex = 0; Press(ad, "Save");
        Eq(null, App(svc, "code.exe").Category, "Automatic takes the category back");
        ad.LimitBox.Text = "a lot";
        Check(Boxes(DialogResult.OK, () => Key(ad.LimitBox, Keys.Enter)).Length > 0 && ad.LimitBox.Text == "a lot", "a limit that makes no sense is refused, and stays to be corrected");
        ad.LimitBox.Text = "";

        // typed, not saved: another button keeps it, and closing asks
        ad.NameBox.Text = "Half typed";
        Press(ad, "Stop tracking"); Press(ad, "Track again");
        Eq("Half typed", ad.NameBox.Text, "another button on the page keeps what is typed");
        Check(Boxes(DialogResult.No, () => form.Shortcut(Keys.Escape)).StartsWith("Save what you changed") && App(svc, "code.exe").DisplayName == "My editor" && ad.IsDisposed, "closing asks, and No drops it");
        form.OpenApp("code.exe"); Application.DoEvents(); ad = (AppDialog)form.TopDialog;
        ad.LimitBox.Text = "a lot";
        Boxes(DialogResult.Yes, () => form.Shortcut(Keys.Escape));
        Check(form.TopDialog == ad && !ad.IsDisposed, "Yes with something that can't be saved stays on the page");
        ad.LimitBox.Text = "2h";
        Boxes(DialogResult.Yes, () => form.Shortcut(Keys.Escape));
        Check(Limit(svc, "code.exe") == 7200 && !form.PageShowing, "Yes saves it");
        svc.SetLimit("code.exe", "");
        form.OpenApp("code.exe"); Application.DoEvents(); ad = (AppDialog)form.TopDialog;
        cat = Find<ThemedCombo>(ad)[0];
        cat.DroppedDown = true;
        Check(!form.Shortcut(Keys.Escape) && form.TopDialog == ad, "Esc on an open drop-down is the drop-down's, the page stays");
        cat.DroppedDown = false; Application.DoEvents();

        ad.ShowTab(1); Application.DoEvents();
        List<TextBox> edit = Find<TextBox>(ad).FindAll(t => t != ad.NameBox && t != ad.LimitBox && t.Visible);
        TextBox day = edit.Find(t => t.Text == today), time = edit.Find(t => t != day);
        Check(Boxes(DialogResult.OK, () => Press(ad, "Set")).StartsWith("Enter a time"), "Set needs a time");
        day.Text = yesterday; time.Text = "1h 30m"; Press(ad, "Set");
        Near(5400, svc.Store.Rows(yesterday, yesterday).FindAll(r => r.Exe == "code.exe").ConvertAll(r => r.Seconds)[0], "Set gives a day its time");
        Check(ad.DaysList.Items.Count == 2 && ad.DaysList.SelectedItems.Count == 1 && (string)ad.DaysList.SelectedItems[0].Tag == yesterday, "and picks it in the list");
        foreach (ListViewItem it in ad.DaysList.Items) it.Selected = (string)it.Tag == today;
        Application.DoEvents();
        Check(day.Text == today && time.Text == "1h 00m", "a day picked fills the boxes: " + day.Text + " " + time.Text);
        day.Text = "tomorrow";
        Check(Boxes(DialogResult.Yes, () => Press(ad, "Delete day")).StartsWith("Bad day"), "Delete day needs a day");
        day.Text = yesterday;
        Check(Boxes(DialogResult.No, () => Press(ad, "Delete day")).StartsWith("Delete My editor time on") && boxDefault == MessageBoxDefaultButton.Button2 && ad.DaysList.Items.Count == 2, "it asks first, and No keeps the day");
        Boxes(DialogResult.Yes, () => Press(ad, "Delete day"));
        Check(ad.DaysList.Items.Count == 1 && TimeOf(svc, "code.exe") == 3600, "Yes deletes that day only");

        Press(ad, "Stop tracking");
        Check(App(svc, "code.exe").Ignored, "Stop tracking");
        Press(ad, "Track again");
        Check(!App(svc, "code.exe").Ignored, "and Track again");
        string box = Boxes(DialogResult.No, () => Press(ad, "Delete all its data…"));
        Check(boxDefault == MessageBoxDefaultButton.Button2 && !ad.IsDisposed && TimeOf(svc, "code.exe") == 3600, "deleting all its data asks first: " + box);
        Boxes(DialogResult.Yes, () => Press(ad, "Delete all its data…"));
        Check(TimeOf(svc, "code.exe") == 0 && ad.IsDisposed && !form.PageShowing, "Yes deletes it and closes the page");
    }

    static void PressBackups(MainForm form, Service svc)
    {
        form.Open("backups"); Application.DoEvents();
        var bd = (BackupsDialog)form.TopDialog;
        SimpleList list = Find<SimpleList>(bd)[0];
        Check(list.Items.Count == 0 && !Find<Button>(bd).Find(b => b.Text == "Restore…").Enabled, "no backups yet, nothing to restore");
        Check(Boxes(DialogResult.OK, () => Press(bd, "Back up now")).Length > 0, "Back up now says it is done");
        Eq(1, list.Items.Count, "and makes one");
        svc.SetUsage("code.exe", Fmt.Iso(svc.Today), "5h");
        list.Items[0].Selected = true; Application.DoEvents();
        string box = Boxes(DialogResult.No, () => Press(bd, "Restore…"));
        Check(box.StartsWith("Replace ALL current data") && boxDefault == MessageBoxDefaultButton.Button2 && TimeOf(svc, "code.exe") == 18000, "Restore asks first, and No keeps the data: " + box);
        int told = 0;
        svc.SettingsChanged += () => told++;
        box = Boxes(DialogResult.Yes, () => Press(bd, "Restore…"));
        Check(box.EndsWith("Restored.") && TimeOf(svc, "code.exe") == 3600, "Yes brings the backup's data back: " + box);
        Check(told > 0, "and tells the app its settings may be others now");
        Check(svc.ListSafetyCopies().Contains(UsageStore.BeforeRestore), "with a copy of what was there");

        // the extra copy, set and turned off (picking its folder is Windows' own dialog)
        string copy = NewDir();
        svc.SetBackupCopy(copy);
        form.ClosePages(); form.Open("backups"); Application.DoEvents();
        bd = (BackupsDialog)form.TopDialog;
        Check(bd.CopyStateText.StartsWith("On | " + copy) && !bd.CopyStateText.Contains("failed"), "the extra copy is on, and says where: " + bd.CopyStateText);
        Check(!Find<Button>(bd).Find(b => b.Text == "Choose a folder…").Visible, "with no folder left to choose");
        Press(bd, "Turn off");
        Check(svc.BackupCopy == "" && bd.CopyStateText.StartsWith("Off | "), "Turn off turns it off");
        Check(Find<Button>(bd).Find(b => b.Text == "Choose a folder…").Visible && !Find<Button>(bd).Find(b => b.Text == "Turn off").Visible, "and one can be chosen again");
        form.ClosePages();
    }

    // ------------------------------------------------------------------ the mouse and keyboard on the hand-drawn controls
    /// <summary>Texts and lists at their longest, in the smallest window.</summary>
    static void TestPagesFit()
    {
        using (var window = new SampleWindow())
        {
            MainForm form = window.Form; Service svc = window.Svc;
            form.Size = form.MinimumSize;
            string own = "A category with thirty letters";
            svc.Store.SetCategory("code.exe", own);
            for (int i = 0; i < 40; i++)
            {
                DateTime day = new DateTime(window.Today.Year - 1, 12, 20).AddDays(-i); string d = Fmt.Iso(day);
                double from = (i % 2 == 0 ? 11.5 : 10 + 1 / 3.0) * 3600, to = (i % 2 == 0 ? 12.75 : 22) * 3600;   // over noon: AM and PM both
                svc.Store.AddUsage(d, 11, "eldenring.exe", "", 3600); svc.Store.AddSegment(d, "eldenring.exe", from, to);
            }
            form.Open("games"); var games = (GamesDialog)form.TopDialog; Application.DoEvents();
            SimpleList l = games.SessionsList;
            Check(l.Items.Count > 40, "a long list of sessions: " + l.Items.Count);
            Check(l.GetItemRect(1).Top - l.GetItemRect(0).Top == l.GetItemRect(0).Height && l.GetItemRect(0).Top == l.HeaderHeight, "its rows went in with drawing off, and are in their place");
            using (var out_ = new SimpleList("a", "b") { Visible = false, Parent = games })
            {
                out_.Items.Add("x"); var h = out_.Handle;
                Check(!IsWindowVisible(h), "a list that is not shown yet doesn't appear with its rows");
            }
            var cut = new List<string>();
            foreach (ListViewItem it in l.Items)
                for (int c = 0; c < 2; c++)
                {
                    string text = it.SubItems[c].Text;
                    int room = l.Columns[c].Width - (c == 0 ? Theme.Px(12) + Theme.Px(8) : 2 * Theme.Px(8));
                    int needs = UI.Measure(text, Theme.Base, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
                    if (needs > room && cut.Count < 3) cut.Add(text + " needs " + needs + " of " + room);
                }
            Eq("", string.Join(", ", cut.ToArray()), "games: a session's day and time are whole, over noon and in another year");
            form.ClosePages();

            form.Open("calendar"); Form cal = form.TopDialog; Application.DoEvents();
            var pick = Find<ComboBox>(cal)[0];
            for (int i = 0; i < pick.Items.Count; i++) if (pick.Items[i].ToString().Contains(own)) pick.SelectedIndex = i;
            KeyNumbers facts = Find<KeyNumbers>(cal)[0];
            Check(facts.Words.Contains(own), "calendar: a category of your own: " + facts.Words);
            foreach (Control c in facts.Controls) Check(c.Right <= facts.ClientSize.Width, "calendar: '" + c.Text + "' is on the page, long name or not");
            form.ClosePages();
        }

        // the window goes (Quit, a light/dark switch) with "Save what you changed here?" on it: what was typed is saved, once
        foreach (bool category in new[] { false, true })
            using (var window = new SampleWindow())
            {
                MainForm form = window.Form; Service svc = window.Svc;
                svc.Rename("code.exe", "My editor"); svc.SetCategory("code.exe", "Work"); svc.SetLimit("code.exe", "2h"); svc.SetLimit("cat:Work", "1h");
                if (category) form.OpenCategory("cat:Work"); else form.OpenApp("code.exe");
                Form page = form.TopDialog;
                TextBox limit = Find<TextBox>(page).Find(x => x.Text == (category ? "1h" : "2h") || x.Text == (category ? "1h 00m" : "2h 00m"));
                Check(limit != null, "the page has its limit in a box");
                if (limit == null) continue;
                limit.Text = "3h";
                WithCard(form, o => { page.Close(); return DialogResult.None; }, c => { form.CloseDialogs(); form.AllowClose = true; form.Close(); form.Dispose(); });
                double app, cat; svc.Store.GetLimits().TryGetValue("code.exe", out app); svc.Store.GetLimits().TryGetValue("cat:Work", out cat);
                Eq("My editor, Work, " + (category ? "7200, 10800" : "10800, 3600"), App(svc, "code.exe").DisplayName + ", " + App(svc, "code.exe").Category + ", " + app + ", " + cat, "quitting under the question keeps the name, the category and the limits");
            }

        // a page that scrolls when it has to, and only then: made lower step by step it never shows a scrollbar for nothing
        using (var f = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ClientSize = new Size(500, 500) })
        {
            var g = new TableLayoutPanel { ColumnCount = 1 };
            g.RowStyles.Add(new RowStyle(SizeType.Absolute, 200)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.Controls.Add(new Label { Dock = DockStyle.Fill }, 0, 0); g.Controls.Add(new Label { AutoSize = true, Text = "last" }, 0, 1);
            Panel page = DialogScroll.Of(g);
            f.Controls.Add(page); f.Show(); Application.DoEvents();
            int bars = 0;
            for (int h = 500; h > 260; h -= 13) { f.ClientSize = new Size(500, h); if (page.VerticalScroll.Visible || g.Width != page.ClientSize.Width) bars++; }
            Eq(0, bars, "no scrollbar while the rows fit");
            f.ClientSize = new Size(500, 120);
            Check(page.VerticalScroll.Visible, "one when they don't");
            f.ClientSize = new Size(500, 400);
            Check(!page.VerticalScroll.Visible, "and none again after that");
        }

        // the note beside Apps / Categories stands level with its chip, cut or not
        using (var note = new ListNote { Size = new Size(Theme.Px(600), Theme.Px(49)), BackColor = Theme.Bg })
        {
            note.CreateControl();
            Func<int> top = () =>
            {
                note.PerformLayout();
                using (Bitmap b = Render(note, note.Width, note.Height))
                    for (int y = 0; y < b.Height; y++) for (int x = 0; x < note.Chip.Left - Theme.Px(8); x++) if (b.GetPixel(x, y).ToArgb() != Theme.Bg.ToArgb()) return y;
                return -1;
            };
            note.Say("Moved Code to Social", "Undo", false, null); int whole = top();
            note.Say("Moved Code and one, two, three, four, five, six, seven, eight, nine, ten, eleven, twelve other apps to Entertainment", "Undo", false, null);
            Check(whole > 0 && Math.Abs(top() - whole) <= 1, "a sentence that is cut is as high as one that fits: " + top() + " and " + whole);
        }
    }

    static void TestMouse()
    {
        using (var window = new SampleWindow())
        {
            MainForm form = window.Form; Service svc = window.Svc;
            form.RefreshAll(true, false); form.Refresh(); Application.DoEvents();
            Func<Control, Bitmap> draw = c => { var b = new Bitmap(c.Width, c.Height); c.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); return b; };

            // the hourly chart: hover names the bar, a click narrows the list to it
            ChartControl chart = form.Chart;
            using (draw(chart)) { }   // where its bars are comes from its last paint
            float y = chart.Height / 2f, at10 = 0;
            for (int x = 0; x < chart.Width && at10 == 0; x++) { Mouse(chart, "Move", x, y); if (HoverTip.TextOn(chart).Contains("\nCode ")) at10 = x + 2; }
            Mouse(chart, "Move", at10, y);
            Check(at10 > 0 && HoverTip.TextOn(chart).StartsWith("10:00") && chart.Cursor == Cursors.Hand, "hovering a bar says what it holds: " + HoverTip.TextOn(chart));
            Color inBar = HoverTip.CardOn(chart).Rows[0].Dot;
            Check(inBar == Theme.SlotColor(form.CategorySlot("Work")), "with a dot in the bar's colour: " + inBar);
            ClickAt(chart, at10, y);
            Eq("10", form.FilterBucket, "a click on it narrows the list to its hour");
            ClickAt(chart, at10, y);
            Eq(null, form.FilterBucket, "and another shows everything");
            // the window counts on every 2 s: a mouse that rests keeps its bar
            string says = HoverTip.TextOn(chart);
            form.RefreshAll(false, false); Application.DoEvents();
            Check(says.Length > 0 && HoverTip.TextOn(chart) == says && chart.Cursor == Cursors.Hand, "a refresh keeps the bar under the mouse, and its card: " + HoverTip.TextOn(chart));
            Mouse(chart, "Click", at10, y, MouseButtons.Left);
            Eq("10", form.FilterBucket, "and a click without another move still picks it");
            Mouse(chart, "Click", at10, y, MouseButtons.Left);
            form.PickRange("30"); Application.DoEvents();
            Check(HoverTip.CardOn(chart) == null && chart.Cursor == Cursors.Default, "another period has other bars: nothing is lit");
            form.PickRange("today"); Application.DoEvents();
            using (draw(chart)) { }
            Mouse(chart, "Move", at10, y);
            Leave(chart);
            Check(HoverTip.CardOn(chart) == null && chart.Cursor == Cursors.Default, "leaving it takes the card away");
            Check(form.InfoText.StartsWith("Hover "), "and the hint of the first week stays put: " + form.InfoText);

            // the category bar and the facts in the hero
            HeroPanel hero = form.Hero;
            using (draw(hero)) { }
            Point part = Point.Empty, fact = Point.Empty;
            for (int hy = 0; hy < hero.Height && part.IsEmpty; hy += 2) { Mouse(hero, "Move", Theme.Px(40), hy); if (HoverTip.TextOn(hero).Contains("% of the time")) part = new Point(Theme.Px(40), hy); }
            Check(!part.IsEmpty && HoverTip.TextOn(hero).StartsWith(hero.Parts[0].Name + " · "), "hovering the category bar names the part: " + HoverTip.TextOn(hero));
            ClickAt(hero, part.X, part.Y);
            Eq("cat:" + hero.Parts[0].Name, form.FilterCategory, "a click narrows the list to it");
            using (draw(hero)) { }
            ClickAt(hero, part.X, part.Y);
            Eq(null, form.FilterCategory, "and another shows everything");
            form.RefreshAll(false, false); Application.DoEvents();
            Check(hero.PartHover == 0 && HoverTip.TextOn(hero).Contains("% of the time"), "a refresh keeps the part under the mouse too");
            Mouse(hero, "Click", part.X, part.Y, MouseButtons.Left);
            Eq("cat:" + hero.Parts[0].Name, form.FilterCategory, "and a click without another move picks it");
            Mouse(hero, "Click", part.X, part.Y, MouseButtons.Left);
            form.PickRange("30"); Application.DoEvents();
            Check(hero.PartHover == -1 && HoverTip.CardOn(hero) == null, "another period: its bar has moved on");
            form.PickRange("today"); Application.DoEvents();
            using (draw(hero)) { }
            // yesterday had one category: the mouse can move over today's bar before yesterday's is painted
            Check(hero.Parts.Count > 1, "today has several");
            form.ShowDay(window.Today.AddDays(-1));
            Eq(1, hero.Parts.Count, "yesterday had one");
            Mouse(hero, "Move", hero.Width - Theme.Px(24), part.Y);
            Check(hero.PartHover == -1 && HoverTip.CardOn(hero) == null, "a part that is gone is nobody's");
            form.PickRange("today"); Application.DoEvents();
            using (draw(hero)) { }
            // the legend under it does the same: the last thing in the card
            Mouse(hero, "Move", Theme.Px(40), hero.Height - Theme.Px(30));
            Check(hero.PartHover == 0 && hero.Cursor == Cursors.Hand && HoverTip.TextOn(hero).Contains("% of the time"), "the legend names the part too: " + HoverTip.TextOn(hero));
            Mouse(hero, "Click", Theme.Px(40), hero.Height - Theme.Px(30), MouseButtons.Left);
            Eq("cat:" + hero.Parts[0].Name, form.FilterCategory, "and a click on it picks it");
            form.ClearFilters(); Application.DoEvents();
            for (int hy = 0; hy < hero.Height && fact.IsEmpty; hy += 3) for (int hx = 0; hx < hero.Width && fact.IsEmpty; hx += 5) if (hero.FactAt(new Point(hx, hy)) >= 0) fact = new Point(hx, hy);
            Mouse(hero, "Move", fact.X, fact.Y);
            Check(!fact.IsEmpty && hero.Cursor == Cursors.Hand && HoverTip.TextOn(hero).StartsWith("Click "), "a fact with a page behind it has the hand cursor, and says what a click does");
            Mouse(hero, "Move", part.X, part.Y);
            Check(HoverTip.TextOn(hero).Contains("% of the time"), "from a fact straight onto the bar: the bar's card");
            Leave(hero);
            Check(hero.Cursor == Cursors.Default && HoverTip.CardOn(hero) == null, "and it goes with the mouse");

            // a drag on the timeline (released, it opens the menu TestRemoveTimeWindow presses: stopped short here)
            TimelineControl tl = form.TimelineStrip;
            float a = tl.XOf(10.25 * 3600), b2 = tl.XOf(10.75 * 3600);
            Mouse(tl, "Down", a, 5, MouseButtons.Left);
            Mouse(tl, "Move", b2, 5, MouseButtons.Left);
            Check(tl.IsDragging && tl.HasSelection && HoverTip.TextOn(tl).Contains(" – ") && HoverTip.TextOn(tl).EndsWith(" · 30m"), "dragging says which stretch it is: " + HoverTip.TextOn(tl));
            Mouse(tl, "Up", a, 5, MouseButtons.Left);
            Check(!tl.IsDragging && !tl.HasSelection, "let go where it began: nothing is chosen");
            Leave(tl);
            Check(tl.HoverSegment == null && tl.HoverGap == null, "and nothing stays lit");

            // the strip in the header opens Progress; its quests answer the mouse
            Mouse(form.GameStrip, "Move", form.GameStrip.LevelZone.Left + 2, 5);
            Mouse(form.GameStrip, "Click", 5, 5, MouseButtons.Left);
            Check(form.ProgressShowing, "a click on the strip opens Progress");
            QuestList quests = form.ProgressView.QuestControl;
            int open = quests.Quests.FindIndex(q => q.Swappable && !q.Done);
            if (open >= 0)
            {
                Rectangle r = quests.BoxRect(open);
                Mouse(quests, "Move", r.Left + 5, r.Top + 5);
                Check(quests.Cursor == Cursors.Hand, "a quest that can be swapped has the hand cursor");
                Leave(quests);
            }
            Mouse(form.GameStrip, "Click", 5, 5, MouseButtons.Left);
            Check(!form.ProgressShowing, "and another closes it");

            // the pills: a click, and the arrow keys
            Segmented range = Find<Segmented>(form).Find(s => s.Count == Period.All.Length);
            Mouse(range, "Move", range.Width - 5, range.Height / 2);
            Mouse(range, "Down", range.Width - 5, range.Height / 2, MouseButtons.Left);
            Mouse(range, "Up", range.Width - 5, range.Height / 2, MouseButtons.Left);
            Eq("all", form.Mode, "a click on the last period picks it");
            Key(range, Keys.Left);
            Eq("30", form.Mode, "Left picks the one before");
            Key(range, Keys.Right); Key(range, Keys.Right);
            Eq("all", form.Mode, "Right stops at the end");
            Leave(range);
            form.PickRange("today");

            // the keyboard and the click map
            string d = window.D;
            svc.Store.AddStat(d, StatKeys.Keys, 5); svc.Store.AddStat(d, StatKeys.Of(StatKeys.KeyCode, "65"), 5);
            svc.Store.AddStat(d, StatKeys.LeftClicks, 3); svc.Store.AddStat(d, StatKeys.Of(StatKeys.Heat, "0"), 3);
            svc.Store.AddStat(d, StatKeys.Of(StatKeys.AppKeys, "code.exe"), 5); svc.Store.AddStat(d, StatKeys.Of(StatKeys.AppClicks, "chrome.exe"), 9);
            form.Open("input"); Application.DoEvents();
            Form p = form.TopDialog;
            KeyboardHeatmap kb = Find<KeyboardHeatmap>(p)[0];

            bool found = false;
            for (int ky = 2; ky < kb.Height && !found; ky += 6) for (int kx = 2; kx < kb.Width && !found; kx += 6) { Mouse(kb, "Move", kx, ky); found = HoverTip.TextOn(kb) == "A \u00b7 5 presses"; }
            Check(found, "hovering a key says how often it was pressed");
            Leave(kb);
            Eq("", HoverTip.TextOn(kb), "and nothing once the mouse is gone");
            using (Bitmap b = draw(kb)) Check(HasColour(b, Ui3Heat(1)), "the key pressed most is in the strongest colour");
            using (Bitmap b = draw(Find<ClickHeatmap>(p)[0])) Check(HasColour(b, Ui3Heat(1)), "so is the corner clicked most");
            SimpleList apps = Find<SimpleList>(p)[0];
            Check(apps.Items.Count == 2 && apps.Items[0].Text == "Code" && apps.Items[0].SubItems[1].Text == "5" && apps.Items[1].SubItems[2].Text == "9", "and the apps list their keys and clicks, by keys first");
            Check(!kb.CanSelect && !Find<ClickHeatmap>(p)[0].CanSelect, "Tab passes by the pictures, which do nothing with keys");
            form.ClosePages();

            // Rhythm: another number of weeks, and an hour's own numbers under the grid
            form.Open("rhythm"); Application.DoEvents();
            var rhythm = (RhythmDialog)form.TopDialog;
            Find<Segmented>(rhythm).Find(s => s.Count == Rhythm.WeekChoices.Length).Pick(0);
            Eq(Rhythm.WeekChoices[0], rhythm.Data.Weeks, "the switch picks the weeks");
            Rectangle corner = rhythm.View.CellRect(6, 23);
            Mouse(rhythm.View, "Move", corner.Right - 2, corner.Bottom - 2);
            string last = rhythm.View.TextOf(6, 23);
            Check(last.StartsWith("Sunday") && HoverTip.TextOn(rhythm.View) == last, "hovering an hour says how much it usually is: " + last);
            Check(corner.Height <= Theme.Px(64) && corner.Bottom < rhythm.View.Height, "the hours don't stretch with the page, their scale stands under them: " + corner + " in " + rhythm.View.Size);
            Mouse(rhythm.View, "Move", corner.Right - 2, corner.Bottom + Theme.Px(4));
            Eq("", HoverTip.TextOn(rhythm.View), "and under the grid there is no hour");
            Mouse(rhythm.View, "Move", corner.Right - 2, corner.Bottom - 2);
            Leave(rhythm.View);
            Eq("", HoverTip.TextOn(rhythm.View), "and the card goes with the mouse");
            form.ClosePages();
        }

        // the switch and the quick glance by keyboard
        using (var t = new Toggle())
        {
            int changes = 0;
            t.CheckedChanged += delegate { changes++; };
            Key(t, Keys.Space); Key(t, Keys.Enter);
            Check(t.Checked && changes == 1, "Space flips a switch, other keys don't");
            t.SetSilently(false);
            Check(!t.Checked && changes == 1, "set in code it tells nobody");
            bool asked = false;
            t.AskOn = () => asked = true;
            Raise(t, "Click", EventArgs.Empty);
            Check(asked && !t.Checked, "one with choices asks first");
        }
        using (var window = new SampleWindow())
        {
            bool opened = false;
            var g = new GlanceForm(window.Svc, window.Tracker, window.Form, () => opened = true) { Location = new Point(-30000, -30000) };
            g.Show(); Application.DoEvents();
            Press(g, "Pause");
            Check(!window.Tracker.Paused && g.PauseChoices.Items.Count > 2 && !g.IsDisposed, "the quick glance asks for how long");
            g.PauseChoices.Items[0].PerformClick(); Application.DoEvents();
            Check(window.Tracker.Paused && window.Tracker.PausedUntil != null && g.Panel.Status.StartsWith("Paused"), "and pauses: " + g.Panel.Status);
            g.PauseChoices.Close(); Application.DoEvents();
            Press(g, "Resume");
            Check(!window.Tracker.Paused, "and resumes");
            Press(g, "Open Time Tracker");
            Check(opened && g.IsDisposed, "its other button opens the window and closes it");
            g = new GlanceForm(window.Svc, window.Tracker, window.Form, null) { Location = new Point(-30000, -30000) };
            g.Show(); Application.DoEvents();
            Key(g, Keys.Escape);
            Check(g.IsDisposed, "Esc closes the quick glance");
        }
    }

    /// <summary>A heat map's colour for a count, 0 to 1 of the biggest (Ui3.Heat, which the tests can't see).</summary>
    static Color Ui3Heat(double t) { return Theme.Blend(Theme.Accent, Theme.Bg, 0.10 + 0.90 * t); }
}
