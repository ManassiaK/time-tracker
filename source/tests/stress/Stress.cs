using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using TimeTracker;

// Stress harness for TimeTracker. Usage: stress.exe <phase|all> [years]
static class Stress
{
    static int problems;
    static void Problem(string s) { problems++; Console.WriteLine("  PROBLEM: " + s); }
    static string NewDir(string tag)
    {
        string d = Path.Combine(Path.GetTempPath(), "tt-stress-" + tag + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(d);
        return d;
    }
    static double Ms(Stopwatch sw) { return sw.Elapsed.TotalMilliseconds; }
    /// <summary>Times <paramref name="a"/>; with runs > 1 it does the work that many times and prints the time for one run.</summary>
    static void Time(string label, Action a, double warnMs, int runs = 1)
    {
        var sw = Stopwatch.StartNew();
        try { for (int i = 0; i < runs; i++) a(); }
        catch (Exception ex) { Problem(label + " threw " + ex.GetType().Name + ": " + ex.Message); return; }
        double ms = Ms(sw) / runs;
        if (runs > 1) label += " (each, avg of " + runs + ")";
        Console.WriteLine(string.Format("  {0,-46} {1,9:0.0} ms{2}", label, ms, ms > warnMs ? "   <-- SLOW (>" + warnMs + ")" : ""));
        if (ms > warnMs) problems++;
    }
    static long MemMb() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return GC.GetTotalMemory(true) / (1024 * 1024); }

    static readonly string[] Browsers = { "chrome.exe", "msedge.exe", "firefox.exe" };
    static readonly string[] Sites = { "YouTube", "GitHub", "Stack Overflow", "Reddit", "Gmail", "Google Docs", "Wikipedia", "Amazon", "Twitch", "Netflix" };

    // ------------------------------------------------------------------ data generation
    static string Generate(int years, out DateTime today)
    {
        string dir = NewDir("big");
        var st = new UsageStore(dir);
        st.SetTrackTitles(true);
        var rnd = new Random(42);
        var exes = new List<string>(Browsers);
        exes.Add("code.exe"); exes.Add("discord.exe"); exes.Add("excel.exe"); exes.Add("winword.exe"); exes.Add("spotify.exe");
        for (int i = 0; i < 110; i++) exes.Add("app" + i + ".exe");
        for (int i = 0; i < 20; i++) { exes.Add("game" + i + ".exe"); st.SetCategory("game" + i + ".exe", "Games"); }
        today = DateTime.Today;
        DateTime start = today.AddDays(-365 * years);
        long rows = 0;
        for (DateTime d = start; d <= today; d = d.AddDays(1))
        {
            string day = Fmt.Iso(d);
            int apps = 15 + rnd.Next(15);
            double sinceStart = 8 * 3600;
            for (int h = 8; h < 24; h++)
            {
                for (int k = 0; k < 7; k++)
                {
                    string exe = exes[rnd.Next(Math.Min(exes.Count, apps * 4))];
                    bool browser = Array.IndexOf(Browsers, exe) >= 0;
                    int titles = browser ? 12 : 3;
                    for (int t = 0; t < titles; t++)
                    {
                        string title = browser ? Sites[rnd.Next(Sites.Length)] + " - page " + rnd.Next(400) + " - Google Chrome" : exe + " document " + rnd.Next(30);
                        st.AddUsage(day, h, exe, title, 10 + rnd.Next(120));
                        rows++;
                    }
                    double len = 30 + rnd.Next(500);
                    st.AddSegment(day, exe, sinceStart, sinceStart + len);
                    sinceStart += len + rnd.Next(30);
                    if (browser) st.AddStat(day, "site" + UsageStore.Sep + exe + UsageStore.Sep + Sites[rnd.Next(Sites.Length)] + rnd.Next(40), 30 + rnd.Next(300));
                    else if (rnd.Next(3) == 0) st.AddStat(day, "doc" + UsageStore.Sep + exe + UsageStore.Sep + "file" + rnd.Next(60) + ".docx", 30 + rnd.Next(300));
                }
            }
            st.AddStat(day, "on", 40000 + rnd.Next(20000));
            st.AddStat(day, "in.keys", 5000 + rnd.Next(20000));
            for (int v = 0; v < 70; v++) st.AddStat(day, "in.vk" + UsageStore.Sep + (30 + v), 10 + rnd.Next(300));
            for (int c = 0; c < 150; c++) st.AddStat(day, "in.heat" + UsageStore.Sep + rnd.Next(1200), 1 + rnd.Next(30));
            for (int a = 0; a < 20; a++) st.AddStat(day, "in.ak" + UsageStore.Sep + exes[rnd.Next(30)], 10 + rnd.Next(2000));
        }
        st.SetLimit("discord.exe", 3600); st.SetLimit("cat:Games", 7200);
        var sw = Stopwatch.StartNew();
        st.Save();
        long bytes = 0; foreach (string f in Directory.GetFiles(dir)) bytes += new FileInfo(f).Length;
        Console.WriteLine(string.Format("  generated {0} days, {1:N0} usage rows; first save {2:0} ms; files {3:0.0} MB", (today - start).Days + 1, rows, Ms(sw), bytes / 1048576.0));
        return dir;
    }

