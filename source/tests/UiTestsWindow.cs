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
            svc.PhoneMaySend = true; svc.PhoneProtect = svc.PhoneUnprotect = b => b;
            using (var pd = new PhoneDialog(form)) Check(pd.State.Title == "Not available" && pd.State.Says == UsageStore.ReadOnlyText, "and the phone view can't be set up in it: " + pd.State.Says);
        }
        var normal = new UsageStore(NewDir());
        var t2 = new Tracker(normal, () => new Sample("code.exe", null, "x", 0), null, 1.0);
        using (var form = new MainForm(new Service(normal, t2, () => new DateTime(2026, 12, 3)), t2))
        {
            form.RefreshAll(false, true);
            Check(!form.StatusText.StartsWith("Read-only"), "a normal window doesn't: " + form.StatusText);
            // nothing tracked yet: the pages say so once, without headings over nothing
            using (var bd = new BreaksDialog(form)) Check(bd.DayList.Items.Count == 0 && bd.DayList.EmptyText == "Nothing tracked yet." && bd.DayList.Height > bd.Height / 2, "Breaks has only its empty list");
        }
    }

    // All time on the very first day is one day, by the hour like Today: the same facts, and nothing takes an hour for a date
    static void TestAllTimeFirstDay()
    {
        var store = new UsageStore(NewDir());
        DateTime first = new DateTime(2026, 12, 3), today = first;
        string d = Fmt.Iso(first);
        store.AddUsage(d, 10, "code.exe", "", 3600); store.AddSegment(d, "code.exe", 10 * 3600, 11 * 3600);
        store.AddUsage(d, 11, "chrome.exe", "", 1200); store.AddSegment(d, "chrome.exe", 11.5 * 3600, 11.5 * 3600 + 1200);
        var tracker = new Tracker(store, () => new Sample("code.exe", null, "x", 0), null, 1.0);
        var svc = new Service(store, tracker, () => today);
        using (var form = new MainForm(svc, tracker) { ShowInTaskbar = false, Location = new Point(-30000, -30000) })
        {
            StopPolling(form);
            form.Show(); Application.DoEvents();
            HeroPanel hero = form.Hero;
            Func<string> facts = () => string.Join(", ", hero.Facts.ConvertAll(f => f.Key + "=" + f.Value).ToArray());
            Func<string, bool> click = fact => { bool did = hero.ClickFact(hero.Facts.FindIndex(f => f.Key == fact)); Application.DoEvents(); return did; };
            foreach (bool cats in new[] { false, true })
            {
                string how = cats ? ", by category" : "";
                form.SetGrouping(cats);
                form.PickRange("today"); Application.DoEvents();
                string day = facts();
                Check(day.StartsWith("Busiest hour=10 AM", StringComparison.Ordinal), "(today has a day's facts" + how + ": " + day + ")");
                form.PickRange("all"); Application.DoEvents();
                Check(!form.StatusText.StartsWith("Error", StringComparison.Ordinal), "all time on the first day is drawn" + how + ": " + form.StatusText);
                Eq(day, facts(), "with the day's facts" + how);
                Eq(2, form.ListControl.Items.Count, "and its rows" + how);
            }
            form.SetGrouping(false); Application.DoEvents();
            Eq("All time", hero.Caption, "it is still called All time");
            Eq(Fmt.ShortDay(first, today), form.PeriodText, "and is one date, not a range from it to itself");
            Check(form.InfoText.Contains("click an hour") && !form.InfoText.Contains("timeline"), "the hint names the hours, not the timeline only a day has: " + form.InfoText);
            form.SetChartFolded(true); form.RefreshAll(false, false);
            Eq("", form.InfoText, "with the chart folded there is nothing to hover over");
            form.SetChartFolded(false); form.RefreshAll(false, false); Application.DoEvents();

            Check(click("Busiest hour"), "the busiest hour is clickable");
            Check(form.FilterBucket == "10" && form.ListControl.Items.Count == 1 && form.ListHintText.StartsWith("Only 10 AM", StringComparison.Ordinal), "and narrows the list to that hour: " + form.ListHintText);
            Check(click("Busiest hour") && !form.Filtering && form.ListControl.Items.Count == 2, "a click again shows everything");
            int eleven = svc.GetSummary(null, d).Buckets.FindIndex(b => b.Key == "11");
            form.ClickBar(eleven); Application.DoEvents();
            Check(form.Mode == "all" && form.FilterBucket == "11" && form.ListControl.Items.Count == 1, "a click on a bar picks its hour, and stays in All time");

            today = first.AddDays(1);   // the day rolls over with the hour still picked: now it has days
            form.RefreshAll(false, false); Application.DoEvents();
            Check(!form.StatusText.StartsWith("Error", StringComparison.Ordinal) && !form.Filtering, "the next day the hour is no longer picked: " + form.StatusText);
            Check(facts().StartsWith("Daily average=", StringComparison.Ordinal) && click("Busiest day") && form.Mode == "day" && form.Day == first, "and the busiest day opens that day: " + facts());
        }
    }

    // a newer version found by the daily check: the rail says so, and a click leads to "Update now" in Settings
    static void TestUpdateButton()
    {
        var store = new UsageStore(NewDir());
        var tracker = new Tracker(store, () => new Sample("code.exe", null, "x", 0), null, 1.0);
        var svc = new Service(store, tracker, () => new DateTime(2026, 12, 3));
        string shipped = Updates.PublicKey;
        Func<UpdateInfo, string> fetch = SettingsDialog.GetSetup; Action<string> run = SettingsDialog.OpenSetup;
        Action<Service> again = SettingsDialog.CheckAgain;
        SettingsDialog.CheckAgain = s => { throw new InvalidOperationException("offline"); };   // never online here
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

            // the download goes on when Settings is left, and coming back doesn't start another
            int fetched = 0; string opened = null;
            var go = new System.Threading.ManualResetEvent(false);
            SettingsDialog.GetSetup = u => { System.Threading.Interlocked.Increment(ref fetched); go.WaitOne(10000); return "setup.exe"; };
            SettingsDialog.OpenSetup = path => opened = path;
            sd.UpdateButton.PerformClick(); Application.DoEvents();
            form.ClosePages(); form.OpenUpdate(); Application.DoEvents();
            sd = (SettingsDialog)form.TopDialog;
            Check(!sd.UpdateButton.Enabled && sd.UpdateButton.Text.StartsWith("Downloading"), "Settings opened again shows the download still running: " + sd.UpdateButton.Text);
            form.ClosePages();
            go.Set();
            for (int i = 0; i < 200 && opened == null; i++) { System.Threading.Thread.Sleep(10); Application.DoEvents(); }
            Check(opened == "setup.exe" && fetched == 1, "the setup opens although Settings was closed, and was fetched once");
            // a release between the daily check and the click: that one, for only the newest is online
            string m2 = Updates.Manifest("2999.1.2", new string('b', 64)), asked = null;
            string sig2 = Convert.ToBase64String(key.SignHash(Updates.SignedHash(Updates.Parse(m2)), System.Security.Cryptography.CryptoConfig.MapNameToOID("SHA256")));
            opened = null;
            SettingsDialog.CheckAgain = s => s.TakeManifest(m2, sig2);
            SettingsDialog.GetSetup = u => { asked = u.Version + " " + u.Sha256[0]; return "newest.exe"; };
            form.OpenUpdate(); ((SettingsDialog)form.TopDialog).UpdateButton.PerformClick();
            for (int i = 0; i < 200 && opened == null; i++) { System.Threading.Thread.Sleep(10); Application.DoEvents(); }
            Check(asked == "2999.1.2 b" && opened == "newest.exe", "a version published since the check is the one that is fetched: " + asked);
            SettingsDialog.CheckAgain = s => { throw new InvalidOperationException("offline"); };
            form.ClosePages();
            SettingsDialog.GetSetup = u => { throw new UserException("no network"); };
            form.OpenUpdate(); sd = (SettingsDialog)form.TopDialog;
            string told = Boxes(DialogResult.OK, () => { sd.UpdateButton.PerformClick(); for (int i = 0; i < 200 && boxes.Count == 0; i++) { System.Threading.Thread.Sleep(10); Application.DoEvents(); } });
            Check(told == "no network" && sd.UpdateButton.Enabled && sd.UpdateButton.Text == "Update now", "a failed download says why and can be tried again: " + told);
            form.ClosePages();
            svc.SetUpdateCheck(false);
            form.RefreshAll(false, true); Application.DoEvents();
            Check(!form.UpdateShown && !form.UpdateButton.Visible, "with the check turned off it goes away");
        }
        finally { Updates.PublicKey = shipped; SettingsDialog.GetSetup = fetch; SettingsDialog.OpenSetup = run; SettingsDialog.CheckAgain = again; }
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

    /// <summary>The main window's layout at the smallest size, where everything has the least room (Main sets it).</summary>
    static void TestSmallWindow()
    {
        using (var window = new SampleWindow())
        {
            CheckRows(window.Form);
            CheckHeaderFits(window.Form);
            // at the smallest size a window wide enough for the XP bar fits this screen
            MainForm form = window.Form; GameStrip gs = form.GameStrip;
            form.Width = Theme.Px(980); Application.DoEvents(); form.RefreshAll(false, false); Application.DoEvents();
            if (form.Width < Theme.Px(980)) Skip("a wide window has the XP bar", "the screen is too narrow");
            else Eq(gs.WidthFor(gs.State, false), gs.Width, "a wide window has the XP bar");
            CheckWide(form);
        }
    }

    /// <summary>A maximised window: everything under and in the header is a column in the middle, a form a narrower one in its card,
    /// the wheel works beside both, and a step of dragging the edge lays the window out once.</summary>
    static void CheckWide(MainForm form)
    {
        var root = (CardTable)form.Hero.Parent;
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        form.Size = new Size(Theme.Px(840), Theme.Px(840)); Application.DoEvents();
        Eq(root.Width - Theme.Px(4) - Theme.Px(20), form.Hero.Width, "the usual window is filled from the rail to the edge");
        form.Width = Math.Min(wa.Width, Theme.Px(1700)); Application.DoEvents();
        int spare = root.Width - Theme.Px(MainForm.MostWide) - Theme.Px(24);
        if (spare < Theme.Px(80)) { Skip("a wide window is a column in the middle", "the screen is too narrow"); return; }
        Func<Control, string> centred = c => Math.Abs((c.Left - c.Margin.Left - Theme.Px(4)) - (root.Width - Theme.Px(20) - c.Right)) <= 1 && Math.Abs(c.Width + c.Margin.Horizontal - Theme.Px(MainForm.MostWide)) <= 1 ? "" : c.Bounds + " in " + root.Width;
        Eq("", centred(form.Hero), "in a wide window the cards are a column in the middle");
        Eq("", centred(form.GameStrip.Parent), "and the header over them");
        int laid = 0;
        LayoutEventHandler count = delegate { laid++; };
        root.Layout += count;
        form.Width -= Theme.Px(10); Application.DoEvents();
        Eq(1, laid, "a step of dragging its edge lays it out once");
        root.Layout -= count;
        Eq("", centred(form.Hero), "and keeps it in the middle");

        float usual = form.ChartRowHeight;
        form.Height = Math.Min(wa.Height, Theme.Px(1300)); Application.DoEvents();
        if (form.Height < Theme.Px(1100)) Skip("a tall window has a taller chart", "the screen is too low");
        else
        {
            float tall = form.ChartRowHeight;
            Check(tall > Theme.Px(172) && tall <= Theme.Px(240), "a tall window gives the chart some of its height: " + usual + " then " + tall);
            form.SetChartFolded(true); form.SetChartFolded(false);
            Eq(tall, form.ChartRowHeight, "folded and opened again too");
            laid = 0; root.Layout += count; form.Height -= Theme.Px(12); Application.DoEvents(); root.Layout -= count;
            Eq(1, laid, "without laying the window out twice for it");
        }
        form.Height = Theme.Px(840); Application.DoEvents();
        Eq(usual, form.ChartRowHeight, "and takes it back");

        Action<Control, int, int> wheel = (over, x, y) =>
        {
            Point p = over.PointToScreen(new Point(x, y));
            SendTo(over.Handle, 0x020A, new IntPtr(-120 << 16), new IntPtr((p.Y << 16) | (p.X & 0xffff))); Application.DoEvents();
        };
        form.ToggleExpand("chrome.exe"); Application.DoEvents();
        AppList l = form.ListControl;
        l.EnsureVisible(0);
        wheel(root, root.Width - 3, l.Top - Theme.Px(80));
        Eq(0, l.TopItem.Index, "the wheel beside the chart scrolls nothing");
        wheel(root, root.Width - 3, l.Top + l.Height / 2);
        Check(l.TopItem.Index > 0, "beside the list it scrolls the list");
        l.EnsureVisible(0); form.ToggleExpand("chrome.exe");

        // a page of settings or fields: a narrower column, its title with it; the others use the card
        form.Height = form.MinimumSize.Height; form.OpenSettings(); Application.DoEvents();
        var page = (DialogPage)form.TopPage; Control body = page.Dialog.Parent;
        Check(Math.Abs(page.Dialog.Width - Theme.Px(DialogCatalog.FormWidth)) <= 1 && Math.Abs(page.Dialog.Left - (body.ClientSize.Width - page.Dialog.Right)) <= 1, "Settings is a column in the middle of its card: " + page.Dialog.Bounds + " in " + body.ClientSize);
        Eq(page.Dialog.Left, page.PointToClient(page.BackButton.PointToScreen(Point.Empty)).X, "with Back on its edge");
        ((SettingsDialog)page.Dialog).ShowTab(0); Application.DoEvents();
        ScrollableControl inner = Find<Panel>(page.Dialog).Find(p => p.Visible && p.AutoScroll && p.VerticalScroll.Visible);
        if (inner == null) Skip("the wheel beside Settings", "all of it fits");
        else
        {
            wheel(body, 3, body.Height / 2);
            Check(inner.AutoScrollPosition.Y < 0, "the wheel beside Settings scrolls it");
        }
        form.Open("calendar"); Application.DoEvents();
        page = (DialogPage)form.TopPage;
        Check(page.Dialog.Left == 0 && page.Dialog.Width == page.Dialog.Parent.ClientSize.Width, "the calendar has all of its card");
        form.OpenSettings(); form.Width = form.MinimumSize.Width; Application.DoEvents();
        page = (DialogPage)form.TopPage;
        Check(page.Dialog.Left == 0 && page.BackButton.Left == 0, "and in the narrowest window Settings does too");
        form.ClosePages(); Application.DoEvents();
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
        GameStrip gs = form.GameStrip;
        Func<bool> fits = () =>
        {
            var hp = (TableLayoutPanel)gs.Parent; Control left = hp.GetControlFromPosition(0, 0), right = hp.GetControlFromPosition(2, 0);
            foreach (Control c in left.Controls) if (c.Visible && c.Right > left.Width) return false;   // the status ends in an ellipsis, not under the flame
            return left.Right <= gs.Left + 1 && gs.Right <= right.Left + 1;
        };
        Check(fits(), "the header doesn't overlap at the normal size");
        Size before = form.Size;
        form.Size = form.MinimumSize; Application.DoEvents(); form.RefreshAll(false, false); Application.DoEvents();
        Check(fits(), "the header doesn't overlap at the smallest size");
        Check(gs.Width < gs.WidthFor(gs.State, false), "the strip drops its XP bar when space is tight");

        // what the status says moves nothing beside it, at any width: pausing took room from it, and the strip grew its bar there
        Toggle pause = Find<Toggle>(form).Find(t => t.AskOn != null);
        // the first pause ever earns a badge (Off the Record), whose XP can be a level: that widens the strip, not the pause
        pause.Checked = true; Application.DoEvents(); pause.Checked = false; Application.DoEvents();
        Label words = Find<Label>(pause.Parent)[0];
        Eq("Pause", words.Text, "the smallest window says Pause");
        Eq("Pause tracking", pause.AccessibleName, "(a screen reader all of it)");
        bool whole = false, back = false, fit = true;
        for (int w = form.MinimumSize.Width; w <= before.Width + Theme.Px(240); w += Theme.Px(30))
        {
            form.Width = w; Application.DoEvents(); form.RefreshAll(false, false); Application.DoEvents();
            if (form.Width < w) break;   // as wide as the screen lets it
            string said = form.StatusText;
            fit &= fits();
            if (words.Text == "Pause tracking") whole = true; else back |= whole;
            Rectangle strip = gs.Bounds, level = gs.LevelZone, box = pause.Parent.Bounds;
            pause.Checked = true; Application.DoEvents();
            bool same = gs.Bounds == strip && gs.LevelZone == level && pause.Parent.Bounds == box, other = form.StatusText.Length != said.Length;
            pause.Checked = false; Application.DoEvents();
            if (!same || !other) { Check(false, "pausing moves nothing in the header at " + form.Width + " wide: " + strip + " and " + gs.Bounds); break; }
            else Check(true, "pausing moves nothing in the header");
        }
        Check(fit, "and nothing runs into anything at any of these widths");
        Check(!back && (whole || form.Width < Theme.Px(800)), "from some width on it says Pause tracking");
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
            foreach (ToolStripItem it in form.ToolsMenu.Items) Check(it.Text != "Phone", "Tools has no Phone while the exe knows no relay");
            // keyboard shortcuts: 2 = 7 days, 1 = today, Left = yesterday, Right = back to today, C = categories and back
            Check(form.Shortcut(Keys.D2) && form.Mode == "7", "key 2 picks 7 days");
            Check(form.Shortcut(Keys.D1) && form.Mode == "today", "key 1 picks today");
            Check(form.Shortcut(Keys.Left) && form.Mode == "day", "Left goes a day back");
            Check(form.Shortcut(Keys.Right) && form.Mode == "today", "Right comes back to today");
            Func<bool> byCategory = () => ((AppRow)form.ListControl.Items[0].Tag).Exe.StartsWith("cat:", StringComparison.Ordinal);
            Check(form.Shortcut(Keys.C) && byCategory(), "C switches to categories");
            Check(form.Shortcut(Keys.C) && !byCategory(), "and back to apps");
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
                using (ContextMenuStrip m = form.BuildCategoryMenu("cat:R & D"))
                    Eq("Apps in R && D", m.Items[0].Text, "a category's & isn't taken for a shortcut key");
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
                Check(ad == null || ad.ActiveControl == ad.LimitBox, "and the cursor in the limit box");
                Check(ad == null || ad.SitesList.Items.Count == 10, "and its overview lists Chrome's websites");
                form.ClosePages(); Application.DoEvents();
            }, "limits in the app list");

            // an app overtakes another while you read further down: the list stays where it was scrolled to
            NoThrow(() =>
            {
                AppList l = form.ListControl;
                var many = new List<AppRow>();
                for (int i = 0; i < 40; i++) many.Add(new AppRow { Exe = "app" + i + ".exe", Name = "App " + i, Seconds = 4000 - i, Share = 0.02 });
                l.SetRows(many);
                l.SelectedItems.Clear(); l.Items[9].Selected = true;
                l.TopItem = l.Items[8]; Application.DoEvents();
                Eq(8, l.TopItem.Index, "the list is scrolled");
                many.Reverse(0, 2);
                l.SetRows(many); Application.DoEvents();
                Eq("app1.exe", ((AppRow)l.Items[0].Tag).Exe, "the new order is in the list");
                Eq(8, l.TopItem.Index, "and it is still scrolled to the same row");
                Eq("app9.exe", l.SelectedExe, "with the same app selected");
                l.SelectedItems.Clear();
                form.RefreshAll(false, false); Application.DoEvents();
            }, "the scroll position when the order changes");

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
            NoThrow(() =>
            {
                // a narrower window: Windows shows its sideways scrollbar under the list for a moment, and must take it away again
                Size size = form.Size;
                int bars = 0;
                for (int w = Theme.Px(840); w >= form.MinimumSize.Width; w -= Theme.Px(30))   // further than the room the list keeps free on the right
                {
                    form.Width = w; Application.DoEvents();
                    form.RefreshAll(false, false); Application.DoEvents();
                    if (form.ListControl.ClientSize.Height != form.ListControl.Height) bars++;
                }
                Eq(0, bars, "no sideways scrollbar under the list at any width");
                form.Size = size; Application.DoEvents();
                foreach (int rows in new[] { 2, 30 })   // and under the pages' lists, with and without the other scrollbar
                    using (var lf = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ShowInTaskbar = false, Size = new Size(Theme.Px(700), Theme.Px(300)) })
                    {
                        var list = new SimpleList("App", "Time") { Dock = DockStyle.Fill };
                        for (int i = 0; i < rows; i++) list.Items.Add(new ListViewItem(new[] { "app " + i, "1h" }));
                        lf.Controls.Add(list); lf.Show(form); Application.DoEvents();
                        bars = 0;
                        for (; lf.Width > Theme.Px(400); lf.Width -= Theme.Px(30)) { Application.DoEvents(); if (list.ClientSize.Height != list.Height) bars++; }
                        Eq(0, bars, "nor under a list of " + rows + " rows on a page");
                        lf.Close();
                    }
            }, "narrow the window step by step");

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
                    string says = "";
                    for (int at = 0; at < g.Panel.Height && says == ""; at += 2) { Mouse(g.Panel, "Move", 3, at); says = HoverTip.TextOn(g.Panel); }
                    Check(says.StartsWith("Work \u00b7 ") && says.EndsWith("% of the time"), "its category bar says which part is which, as the window's does: " + says);
                    Leave(g.Panel);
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

            // the day pill's ‹ paints the pill under it, its round end too: a see-through button gets no background
            // from WinForms, and the pictures can't tell (DrawToBitmap draws the parent first)
            NoThrow(() =>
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
                        Check(!HasColour(b, Color.Magenta) && corner.ToArgb() == Theme.BackOf(prev.Parent).ToArgb() && side.ToArgb() == Theme.Surface2.ToArgb(),
                              "a day button paints the pill behind it, round end and all (corner " + corner + " for " + Theme.BackOf(prev.Parent)
                              + ", side " + side + " for " + Theme.Surface2 + ", at " + prev.Bounds + ")");
                    }
                CheckSeeThrough(form, "main window");
            }, "the day pill");

            // remembered window: a saved spot is fitted to the monitors, scaled by the size setting
            NoThrow(() =>
            {
                var areas = new List<Rectangle> { new Rectangle(0, 0, 1920, 1040), new Rectangle(1920, -400, 1200, 1880) };
                Size min = new Size(600, 500);
                Rectangle r;
                Check(MainForm.FitPlacement(new Rectangle(100, 50, 900, 800), 1f, areas, min, out r) && r == new Rectangle(100, 50, 900, 800), "a spot that fits is kept");
                Check(MainForm.FitPlacement(new Rectangle(100, 50, 900, 800), 1.5f, areas, min, out r) && r.Width == 1350 && r.Height == 1040 && r.Top == 0, "a bigger size setting scales it, capped at the screen height");
                Check(MainForm.FitPlacement(new Rectangle(2000, 100, 1000, 1500), 1f, areas, min, out r) && r.Left >= 1920 && r.Right <= 3120, "a spot on the portrait monitor stays there");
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
                        // ... and the day, the narrowed list and the pages
                        f2.ShowDay(svc.Today.AddDays(-1)); f2.ShowCategory("cat:Games");
                        f2.OpenReport("month", svc.Today); f2.OpenApp("code.exe"); ((AppDialog)f2.TopDialog).ShowTab(1); Application.DoEvents();
                        Action pages = f2.HandOverView(f3);
                        pages(); Application.DoEvents();
                        Check(f3.Mode == "day" && f3.Day == svc.Today.AddDays(-1) && f3.FilterCategory == f2.FilterCategory, "the new window shows the same day, narrowed the same");
                        Check(f3.TopDialog is AppDialog && ((AppDialog)f3.TopDialog).Tab == 1, "with the same page up, on its tab");
                        f3.ClosePage(f3.TopPage); Application.DoEvents();
                        Check(f3.TopDialog is ReportDialog && ((ReportDialog)f3.TopDialog).Data.Kind == "month", "and the one under it");
                        f3.ClosePages(); f2.ClosePages();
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
            NoThrow(() => CheckPageMotion(form), "pages and folding move");

            // the gaps in the timeline say what they were
            NoThrow(() =>
            {
                form.PickRange("today"); Application.DoEvents();
                TimelineControl tl = form.TimelineStrip;
                tl.HoverAt((int)tl.XOf(11.25 * 3600)); Application.DoEvents();
                Check(tl.HoverGap != null && Math.Abs(tl.HoverGap.Length - 1800) < 1, "the 30 minutes between Code and Chrome are a gap");
                Check(HoverTip.TextOn(tl).StartsWith("Break \u00b7 " + Fmt.Dur(1800) + "\n"), "and the hover card calls it a break: " + HoverTip.TextOn(tl));
                tl.HoverAt((int)tl.XOf(10.5 * 3600)); Application.DoEvents();
                Check(tl.HoverGap == null && tl.HoverSegment != null && tl.HoverSegment.Exe == "code.exe", "over Code: the stretch, not a gap");
                Check(HoverTip.TextOn(tl).StartsWith("Code"), "and the card names the app: " + HoverTip.TextOn(tl));
                tl.HoverAt((int)tl.XOf(8 * 3600)); Application.DoEvents();
                Check(tl.HoverGap == null && tl.HoverSegment == null, "before the first stretch: no gap");
                Eq("", HoverTip.TextOn(tl), "and the card is gone");
                tl.HoverAt((int)tl.XOf(10.5 * 3600)); Application.DoEvents();
                form.RefreshAll(true, false); Application.DoEvents();
                Check(HoverTip.TextOn(tl).StartsWith("Code") && tl.HoverSegment != null, "a refresh keeps the stretch under the mouse, and its card");
                Leave(tl);
                Eq("", HoverTip.TextOn(tl), "and leaving the strip takes the card away");
                // the chart and the strip share one axis, fitted to the hours used, and a category filter doesn't move them
                Check(tl.Axis == form.Chart.Axis && !tl.Axis.IsNarrow(tl.Axis.SlotOf(10)) && !tl.Axis.IsNarrow(tl.Axis.SlotOf(11)) && tl.Axis.IsNarrow(tl.Axis.SlotOf(15)), "the hours used have the room");
                float tenAt = tl.XOf(10 * 3600), elevenAt = tl.XOf(11 * 3600);
                Check(elevenAt - tenAt > tl.Width / 4f, "an hour of a short day is wide: " + (elevenAt - tenAt) + " of " + tl.Width);
                form.ShowCategory("cat:Browsing"); Application.DoEvents();
                Near(tenAt, tl.XOf(10 * 3600), "and stay put when narrowed to a category");
                form.ClearFilters(); Application.DoEvents();
                // narrowed to a category the rest of the day is faint
                Color code = tl.ColorFor(new Segment { Exe = "code.exe" });
                form.ShowCategory("cat:Browsing"); Application.DoEvents();
                Check(tl.ColorFor(new Segment { Exe = "code.exe" }) != code, "the When strip follows the category too");
                Check(form.Shortcut(Keys.Escape) && !form.Filtering, "Esc shows everything again, whatever has the keyboard");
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
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int how);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetUpdateRect(IntPtr hwnd, IntPtr rect, bool erase);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out int key, out byte alpha, out int flags);

    /// <summary>One page fades into the other, the chart folds in steps; and with Windows' animations off nothing of it happens.</summary>
    static void CheckPageMotion(MainForm form)
    {
        form.ShowProgress(); Check(PageFade.Current == null, "without motion a page is there at once"); form.HideProgress();
        float open = form.ChartRowHeight;
        form.SetChartFolded(true); Check(Motion.Count == 0 && form.ChartRowHeight == 0, "and so is the folded chart");
        form.SetChartFolded(false); Eq(open, form.ChartRowHeight, "and the open one");
        Moving(() =>
        {
            int windows = Application.OpenForms.Count;
            Form active = Form.ActiveForm;
            form.ShowProgress();
            PageFade f = PageFade.Current;
            Check(f != null && form.ProgressShowing, "Progress is there, under a picture of the page before");
            if (f == null) return;
            Check(form.RectangleToScreen(form.ClientRectangle).Contains(f.Bounds) && f.Width > form.ClientSize.Width / 2, "over the part that changes: " + f.Bounds);
            Check(Form.ActiveForm == active, "it doesn't take the focus");
            using (Bitmap b = Shot(f)) Check(HasColour(b, Color.Fuchsia), "it starts as that picture");
            Eq(1.0, Motion.SolidOf(f), "solid");
            Check(!f.Slides, "another part of the app doesn't slide");
            // straight from the one page to the other, evenly: the picture itself never changes, so the ground between them never shows
            // (over the bare ground a dark window blinked black)
            double solid = 1;
            for (int i = 1; i <= 3; i++)
            {
                Steps(0.05);
                double now = Motion.SolidOf(f);
                Check(Math.Abs(now - (1 - 0.25 * i)) < 0.1 && now < solid, "the new page comes through evenly: " + now + " after " + 50 * i + " ms");
                solid = now;
                using (Bitmap b = Shot(f)) Check(!HasColour(b, Theme.Window) && !HasColour(b, Theme.Bg), "under all of the old one");
            }
            Steps(0.1); Check(f.IsDisposed && PageFade.Current == null && Application.OpenForms.Count == windows, "and it is gone, in a fifth of a second");
            form.Open("records");
            f = PageFade.Current; Check(f != null && !f.Slides, "from page to page");
            Steps(0.09);
            form.ClosePages();
            PageFade second = PageFade.Current;
            Check(second != null && second != f && f.IsDisposed && !form.PageShowing, "a second change on the way goes on from there, it doesn't jump");
            Eq(1.0, Motion.SolidOf(second), "solid, too");
            using (Bitmap b = Shot(second))
            {
                Color c = b.GetPixel(b.Width / 2, b.Height / 2);   // the old page was fuchsia, the new one lime
                Check(Math.Abs(c.R - 140) < 25 && Math.Abs(c.G - 115) < 25 && Math.Abs(c.B - 140) < 25, "with a picture of what was on the screen, as far as the two had got: " + c);
            }
            Eq(windows + 1, Application.OpenForms.Count, "one picture at a time");
            Steps(0.3); Check(PageFade.Current == null, "and is there");
            form.Open("records"); Steps(0.07); f = PageFade.Current;
            form.Open("records");
            Check(PageFade.Current != null && f.IsDisposed, "a double click doesn't cut the fade off");
            Steps(0.3); Check(PageFade.Current == null && form.PageShowing, "it is there after it");
            form.Open("records"); Check(PageFade.Current == null, "the page that is up already doesn't fade");
            form.ClosePages(); Steps(0.3);
            using (PageFade large = PageFade.Begin(form, new Rectangle(0, 0, 3600, 1900), Way.Forward)) Check(large != null && !large.Slides, "a window as large as a 4K screen only fades: a slide paints all of it at every step");
            form.ClosePages();
            Check(PageFade.Current == null, "nothing to close, nothing to fade");

            // one step deeper slides in from the right, a step back from the left; the edge of their card stays
            Func<Color, bool> greenish = c => c.G > c.R + 40 && c.G > c.B + 40;
            Func<Bitmap, int[]> green = b => { int l = -1, r = -1; for (int x = 0; x < b.Width; x++) if (greenish(b.GetPixel(x, b.Height / 2))) { if (l < 0) l = x; r = x; } return new[] { l, b.Width - 1 - r }; };
            Action<string, Action, bool> slides = (what, go, forward) =>
            {
                Control dialog = form.TopDialog;
                bool whole = true;
                Func<Form, Rectangle, Bitmap> plain = PageFade.Picture;
                PageFade.Picture = (w, r) => { whole = dialog == null || dialog.Visible && dialog.Parent != null; return plain(w, r); };
                try { go(); }
                finally { PageFade.Picture = plain; }
                f = PageFade.Current;
                Check(f != null && f.Slides, what + " slides");
                Check(whole, what + ": the old page still has everything on it when it goes");
                if (f == null || !f.Slides) return;
                Application.DoEvents();
                Steps(0.05); Eq(1.0, Motion.SolidOf(f), what + ": nothing under it shows");
                Steps(0.06);
                int[] was, now;
                using (Bitmap b = Shot(f)) was = green(b);
                Steps(0.05);
                using (Bitmap b = Shot(f)) now = green(b);
                int side = forward ? 0 : 1;   // the gap on that side closes, the other edge is cut off where the page ends
                Check(was[side] > now[side] && now[side] >= 0 && was[1 - side] == now[1 - side], what + ": the new page comes from the " + (forward ? "right" : "left") + " (" + was[0] + ", " + was[1] + " then " + now[0] + ", " + now[1] + ")");
                Steps(0.5);
                Check(f.IsDisposed && PageFade.Current == null, what + ": and is there");
            };
            slides("an app from the list", () => form.OpenApp("code.exe"), true);
            slides("closing it", () => form.ClosePage(form.TopPage), false);
            form.ShowProgress(); Steps(1);
            slides("a page opened on another", () => form.OpenRewards(), true);
            slides("and back", () => form.ClosePage(form.TopPage), false);
            form.HideProgress();
            Check(PageFade.Current != null && !PageFade.Current.Slides, "a part of the app closes as it came");
            Steps(1);
            form.Open("calendar"); Steps(1);
            slides("an app on it", () => form.OpenApp("code.exe"), true);
            form.ClosePages(); Check(PageFade.Current != null && !PageFade.Current.Slides, "Home from down there is another part of the app");
            Steps(1);

            form.SetChartFolded(true);
            Eq(open, form.ChartRowHeight, "folding starts from the open chart");
            Steps(0.05); float mid = form.ChartRowHeight;
            Check(mid > 0 && mid < open, "goes down: " + mid);
            form.SetChartFolded(false);
            Check(form.ChartRowHeight < open, "and back up from there");
            Steps(1); Eq(open, form.ChartRowHeight, "to where it was");
            Eq(null, form.RootLayoutProblem(), "with every row in its place");
            form.SetChartFolded(true); Steps(1); Eq(0f, form.ChartRowHeight, "folded all the way");
            form.SetChartFolded(false); Steps(1);
        });
        Check(form.ChartRowHeight == open && form.Chart.Full == 0, "the chart is as it was");

        // the level card fills up while its page comes: only the ring and the bar are painted on the way
        double at = 0;
        form.ShowProgress(); Application.DoEvents();
        PlayerCardPanel card = Find<PlayerCardPanel>(form)[0];
        using (var b = new Bitmap(card.Width, card.Height)) card.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));   // this window lies off the screen, where Windows has nothing painted
        Theme.Animate = true; Motion.Clock = () => at;
        try
        {
            int steps = 0, most = 0;
            card.Invalidated += (s, e) => { steps++; most = Math.Max(most, e.InvalidRect.Height); };
            card.GrowIn();
            for (int i = 0; i < 5; i++) { at += 0.05; Motion.Tick(); }
            Check(steps > 4 && most > 0 && most < card.Height * 2 / 3, "the level card isn't painted whole at every step: " + most + " of " + card.Height + ", " + steps + " times");
        }
        finally { Theme.Animate = false; Motion.Clock = Motion.Real; Motion.Tick(); }
        form.ClosePages();

        // the window's first time on the screen: there, and nothing of it still white
        using (var first = new MainForm(form.Svc, new Tracker(form.Svc.Store, () => null, null, 1.0)) { ShowInTaskbar = false, Location = new Point(-30000, -30000) })
        {
            int during = -1, cloaked = -1;
            first.VisibleChanged += delegate { if (first.Visible) DwmGetWindowAttribute(first.Handle, 14, out during, 4); };
            for (int i = 0; i < 2; i++)
            {
                first.Show();
                DwmGetWindowAttribute(first.Handle, 14, out cloaked, 4);
                Check(during == 1 && cloaked == 0, (i == 0 ? "a new window" : "one opened again") + " is not to be seen until it is painted: " + during + ", then " + cloaked);
                first.Hide(); during = -1;
            }
            first.AllowClose = true;
        }

        // in real time, on the fade's own thread. On the screen it was black until this thread had made the page, and went in jumps
        // whenever it was busy (the user saw both); a desktop that is never shown can only be asked how it is done
        Func<Form, Rectangle, Bitmap> picture = PageFade.Picture;
        PageFade.Picture = (w, r) => new Bitmap(r.Width, r.Height);
        Theme.Animate = true;
        try
        {
            using (PageFade f = PageFade.Begin(form, new Rectangle(0, 0, 200, 200)))
            {
                Check(f != null && f.Visible && !GetUpdateRect(f.Handle, IntPtr.Zero, false), "Windows has the old page's picture from the first moment: nothing waits to be painted");
                int key, flags; byte alpha;
                Check(!GetLayeredWindowAttributes(f.Handle, out key, out alpha, out flags), "it came with the picture and how solid it is in one step");
                f.Go(Rectangle.Empty, form); Application.DoEvents();
                System.Threading.Thread.Sleep(60);
                double part = f.Solid;
                Check(part < 1, "it goes on while the window is busy: " + part);
                System.Threading.Thread.Sleep(400);
                Check(f.Solid == 0 && !f.IsDisposed, "all the way: " + f.Solid);
                Application.DoEvents();
                Check(f.IsDisposed && PageFade.Current == null, "and it goes when the window has time");
            }
            PageFade early = PageFade.Begin(form, new Rectangle(0, 0, 200, 200));
            early.Go(Rectangle.Empty, form); Application.DoEvents();
            form.Left += 10;
            Check(early.IsDisposed && PageFade.Current == null, "a window that is moved takes it away");
            form.Left -= 10;

            // a step that fails: Windows takes no picture for a window that isn't there
            PageFade broken = PageFade.Begin(form, new Rectangle(0, 0, 200, 200), Way.Forward);
            broken.Go(Rectangle.Empty, form);
            typeof(PageFade).GetField("_window", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(broken, IntPtr.Zero);
            for (int i = 0; i < 40 && !broken.IsDisposed; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
            Check(broken.IsDisposed && PageFade.Current == null, "a slide that fails on the way doesn't leave the old page lying there");

            form.ShowProgress(); Application.DoEvents();
            SendMessage(form.Handle, 0x0112, (IntPtr)0xF060, IntPtr.Zero);   // SC_CLOSE: a click on the X
            Check(!form.Visible && !form.IsDisposed && PageFade.Current == null, "the X on a page: no picture of it stays behind on the desktop");
            form.Show();
            PageFade left = PageFade.Begin(form, new Rectangle(0, 0, 200, 200));
            left.Go(Rectangle.Empty, form); Application.DoEvents();
            ShowWindow(form.Handle, 0);   // hidden without WinForms knowing
            for (int i = 0; i < 20 && !left.IsDisposed; i++) { System.Threading.Thread.Sleep(5); Application.DoEvents(); }
            Check(left.IsDisposed, "nor when the window is hidden some other way");
            ShowWindow(form.Handle, 8);
        }
        finally { Theme.Animate = false; PageFade.Picture = picture; if (PageFade.Current != null) PageFade.Current.Dispose(); }
    }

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
        Check(host.GetNextControl(null, true) != null && host.GetNextControl(host, true).Contains(((DialogPage)host).BackButton), name + ": Tab comes to the bar with Back before the page");
        Check(!Find<Label>(host).Exists(l => l.AutoEllipsis && !(l is ClipLabel)) && !Find<ListView>(host).Exists(l => l.ShowItemToolTips), name + ": no Windows tooltip on a label or a list");
        // the whole way round with Tab: a page keeps it to itself otherwise
        Button back = ((DialogPage)host).BackButton;
        p.SelectNextControl(null, true, true, true, false);
        int tabs = 0;
        for (Control at = Leaf(form); at != back && tabs < 150; at = Leaf(form)) { var tab = new Message { HWnd = at.Handle, Msg = 0x100, WParam = (IntPtr)9 }; at.PreProcessMessage(ref tab); tabs++; }
        Check(Leaf(form) == back, name + ": Tab reaches Back");
        Size was = form.Size;
        form.Size = form.MinimumSize; Application.DoEvents();
        Eq("", CutOff(p), name + ": nothing is cut off in the smallest window");
        form.Size = was; Application.DoEvents();
    }

    /// <summary>The control the keyboard is in, inside any page.</summary>
    static Control Leaf(ContainerControl c)
    {
        while (c.ActiveControl is ContainerControl && ((ContainerControl)c.ActiveControl).ActiveControl != null) c = (ContainerControl)c.ActiveControl;
        return c.ActiveControl ?? c;
    }

    /// <summary>Whether a list is just as tall as its rows.</summary>
    static bool AsTall(SimpleList l) { return l.Height == l.HeightFor(l.Items.Count); }

    /// <summary>What reaches past the right edge of the control it is in, "" when all of it shows.</summary>
    static string CutOff(Control root)
    {
        var bad = new List<string>();
        var stack = new Stack<Control>(); stack.Push(root);
        while (stack.Count > 0)
        {
            Control c = stack.Pop();
            foreach (Control k in c.Controls) if (k.Visible) stack.Push(k);
            if (c.Parent != null && c.Right > c.Parent.ClientSize.Width + 1) bad.Add(c.GetType().Name + " '" + Fmt.Clip(c.Text, 30) + "' by " + (c.Right - c.Parent.ClientSize.Width));
        }
        return string.Join(", ", bad.ToArray());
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
        WeakReference weak;
        try { weak = AllPages(out svc, out tracker); }
        finally { PhoneLink.Relay = ""; PhoneLink.Send = PhoneLink.Http; }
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
        PhoneLink.Relay = "https://relay.invalid";   // before the window is made: without one Tools has no Phone (TestMainWindow)
        PhoneLink.Send = (relay, q) => { Check(false, "a page went online: " + q.Method); return new PhoneReply(); };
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
                // a limit on something the picker doesn't offer (an app no longer tracked): its row still picks that, nothing else
                form.Svc.SetLimit("gone.exe", "1h");
                form.ClosePages(); form.Open("limits"); Application.DoEvents();
                list = Find<SimpleList>(form.TopDialog)[0]; pick = Find<ComboBox>(form.TopDialog)[0];
                foreach (ListViewItem it in list.Items) if (it.Text.StartsWith("Gone", StringComparison.OrdinalIgnoreCase)) it.Selected = true;
                Application.DoEvents();
                Check(pick.Text.StartsWith("Gone", StringComparison.OrdinalIgnoreCase), "a row picks its own target: " + pick.Text);
                form.Svc.SetLimit("gone.exe", "");
                Check(weekend, "the weekend limit is listed with its days");
                Check(days != null && days.Count == 3, "a pill picks every day / weekdays / weekends");
                form.ClosePages(); Application.DoEvents();
                form.Svc.SetLimit("site:Site 3", "");
                form.Svc.SetLimit("site:Site 3", "", LimitScope.Weekends);
            }, "website limits on the Limits page");

            NoThrow(() => PhonePage(form, svc), "the phone page");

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
                        foreach (BlockRow b in Find<BlockRow>(sd))
                            if (b.Visible) Check(b.Controls[1].Height < Theme.Small.Height * 1.6, "a setting's line is one line: " + b.Controls[1].Text);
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
                    Color work = form.CategoryColor("Work");
                    Check(ad.Calendar.Tint == work && ad.RhythmView.Tint == work, "both in the colour of its category");
                    Rectangle sq = ad.Calendar.CellRect(today);
                    Check(ad.Calendar.LevelOf(3 * 3600) == CalendarYear.Level(3 * 3600, 1) && ad.Calendar.TipAt(new Point(sq.X + 2, sq.Y + 2)).ToString().EndsWith(" · " + Fmt.Dur(3600)), "a day is shaded by one category's hours and says the app's time alone: " + ad.Calendar.TipAt(new Point(sq.X + 2, sq.Y + 2)));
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
                    // the wheel over a view that takes no focus scrolls the page under it
                    Size was = form.Size; form.Size = form.MinimumSize; Application.DoEvents();
                    int at = cd.Panel.AutoScrollPosition.Y;
                    Check(!cd.Panel.Calendar.TabStop && !cd.Panel.Calendar.CanSelect, "Tab passes the calendar by");
                    SendTo(cd.Panel.Calendar.Handle, 0x020A, new IntPtr(-120 << 16), IntPtr.Zero); Application.DoEvents();
                    Check(cd.Panel.AutoScrollPosition.Y < at, "and the wheel over it still scrolls the page: " + at + " -> " + cd.Panel.AutoScrollPosition.Y);
                    form.Size = was; Application.DoEvents();
                    Check(cd.Overview != null && cd.Overview.Total >= 3600 && cd.Panel.Calendar.Visible, "a category's hub has the overview: " + (cd.Overview == null ? "none" : Fmt.Dur(cd.Overview.Total)));
                    Check(cd.Text == "Work" && cd.Key == "cat:Work", "titled by the category");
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
                    Eq(4, rd.Pickers.Count, "Customise has a row per kind of look");
                    int level = form.Svc.GetGame().Level;
                    foreach (RewardPicker p in rd.Pickers)
                    {
                        Eq(Game.RewardsOf(p.Kind).Count, p.Tiles, p.Kind + ": a tile per reward");
                        Rectangle lastTile = p.TileRect(p.Tiles - 1);
                        Check(lastTile.Right <= p.Width && lastTile.Bottom <= p.Height, p.Kind + ": every tile has room");
                    }
                    CheckRewardsScroll(rd);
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
            }, "customise");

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
                    string tip = cs.TipAt(mid).ToString();
                    Check(tip.Contains(today.Year.ToString()) && tip.Contains("Work"), "calendar hover text: " + tip);
                    Check(!cd.CanGoForward, "no years after this one");
                    Check(cd.FactsText.Contains("with the PC on"), "calendar facts: " + cd.FactsText);
                    int browsing = Array.IndexOf(cd.MetricLabels, "Browsing");
                    KeyNumbers facts = Find<KeyNumbers>(cd)[0];
                    Check(facts.Number(0).Left == 0 && facts.Number(1).Left > facts.Number(0).Right && facts.Number(3).Right <= facts.Width, "its numbers stand side by side: " + cd.FactsText);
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
                svc.Store.CreateBackup(UsageStore.CutRestore);
                using (var bd = new BackupsDialog(form))
                {
                    OpenPage(form, bd);
                    Check(bd.RowTexts.Exists(t => t.StartsWith("Before a restore that was cut off, ")), "the copy from a cut-off restore is listed: " + string.Join(" | ", bd.RowTexts.ToArray()));
                    ClosePage(form, bd);
                }
                Directory.Delete(Path.Combine(svc.Store.BackupRoot, UsageStore.CutRestore), true);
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
                Check(form.TopDialog is RewardsDialog, "Customise opens over Progress");
                form.Shortcut(Keys.Escape); Application.DoEvents();
                Check(form.ProgressShowing, "Back from Customise returns to Progress");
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
                    Check(AsTall(bd.TodayList), "breaks: today's list is as tall as its rows");
                    Check(AsTall(bd.DayList) && bd.DayList.Items[0].SubItems[3].Text == "30m" && bd.DayList.Items[1].SubItems[1].Text == "\u2013", "breaks: a dash on a day without one");
                    svc.Store.AddSegment(d, "code.exe", 15 * 3600, 16 * 3600);
                    bd.Fill(window.Today.AddHours(16)); Application.DoEvents();
                    Check(bd.TodayList.Items[0].Text.EndsWith(" \u00b7 away") && bd.TodayList.Items[0].SubItems[1].Text == "3h 00m" && bd.TodayList.Items.Count == 2 && AsTall(bd.TodayList), "breaks: a long one is time away, and the list grows with it");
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
                    Check(AsTall(sd.SitesList) && AsTall(sd.ProjectsList), "sites & docs: with room, every list is as tall as its rows");
                    Size was = form.Size;
                    var many = new List<string[]>();
                    for (int i = 0; i < 60; i++) many.Add(new[] { "Site " + i, "1m" });
                    sd.SitesList.SetRows(many, null);
                    form.Height -= 20; Application.DoEvents();
                    Check(!AsTall(sd.SitesList) && AsTall(sd.ProjectsList), "and too long a one leaves the other its room");
                    sd.ProjectsList.SetRows(many, null);
                    form.Height += 20; Application.DoEvents();
                    Check(Math.Abs(sd.ProjectsList.Height / (double)(sd.SitesList.Height + sd.ProjectsList.Height) - 0.45) < 0.02, "two long ones share it");
                    form.Size = was; Application.DoEvents();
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
                    Check(sd.Data.Count == 0 && sd.EmptyText.StartsWith("Nothing yet for this period"), "nothing on other screens that day, and the list says so");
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
                Label fact = rd.DayLinks[0].Key; string factText = fact.Text; int line = fact.Height;
                fact.Text = "A day with the longest name of an app that anybody has seen so far, too long for the page: a name like that wraps, it isn't cut off at the edge " + factText; Application.DoEvents();
                Check(fact.Height > line && fact.Width > fact.Parent.Width / 2 && fact.Right <= fact.Parent.Width, "a long value takes the width there is, then wraps: " + fact.Bounds + " in " + fact.Parent.Size);
                CheckPage(form, rd);
                fact.Text = factText; Application.DoEvents();
                Check(rd.DayLinks[0].Key.Cursor == Cursors.Hand, "with the hand cursor");
                Label busiest = rd.DayLinks[1].Key;
                var facts = (BlockGrid)busiest.Parent;
                Eq(today.AddDays(-1), rd.DayLinks[1].Value, "the first of them is yesterday");
                Control number = facts.GetControlFromPosition(0, facts.GetRow(busiest));
                Raise(number, "MouseEnter", EventArgs.Empty);
                Eq(facts.GetRow(busiest), facts.HotRow, "the whole block of a day lights up under the mouse");
                Raise(number, "Click", EventArgs.Empty);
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
                // with little room the key numbers stand closer, then captions drop their date, the last one first
                using (var k = new KeyNumbers(2))
                {
                    k.Set(0, "1h", "busiest day, Dec 23", "busiest day"); k.Set(1, "2h", "longest session, Dec 23", "longest session");
                    Func<string> captions = () => { string s = ""; foreach (Control c in k.Controls) if (c.Text.Contains(" ")) s += c.Text + " | "; return s; };
                    k.Width = Theme.Px(900); int wide = k.Number(1).Left;
                    Eq("busiest day, Dec 23 | longest session, Dec 23 | ", captions(), "key numbers with room say everything");
                    int need = 0; foreach (Control c in k.Controls) need = Math.Max(need, c.Right);
                    k.Width = need - Theme.Px(5); Check(k.Number(1).Left < wide && captions().EndsWith("Dec 23 | "), "with less they stand closer");
                    k.Width = need - Theme.Px(30); Eq("busiest day, Dec 23 | longest session | ", captions(), "and then the last date goes");
                    Check(k.Words.EndsWith("Dec 23"), "the page still knows it");
                    k.Width = Theme.Px(900); Check(captions().EndsWith("Dec 23 | "), "and it comes back with the room");
                }
            }, "key numbers");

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
                    // a month under the mouse says its numbers; the oldest one's label has its year
                    using (Bitmap b = new Bitmap(td.Chart.Width, td.Chart.Height)) td.Chart.DrawToBitmap(b, td.Chart.ClientRectangle);
                    Rectangle month = td.Chart.Column(td.Chart.BarCount - 1);
                    Mouse(td.Chart, "Move", month.Left + month.Width / 2, month.Top + 5);
                    string says = HoverTip.TextOn(td.Chart);
                    Check(says.StartsWith(today.ToString("MMMM yyyy")) && says.Contains(" a day") && says.Contains("\n" + td.List.Row(0).Name + " "), "trends: hovering a month says its time a day and what took it: " + says);
                    Leave(td.Chart);
                    Eq("", HoverTip.TextOn(td.Chart), "trends: and the card goes with the mouse");
                    var months = new List<string>(); for (int i = 0; i < 24; i++) months.Add(new DateTime(2025, 1, 1).AddMonths(i).ToString("yyyy-MM"));
                    using (var ch = new TrendChart { Size = new Size(Theme.Px(480), Theme.Px(200)) })
                    using (Bitmap b = new Bitmap(ch.Width, ch.Height))
                        foreach (int n in new[] { 12, 24 })
                        {
                            ch.SetData(months.GetRange(24 - n, n), null, null, null);
                            ch.DrawToBitmap(b, ch.ClientRectangle);
                            string first = TrendChart.MonthLabel(months[24 - n], true), jan = TrendChart.MonthLabel("2026-01", true);
                            Check(ch.Labels[0] == first && ch.Labels.Contains(jan) && ch.Labels[ch.Labels.Count - 1] == TrendChart.MonthLabel("2026-12", false), "trends: " + n + " months in the narrowest page label the first, January and the last: " + string.Join(" ", ch.Labels.ToArray()));
                        }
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
                Check(rp.DeltaText.Length > 0, "compared with yesterday");
                Check(rp.TitleText.EndsWith("(today)"), "today is marked: " + rp.TitleText);
                Check(!rp.CanGoForward && rp.CanGoBack, "nothing after today, yesterday before it");
                Eq(2, rp.AppsList.Items.Count, "today's two apps");
                Eq("code.exe", rp.AppsList.Items[0].Tag as string, "rows carry the app, for its details");
                Check(rp.BusiestLink == null && !rp.FactsText.Exists(f => f.StartsWith("Busiest day")), "a day has no busiest day");
                rp.ShowPeriod("day", today.AddDays(-1)); Application.DoEvents();
                Check(rp.Data.Start == y && rp.CanGoForward && rp.DeltaText.Length == 0, "yesterday: forward again, and no change shown (nothing was recorded before it)");
                Near(5400, rp.Data.Total, "yesterday's game");
                rp.ShowPeriod("year", today); Application.DoEvents();
                Check(rp.Data.Kind == "year" && rp.Data.Start == today.Year + "-01-01", "the year");
                Check(rp.FactsText.Exists(f => f.StartsWith("Daily average")) && rp.BusiestLink != null, "a year has a daily average and a busiest day");
                rp.ShowPeriod("week", today.AddYears(5)); Application.DoEvents();
                Check(rp.Data.Start.CompareTo(d) <= 0 && rp.Data.End.CompareTo(d) >= 0, "never past today");
                Raise(rp.BusiestLink, "Click", EventArgs.Empty);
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
                    var ok = (Button)wd.AcceptButton;
                    WelcomeIsClear(ok);
                    wd.Close();
                }
                try
                {
                    foreach (int size in new[] { 90, 200 })
                    {
                        Theme.Init(false, size);
                        using (var wd = new WelcomeDialog(form)) WelcomeIsClear((Button)wd.AcceptButton);
                    }
                }
                finally { Theme.Init(false, 120); }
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
}
