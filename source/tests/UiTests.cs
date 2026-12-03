using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using TimeTracker;

/// <summary>
/// Smoke tests for the Windows-only parts: Win32 calls, hand-drawn controls, the main window and every dialog.
/// Windows only (needs a desktop session, but never shows a window). Compiled against the whole app; see CLAUDE.md.
/// </summary>
static class UiTests
{
    static int passed, failed, skipped;

    /// <summary>A check this machine can't run (a screen too small for the window it needs): counted and named, not failed.</summary>
    static void Skip(string what, string why)
    {
        skipped++;
        Console.WriteLine("SKIP: " + what + " (" + why + ")");
    }

    static void Check(bool ok, string what)
    {
        if (ok) { passed++; return; }
        failed++;
        Console.WriteLine("FAIL: " + what);
    }

    static void Eq<V>(V expected, V actual, string what)
    {
        Check(EqualityComparer<V>.Default.Equals(expected, actual), what + " (expected " + expected + ", got " + actual + ")");
    }

    static void NoThrow(Action a, string what)
    {
        try { a(); passed++; }
        catch (Exception ex) { failed++; Console.WriteLine("FAIL: " + what + " threw " + ex.GetType().Name + ": " + ex.Message); }
    }

    static string NewDir()
    {
        string d = Path.Combine(Path.GetTempPath(), "tt-uitest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    /// <summary>Distinct colours in a bitmap (sampled), to tell "something was drawn" from a blank fill.</summary>
    static int Colours(Bitmap b)
    {
        var seen = new HashSet<int>();
        for (int y = 0; y < b.Height; y += 2)
            for (int x = 0; x < b.Width; x += 2) seen.Add(b.GetPixel(x, y).ToArgb());
        return seen.Count;
    }

    static bool HasColour(Bitmap b, Color c)
    {
        for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++) if (b.GetPixel(x, y).ToArgb() == c.ToArgb()) return true;
        return false;
    }

    static Bitmap Render(Control c, int w, int h)
    {
        c.Size = new Size(w, h);
        var bmp = new Bitmap(w, h);
        c.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
        return bmp;
    }

    static readonly HashSet<string> ran = new HashSet<string>();
    static void Run(Action test) { ran.Add(test.Method.Name); test(); }

    /// <summary>Fails for every parameterless static Test* method that nothing ran through Run: a new test can't
    /// silently not run.</summary>
    static void CheckAllRan(Type type)
    {
        foreach (var m in type.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            if (m.Name.StartsWith("Test", StringComparison.Ordinal) && m.GetParameters().Length == 0 && m.ReturnType == typeof(void) && !ran.Contains(m.Name))
            { failed++; Console.WriteLine("FAIL: " + m.Name + " is never run (call it with Run from Main)"); }
    }

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Theme.Init(false);
        Run(TestWin32);
        Run(TestControls);
        Run(TestMainFormAndDialogs);
        Run(TestReadOnlyWindow);
        Theme.Init(true);
        Run(TestControls);   // dark theme draws with different colours
        Run(TestScale);
        Theme.Init(false, 100);
        CheckAllRan(typeof(UiTests));
        Console.WriteLine((failed == 0 ? "ALL " + passed + " UI CHECKS PASSED" : failed + " FAILED, " + passed + " passed") + (skipped > 0 ? " (" + skipped + " skipped: screen too small)" : ""));
        Environment.Exit(failed == 0 ? 0 : 1);
    }

    // ------------------------------------------------------------------ Win32
    static void TestWin32()
    {
        double idle = WinPlatform.InputIdleSeconds();
        Check(idle >= 0 && !double.IsInfinity(idle) && !double.IsNaN(idle), "keyboard/mouse idle time is a real number");
        double all = WinPlatform.IdleSeconds();
        Check(all >= 0 && all <= idle + 1, "idle with controllers is never more than keyboard/mouse idle");

        Sample s = null;
        NoThrow(() => { s = WinPlatform.SampleForeground(); }, "sample the foreground window");
        if (s != null)
        {
            Check(s.Exe.Length > 0 && s.Exe == s.Exe.ToLowerInvariant(), "foreground exe is lower-case: " + s.Exe);
            Check(s.Path == null || Path.GetFileName(s.Path).ToLowerInvariant() == s.Exe, "exe matches its path");
            Check(s.Title != null, "title is never null");
        }

        string notepad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
        if (File.Exists(notepad))
        {
            string name = WinPlatform.Describe(notepad);
            Check(name.IndexOf("notepad", StringComparison.OrdinalIgnoreCase) >= 0, "friendly name from version info: " + name);
            using (Bitmap icon = WinPlatform.LoadIcon(notepad))
            {
                Check(icon != null && icon.Width == 32 && icon.Height == 32, "exe icon loads at 32x32");
                if (icon != null) Check(Colours(icon) > 2, "exe icon is not blank");
            }
        }
        Eq("My Tool", WinPlatform.Describe(@"C:\does-not-exist\my_tool.exe"), "missing exe falls back to its file name");
        Check(WinPlatform.LoadIcon(null) == null, "no path, no icon");
        Check(WinPlatform.LoadIcon(@"C:\does-not-exist\x.exe") == null, "missing exe, no icon");

        using (Icon app = AppIcon.Make(48)) Eq(48, app.Width, "app icon drawn at the size asked for");

        double mm = InputHooks.MmPerPixel();
        Check(mm > 0.05 && mm < 2, "pixel size in mm is plausible: " + mm);
        Check(!MediaDetect.AppIsPlaying("tt-no-such-app.exe"), "an app that isn't running plays no sound");
        Check(!MediaDetect.AppIsPlaying(null), "no exe, no sound");
        NoThrow(() => WinPlatform.AutostartEnabled(), "read the start-with-Windows setting");
    }

    // ------------------------------------------------------------------ controls
    static void TestControls()
    {
        Eq(Color.FromArgb(255, 0, 0).ToArgb(), Theme.Blend(Color.Red, Color.Blue, 1).ToArgb(), "blend t=1 is the first colour");
        Eq(Color.FromArgb(0, 0, 255).ToArgb(), Theme.Blend(Color.Red, Color.Blue, 0).ToArgb(), "blend t=0 is the second colour");
        Check(Theme.Px(100) >= (int)Math.Round(100 * Theme.Zoom), "Windows' DPI scale never shrinks below the size setting");

        Eq("1p", ChartControl.BucketLabel("hour", "13", true), "short hour label");
        Eq("12 AM", ChartControl.BucketLabel("hour", "0", false), "long hour label");
        Check(ChartControl.BucketLabel("week", "2026-11-30", false).StartsWith("Week of "), "week label");

        // toggle: setting Checked raises the event once, SetSilently doesn't
        var t = new Toggle();
        int raised = 0;
        t.CheckedChanged += delegate { raised++; };
        t.Checked = true; t.Checked = true;
        Eq(1, raised, "toggle raises CheckedChanged once per change");
        t.SetSilently(false);
        Check(!t.Checked && raised == 1, "SetSilently changes without the event");
        using (Bitmap b = Render(t, Theme.Px(42), Theme.Px(22))) Check(Colours(b) > 1, "toggle draws");

        // chart: a stacked bar in the first series colour
        var sum = new Summary { Kind = "hour", Start = "2026-12-02", End = "2026-12-02" };
        for (int h = 0; h < 24; h++) sum.Buckets.Add(new Bucket { Key = h.ToString() });
        sum.Buckets[10].Apps["code.exe"] = 3000; sum.Buckets[10].Total = 3000;
        sum.Buckets[14].Apps["chrome.exe"] = 1800; sum.Buckets[14].Total = 1800;
        sum.Total = 4800;
        var chart = new ChartControl();
        chart.SetData(sum, new Dictionary<string, int> { { "code.exe", 0 }, { "chrome.exe", 1 } });
        using (Bitmap b = Render(chart, 700, 220))
        {
            Check(HasColour(b, Theme.Series[0]), "chart draws the first app in series colour 1");
            Check(HasColour(b, Theme.Series[1]), "chart draws the second app in series colour 2");
        }
        // night hours: shaded, and the night bars are drawn narrower than the day bars
        sum.Buckets[2].Apps["code.exe"] = 1200; sum.Buckets[2].Total = 1200;   // 2 AM
        chart.Axis = new HourAxis(0, 0, 8);
        chart.SetData(sum, new Dictionary<string, int> { { "code.exe", 0 }, { "chrome.exe", 1 } });
        using (Bitmap b = Render(chart, 700, 220))
        {
            Check(HasColour(b, ChartControl.NightShade), "night hours are shaded");
            // columns that contain the code.exe colour: the 2 AM bar sits in the left (night) part, the 10 AM bar further right
            int nightBar = 0, dayBar = 0;
            for (int x = 0; x < b.Width; x++)
            {
                bool hit = false;
                for (int yy = 0; yy < b.Height && !hit; yy++) hit = b.GetPixel(x, yy).ToArgb() == Theme.Series[0].ToArgb();
                if (!hit) continue;
                if (x < b.Width * 0.25) nightBar++; else dayBar++;
            }
            Check(nightBar > 0 && dayBar > nightBar * 2, "night bar is narrower than a day bar (" + nightBar + " vs " + dayBar + " px)");
        }
        sum.Buckets[2].Apps.Remove("code.exe"); sum.Buckets[2].Total = 0;
        chart.Axis = null;

        var empty = new ChartControl();
        NoThrow(() => { using (Render(empty, 700, 220)) { } }, "chart with no data draws");

        // timeline: segments drawn in the colour the owner picks
        var tl = new TimelineControl { ColorFor = g => Color.FromArgb(200, 10, 10) };
        tl.SetSegments(new List<Segment> { new Segment { Exe = "code.exe", Start = 9 * 3600, End = 12 * 3600 } });
        using (Bitmap b = Render(tl, 700, 30)) Check(HasColour(b, Color.FromArgb(200, 10, 10)), "timeline draws a segment");

        var list = new AppList { ColorFor = exe => Theme.Series[0], IconFor = (exe, name) => null };
        NoThrow(() =>
        {
            list.SetRows(new List<AppRow>
            {
                new AppRow { Exe = "code.exe", Name = "VS Code", Seconds = 3000, Share = 0.6, Limit = 2000 },
                new AppRow { Exe = "chrome.exe", Name = "Chrome", Seconds = 1800, Share = 0.4 }
            });
            using (Render(list, 500, 200)) { }
        }, "app list fills and draws");
        Eq(2, list.Items.Count, "app list has one item per row");

        // an expandable app (chevron + "N sites") and its website rows, tinted under it
        var tree = new AppList { ColorFor = exe => Theme.Series[0], IconFor = (exe, name) => null };
        NoThrow(() =>
        {
            tree.SetRows(new List<AppRow>
            {
                new AppRow { Exe = "chrome.exe", Name = "Chrome", Seconds = 1800, Share = 1, Expandable = true, Expanded = true, DetailHint = "2 sites" },
                new AppRow { Exe = "chrome.exe|YouTube", Parent = "chrome.exe", Name = "YouTube", Seconds = 1200, Share = 0.67 },
                new AppRow { Exe = "chrome.exe|+more", Parent = "chrome.exe", Name = "+3 more", MoreRow = true }
            });
            tree.Columns[0].Width = Theme.Px(300);
            using (Bitmap b = Render(tree, Theme.Px(500), Theme.Px(220)))
            {
                Check(HasColour(b, AppList.DetailBack), "detail rows get their tint");
                Check(HasColour(b, Theme.Accent), "the +N more row is drawn in the accent colour");
            }
        }, "app list draws expandable and detail rows");
        Eq("", tree.Items[2].SubItems[1].Text, "the +N more row has no time");

        // all-time milestones at the right of the name line: a ring in the last medal's colour and "42h / 50h"
        var msList = new AppList { ColorFor = exe => Theme.Series[0], IconFor = (exe, name) => null };
        NoThrow(() =>
        {
            var ms = new AppRow { Exe = "code.exe", Name = "Code", Seconds = 3600, Share = 1, Lifetime = 42 * 3600, MsPrev = 20, MsNext = 50 };
            var small = new AppRow { Exe = "a.exe", Name = "A", Seconds = 60, Share = 0.1, Lifetime = 0.9 * 3600, MsNext = 10 };
            var done = new AppRow { Exe = "b.exe", Name = "B", Seconds = 60, Share = 0.1, Lifetime = 5200 * 3600, MsPrev = 5000 };
            Check(ms.HasMilestone && !small.HasMilestone && done.HasMilestone, "milestones show from 1 hour");
            Eq("42h / 50h", ms.MsText, "milestone text");
            Eq("5,200h", done.MsText, "every milestone passed: just the total");
            Check(ms.MsTip.StartsWith("Next milestone: 50 hours (8h") && ms.MsTip.Contains("Reached 20 hours"), "milestone hover text");
            Check(!new AppRow { Parent = "x", Lifetime = 99 * 3600 }.HasMilestone, "detail rows have no milestone");
            msList.SetRows(new List<AppRow> { ms, small, done });
            Eq(ms.MsTip, msList.Items[0].ToolTipText, "the row's tooltip is the milestone text");
            msList.Columns[0].Width = Theme.Px(320);
            using (Bitmap b = Render(msList, Theme.Px(560), Theme.Px(160)))
            {
                Check(HasColour(b, GamePaint.TierColor(2)), "42h: the ring is silver (20h+)");
                Check(HasColour(b, GamePaint.TierColor(5)), "200h+: diamond");
            }
        }, "app list draws milestones");
        Eq("67%", tree.Items[1].SubItems[2].Text, "detail share = share of its app");

        // change column text and colour
        Eq("\u25B2 30m", AppList.Text3(new AppRow { HasChange = true, Change = 1800 }), "change up");
        Eq("\u25BC 1h 00m", AppList.Text3(new AppRow { HasChange = true, Change = -3600 }), "change down");
        Eq("new", AppList.Text3(new AppRow { HasChange = true, IsNew = true, Change = 600 }), "new app");
        Eq("", AppList.Text3(new AppRow { HasChange = false, Change = 600 }), "no comparison (All time)");
        Check(AppList.ChangeColor(new AppRow { HasChange = true, Change = 1800, Tone = -1 }) == Theme.Bad, "more distracting time is red");
        Check(AppList.ChangeColor(new AppRow { HasChange = true, Change = -1800, Tone = -1 }) == Theme.Good, "less distracting time is green");
        Check(AppList.ChangeColor(new AppRow { HasChange = true, Change = 1800, Tone = 0 }) == Theme.Muted, "neutral stays grey");

        // pill switch: Pick raises Picked, setting Selected doesn't
        var seg = new Segmented("A", "B", "C");
        int picked = -1;
        seg.Picked += i => picked = i;
        seg.Selected = 2;
        Eq(-1, picked, "Selected set in code raises nothing");
        seg.Pick(1);
        Check(picked == 1 && seg.Selected == 1, "Pick selects and raises Picked");
        Check(seg.Width > 0 && seg.Height > 0, "switch sizes itself");

        // hero: big total, chip, split bar
        var hero = new HeroPanel { Total = "5h 01m", Chip = "\u25B2 1h more", ChipTone = 1 };
        hero.Parts.Add(new SplitPart { Name = "Work", Seconds = 3600, Color = Color.FromArgb(10, 120, 200) });
        hero.Parts.Add(new SplitPart { Name = "Games", Seconds = 1800, Color = Color.FromArgb(220, 90, 20) });
        hero.Facts.Add(new KeyValuePair<string, string>("Most used", "Code"));
        using (Bitmap b = Render(hero, Theme.Px(700), HeroPanel.PreferredHeightNow()))
        {
            Check(HasColour(b, Color.FromArgb(10, 120, 200)) && HasColour(b, Color.FromArgb(220, 90, 20)), "hero draws the split bar");
            Check(HasColour(b, Theme.Blend(Theme.Good, Theme.Bg, Theme.Dark ? 0.22 : 0.12)), "hero draws a green chip");
        }

        var simple = new SimpleList("Day", "Time");
        simple.SetRows(new List<string[]> { new[] { "Tue, Dec 1", "1h 00m" }, new[] { "Wed, Dec 2" } }, new List<string> { "a", "b" });
        Eq(2, simple.Items.Count, "simple list rows");
        Eq("", simple.Items[1].SubItems[1].Text, "missing cells are blank");
        Eq("b", (string)simple.Items[1].Tag, "row keys kept as tags");

        // the header's empty end (past the last column) is painted in the theme, not left system-white
        using (var host = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ClientSize = new Size(Theme.Px(320), Theme.Px(200)) })
        {
            simple.Dock = DockStyle.Fill;
            host.Controls.Add(simple);
            host.Show(); Application.DoEvents();
            Rectangle strip = simple.HeaderStrip;
            Check(strip.Width > 0 && strip.Height > 0, "the list header has an empty end to fill: " + strip);
            Point outer = host.PointToScreen(simple.Location), inner = simple.PointToScreen(Point.Empty);
            Rectangle client = new Rectangle(inner.X - outer.X, inner.Y - outer.Y, 0, 0);
            using (var b = new Bitmap(simple.Width, simple.Height))
            {
                simple.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                Point at = new Point(client.Left + strip.Left + strip.Width / 2, client.Top + strip.Top + strip.Height / 3);
                Color c = b.GetPixel(at.X, at.Y);
                Check(c.ToArgb() == Theme.Bg.ToArgb(), "the header's empty end uses the background colour: " + c);
            }
            host.Controls.Remove(simple);
        }
    }