    /// <summary>What each kind of file costs to load, alone: its files copied to a folder of their own.</summary>
    static void LoadByKind(string dir)
    {
        foreach (string kind in new[] { "usage", "sessions", "stats" })
        {
            string d = NewDir("kind");
            long bytes = 0;
            foreach (string f in Directory.GetFiles(dir, kind + "-*.tsv"))
            {
                string to = Path.Combine(d, Path.GetFileName(f));
                File.Copy(f, to);
                bytes += File.ReadAllBytes(to).Length;   // read once: the first read of a new file is slower (the virus scanner)
            }
            long before = MemMb();
            UsageStore one = null;
            var sw = Stopwatch.StartNew();
            one = new UsageStore(d);
            double ms = Ms(sw);
            Console.WriteLine(string.Format("    {0,-9} {1,6:0.0} MB of files {2,8:0.0} ms {3,5} MB", kind, bytes / 1048576.0, ms, MemMb() - before));
            GC.KeepAlive(one);
            TryDelete(d);
        }
    }

    // ------------------------------------------------------------------ phase 1+2: volume and query speed
    static void Volume(int years)
    {
        Console.WriteLine("== Volume: " + years + " year(s) of heavy use (titles, sites, docs, input stats)");
        DateTime today;
        string dir = Generate(years, out today);
        long before = MemMb();
        UsageStore st = null;
        // the limits that grow with the data grow with the years: 10 years may take what 3 may not
        Time("load store from disk (files just written: their first read)", () => st = new UsageStore(dir), Math.Max(300, 75 * years));
        long counted = GC.GetTotalMemory(false) / (1024 * 1024) - before;   // as the app's start-up line in tracker.log counts it
        Console.WriteLine("  store memory ~" + (MemMb() - before) + " MB (before a clean-up, as the app's log line says it: ~" + counted + " MB)");
        Console.WriteLine("  the window titles of " + st.MonthsOnDisk + " older months stay in their files (the newest " + UsageStore.DefaultWarmMonths + " are in memory)");
        Time("load again (files in Windows' cache)", () => new UsageStore(dir), Math.Max(200, 50 * years));
        long whole = MemMb();
        var all = new UsageStore(dir, int.MaxValue);
        Console.WriteLine("  ... with every title in memory the store would take ~" + (MemMb() - whole) + " MB");
        GC.KeepAlive(all); all = null;
        LoadByKind(dir);
        var tracker = new Tracker(st, () => new Sample("code.exe", null, "x", 0), null, 1.0);
        var svc = new Service(st, tracker, () => today);
        string t = Fmt.Iso(today), w = Fmt.Iso(today.AddDays(-6)), m = Fmt.Iso(today.AddDays(-29));
        Console.WriteLine(" service reads (UI does several of these every 2 s):");
        Time("GetSummary today", () => svc.GetSummary(t, t, false), 50);
        Time("GetSummary 7 days", () => svc.GetSummary(w, t, false), 80);
        Time("GetSummary 30 days", () => svc.GetSummary(m, t, false), 150);
        Time("GetSummary all time", () => svc.GetSummary(null, t, false), 600);
        Time("GetSummary all time by category", () => svc.GetSummary(null, t, true), 600);
        Time("GetSummary all time, past days cached (every 2 s)", () => svc.GetSummary(null, t, false), 30, 5);
        Time("GetComparison today", () => svc.GetComparison(t, t, DateTime.Now), 50);
        Time("GetComparison 30 days", () => svc.GetComparison(m, t, DateTime.Now), 200);
        Time("DetailsByApp today", () => svc.DetailsByApp(t, t), 50);
        Time("DetailsByApp all time", () => svc.DetailsByApp(null, t), 600);
        Time("GetDayLength", () => svc.GetDayLength(t), 30);
        Time("GetTimeline", () => svc.GetTimeline(t), 30);
        Time("GetLimitStatuses", () => svc.GetLimitStatuses(today), 50);
        Console.WriteLine(" dialog / chore reads:");
        Time("GetRecords", () => svc.GetRecords(today), 1500);
        Time("GetGames", () => svc.GetGames(), 1500);
        Time("GetPlaySessions game0", () => svc.GetPlaySessions("game0.exe"), 800);
        Time("GetSites all", () => svc.GetSites(null, t), 800);
        Time("GetInput 30 days", () => svc.GetInput(m, t), 500);
        Time("Search 'page 12'", () => svc.Search("page 12", 200), 1500);
        Time("GetAppDetail chrome all", () => svc.GetAppDetail("chrome.exe", null, t), 800);
        Time("ExportCsv", () => svc.ExportCsv(), 3000);
        Time("Report.Year", () => Report.Year(svc, today.Year), 2000);
        Time("NewMilestones", () => svc.NewMilestones(), 1000);
        Time("DaySummaryText", () => svc.DaySummaryText(today, DateTime.Now), 200);
        Time("GetRecap", () => svc.GetRecap(today.AddDays(-7)), 300);
        Time("GetTrends all months, counting the past (opening Trends)", () => svc.GetTrends(0), 1500);
        Time("GetTrends 12 months, past counted (switching views)", () => svc.GetTrends(12), 50, 5);
        Console.WriteLine(" game (XP, quests, streak, badges):");
        long gameBefore = MemMb();
        Time("GetGame, replaying all history (first look, or a change that reaches every day)", () => svc.GetGame(), Math.Max(400, 100 * years));
        Console.WriteLine("  game cache memory (the replay with its monthly snapshots) ~" + (MemMb() - gameBefore) + " MB");
        Time("GetGame, cached past (every 2 s)", () => svc.GetGame(), 20, 5);
        Time("GetPlayerCard", () => svc.GetPlayerCard(svc.GetGame()), 600);
        Time("NewGameEvents", () => svc.NewGameEvents(), 100);
        DateTime realToday = today;
        today = today.AddDays(1);
        Time("GetGame, a new day (adds yesterday only)", () => svc.GetGame(), 60);
        st.AddUsage(Fmt.Iso(today.AddDays(-7)), 10, "code.exe", "", 600);
        st.AddUsage(Fmt.Iso(today), 10, "code.exe", "", 60);
        Time("GetGame, after an edit last week (from its month)", () => svc.GetGame(), 150);
        // the app replays in the background: a category change costs the window almost nothing, the replay runs aside
        svc.ReplayInBackground = true;
        st.SetCategory("game0.exe", "");
        // ~28 ms at 10 years (vs 1 ms cached): the window waits a moment for the store while the worker reads the history
        Time("GetGame after a category change, in the background (shows the earlier result)", () => svc.GetGame(), 50);
        var replay = Stopwatch.StartNew();
        svc.WaitForGameReplay(60000);
        Console.WriteLine("  ... the background replay took " + replay.ElapsedMilliseconds + " ms");
        st.SetCategory("game0.exe", "Games");
        svc.GetGame(); svc.WaitForGameReplay(60000);
        svc.ReplayInBackground = false;
        today = realToday;

        Console.WriteLine(" tracker flush with a full current month (every 60 s while tracking):");
        var rnd = new Random(1);
        double now = 0;
        DateTime when = DateTime.Now;
        for (int i = 0; i < 10; i++) tracker.Tick(now += 1, when = when.AddSeconds(1), new Sample("chrome.exe", null, "YouTube - x" + rnd.Next(5), 0));
        Time("Flush (commit + save dirty month)", () => tracker.Flush(), 400);
        for (int i = 0; i < 10; i++) tracker.Tick(now += 1, when = when.AddSeconds(1), new Sample("chrome.exe", null, "YouTube - x", 0));
        Time("Flush again", () => tracker.Flush(), 400);

        Console.WriteLine(" main window refresh (UI thread, every 2 s):");
        Theme.MakeDpiAware();
        Theme.Init(false, 120);
        // as the app starts: nothing counted yet, the game's first replay on its worker
        var atStart = new Service(st, tracker, () => today) { ReplayInBackground = true };
        MainForm first = null;
        var counting = Stopwatch.StartNew();
        Time("first window as the app starts (the game counted on the side)", () => first = new MainForm(atStart, tracker), Math.Max(600, 40 * years));
        atStart.WaitForGameReplay(60000);
        Console.WriteLine("  ... the game was in " + counting.ElapsedMilliseconds + " ms after the start");
        if (first != null) { first.AllowClose = true; first.Dispose(); }
        MainForm form = null;
        Time("MainForm constructor + first refresh", () => form = new MainForm(svc, tracker), 1500);
        if (form != null)
        {
            form.ShowInTaskbar = false; form.Location = new Point(-30000, -30000); form.Show(); Application.DoEvents();
            foreach (string r in new[] { "today", "7", "30", "all" })
            {
                string rr = r;
                form.PickRange(rr);
                Time("RefreshAll (" + rr + ", apps)", () => form.RefreshAll(false, false), 120, 5);
            }
            form.SetGrouping(true);
            Time("RefreshAll (all, categories)", () => form.RefreshAll(false, false), 120, 5);
            form.PickRange("today"); form.SetGrouping(false);
            Time("RefreshAll forceSlots (today)", () => form.RefreshAll(true, false), 250, 5);
            Time("paint main window", () => { using (var b = new Bitmap(form.Width, form.Height)) form.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); }, 300);
            form.AllowClose = true; form.Close();
        }
        Console.WriteLine("  memory now ~" + MemMb() + " MB");
        TryDelete(dir);
    }

    // ------------------------------------------------------------------ phase 3: concurrency
    static void Concurrency(int seconds)
    {
        Console.WriteLine("== Concurrency: tracker thread at 500 ticks/s + UI refresh loop + an editing thread, " + seconds + " s");
        string dir = NewDir("conc");
        Log.Path = Path.Combine(dir, "tracker.log");
        var st = new UsageStore(dir);
        st.SetTrackTitles(true);
        st.EditSettings(s => { s.TrackSites = true; s.TrackDocs = true; });
        var rnd = new Random(7);
        object rl = new object();
        string[] exes = { "chrome.exe", "code.exe", "discord.exe", "game1.exe", "excel.exe", "notepad.exe" };
        long samples = 0;
        Func<Sample> sampler = () =>
        {
            Interlocked.Increment(ref samples);
            lock (rl)
            {
                int r = rnd.Next(100);
                if (r < 3) return null;
                string exe = exes[rnd.Next(exes.Length)];
                return new Sample(exe, null, (exe == "chrome.exe" ? "Site " + rnd.Next(500) + " - YouTube - Google Chrome" : "file" + rnd.Next(400) + ".txt - " + exe), r < 6 ? 99999 : 0);
            }
        };
        var tracker = new Tracker(st, sampler, null, 0.002);
        var svc = new Service(st, tracker, () => Tracker.LogicalDay(DateTime.Now, 4));
        Theme.Init(false, 100);
        var form = new MainForm(svc, tracker);
        form.ShowInTaskbar = false; form.Location = new Point(-30000, -30000); form.Show(); Application.DoEvents();
        tracker.Start();
        var errors = new List<string>();
        bool stop = false;
        var editor = new Thread(() =>
        {
            var r2 = new Random(9);
            int n = 0;
            while (!stop)
            {
                try
                {
                    string exe = exes[r2.Next(exes.Length)];
                    string day = Fmt.Iso(Tracker.LogicalDay(DateTime.Now, 4));
                    switch (r2.Next(10))
                    {
                        case 0: svc.SetCategory(exe, r2.Next(2) == 0 ? "Games" : ""); break;
                        case 1: svc.SetLimit(exe, r2.Next(2) == 0 ? "1h" : ""); break;
                        case 2: svc.AddRule("Site " + r2.Next(5), "chrome.exe", "Entertainment"); break;
                        case 3: if (svc.GetRules().Count > 0) svc.RemoveRule(0); break;
                        case 4: if (r2.Next(20) == 0) svc.DeleteUsage(exe, day); break;
                        case 5: st.Save(); break;
                        case 6: if (r2.Next(30) == 0) st.CreateBackup("stress"); break;
                        case 7: svc.Rename(exe, "Renamed " + r2.Next(3)); break;
                        case 8: svc.GetRecords(DateTime.Today); svc.GetGames(); break;
                        case 9: svc.SetUsage(exe, Fmt.Iso(DateTime.Today.AddDays(-1)), (r2.Next(90) + 1) + "m"); break;
                    }
                    n++;
                }
                catch (UserException) { }
                catch (Exception ex) { lock (errors) errors.Add("editor: " + ex.GetType().Name + ": " + ex.Message); }
                Thread.Sleep(2);
            }
        }) { IsBackground = true };
        editor.Start();
        var sw = Stopwatch.StartNew();
        int refreshes = 0; double worst = 0;
        string[] ranges = { "today", "7", "30", "all" };
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            var one = Stopwatch.StartNew();
            try
            {
                if (refreshes % 25 == 0) form.PickRange(ranges[(refreshes / 25) % 4]);
                if (refreshes % 40 == 0) form.SetGrouping((refreshes / 40) % 2 == 1);
                if (refreshes % 15 == 0) form.ToggleExpand("chrome.exe");
                form.RefreshAll(refreshes % 10 == 0, false);
                Application.DoEvents();
            }
            catch (Exception ex) { errors.Add("ui: " + ex.GetType().Name + ": " + ex.Message); }
            worst = Math.Max(worst, Ms(one));
            refreshes++;
        }
        stop = true;
        editor.Join(5000);
        var stopSw = Stopwatch.StartNew();
        tracker.Stop();
        Console.WriteLine(string.Format("  {0:N0} samples, {1:N0} UI refreshes (worst {2:0} ms), stop took {3:0} ms", samples, refreshes, worst, Ms(stopSw)));
        if (Ms(stopSw) > 3000) Problem("tracker.Stop took " + Ms(stopSw) + " ms");
        foreach (string e in errors.Count > 10 ? errors.GetRange(0, 10) : errors) Problem(e);
        if (errors.Count > 10) Problem("... " + (errors.Count - 10) + " more");
        if (File.Exists(Log.Path))
        {
            string log = File.ReadAllText(Log.Path);
            int ec = 0; foreach (string line in log.Split('\n')) if (line.Contains(" ERROR ")) { ec++; if (ec <= 5) Problem("log: " + line); }
            if (ec > 5) Problem("log: " + ec + " errors in total");
        }
        form.AllowClose = true; form.Close();
        // reload what was saved: must parse and agree with memory
        var st2 = new UsageStore(dir);
        double a = 0, b = 0;
        foreach (UsageRow r in st.Rows(null, null)) a += r.Seconds;
        foreach (UsageRow r in st2.Rows(null, null)) b += r.Seconds;
        Console.WriteLine(string.Format("  in memory {0:0.0} s, reloaded from disk {1:0.0} s", a, b));
        if (Math.Abs(a - b) > 1) Problem("saved data differs from memory by " + (a - b) + " s");
        Log.Path = null;
        TryDelete(dir);
    }

    // ------------------------------------------------------------------ phase 4: edge cases
    static void Edges()
    {
        Console.WriteLine("== Edge cases: corrupt files, clock jumps, odd samples");
        string dir = NewDir("edge");
        Log.Path = Path.Combine(dir, "tracker.log");
        File.WriteAllText(Path.Combine(dir, "usage-2026-11.tsv"),
            "2026-11-01\t10\tcode.exe\t\t60\n" +
            "garbage line\n\n\t\t\t\t\n" +
            "2026-11-01\t99\tcode.exe\t\t60\n" +
            "2026-11-01\t10\tcode.exe\t\tNaN\n" +
            "2026-11-01\t10\tcode.exe\t\t-5\n" +
            "2026-13-45\t10\tcode.exe\t\t60\n" +
            "2026-11-02\t10\t\t\t60\n" +
            "2026-11-02\t10\tcode.exe\t\t1e308\n" +
            "2026-11-03\t5\tcode.exe\t" + new string('x', 100000) + "\t60\n");
        File.WriteAllBytes(Path.Combine(dir, "stats-2026-11.tsv"), new byte[] { 0xFF, 0xFE, 0x00, 0x41, 0x09, 0x42, 0x0A, 0xC3, 0x28 });
        File.WriteAllText(Path.Combine(dir, "sessions-2026-11.tsv"), "2026-11-01\t100\t50\tcode.exe\n2026-11-01\tx\ty\tz\n2026-11-01\t10\t20\n");
        File.WriteAllText(Path.Combine(dir, "settings.ini"), "idle_minutes=abc\nui_scale=-4\nnight_start=99\nday_start_hour=6\n=\n==\nnoequals\n");
        File.WriteAllText(Path.Combine(dir, "apps.tsv"), "code.exe\n\t\t\t\t\nchrome.exe\tC:\\x\tChrome\t\t1\tBrowsing\textra\n");
        File.WriteAllText(Path.Combine(dir, "limits.tsv"), "code.exe\tabc\nchrome.exe\t-1\nx.exe\t99999999\n");
        File.WriteAllText(Path.Combine(dir, "focus.tsv"), "bad\n2026-11-01 10:00:00\tx\t1\t1\t1\n");
        File.WriteAllText(Path.Combine(dir, "rules.tsv"), "\t\t\nYouTube\tchrome.exe\n");
        File.WriteAllText(Path.Combine(dir, "usage-2026-12.tsv.tmp"), "half written");
        UsageStore st = null;
        try { st = new UsageStore(dir); } catch (Exception ex) { Problem("load of corrupt files threw " + ex.GetType().Name + ": " + ex.Message); return; }
        double big = 0; foreach (UsageRow r in st.Rows(null, null)) big = Math.Max(big, r.Seconds);
        if (big > 86400 * 2) Problem("absurd seconds value loaded from a corrupt line: " + big);
        if (File.Exists(Path.Combine(dir, "usage-2026-12.tsv.tmp"))) Problem("leftover .tmp not cleaned");

        DateTime today = new DateTime(2026, 11, 3);
        var tracker = new Tracker(st, () => null, null, 1);
        var svc = new Service(st, tracker, () => today);
        Action<string, Action> check = (label, act) => { try { act(); } catch (UserException) { } catch (Exception ex) { Problem(label + ": " + ex.GetType().Name + ": " + ex.Message); } };
        check("summary over corrupt data", () => { svc.GetSummary(null, "2026-11-03", false); svc.GetSummary(null, "2026-11-03", true); });
        check("records over corrupt data", () => svc.GetRecords(today));
        check("games over corrupt data", () => svc.GetGames());
        check("search over corrupt data", () => svc.Search("xx", 50));

        // clock jumps and odd samples
        double now = 0; DateTime when = new DateTime(2026, 11, 3, 23, 59, 50);
        Func<string, string, Sample> S = (e, ti) => new Sample(e, null, ti, 0);
        check("normal ticks", () => { for (int i = 0; i < 30; i++) tracker.Tick(now += 1, when = when.AddSeconds(1), S("code.exe", "a")); });
        check("clock set back a day", () => { when = when.AddDays(-1); for (int i = 0; i < 5; i++) tracker.Tick(now += 1, when = when.AddSeconds(1), S("code.exe", "a")); });
        check("clock set forward a year", () => { when = when.AddYears(1); for (int i = 0; i < 5; i++) tracker.Tick(now += 1, when = when.AddSeconds(1), S("code.exe", "a")); });
        check("stopwatch stall (sleep)", () => { tracker.Tick(now += 3600, when = when.AddHours(1), S("code.exe", "a")); });
        check("empty exe", () => tracker.Tick(now += 1, when = when.AddSeconds(1), S("", "a")));
        check("null exe", () => tracker.Tick(now += 1, when = when.AddSeconds(1), S(null, "a")));
        check("tab/newline/unicode title", () => { for (int i = 0; i < 3; i++) tracker.Tick(now += 1, when = when.AddSeconds(1), S("code.exe", "a\tb\nc\r d \u001f e \U0001F600 ‮ rtl")); });
        check("huge title", () => tracker.Tick(now += 1, when = when.AddSeconds(1), S("chrome.exe", new string('y', 1000000))));
        check("exe with tab", () => tracker.Tick(now += 1, when = when.AddSeconds(1), S("we\tird.exe", "t")));
        check("5000 distinct exes", () => { for (int i = 0; i < 5000; i++) tracker.Tick(now += 1, when = when.AddSeconds(1), S("x" + i + ".exe", "t")); });
        check("FPS counter title (new every tick)", () => { for (int i = 0; i < 3000; i++) tracker.Tick(now += 1, when = when.AddSeconds(1), S("game.exe", "Game FPS " + i)); });
        check("flush after odd samples", () => tracker.Flush());
        var st2 = new UsageStore(dir);
        double a = 0, b = 0;
        foreach (UsageRow r in st.Rows(null, null)) a += r.Seconds;
        foreach (UsageRow r in st2.Rows(null, null)) b += r.Seconds;
        if (Math.Abs(a - b) > 1) Problem("after odd samples: memory " + a + " s vs reloaded " + b + " s (data lost on save)");
        int titles = 0; foreach (var tt in st2.Titles("game.exe", null, null, 100000)) titles++;
        if (titles > Tracker.MaxTitles + 1) Problem("title cap broken: " + titles + " titles for game.exe");
        check("summary after odd samples", () => { svc.GetSummary(null, null, false); svc.GetSummary(null, null, true); svc.GetRecords(today); svc.GetGames(); });
        if (File.Exists(Log.Path)) foreach (string line in File.ReadAllText(Log.Path).Split('\n')) if (line.Contains(" ERROR ")) Problem("log: " + line);

        // UI over the odd data
        Theme.Init(true, 100);
        check("main window over odd data", () =>
        {
            var svc2 = new Service(st2, new Tracker(st2, () => null, null, 1), () => today);
            using (var f = new MainForm(svc2, new Tracker(st2, () => null, null, 1)))
            {
                f.ShowInTaskbar = false; f.Location = new Point(-30000, -30000); f.Show(); Application.DoEvents();
                foreach (string r in new[] { "today", "7", "30", "all" }) { f.PickRange(r); f.SetGrouping(true); f.SetGrouping(false); }
                f.ShowDay(new DateTime(2000, 1, 1));
                using (var b2 = new Bitmap(f.Width, f.Height)) f.DrawToBitmap(b2, new Rectangle(0, 0, b2.Width, b2.Height));
                f.AllowClose = true;
            }
        });
        // read-only data folder: save must not throw, data must stay dirty
        check("save to a locked file", () =>
        {
            var st3 = new UsageStore(NewDir("lock"));
            st3.AddUsage("2026-11-03", 10, "code.exe", "", 60);
            st3.Save();
            string f = Path.Combine(st3.Dir, "usage-2026-11.tsv");
            using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                st3.AddUsage("2026-11-03", 10, "code.exe", "", 60);
                st3.Save();
            }
            st3.Save();
            double tot = 0; foreach (UsageRow r in new UsageStore(st3.Dir).Rows(null, null)) tot += r.Seconds;
            if (Math.Abs(tot - 120) > 0.01) Problem("save while the file was locked lost data: " + tot + " s on disk, expected 120");
        });
        Log.Path = null;
        TryDelete(dir);
    }

    // ------------------------------------------------------------------ phase 5: a simulated week of ticks
    static void LongRun()
    {
        Console.WriteLine("== Long run: one simulated week of 1 s ticks, commit every 2 s, flush every 10 s (the app: every 60 s)");
        string dir = NewDir("long");
        var st = new UsageStore(dir);
        st.SetTrackTitles(true);
        st.EditSettings(s => { s.TrackSites = true; s.TrackDocs = true; });
        var rnd = new Random(3);
        var tracker = new Tracker(st, () => null, null, 1);
        DateTime when = DateTime.Now.Date.AddDays(-7);
        long mem0 = MemMb();
        var sw = Stopwatch.StartNew();
        double flushMs = 0, worstFlush = 0; int flushes = 0;
        string exe = "code.exe"; string title = "x";
        for (int i = 0; i < 7 * 86400; i++)
        {
            if (i % 120 == 0) { exe = new[] { "chrome.exe", "code.exe", "discord.exe", "game.exe" }[rnd.Next(4)]; }
            if (i % 15 == 0) title = exe == "chrome.exe" ? "Page " + rnd.Next(2000) + " - YouTube - Google Chrome" : exe == "game.exe" ? "FPS " + rnd.Next(144) : "file" + rnd.Next(50) + ".cs - Visual Studio Code";
            bool asleep = when.Hour >= 1 && when.Hour < 8;
            tracker.Tick(i, when = when.AddSeconds(1), asleep ? null : new Sample(exe, null, title, 0));
            if (i % 2 == 0) tracker.Commit();
            if (i % 10 == 0)
            {
                var f = Stopwatch.StartNew(); tracker.FlushInBackground(); double ms = Ms(f);
                flushMs += ms; worstFlush = Math.Max(worstFlush, ms); flushes++;
            }
        }
        tracker.Flush();
        { double a = 0, b = 0; foreach (UsageRow r in st.Rows(null, null)) a += r.Seconds; foreach (UsageRow r in new UsageStore(dir).Rows(null, null)) b += r.Seconds;
          if (Math.Abs(a - b) > 1) Problem("disk has " + b + " s, memory " + a + " s"); }
        long mem1 = MemMb();
        long bytes = 0; foreach (string f in Directory.GetFiles(dir)) bytes += new FileInfo(f).Length;
        Console.WriteLine(string.Format("  {0:N0} ticks in {1:0.0} s; tracker-thread flush avg {2:0.00} ms, worst {3:0.0} ms; memory +{4} MB; files {5:0.0} MB",
            7 * 86400, sw.Elapsed.TotalSeconds, flushMs / flushes, worstFlush, mem1 - mem0, bytes / 1048576.0));
        if (worstFlush > 300) Problem("a flush took " + worstFlush + " ms");
        TryDelete(dir);
    }

    static void TryDelete(string dir) { try { Directory.Delete(dir, true); } catch { } }

    [STAThread]
    static int Main(string[] args)
    {
        string phase = args.Length > 0 ? args[0] : "all";
        int years = args.Length > 1 ? int.Parse(args[1]) : 3;
        try
        {
            if (phase == "all" || phase == "volume") Volume(years);
            if (phase == "all" || phase == "conc") Concurrency(20);
            if (phase == "all" || phase == "edges") Edges();
            if (phase == "all" || phase == "long") LongRun();
        }
        catch (Exception ex) { Problem("harness crashed: " + ex); }
        Console.WriteLine(problems == 0 ? "STRESS: NO PROBLEMS" : "STRESS: " + problems + " PROBLEM(S)");
        return problems == 0 ? 0 : 1;
    }
}
