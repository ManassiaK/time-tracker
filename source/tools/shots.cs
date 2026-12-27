using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using TimeTracker;

/// <summary>Screenshots of the app on fake data, for checking a UI change in each theme and size without opening it.
/// Usage: shots.exe outDir [light,dark] [90] [name,name...]   Each theme and size runs in its own process.
/// Names match by prefix: "dlg" = every dialog, "grid" = the badge grid views, "main" = the main window ones.</summary>
static class Shots
{
    static string _out;
    static string[] _only;
    static bool _clientOnly;   // look.cs: windows without their frame

    [STAThread]
    static int Main(string[] args)
    {
        UsageStore.FlushToDisk = false;   // throwaway files
        // WinForms' own error box would wait for a click on a desktop nobody sees
        Application.ThreadException += (o, e) => { Console.WriteLine("FAILED: " + e.Exception); Environment.Exit(3); };
        if (args.Length >= 4 && args[1] == "--one") return One(args[0], args[2], int.Parse(args[3]), args.Length > 4 ? args[4] : "");
        string outDir = args[0];
        string[] themes = (args.Length > 1 ? args[1] : "light,dark").Split(',');
        string[] scales = (args.Length > 2 ? args[2] : "90").Split(',');
        string only = args.Length > 3 ? args[3] : "";
        string self = Process.GetCurrentProcess().MainModule.FileName;
        int failed = 0;
        foreach (string t in themes)
            foreach (string s in scales)
            {
                var psi = new ProcessStartInfo(self, "\"" + outDir + "\" --one " + t + " " + s + (only != "" ? " " + only : "")) { UseShellExecute = false };
                using (Process p = Process.Start(psi)) { p.WaitForExit(); if (p.ExitCode != 0) failed++; }
            }
        return failed;
    }