    // ------------------------------------------------------------------ window size setting
    static void TestScale()
    {
        Theme.Init(false, 100);
        float s100 = Theme.S, f100 = Theme.Base.SizeInPoints;
        int w100 = Theme.Px(840);
        Eq(1f, Theme.Zoom, "100% means no extra zoom");

        Theme.Init(false, 200);
        Check(Math.Abs(Theme.S - 2 * s100) < 1e-4, "200% doubles the pixel scale");
        Check(Math.Abs(Theme.Base.SizeInPoints - 2 * f100) < 0.01, "200% doubles the font size");
        Check(Math.Abs(Theme.Pt(13f) - 26f) < 1e-4, "Pt scales point sizes");
        Eq(2 * w100, Theme.Px(840), "Px follows the size setting");
        Theme.Init(false, 1000);
        Eq(300, Theme.ScalePercent, "size is clamped to 300%");

        // everything still builds and paints at the smallest and largest offered sizes
        foreach (int p in new[] { Service.UiScales[0], Service.UiScales[Service.UiScales.Length - 1] })
        {
            Theme.Init(false, p);
            int before = failed;
            TestControls();
            TestMainFormAndDialogs();
            Check(failed == before, "all windows work at " + p + "%");
        }
    }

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

    static void TestMainFormAndDialogs()
    {
        var store = new UsageStore(NewDir());
        DateTime today = DateTime.Today;
        string d = Fmt.Iso(today), y = Fmt.Iso(today.AddDays(-1));
        store.AddUsage(d, 10, "code.exe", "Program.cs - TimeTracker - Visual Studio Code", 3600);
        store.AddUsage(d, 11, "chrome.exe", "", 1200);
        store.AddUsage(y, 20, "eldenring.exe", "", 5400);
        store.SetCategory("eldenring.exe", "Games");
        store.AddSegment(d, "code.exe", 10 * 3600, 11 * 3600);
        store.AddSegment(y, "eldenring.exe", 20 * 3600, 21.5 * 3600);
        store.AddSegment(d, "chrome.exe", 11.5 * 3600, 12 * 3600);   // a 30-minute break after Code
        store.AddStat(d, Tracker.ScreenKey + UsageStore.Sep + "discord.exe", 1800);
        store.SetLimit("chrome.exe", 600);
        for (int s = 0; s < 10; s++) store.AddStat(d, "site" + UsageStore.Sep + "chrome.exe" + UsageStore.Sep + "Site " + s, 60 + s * 10);

        // a fake sampler: the window is never shown and the tracker thread never starts
        var tracker = new Tracker(store, () => new Sample("code.exe", null, "x", 0), null, 1.0);
        var svc = new Service(store, tracker, () => today);

        MainForm form = null;
        NoThrow(() => { form = new MainForm(svc, tracker); }, "main window builds and does its first refresh");
        if (form == null) return;
        try
        {
            // Child controls only lay out once the form is shown, so show it far off-screen (never visible to the user).
            NoThrow(() => { form.ShowInTaskbar = false; form.Location = new Point(-30000, -30000); form.Show(); Application.DoEvents(); }, "main window shows");
            foreach (string range in new[] { "7", "30", "all", "today" })
            {
                string r = range;
                NoThrow(() => form.PickRange(r), "range " + r);
            }
            NoThrow(() => form.SetGrouping(true), "group by category");
            NoThrow(() => form.SetGrouping(false), "group by app");

            // the timeline row folds to 0 outside Today; hiding the control instead would give up its cell in _root and
            // shift every row below it up (the list shrank to two rows and the footer floated mid-window in All time)
            NoThrow(() =>
            {
                Action<string> rows = what => { string p = form.RootLayoutProblem(); Check(p == null, "every row of the window keeps its control (" + what + "): " + p); };
                foreach (string range in new[] { "today", "7", "30", "all" })
                    foreach (bool cats in new[] { false, true })
                        foreach (bool folded in new[] { false, true })
                        {
                            form.PickRange(range); form.SetGrouping(cats); form.SetChartFolded(folded); Application.DoEvents();
                            rows(range + (cats ? ", categories" : ", apps") + (folded ? ", chart folded" : ""));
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
            }, "layout holds across ranges");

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
                }
                form.ToggleExpand("chrome.exe");
                Eq(n, l.Items.Count, "collapsing removes them");
                form.SetGrouping(true);
                foreach (ListViewItem it in l.Items) Check(!((AppRow)it.Tag).Expandable, "categories don't expand");
                form.SetGrouping(false);
            }, "expandable app rows");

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
                form.SetChartFolded(false); Application.DoEvents();
                Check(Math.Abs(l.Height - listOpen) <= 2 && chart.Height > Theme.Px(60), "unfolding restores the layout");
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

            // the footer's two menus hold everything the old buttons did
            NoThrow(() =>
            {
                var all = new List<string>();
                foreach (ToolStripItem it in form.InsightsMenu.Items) all.Add(it.Text);
                foreach (ToolStripItem it in form.ToolsMenu.Items) all.Add(it.Text);
                foreach (string want in new[] { "Progress && badges", "Games", "Sites && docs", "Records && streaks", "Keyboard && mouse", "Year in review", "Daily limits", "Focus session", "Title rules", "Export CSV", "Backups", "Search titles", "Printable report" })
                    Check(all.Exists(t => t.StartsWith(want, StringComparison.Ordinal)), "footer menus have " + want);
                Check(form.InsightsMenu.Font.Equals(Theme.Base) && form.ToolsMenu.Font.Equals(Theme.Base), "footer menus use the theme font");
            }, "footer menus");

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
                gs.Pop(true, false);
                Check(gs.Animating, "today counting pops the flame");

                // the default size of a dialog not yet shown (Windows squeezes a shown window that is wider than the screen)
                Size defaultSize, asSet;
                using (var pd = new ProgressDialog(form)) defaultSize = pd.ClientSize;
                using (var pd = new ProgressDialog(form))
                {
                    pd.Location = new Point(-30000, -30000); pd.Show(form); Application.DoEvents();
                    pd.ClientSize = new Size(defaultSize.Width + Theme.Px(150), defaultSize.Height);
                    Application.DoEvents();
                    asSet = pd.ClientSize;   // what it really got: less on a narrow monitor
                    pd.Close();
                }
                Size saved;
                Check(DialogBase.ParseSize(form.Svc.ProgressSize, out saved), "closing Progress saves its size");
                Check(Math.Abs(asSet.Width / Theme.S - saved.Width) <= 2, "the saved width is in 96-DPI px");
                using (var pd = new ProgressDialog(form))
                {
                    // the saved width, within the monitor and never under the default
                    int chrome = pd.Width - pd.ClientSize.Width;
                    int minClient = pd.MinimumSize.Width - chrome;   // the default, but WinForms caps it at the screen
                    int want = Math.Max(minClient, Math.Min(Theme.Px(saved.Width), Screen.FromControl(form).WorkingArea.Width - chrome));
                    Check(Math.Abs(want - pd.ClientSize.Width) <= 3, "Progress reopens at the saved width (want " + want + ", got " + pd.ClientSize.Width + ")");
                    Check(Math.Abs(Math.Max(defaultSize.Height, Theme.Px(saved.Height)) - pd.ClientSize.Height) <= 3, "and the saved height");
                }
                using (var sd = new SettingsDialog(form))
                {
                    Check(System.Text.RegularExpressions.Regex.IsMatch(Release.Version, @"^20\d\d\.\d{1,2}\.\d{1,2}(\.\d+)?$"), "the version is a date (" + Release.Version + ")");
                    Eq("Time Tracker " + Release.Version, sd.VersionLabel.Text, "Settings shows the version");
                }
                form.Svc.SetProgressSize("1,1");
                using (var pd = new ProgressDialog(form))
                    Eq(defaultSize, pd.ClientSize, "a nonsense saved size falls back to the default");
                form.Svc.SetProgressSize(null);