    static bool Want(string name)
    {
        if (_only == null || _only.Length == 0) return true;
        foreach (string o in _only) if (name.StartsWith(o, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static int One(string outRoot, string theme, int scale, string only)
    {
        return Render(Path.Combine(outRoot, theme + "-" + scale), theme, scale, only, DateTime.Today, false);
    }

    /// <summary>Writes the PNGs for one theme and size into outDir. look.cs passes a fixed day and fixedText (the version
    /// in Settings becomes a placeholder), so the same code gives the same pixels on any day and in any release.
    /// Call once per process: the theme and fonts are static.</summary>
    internal static int Render(string outDir, string theme, int scale, string only, DateTime today, bool fixedText)
    {
        _only = only.Length > 0 ? only.Split(',') : null;
        _out = outDir;
        _clientOnly = fixedText;
        Directory.CreateDirectory(_out);
        Theme.MakeDpiAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);   // as Program.Main: labels are drawn another way without it
        string data = Path.Combine(Path.GetTempPath(), "tt-shots-" + Guid.NewGuid().ToString("N"));
        int saved = 0;
        try
        {
            var store = new UsageStore(data);
            FakeData(store, today);
            var tracker = new Tracker(store, () => null, null, 1.0);
            var svc = new Service(store, tracker, () => today);
            svc.Clock = () => today.AddHours(16);   // the quests' deadlines and "new quests in" from a fixed time of day
            // the glance's streak nudge reads the real clock (after 6 PM) unless today already counts: keep it counting
            if (fixedText && !svc.GetGame().TodayCounts) throw new Exception("the fake today must count for the streak, or the glance depends on the time of day");
            Theme.Init(theme == "dark", scale);
            // the phone view as in an exe that knows a relay (before the window: Tools has no Phone without one); nothing goes online
            PhoneLink.Relay = "https://relay.invalid";
            PhoneLink.Send = (relay, q) => new PhoneReply { Status = q.Method == "PUT" ? 200 : q.Method == "DELETE" ? 204 : 201, FromRelay = true };
            svc.PhoneProtect = svc.PhoneUnprotect = b => b;
            svc.PhoneMaySend = true;
            string d = Fmt.Iso(today);
            using (var f = new MainForm(svc, tracker))
            {
                f.ShowInTaskbar = false; f.Location = new Point(-30000, -30000); f.Show(); Application.DoEvents();
                if (Environment.GetEnvironmentVariable("TIMETRACKER_SHOTS") == "narrow") f.Width = f.MinimumSize.Width;
                if (Environment.GetEnvironmentVariable("TIMETRACKER_SHOTS") == "wide") f.Size = Screen.PrimaryScreen.WorkingArea.Size;   // as large as a maximised window
                f.RefreshAll(true, false); Application.DoEvents();
                saved += Save("main", f);
                if (Want("main-hover"))
                {
                    // the mouse on the 3 PM bar: the hover card, laid over the picture where the window would show it
                    using (Grab(f)) { }   // where the bars are comes from the chart's last paint
                    Point at = Point.Empty;
                    for (int x = 0; x < f.Chart.Width && at.IsEmpty; x += 2) { MoveOver(f.Chart, x, f.Chart.Height / 2); if (HoverTip.TextOn(f.Chart).StartsWith("3:00")) at = new Point(x + 4, f.Chart.Height / 2); }
                    if (at.IsEmpty) throw new Exception("no 3 PM bar under the mouse");
                    using (Bitmap b = Grab(f))
                    {
                        Point o = f.Chart.PointToScreen(at), w = _clientOnly ? f.PointToScreen(Point.Empty) : f.Location;
                        Card(b, HoverTip.CardOn(f.Chart), new Point(o.X - w.X, o.Y - w.Y));
                        saved++; Write("main-hover", b);
                    }
                    MoveOver(f.Chart, -1, 0);   // off it again: a refresh keeps the bar under the mouse lit
                }
                if (_only != null && Array.IndexOf(_only, "motion") >= 0) saved += Moves(f);   // only when asked for: a few hundred pictures
                if (Want("hover")) { saved++; using (Bitmap b = Cards(f, svc)) Write("hover", b); }
                if (Want("main-header")) { saved++; using (Bitmap b = Grab(f)) using (Bitmap c = b.Clone(new Rectangle(0, 0, b.Width, Math.Max(1, b.Height / 6)), b.PixelFormat)) Write("main-header", c); }
                if (Want("main-folded")) { f.SetChartFolded(true); Application.DoEvents(); saved += Save("main-folded", f); f.SetChartFolded(false); Application.DoEvents(); }
                if (Want("main-hour"))
                {
                    int i15 = svc.GetSummary(d, d, false).Buckets.FindIndex(b => b.Key == "15");
                    f.ClickBar(i15); Application.DoEvents(); saved += Save("main-hour", f); f.ClearFilters(); Application.DoEvents();
                }
                if (Want("main-games"))
                {
                    int games = f.Hero.Parts.FindIndex(p => p.Name == "Games");
                    f.ClickCategory(games); Application.DoEvents(); saved += Save("main-games", f); f.ClearFilters(); Application.DoEvents();
                }
                if (Want("main-expanded"))
                {
                    f.ToggleExpand("chrome.exe"); Application.DoEvents();
                    int firstSite = -1, lastSite = 0;   // scroll to Chrome's websites (and their icons): all of them, else the first
                    for (int i = 0; i < f.ListControl.Items.Count; i++)
                    {
                        var r = f.ListControl.Items[i].Tag as AppRow;
                        if (r != null && r.Parent == "chrome.exe") { lastSite = i; if (firstSite < 0) firstSite = i; }
                    }
                    f.ListControl.EnsureVisible(lastSite); f.ListControl.EnsureVisible(Math.Max(0, firstSite)); Application.DoEvents();
                    saved += Save("main-expanded", f); f.ToggleExpand("chrome.exe"); Application.DoEvents();
                    if (f.ListControl.Items.Count > 0) { f.ListControl.EnsureVisible(0); Application.DoEvents(); }   // the next shots start at the top
                }
                if (Want("menu"))
                {
                    f.InsightsMenu.Show(new Point(-30000, -30000)); Application.DoEvents(); saved += Save("menu-insights", f.InsightsMenu);
                    foreach (ToolStripItem it in f.InsightsMenu.Items)
                    {
                        var side = it as ToolStripMenuItem;
                        if (side == null || !side.HasDropDownItems) continue;
                        side.ShowDropDown(); Application.DoEvents(); saved += Save("menu-" + side.Text.ToLowerInvariant(), side.DropDown); side.HideDropDown();
                    }
                    f.InsightsMenu.Close();
                    f.ToolsMenu.Show(new Point(-30000, -30000)); Application.DoEvents(); saved += Save("menu-tools", f.ToolsMenu); f.ToolsMenu.Close();
                    saved += Menus(f, tracker);
                }
                if (Want("glance")) using (var gl = new GlanceForm(svc, tracker, f, null)) { gl.Location = new Point(-30000, -30000); gl.Show(); Application.DoEvents(); saved += Save("glance", gl); gl.Close(); }
                if (Want("card") || Want("progress"))
                {
                    // Progress is a page of the main window
                    f.ShowProgress(); Application.DoEvents(); f.ProgressView.Fill(); Application.DoEvents();
                    saved += Save("progress", f);
                    if (Want("card")) { saved++; using (Bitmap cb = f.ProgressView.CardPanel.Render()) Write("card", cb); }
                    // scrolled into the badges: the rewards and quests are out of the way
                    if (Want("progress-badges")) { f.ProgressView.ScrollPage(f.ProgressView.FoldHeight + Theme.Px(60)); Application.DoEvents(); saved += Save("progress-badges", f); }
                    f.HideProgress(); Application.DoEvents();
                }
                if (Want("grid"))
                    using (var gf = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false,
                                               Location = new Point(-30000, -30000), Size = new Size(Theme.Px(640), Theme.Px(900)) })
                    {
                        var g = new BadgeGrid { Dock = DockStyle.Fill };
                        gf.Controls.Add(g); gf.Show(); g.SetBadges(svc.GetGame().Badges, svc.Today); Application.DoEvents();
                        saved += Save("grid-top", gf);
                        g.ScrollOffset = g.SectionTop("Secret"); Application.DoEvents(); saved += Save("grid-secret", gf);
                        g.ScrollOffset = int.MaxValue; Application.DoEvents(); saved += Save("grid-bottom", gf);
                    }
                if (Want("confetti"))
                    using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, f.ClientSize.Width, f.ClientSize.Height), 3)) { IntPtr h = cf.Handle; for (int k = 0; k < 30; k++) cf.Step(); saved += Save("confetti", cf); }   // not shown: shown, its clock runs and the frame depends on timing
                if (Want("confetti"))
                    using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, f.ClientSize.Width, f.ClientSize.Height), 3))
                    {
                        // the card for a level-up and the badges the data earned last, worded by the game
                        GameState gs = svc.GetGame();
                        var news = new List<GameEvent> { new GameEvent { Kind = "level", Level = gs.Level, Title = "Level up! You're level " + gs.Level, Text = Game.Num(gs.XpToNext) + " XP to level " + (gs.Level + 1) + "." } };
                        List<Badge> last = Game.RecentBadges(gs.Badges, 8);
                        Badge tiered = last.Find(b => b.Tier != Game.SpecialTier);   // first, for its lines about tiers
                        if (tiered != null) { last.Remove(tiered); last.Insert(0, tiered); }
                        foreach (Badge b in last.GetRange(0, Math.Min(3, last.Count))) news.Add(Game.BadgeEvent(b, gs.Badges));
                        cf.SetNews(news);
                        IntPtr h = cf.Handle; for (int k = 0; k < 60; k++) cf.Step(); saved += Save("confetti-news", cf);
                    }
                if (Want("main-pastday")) { f.ShowDay(today.AddDays(-2)); Application.DoEvents(); saved += Save("main-pastday", f); f.PickRange("today"); Application.DoEvents(); }
                if (Want("main-7days")) { f.PickRange("7"); Application.DoEvents(); saved += Save("main-7days", f); f.PickRange("today"); Application.DoEvents(); }
                if (Want("main-alltime")) { f.PickRange("all"); Application.DoEvents(); saved += Save("main-alltime", f); f.PickRange("today"); Application.DoEvents(); }
                if (Want("main-update"))
                {
                    // a made-up newer version, signed with a throwaway key: the rail shows "Update"
                    string shipped = Updates.PublicKey;
                    using (var key = new System.Security.Cryptography.RSACryptoServiceProvider(2048))
                    try
                    {
                        key.PersistKeyInCsp = false;
                        Updates.PublicKey = key.ToXmlString(false);
                        string m = Updates.Manifest("2999.1.1", new string('a', 64));
                        svc.TakeManifest(m, Convert.ToBase64String(key.SignHash(Updates.SignedHash(Updates.Parse(m)), System.Security.Cryptography.CryptoConfig.MapNameToOID("SHA256"))));
                        f.RefreshAll(false, true); Application.DoEvents(); saved += Save("main-update", f);
                    }
                    finally { Updates.PublicKey = shipped; svc.TakeManifest("", null); f.RefreshAll(false, true); Application.DoEvents(); }
                }
                if (Want("main-categories"))
                {
                    f.SetGrouping(true); Application.DoEvents(); saved += Save("main-categories", f);
                    using (ContextMenuStrip m = f.BuildCategoryMenu("cat:Work"))
                    {
                        m.Show(new Point(-30000, -30000)); Application.DoEvents(); saved += Save("menu-category", m);
                        var app = (ToolStripMenuItem)m.Items[2];
                        app.ShowDropDown(); Application.DoEvents(); saved += Save("menu-category-app", app.DropDown); app.HideDropDown();
                        m.Close();
                    }
                    f.SetGrouping(false); Application.DoEvents();
                }
                var dialogs = new List<KeyValuePair<string, Func<Form>>>
                {
                    new KeyValuePair<string, Func<Form>>("dlg-app", () => new AppDialog(f, "code.exe")),
                    new KeyValuePair<string, Func<Form>>("dlg-category", () => new CategoryDialog(f, "cat:Work")),
                    new KeyValuePair<string, Func<Form>>("dlg-category-games", () => new CategoryDialog(f, "cat:Games")),   // in a colour that isn't the accent's
                    new KeyValuePair<string, Func<Form>>("dlg-welcome", () => new WelcomeDialog(f)),
                    new KeyValuePair<string, Func<Form>>("dlg-reports-day", () => new ReportDialog(f, "day", today)),
                };
                foreach (CatalogEntry ce in DialogCatalog.All)   // every catalog dialog is "dlg-<id>"
                {
                    CatalogEntry e = ce;
                    if (e.Make != null && e.Shot) dialogs.Add(new KeyValuePair<string, Func<Form>>("dlg-" + e.Id, () => e.Make(f)));
                }
                foreach (var kv in dialogs)
                {
                    if (!Want(kv.Key)) continue;
                    using (Form dlg = kv.Value())
                    {
                        // dialogs are pages of the main window; only the first-run welcome is a window of its own
                        if (dlg is WelcomeDialog) { dlg.ShowInTaskbar = false; dlg.Location = new Point(-30000, -30000); dlg.Show(f); Application.DoEvents(); saved += Save(kv.Key, dlg); }
                        else { f.ShowDialogPage(dlg); Application.DoEvents(); saved += Save(kv.Key, f); }
                        dlg.Close(); Application.DoEvents();
                    }
                }
                string[] tabs = { "dlg-settings", "dlg-settings-display", "dlg-settings-notifications", "dlg-settings-general", "dlg-settings-data" };
                if (Array.Exists(tabs, t => Want(t)))
                    using (var sd = new SettingsDialog(f))   // one window, turned to each tab: Settings is the slowest page to build
                    {
                        if (fixedText) sd.VersionLabel.Text = "Time Tracker 2000.1.1";
                        f.ShowDialogPage(sd);
                        for (int i = 0; i < tabs.Length; i++) { sd.ShowTab(i); Application.DoEvents(); saved += Save(tabs[i], f); }
                        sd.Close(); Application.DoEvents();
                    }
                if (Want("dlg-trends-apps"))
                    using (var td = new TrendsDialog(f))
                    {
                        f.ShowDialogPage(td);
                        td.Pick(true, 2); Application.DoEvents();
                        saved += Save("dlg-trends-apps", f); td.Close(); Application.DoEvents();
                    }
                if (Want("dlg-phone-on") || Want("dlg-phone-code")) saved += Phone(f, svc);
                if (Want("msg-delete") || Want("msg-info"))
                {
                    // the message card, with the darkened window behind it
                    PageFade.Under = (w, r) => { using (Bitmap b = Client(w)) return b.Clone(r, b.PixelFormat); };
                    try
                    {
                        saved += Ask(f, "msg-delete", "Delete ALL recorded time for VS Code?\n\n" + UsageNote, "Delete data", MessageBoxButtons.YesNo, "Delete", "Cancel");
                        saved += Ask(f, "msg-info", "Today's backup is saved.", "Time Tracker", MessageBoxButtons.OK, null, null);
                    }
                    finally { PageFade.Under = PageFade.FromWindow; }
                }
                saved += InUse(f, svc, data + "-copy");
                if (Want("dlg-input-used")) saved += Input(f, store, d);   // last: the counts stay
                f.AllowClose = true;
            }
            if (Want("setup") || (_only != null && Array.IndexOf(_only, "motion-setup") >= 0))
            {
                saved += Setup(data + "-setup", today);
            }
            if (Want("main-early")) saved += Early(data + "-early", today);
            if (Want("empty") || (_only != null && Array.Exists(_only, o => o.StartsWith("empty-")))) saved += Empty(data + "-empty", today);
            Console.WriteLine(theme + " " + scale + "%: " + saved + " PNGs in " + _out);
            return 0;
        }
        catch (Exception ex) { Console.WriteLine(theme + " " + scale + "%: failed: " + ex); return 1; }
        finally
        {
            try { Directory.Delete(data, true); } catch { }
            try { Directory.Delete(data + "-early", true); } catch { }
            try { Directory.Delete(data + "-copy", true); } catch { }
            try { Directory.Delete(data + "-empty", true); } catch { }
        }
    }

    /// <summary>The menus that come up at the mouse, everything a menu can hold (menu-states), and an open drop-down list, which is a window
    /// of Windows' own: its rows as they are painted into it.</summary>
    static int Menus(MainForm f, Tracker tracker)
    {
        int saved = 0;
        Func<string, ContextMenuStrip, int, int> shot = (name, m, pick) =>
        {
            m.Show(new Point(-30000, -30000)); Application.DoEvents();
            if (pick >= 0) { m.Items[pick].Select(); Application.DoEvents(); }
            int n = Save(name, m);
            m.Close();
            return n;
        };
        foreach (ToolStripItem it in f.RowMenu.Items) if (it.Text == "Spicy") it.Visible = false;   // off, as it is by default
        saved += shot("menu-row", f.RowMenu, 0);
        using (ContextMenuStrip m = UI.PauseMenu(tracker, delegate { })) saved += shot("menu-pause", m, -1);
        var tray = typeof(MainForm).Assembly.GetType("TimeTracker.Program").GetMethod("TrayMenu");
        using (var m = (ContextMenuStrip)tray.Invoke(null, new object[] { tracker })) saved += shot("menu-tray", m, -1);
        using (ContextMenuStrip m = UI.MakeMenu())
        {
            ToolStripMenuItem more = UI.MenuItem("One with a menu", null), ticked = UI.MenuItem("One that is ticked", null, true);
            UI.Submenu(more).Add(UI.MenuItem("In it", null));
            ticked.Checked = true;
            m.Items.AddRange(new ToolStripItem[] { UI.MenuHead("A heading"), UI.MenuLine(), UI.MenuItem("An item", null), UI.MenuItem("Under the mouse", null), more, ticked, UI.MenuLine(), UI.MenuHead("A line to read", false) });
            saved += shot("menu-states", m, 3);
        }
        using (var c = new ThemedCombo { DropDownStyle = ComboBoxStyle.DropDownList })
        using (var list = new Panel { Size = new Size(Theme.Px(180), 4 * c.ItemHeight) })
        {
            c.Items.AddRange(new object[] { "15 minutes", "25 minutes", "45 minutes", "An hour" });
            c.SelectedIndex = 1;
            list.Paint += (o, e) => { for (int i = 0; i < c.Items.Count; i++) c.PaintRow(e.Graphics, new Rectangle(0, i * c.ItemHeight, list.Width, c.ItemHeight), i, i == 2); };
            saved += Save("menu-list", list);
        }
        return saved;
    }

    /// <summary>The Tools pages once they are used: a few limits and rules, a focus session that runs, the extra backup copy on. Those last
    /// two show the clock and a path, so not in the pictures that are compared.</summary>
    static int InUse(MainForm f, Service svc, string dir)
    {
        int saved = 0;
        Action<string, Form> shot = (name, p) => { using (p) { f.ShowDialogPage(p); Application.DoEvents(); saved += Save(name, f); p.Close(); Application.DoEvents(); } };
        if (Want("dlg-limits-set"))
        {
            svc.SetLimit("cat:Games", "2h"); svc.SetLimit("cat:Games", "4h", LimitScope.Weekends); svc.SetLimit("site:YouTube", "45m"); svc.SetLimit("discord.exe", "1h");
            shot("dlg-limits-set", new LimitsDialog(f));
        }
        if (Want("dlg-rules-set"))
        {
            svc.AddRule("YouTube", "chrome.exe", "Entertainment"); svc.AddRule("Jira", "", "Work"); svc.AddRule("Weekly planning", "", "Work");
            shot("dlg-rules-set", new RulesDialog(f));
        }
        if (_clientOnly) return saved;
        if (Want("dlg-focus-on"))
        {
            svc.StartFocus(25, new List<string> { "Games" }, DateTime.Now);
            shot("dlg-focus-on", new FocusDialog(f));
            svc.StopFocus(DateTime.Now);
        }
        if (Want("dlg-backups-on"))
        {
            string copy = Path.Combine(dir, "A folder with a long name", "and one more in it", "Backups");
            Directory.CreateDirectory(copy);
            svc.SetBackupCopy(copy); svc.BackupNow(svc.Today);
            shot("dlg-backups-on", new BackupsDialog(f));
            svc.SetBackupCopy("");
        }
        return saved;
    }

    /// <summary>Insights > Keyboard & mouse on a day with counts: letters by how common they are in English, clicks in two clouds.</summary>
    static int Input(MainForm f, UsageStore store, string d)
    {
        const string common = "ETAOINSHRDLCUMWFGYPBVKJXQZ";
        for (int i = 0; i < common.Length; i++) store.AddStat(d, StatKeys.Of(StatKeys.KeyCode, ((int)common[i]).ToString()), 30 * (26 - i));
        foreach (int vk in new[] { 0x20, 0x08, 0x0D, 0xA2, 0xA0 }) store.AddStat(d, StatKeys.Of(StatKeys.KeyCode, vk.ToString()), vk == 0x20 ? 1500 : 400);
        store.AddStat(d, StatKeys.Keys, 13000); store.AddStat(d, StatKeys.LeftClicks, 1900); store.AddStat(d, StatKeys.Scrolls, 5200); store.AddStat(d, StatKeys.MouseMm, 412000);
        for (int y = 0; y < InputAggregator.GridH; y++)
            for (int x = 0; x < InputAggregator.GridW; x++)
            {
                double fx = x / (double)InputAggregator.GridW, fy = y / (double)InputAggregator.GridH;
                double n = 60 * Math.Exp(-60 * ((fx - 0.6) * (fx - 0.6) + (fy - 0.45) * (fy - 0.45))) + 30 * Math.Exp(-90 * ((fx - 0.05) * (fx - 0.05) + (fy - 0.1) * (fy - 0.1)));
                if (n >= 1) store.AddStat(d, StatKeys.Of(StatKeys.Heat, (y * InputAggregator.GridW + x).ToString()), Math.Round(n));
            }
        object[] apps = { "code.exe", 6100, 420, "slack.exe", 2907, 210, "discord.exe", 2591, 640, "chrome.exe", 1300, 560, "explorer.exe", 0, 70 };
        for (int i = 0; i < apps.Length; i += 3)
        {
            if ((int)apps[i + 1] > 0) store.AddStat(d, StatKeys.Of(StatKeys.AppKeys, (string)apps[i]), (int)apps[i + 1]);
            store.AddStat(d, StatKeys.Of(StatKeys.AppClicks, (string)apps[i]), (int)apps[i + 2]);
        }
        f.RefreshAll(false, false); f.Open("input"); Application.DoEvents();   // the quest in the header sees these keys now, not whenever the window next looks
        int saved = Save("dlg-input-used", f);
        f.ClosePages(); Application.DoEvents();
        return saved;
    }

    const string UsageNote = "A \"before delete\" copy is saved first: Settings > Data > Backups can bring it back.";

    static int Ask(MainForm f, string name, string text, string title, MessageBoxButtons buttons, string yes, string no)
    {
        if (!Want(name)) return 0;
        using (MsgCard c = MsgCard.Over(f, text, title, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button2, yes, no)) { c.Show(f); Application.DoEvents(); return Save(name, c); }
    }

    /// <summary>The inside of a window, without its frame.</summary>
    static Bitmap Client(Form f)
    {
        Point o = f.PointToScreen(Point.Empty);
        using (var b = new Bitmap(f.Width, f.Height))
        {
            f.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
            return b.Clone(new Rectangle(o.X - f.Left, o.Y - f.Top, f.ClientSize.Width, f.ClientSize.Height), b.PixelFormat);
        }
    }

    /// <summary>Tools > Phone while it is on, before and after "Show code": the vectors' key, token and code, so it is always the same one.</summary>
    static int Phone(MainForm f, Service svc)
    {
        int saved = 0, next = 0, minutes = 14;
        svc.PhoneRandom = n => { var b = new byte[n]; for (int i = 0; i < n; i++) b[i] = (byte)next++; return b; };   // 00.. 1f, 20.. 3f, 40.. 4f
        PhoneLink.Now = () => svc.PhoneSync(svc.Clock(), q => PhoneLink.Send(PhoneLink.Relay, q));
        svc.PhonePair();
        do svc.PhoneSync(svc.Clock().AddMinutes(-minutes), q => PhoneLink.Send(PhoneLink.Relay, q)); while (--minutes > 1);   // every month has gone up
        using (var pd = new PhoneDialog(f))
        {
            f.ShowDialogPage(pd); Application.DoEvents(); saved += Save("dlg-phone-on", f);
            foreach (Control c in pd.Pair.Controls) if (c.Text == "Show code") ((Button)c).PerformClick();
            if (pd.ShownLink == null) throw new Exception("no code on the page");
            Application.DoEvents(); saved += Save("dlg-phone-code", f);
            pd.Close(); Application.DoEvents();
        }
        return saved;
    }

    /// <summary>The setup's pages, installing into a temp folder: no registry, no real shortcuts, nothing started.</summary>
    static int Setup(string dir, DateTime today)
    {
        int saved = 0;
        var p = new SetupPaths { Source = typeof(Installer).Assembly.Location, AppDir = Path.Combine(dir, "app"), Desktop = Path.Combine(dir, "desktop"),
                                 StartMenu = Path.Combine(dir, "start"), DataDir = Path.Combine(dir, "data"), Real = false, Today = today };
        Func<string, bool> bin = Installer.Recycle;
        Func<string, string, string, SetupWizard> open = (mode, installed, version) =>   // made-up versions: the real one changes with every release
        {
            p.Installed = installed; p.Version = version;
            var w = new SetupWizard(p, mode) { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ShowInTaskbar = false, Start = delegate { } };
            w.Show(); Application.DoEvents();
            return w;
        };
        Action<SetupWizard, Button, string> press = (w, b, page) =>
        {
            b.PerformClick();
            for (int i = 0; i < 500 && w.Page != page; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
            if (w.Page != page) throw new Exception("the setup is on its page " + w.Page + ", not " + page);
        };
        try
        {
            Directory.CreateDirectory(p.Desktop);
            Installer.Recycle = d => { Directory.Delete(d, true); return true; };
            // tools.bat site: the web page shows the setup with its real version, in a frame of the page's own
            string shown = "2026.12.20.4";
            if (Environment.GetEnvironmentVariable("TIMETRACKER_SHOTS") == "site")
            {
                shown = System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(Installer).Assembly.Location).ProductVersion;
                _clientOnly = true;
            }
            using (SetupWizard w = open("install", null, shown))
            {
                if (_only != null && Array.IndexOf(_only, "motion-setup") >= 0)   // only when asked for: a few hundred pictures
                {
                    w.Location = new Point(-30000, -30000);
                    saved += Film(w, "motion-setup", (play, click) =>
                    {
                        click(w.Desktop, w.Desktop.Width / 2, w.Desktop.Height / 2, () => w.Desktop.Flip());
                        click(w.Desktop, w.Desktop.Width / 2, w.Desktop.Height / 2, () => w.Desktop.Flip());
                        _until = () => w.Page != "ready";
                        click(w.Primary, w.Primary.Width / 2, w.Primary.Height / 2, null);
                    });
                    return saved;
                }
                saved += Save("setup-install", w);
                press(w, w.Primary, "ready"); saved += Save("setup-ready", w);
            }
            using (SetupWizard w = open("install", "2026.12.20.4", "2026.12.20.4")) saved += Save("setup-installed", w);
            var st = new UsageStore(p.DataDir);
            for (int i = 0; i < 40; i++) st.AddUsage(Fmt.Iso(today.AddDays(-i)), 9, "code.exe", "", 600);
            st.Save();
            using (SetupWizard w = open("install", "2026.12.20.4", "2026.12.20.7"))
            {
                saved += Save("setup-update", w);
                press(w, w.Primary, "ready"); saved += Save("setup-updated", w);
                w.Broke(new Exception("There is not enough space on the disk.")); Application.DoEvents(); saved += Save("setup-failed", w);
            }
            using (SetupWizard w = open("uninstall", "2026.12.20.7", "2026.12.20.7"))
            {
                saved += Save("setup-remove", w);
                press(w, w.Primary, "removed"); saved += Save("setup-removed", w);
            }
            // with the phone view on, its online copy goes along
            Installer.Install(p, false, false);
            var paired = new Service(st, new Tracker(st, () => new Sample("code.exe", null, "x", 0), null, 1.0), () => today.AddHours(12));
            paired.PhoneProtect = WinPlatform.Protect; paired.PhoneUnprotect = WinPlatform.Unprotect; paired.PhoneMaySend = true;
            paired.PhonePair();
            using (SetupWizard w = open("uninstall", "2026.12.20.7", "2026.12.20.7"))
            {
                w.DeleteData.Flip();
                press(w, w.Primary, "removed"); saved += Save("setup-removed-phone", w);
            }
        }
        finally { Installer.Recycle = bin; try { Directory.Delete(dir, true); } catch { } }
        return saved;
    }

    static Bitmap Grab(Control c)
    {
        Form f = c as Form;
        // look.cs: no focus outline, which shows only when the window happened to get the keyboard focus
        if (_clientOnly && f != null) { f.ActiveControl = null; Application.DoEvents(); }
        var b = new Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height));
        c.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
        if (!_clientOnly || f == null || f.FormBorderStyle == FormBorderStyle.None) return b;
        // the frame is drawn active or inactive depending on which window has the focus: not the same twice
        Point o = f.PointToScreen(Point.Empty);
        var r = new Rectangle(o.X - f.Left, o.Y - f.Top, f.ClientSize.Width, f.ClientSize.Height);
        r.Intersect(new Rectangle(0, 0, b.Width, b.Height));
        if (r.Width < 1 || r.Height < 1) return b;
        Bitmap inside = b.Clone(r, b.PixelFormat);
        b.Dispose();
        return inside;
    }

    /// <summary>Everything that moves, one after the other, as pictures of 1/60 second in motion\, with motion\frames.txt
    /// (how long each stays) for: ffmpeg -f concat -i frames.txt -vf "fps=60,crop=trunc(iw/2)*2:trunc(ih/2)*2" -pix_fmt yuv420p motion.mp4</summary>
    static int Film(Form f, string name, Action<Action<Action>, Action<Control, int, int, Action>> script)
    {
        string dir = Path.Combine(_out, name);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        var list = new List<string>();
        double t = 0; int n = 0;
        _tip = null; _until = null;
        Point inside = f.PointToScreen(Point.Empty);
        inside = new Point(inside.X - f.Left, inside.Y - f.Top);
        Action<double> frame = seconds =>
        {
            using (var whole = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(whole, new Rectangle(0, 0, f.Width, f.Height));
                using (Bitmap b = whole.Clone(new Rectangle(inside, f.ClientSize), whole.PixelFormat))
                {
                    Point o = f.PointToScreen(Point.Empty);
                    if (PageFade.Current != null) Lay(b, PageFade.Current, PageFade.Current.Left - o.X, PageFade.Current.Top - o.Y);
                    if (_tip != null && !_tip.IsDisposed) Lay(b, _tip, _tip.Left + _tipAt.X, _tip.Top + _tipAt.Y);
                    b.Save(Path.Combine(dir, n.ToString("0000") + ".png"), ImageFormat.Png);
                }
            }
            list.Add("file '" + n.ToString("0000") + ".png'"); list.Add("duration " + seconds.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture));
            n++;
        };
        // one thing happens, moves, and stays a moment
        Action<Action> play = what =>
        {
            what(); Application.DoEvents();
            for (Motion.Tick(); Motion.Count > 0 || (_until != null && _until()); Motion.Tick()) { frame(1 / 60.0); t += 1 / 60.0; Application.DoEvents(); }
            Application.DoEvents();
            frame(0.7);
        };
        PageFade.Picture = (w, r) =>
        {
            using (var whole = new Bitmap(w.Width, w.Height))
            {
                w.DrawToBitmap(whole, new Rectangle(0, 0, w.Width, w.Height));
                return whole.Clone(new Rectangle(inside.X + r.X, inside.Y + r.Y, r.Width, r.Height), whole.PixelFormat);
            }
        };
        // painted once before: a bar that fills up starts at its first paint, which on the hidden desktop is this one
        PageFade.Under = (w, r) => { PageFade.Picture(w, r).Dispose(); Motion.Settle(w); return PageFade.Picture(w, r); };
        Func<Control, bool> over = HoverTip.Over;
        Theme.Animate = true; Motion.Clock = () => t; HoverTip.Live = true; HoverTip.Over = c => true;
        try
        {
            frame(0.7);
            // a click, as long as a real one (a Button clicks itself when the mouse goes up, other controls are told what to do)
            Action<Control, int, int, Action> click = (c, x, y, does) =>
            {
                Raise(c, "OnMouseEnter", EventArgs.Empty);
                Raise(c, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
                Application.DoEvents(); Motion.Tick();
                for (int i = 0; i < 6; i++) { frame(1 / 60.0); t += 1 / 60.0; Motion.Tick(); Application.DoEvents(); }
                Raise(c, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
                play(() => { if (does != null) does(); });
                if (!c.IsDisposed) Raise(c, "OnMouseLeave", EventArgs.Empty);
            };
            script(play, click);
        }
        finally { Theme.Animate = false; Motion.Clock = Motion.Real; HoverTip.Live = false; HoverTip.Over = over; PageFade.Picture = PageFade.FromScreen; PageFade.Under = PageFade.FromWindow; }
        list.Add(list[list.Count - 2]);   // ffmpeg wants the last one twice
        File.WriteAllLines(Path.Combine(dir, "frames.txt"), list.ToArray());
        return n;
    }

    static Form _tip; static Point _tipAt;   // the hover card's window, and how far it is from where the picture has it
    static Func<bool> _until;                // what the film waits for besides everything standing still

    static int Moves(MainForm f)
    {
        return Film(f, "motion", (play, click) =>
        {
            var range = (Segmented)Find(f, c => c is Segmented);
            click(range, (int)(range.Width * 0.38), range.Height / 2, null);
            click(range, (int)(range.Width * 0.15), range.Height / 2, null);
            Point at = Point.Empty;
            for (int x = 0; x < f.Chart.Width && at.IsEmpty; x += 2) { MoveOver(f.Chart, x, f.Chart.Height / 2); if (HoverTip.TextOn(f.Chart).StartsWith("3:00")) at = new Point(x + 4, f.Chart.Height / 2); }
            HoverText card = HoverTip.CardOn(f.Chart);
            play(() =>
            {
                HoverTip.Now(f.Chart, card); _tip = HoverTip.Window;
                Size size = HoverTip.SizeOf(card);
                Point real = HoverTip.Place(size, Cursor.Position, Screen.FromPoint(Cursor.Position).WorkingArea).Location;
                Point want = HoverTip.Place(size, f.PointToClient(f.Chart.PointToScreen(at)), f.ClientRectangle).Location;
                _tipAt = new Point(want.X - real.X, want.Y - real.Y);
            });
            play(() => MoveOver(f.Chart, -1, 0));
            var rail = (RailButton)Find(f, c => c is RailButton && c.Text == "Progress");
            click(rail, rail.Width / 2, Theme.Px(16), null);
            Control look = Find(f, c => c is RoundButton && c.Text == "Customise");
            click(look, look.Width / 4, look.Height / 2, null);
            Control back = Find(f, c => c is RoundButton && ((RoundButton)c).Arrow == Arrow.Left || c is RoundButton && ((RoundButton)c).Icon == "arrow_back");
            if (back != null) click(back, back.Width / 2, back.Height / 2, null);
            play(() => f.Open("calendar"));
            play(() => f.ClosePages());
            string app = ((AppRow)f.ListControl.Items[0].Tag).Exe;
            play(() => f.OpenApp(app));
            play(() => f.ClosePages());
            play(() => f.SetChartFolded(true));
            play(() => f.SetChartFolded(false));
            Control pause = Find(f, c => c is Toggle);
            click(pause, pause.Width / 4, pause.Height / 2, () => f.FlipPause());
            click(pause, pause.Width * 3 / 4, pause.Height / 2, () => f.FlipPause());
        });
    }

    static void Raise(Control c, string what, EventArgs e)
    {
        c.GetType().GetMethod(what, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(c, new object[] { e });
    }

    /// <summary>The first control that can be seen and fits.</summary>
    static Control Find(Control inside, Predicate<Control> fits)
    {
        foreach (Control c in inside.Controls)
        {
            if (!c.Visible) continue;
            Control found = fits(c) ? c : Find(c, fits);
            if (found != null) return found;
        }
        return null;
    }

    /// <summary>A window that lies over the main one, as solid as it is.</summary>
    static void Lay(Bitmap b, Form w, int x, int y)
    {
        using (var p = new Bitmap(w.Width, w.Height))
        {
            w.DrawToBitmap(p, new Rectangle(0, 0, p.Width, p.Height));
            using (Graphics g = Graphics.FromImage(b))
            using (var a = new ImageAttributes())
            {
                a.SetColorMatrix(new ColorMatrix { Matrix33 = (float)Motion.SolidOf(w) });
                g.DrawImage(p, new Rectangle(x, y, p.Width, p.Height), 0, 0, p.Width, p.Height, GraphicsUnit.Pixel, a);
            }
        }
    }

    static void MoveOver(Control c, int x, int y)
    {
        typeof(Control).GetMethod("OnMouseMove", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                       .Invoke(c, new object[] { new MouseEventArgs(MouseButtons.None, 0, x, y, 0) });
    }

    /// <summary>A hover card on a picture. Windows rounds its window and draws the edge; here that is done by hand.</summary>
    static Rectangle Card(Bitmap b, HoverText t, Point mouse)
    {
        Rectangle r = HoverTip.Place(HoverTip.SizeOf(t), mouse, new Rectangle(0, 0, b.Width, b.Height));
        using (var on = new Label())
        using (var card = new Bitmap(r.Width, r.Height))
        {
            // the real window's picture: text painted straight on a bitmap gets dark edges
            HoverTip.Live = true;
            try { HoverTip.Now(on, t); HoverTip.Window.DrawToBitmap(card, new Rectangle(Point.Empty, r.Size)); HoverTip.Off(on); }
            finally { HoverTip.Live = false; }
            using (Graphics g = Graphics.FromImage(b))
            using (var br = new TextureBrush(card))
            using (var path = HeroPanel.Rounded(new RectangleF(0, 0, r.Width - 1, r.Height - 1), 8 * Theme.S / Theme.Zoom))
            using (var pen = new Pen(HoverTip.Edge))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TranslateTransform(r.X, r.Y);
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }
        }
        return r;
    }

    /// <summary>Hover cards of every kind under each other, on the colour of the pages.</summary>
    static Bitmap Cards(MainForm f, Service svc)
    {
        GameState s = svc.GetGame();
        var all = new List<HoverText>
        {
            new HoverText("Hide the hourly chart to see more apps"),
            HoverText.Of(GamePaint.StreakTip(s)), HoverText.Of(GamePaint.LevelTip(s)), HoverText.Of(GamePaint.QuestTip(s))
        };
        var strip = new CalendarStrip { Size = new Size(Theme.Px(640), CalendarStrip.HeightFor(Theme.Px(640))), CategoryColor = f.CategoryColor };
        strip.SetData(svc.GetCalendar(svc.Today.Year), 0);
        Rectangle day = strip.CellRect(svc.Today.AddDays(-1));
        all.Add(strip.TipAt(new Point(day.Left + day.Width / 2, day.Top + day.Height / 2)));
        var badges = new List<Badge>(s.Badges);
        string family = Game.RecentBadges(badges, 8).Find(b => b.Tier != Game.SpecialTier).Family;
        all.Add(HoverText.Of(BadgeGrid.FamilyTip(BadgeGrid.Group(badges.FindAll(b => b.Family == family))[0], svc.Today)));
        f.ShowProgress(); Application.DoEvents();
        all.Add(HoverText.Of(f.ProgressView.XpDetails));
        f.HideProgress(); Application.DoEvents();
        int gap = Theme.Px(14), h = gap;
        foreach (HoverText t in all) h += HoverTip.SizeOf(t).Height + gap;
        var bmp = new Bitmap(Theme.Px(400), h);
        using (Graphics g = Graphics.FromImage(bmp)) g.Clear(Theme.Bg);
        int y = gap;
        foreach (HoverText t in all) y = Card(bmp, t, new Point(gap - Theme.Px(12), y - Theme.Px(22))).Bottom + gap;
        return bmp;
    }

    static int Save(string name, Control c)
    {
        if (!Want(name)) return 0;
        using (Bitmap b = Grab(c)) Write(name, b);
        return 1;
    }

    /// <summary>look.cs: asked before a picture is written; true = it is the same as the reference, so don't.</summary>
    internal static Func<string, Bitmap, bool> Unchanged = null;

    static void Write(string name, Bitmap b)
    {
        if (Unchanged != null && Unchanged(name, b)) return;
        b.Save(Path.Combine(_out, name + ".png"), ImageFormat.Png);
    }

    /// <summary>A few weeks of history (so the level, streak and badges show something) and a busy today.</summary>
    /// <summary>The main window on a day that is only two hours old: the chart is fitted to them.</summary>
    static int Early(string data, DateTime today)
    {
        var store = new UsageStore(data);
        string d = Fmt.Iso(today);
        store.AddUsage(d, 9, "code.exe", "", 2700); store.AddUsage(d, 10, "chrome.exe", "", 900); store.AddUsage(d, 10, "code.exe", "", 1200);
        store.AddSegment(d, "code.exe", 9.2 * 3600, 9.95 * 3600); store.AddSegment(d, "chrome.exe", 10 * 3600, 10.25 * 3600); store.AddSegment(d, "code.exe", 10.25 * 3600, 10.6 * 3600);
        var tracker = new Tracker(store, () => null, null, 1.0);
        var svc = new Service(store, tracker, () => today);
        svc.Clock = () => today.AddHours(10.6);
        using (var f = new MainForm(svc, tracker))
        {
            f.ShowInTaskbar = false; f.Location = new Point(-30000, -30000); f.Show(); Application.DoEvents();
            if (Environment.GetEnvironmentVariable("TIMETRACKER_SHOTS") == "narrow") f.Width = f.MinimumSize.Width;
            if (Environment.GetEnvironmentVariable("TIMETRACKER_SHOTS") == "wide") f.Size = Screen.PrimaryScreen.WorkingArea.Size;   // as large as a maximised window
            f.RefreshAll(true, false); Application.DoEvents();
            int n = Save("main-early", f);
            f.AllowClose = true;
            return n;
        }
    }

    /// <summary>"empty-<id>": the pages that say what they are for while nothing is in them yet, on a data folder with nothing in it.</summary>
    static int Empty(string data, DateTime today)
    {
        var store = new UsageStore(data);
        var tracker = new Tracker(store, () => null, null, 1.0);
        var svc = new Service(store, tracker, () => today);
        svc.Clock = () => today.AddHours(16);
        int saved = 0;
        using (var f = new MainForm(svc, tracker))
        {
            f.ShowInTaskbar = false; f.Location = new Point(-30000, -30000); f.Show(); Application.DoEvents();
            if (Environment.GetEnvironmentVariable("TIMETRACKER_SHOTS") == "narrow") f.Width = f.MinimumSize.Width;
            if (Environment.GetEnvironmentVariable("TIMETRACKER_SHOTS") == "wide") f.Size = Screen.PrimaryScreen.WorkingArea.Size;
            f.RefreshAll(true, false); Application.DoEvents();
            foreach (string id in new[] { "games", "breaks", "screens", "calls", "sites", "input", "search", "limits", "rules", "backups" })
            {
                if (!Want("empty-" + id)) continue;
                f.Open(id); Application.DoEvents(); saved += Save("empty-" + id, f);
                f.ClosePages(); Application.DoEvents();
            }
            f.AllowClose = true;
        }
        return saved;
    }

    static void FakeData(UsageStore store, DateTime today)
    {
        string d = Fmt.Iso(today);
        store.AddUsage(d, 6, "code.exe", "", 1500);
        store.AddUsage(d, 9, "code.exe", "", 3400); store.AddUsage(d, 10, "chrome.exe", "", 2400);
        store.AddUsage(d, 13, "discord.exe", "", 1200); store.AddUsage(d, 15, "code.exe", "", 3000);
        store.AddUsage(d, 15, "excel.exe", "", 600); store.AddUsage(d, 20, "eldenring.exe", "", 3600);
        store.AddUsage(d, 1, "eldenring.exe", "", 2400);   // 1 AM: still "today" with a 4 AM day start
        store.SetCategory("eldenring.exe", "Games");
        string[] more = { "spotify.exe", "slack.exe", "outlook.exe", "notepad.exe", "explorer.exe", "steam.exe", "obs64.exe", "teams.exe", "word.exe", "photoshop.exe" };
        for (int i = 0; i < more.Length; i++) store.AddUsage(d, 11 + i % 8, more[i], "", 1100 - i * 90);
        var rnd = new Random(7);
        for (int back = 2; back <= 45; back++)
        {
            if (back == 9 || back == 30 || back == 31) continue;   // missed days (a freeze covers one)
            string hd = Fmt.Iso(today.AddDays(-back));
            double work = 2.5 + rnd.NextDouble() * 3;
            for (int h = 0; h < Math.Ceiling(work); h++) store.AddUsage(hd, 9 + h, "code.exe", "", Math.Min(3600, work * 3600 - h * 3600));
            store.AddSegment(hd, "code.exe", 9 * 3600, 9 * 3600 + work * 3600);
            store.AddUsage(hd, 15, "chrome.exe", "", 1800 + rnd.Next(1800));
            if (back % 2 == 0) { store.AddUsage(hd, 20, "eldenring.exe", "", 3000 + rnd.Next(2400)); store.AddSegment(hd, "eldenring.exe", 20 * 3600, 21.2 * 3600); }
            if (back % 5 == 0) store.AddUsage(hd, 1, "eldenring.exe", "", 2000);
            store.AddStat(hd, "in.keys", 3000 + rnd.Next(4000));
        }
        // 13 months before that, changing slowly (more work, less browsing and gaming lately), so Trends, the calendar
        // and All time have a history to show
        var old = new Random(11);
        Action<string, int, string, double> hours = (day, hour, exe, secs) =>
        {
            for (int h = hour; secs > 0.5; h++) { store.AddUsage(day, h % 24, exe, "", Math.Min(3600, secs)); secs -= 3600; }
        };
        for (int back = 46; back <= 440; back++)
        {
            if (old.Next(7) == 0) continue;
            string hd = Fmt.Iso(today.AddDays(-back));
            double age = back / 440.0;   // 1 = the oldest day
            hours(hd, 9, "code.exe", (1.5 + 2.2 * (1 - age) + old.NextDouble()) * 3600);
            hours(hd, 15, "chrome.exe", (0.6 + 0.8 * age) * 3600 + old.Next(900));
            if (back % 2 == 0) hours(hd, 20, "eldenring.exe", (0.4 + 1.4 * age) * 3600 + old.Next(1200));
            if (back % 3 == 0) hours(hd, 13, "discord.exe", 900 + old.Next(900));
            if (back % 4 == 0) hours(hd, 18, "spotify.exe", 1200 + old.Next(1200));
        }
        store.AddFocus(new FocusRecord { Start = today.AddDays(-3).AddHours(10), Minutes = 25, Focused = 1500, Completed = true });
        store.EditSettings(x => { x.GameLevel = 1; x.QuestsFrom = Fmt.Iso(today); });   // today has the 2026-12 quests, the days before keep theirs
        string y = Fmt.Iso(today.AddDays(-1));
        store.AddUsage(y, 9, "code.exe", "", 3000); store.AddUsage(y, 10, "code.exe", "", 1000); store.AddUsage(y, 14, "discord.exe", "", 1800);
        store.AddUsage(y, 19, "eldenring.exe", "", 2400); store.AddUsage(y, 11, "chrome.exe", "", 2600);
        string[] sites = { "YouTube", "GitHub", "Stack Overflow", "Reddit", "Gmail", "Google Docs", "Wikipedia", "Amazon", "Twitch", "News", "Maps" };
        for (int i = 0; i < sites.Length; i++) store.AddStat(d, "site" + UsageStore.Sep + "chrome.exe" + UsageStore.Sep + sites[i], 900 - i * 75);
        store.AddStat(d, "doc" + UsageStore.Sep + "code.exe" + UsageStore.Sep + "Program.cs", 4000);
        store.AddStat(d, "doc" + UsageStore.Sep + "code.exe" + UsageStore.Sep + "MainForm.cs", 2500);
        store.AddStat(d, StatKeys.Of(StatKeys.Project, "code.exe", "TimeTracker"), 6500); store.AddStat(d, StatKeys.Of(StatKeys.Project, "rider64.exe", "TimeTracker"), 1200);
        store.AddStat(d, StatKeys.Of(StatKeys.Project, "code.exe", "website"), 2100); store.AddStat(d, StatKeys.Of(StatKeys.Project, "notepad++.exe", "notes"), 700);
        store.AddStat(d, StatKeys.Prefix(StatKeys.Screen) + "discord.exe", 5400); store.AddStat(d, StatKeys.Prefix(StatKeys.Screen) + "chrome.exe", 2300);
        store.AddStat(d, StatKeys.Of(StatKeys.Call, "discord.exe"), 3100); store.AddStat(d, StatKeys.Of(StatKeys.Call, "teams.exe"), 2700);
        store.AddStat(d, StatKeys.Of(StatKeys.Sound, "spotify.exe"), 7300); store.AddStat(d, StatKeys.Of(StatKeys.Sound, "chrome.exe"), 1200);
        store.AddSegment(d, "code.exe", 6 * 3600 + 600, 6 * 3600 + 2100);
        store.AddSegment(d, "code.exe", 9 * 3600, 10 * 3600); store.AddSegment(d, "chrome.exe", 10 * 3600, 10.7 * 3600);
        store.AddSegment(d, "discord.exe", 13 * 3600, 13.3 * 3600); store.AddSegment(d, "code.exe", 15 * 3600, 15.9 * 3600);
        store.AddSegment(d, "eldenring.exe", 20 * 3600, 21 * 3600); store.AddSegment(d, "eldenring.exe", 25 * 3600, 25.66 * 3600);
    }
}