                using (var pd = new ProgressDialog(form))
                {
                    pd.Location = new Point(-30000, -30000); pd.Show(form); Application.DoEvents();
                    Eq(3, pd.QuestControl.Quests.Count, "Progress lists today's three quests");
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
                    Eq(BadgeGrid.ClosestSection, bg.SectionAt(new Point(Theme.Px(30), Theme.Px(5))), "the first heading is the closest row");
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
                    Check(pd.CardPanel.Card != null && pd.CardPanel.Card.TopApp == "Eldenring", "the player card knows the all-time top app");
                    using (Bitmap c = pd.CardPanel.Render())
                        Check(c.Width > Theme.Px(400) && HasColour(c, Theme.Accent), "the player card renders as an image with its XP ring");
                    pd.Close();
                }

                using (var ad = new AppDialog(form, "code.exe"))
                {
                    ad.Location = new Point(-30000, -30000); ad.Show(form); Application.DoEvents();
                    Eq("Next milestone: 10 hours", ad.Milestone.Caption, "app details show the next milestone");
                    Check(Math.Abs(ad.Milestone.Fraction - 0.1) < 0.01, "an hour of 10 = 10%");
                    AppRow codeRow = null;
                    foreach (ListViewItem it in form.ListControl.Items) if (((AppRow)it.Tag).Exe == "code.exe") codeRow = (AppRow)it.Tag;
                    Check(codeRow != null && Math.Abs(codeRow.Lifetime - 3600) < 1 && codeRow.MsNext == 10, "the main list knows each app's all-time total");
                    ad.Close();
                }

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
                    Eq(5, lines.Count, "news card: title, text, two more titles, and +N more");
                    Check(lines[0].Contains("Night Owl") && lines[4] == "+2 more", "news card lines: " + string.Join(" | ", lines.ToArray()));
                    Rectangle nr = cf.NewsRect;
                    Check(nr.Left >= 0 && nr.Right <= cf.Width && nr.Top >= 0 && nr.Bottom < cf.Height / 2, "the news card fits in the top half (" + nr + ")");
                    cf.Show(); Application.DoEvents();
                    using (Bitmap b = new Bitmap(cf.Width, cf.Height))
                    {
                        cf.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        Check(HasColour(b, GamePaint.TierColor(3)), "the card is edged in the badge's tier colour");
                    }
                    cf.SetNews(null);
                    Eq(0, cf.NewsLines.Count, "no news, no card");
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
                using (var pd = new ProgressDialog(form))
                {
                    pd.Location = new Point(-30000, -30000); pd.Show(form); Application.DoEvents();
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
                    pd.Close();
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
                using (var rd = new RewardsDialog(form))
                {
                    rd.Location = new Point(-30000, -30000); rd.Show(form); Application.DoEvents();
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
                    rd.Close();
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
                        f3.AllowClose = true;
                    }
                    f2.AllowClose = true;
                }
                svc.SetWindowPlacement(null); svc.SetLastView(null);
            }, "remembered window");
            NoThrow(() => form.ShowDay(today.AddDays(-1)), "show yesterday");
            NoThrow(() => form.RefreshAll(true, false), "full refresh");
            using (Bitmap b = new Bitmap(form.Width, form.Height))
            {
                NoThrow(() => form.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)), "main window paints");
                Check(HasColour(b, Theme.Series[0]), "main window shows its chart (top app in series colour 1)");
            }

            // the year calendar: a strip of squares that fits the window, hover text, click target, facts
            NoThrow(() =>
            {
                using (var cd = new CalendarDialog(form))
                {
                    cd.Location = new Point(-30000, -30000); cd.Show(form); Application.DoEvents();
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
                    double secs = svc.GetCalendar(today.Year).At(today, 0);
                    using (Bitmap b = new Bitmap(cs.Width, cs.Height))
                    {
                        cs.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        Check(HasColour(b, cs.Shade(CalendarYear.Level(secs, 0))), "today's square is shaded by its hours");
                    }
                    cd.Close();
                }
                using (var bd = new BackupsDialog(form))
                {
                    bd.Location = new Point(-30000, -30000); bd.Show(form); Application.DoEvents();
                    Check(bd.CopyStateText.StartsWith("Off | Also copy"), "the extra backup copy starts off: " + bd.CopyStateText);
                    bd.Close();
                }
            }, "calendar and backups");

            Recap recap = svc.GetRecap(today.AddDays(-7));
            var makers = new List<KeyValuePair<string, Func<Form>>>
            {
                new KeyValuePair<string, Func<Form>>("calendar", () => new CalendarDialog(form)),
                new KeyValuePair<string, Func<Form>>("trends", () => new TrendsDialog(form)),
                new KeyValuePair<string, Func<Form>>("app details", () => new AppDialog(form, "code.exe")),
                new KeyValuePair<string, Func<Form>>("app details (unknown app)", () => new AppDialog(form, "never-seen.exe")),
                new KeyValuePair<string, Func<Form>>("settings", () => new SettingsDialog(form)),
                new KeyValuePair<string, Func<Form>>("limits", () => new LimitsDialog(form)),
                new KeyValuePair<string, Func<Form>>("records", () => new RecordsDialog(form)),
                new KeyValuePair<string, Func<Form>>("recap", () => new RecapDialog(form, recap)),
                new KeyValuePair<string, Func<Form>>("backups", () => new BackupsDialog(form)),
                new KeyValuePair<string, Func<Form>>("focus", () => new FocusDialog(form)),
                new KeyValuePair<string, Func<Form>>("games", () => new GamesDialog(form)),
                new KeyValuePair<string, Func<Form>>("breaks", () => new BreaksDialog(form)),
                new KeyValuePair<string, Func<Form>>("other screens", () => new ScreensDialog(form)),
                new KeyValuePair<string, Func<Form>>("websites & documents", () => new SitesDialog(form)),
                new KeyValuePair<string, Func<Form>>("keyboard & mouse", () => new InputDialog(form)),
                new KeyValuePair<string, Func<Form>>("search", () => new SearchDialog(form)),
                new KeyValuePair<string, Func<Form>>("title rules", () => new RulesDialog(form)),
                new KeyValuePair<string, Func<Form>>("reports", () => new ReportDialog(form)),
                new KeyValuePair<string, Func<Form>>("progress", () => new ProgressDialog(form)),
                new KeyValuePair<string, Func<Form>>("rewards", () => new RewardsDialog(form)),
                new KeyValuePair<string, Func<Form>>("quick glance", () => new GlanceForm(svc, tracker, form, null))
            };
            foreach (var m in makers)
            {
                var mk = m;
                NoThrow(() =>
                {
                    using (Form f = mk.Value())
                    {
                        f.Location = new Point(-30000, -30000); f.Show(form); Application.DoEvents();
                        using (Bitmap b = new Bitmap(Math.Max(1, f.Width), Math.Max(1, f.Height)))
                            f.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        f.Close();
                    }
                }, "dialog builds and paints: " + mk.Key);
            }

            NoThrow(() =>
            {
                using (var bd = new BreaksDialog(form))
                {
                    bd.Location = new Point(-30000, -30000); bd.Show(form); Application.DoEvents();
                    Eq(1, bd.TodayList.Items.Count, "breaks: today's one break listed");
                    Eq(2, bd.DayList.Items.Count, "breaks: a row per day with use");
                    Check(bd.FactsText.StartsWith("1 break today, 30m away"), "breaks: the facts line: " + bd.FactsText);
                    bd.Close();
                }
                using (var sd = new ScreensDialog(form))
                {
                    sd.Location = new Point(-30000, -30000); sd.Show(form); Application.DoEvents();
                    Eq(1, sd.List.Items.Count, "other screens: today's app listed");
                    Eq("", sd.EmptyText, "other screens: no empty note when there is data");
                    sd.Pick(3); Application.DoEvents();
                    Eq(1, sd.Data.Count, "other screens: all time");
                    sd.Close();
                }
            }, "breaks and other screens dialogs");

            NoThrow(() =>
            {
                using (var td = new TrendsDialog(form))
                {
                    td.Location = new Point(-30000, -30000); td.Show(form); Application.DoEvents();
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
                    td.Close();
                }
            }, "trends dialog");
        }
        finally
        {
            form.AllowClose = true;
            form.Dispose();
        }
    }
}
