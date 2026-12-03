using System;
using System.Collections.Generic;
using System.IO;
using TimeTracker;

static class T
{
    static int passed, failed;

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

    static void Near(double expected, double actual, string what)
    {
        Check(Math.Abs(expected - actual) < 1e-6, what + " (expected " + expected + ", got " + actual + ")");
    }

    static void Throws(Action a, string what)
    {
        try { a(); }
        catch (UserException) { passed++; return; }
        catch (Exception ex) { failed++; Console.WriteLine("FAIL: " + what + " threw " + ex.GetType().Name); return; }
        failed++;
        Console.WriteLine("FAIL: " + what + " did not throw");
    }

    static string NewDir()
    {
        string d = Path.Combine(Path.GetTempPath(), "tt-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    static Bucket B(Summary s, string key) { return s.Buckets.Find(b => b.Key == key); }

    static Sample S(string exe, string title = "", double idle = 0) { return new Sample(exe, "C:\\x\\" + exe, title, idle); }

    static double Secs(UsageStore st, string a, string b)
    {
        double t = 0;
        foreach (var r in st.Rows(a, b)) t += r.Seconds;
        return t;
    }

    static void Main()
    {
        TestParseDuration();
        TestFmt();
        TestTracker();
        TestTitles();
        TestPad();
        TestStore();
        TestService();
        TestCategories();
        TestSegments();
        TestComparison();
        TestLimits();
        TestRecapRecords();
        TestBackups();
        TestExtract();
        TestCalendar();
        TestRulesShift();
        TestFocusInput();
        TestSearchGamesDay();
        TestMilestonesSummaryReport();
        TestUiScale();
        TestOnlyCategoryAndView();
        TestHourAxis();
        TestCategoryApps();
        TestDetailsByApp();
        TestChangeAndTone();
        TestStressFixes();
        TestGame();
        TestBadges();
        TestBadges2();
        TestGameResume();
        TestDocs();
        TestRewards();
        Console.WriteLine(failed == 0 ? "ALL " + passed + " CHECKS PASSED" : failed + " FAILED, " + passed + " passed");
        Environment.Exit(failed == 0 ? 0 : 1);
    }

    // ------------------------------------------------------------------
    static void TestParseDuration()
    {
        Near(5400, Service.ParseDuration("1h 30m"), "1h 30m");
        Near(5400, Service.ParseDuration("90m"), "90m");
        Near(5400, Service.ParseDuration("1:30"), "1:30");
        Near(2700, Service.ParseDuration("45"), "bare 45 = minutes");
        Near(5410, Service.ParseDuration("1h30m10s"), "1h30m10s");
        Near(7200, Service.ParseDuration("2h"), "2h");
        Near(5400, Service.ParseDuration("1.5h"), "1.5h");
        Near(3661, Service.ParseDuration("1:01:01"), "1:01:01");
        Near(0, Service.ParseDuration("0"), "0");
        Near(90, Service.ParseDuration("  90S "), "case and spaces");
        Throws(() => Service.ParseDuration(""), "empty");
        Throws(() => Service.ParseDuration("abc"), "abc");
        Throws(() => Service.ParseDuration("-5"), "negative");
        Throws(() => Service.ParseDuration("1h x"), "junk after");
        Throws(() => Service.ParseDuration(new string('9', 400)), "huge number");
    }

    static void TestFmt()
    {
        Eq("45s", Fmt.Dur(45), "Dur 45");
        Eq("12m", Fmt.Dur(12 * 60 + 20), "Dur 12m");
        Eq("3h 05m", Fmt.Dur(3 * 3600 + 5 * 60), "Dur 3h05");
        Eq("0s", Fmt.Dur(-4), "Dur negative");
        Eq("'=cmd", Fmt.CsvSafe("=cmd"), "csv formula guard");
        Eq("\"a,b\"", Fmt.CsvCell("a,b"), "csv quote");
        Eq("\"say \"\"hi\"\"\"", Fmt.CsvCell("say \"hi\""), "csv quote escape");
        Eq("Chrome", Fmt.TitleCase(Fmt.Stem("chrome.exe")), "title case");
        Eq("12a", Fmt.HourLabel(0, true), "hour 0");
        Eq("12p", Fmt.HourLabel(12, true), "hour 12");
        Eq("11p", Fmt.HourLabel(23, true), "hour 23");

        double unit; List<double> ticks; double top; bool hours;
        Fmt.NiceTicks(0, out unit, out ticks, out top, out hours);
        Check(ticks.Count >= 2 && top > 0, "NiceTicks zero still has an axis");
        Fmt.NiceTicks(10 * 3600, out unit, out ticks, out top, out hours);
        Check(hours && top >= 10, "NiceTicks 10h in hours");
        Check(ticks.Count <= 6, "NiceTicks not too many ticks");
        Fmt.NiceTicks(348 * 3600, out unit, out ticks, out top, out hours);
        Check(ticks.Count <= 6 && top >= 348, "NiceTicks for hundreds of hours");
    }

    // ------------------------------------------------------------------
    static Tracker MakeTracker(UsageStore st, string describedName = null)
    {
        return new Tracker(st, () => null, p => describedName, 1.0);
    }

    static void TestTracker()
    {
        string dir = NewDir();
        var st = new UsageStore(dir);
        var tr = MakeTracker(st, "Fancy App");
        DateTime t0 = new DateTime(2026, 12, 2, 10, 0, 0);

        // First tick only starts the clock; time is credited for the interval that has ended.
        tr.Tick(100, t0, S("a.exe"));
        tr.Tick(101, t0.AddSeconds(1), S("a.exe"));
        tr.Tick(102, t0.AddSeconds(2), S("b.exe"));
        tr.Tick(103, t0.AddSeconds(3), S("b.exe"));
        tr.Commit();
        Near(3, Secs(st, "2026-12-02", "2026-12-02"), "3 seconds credited");
        var apps = st.GetApps();
        Eq("Fancy App", apps["a.exe"].Name, "friendly name stored");

        // Long gaps (sleep) are not counted.
        tr.Tick(1000, t0.AddSeconds(900), S("b.exe"));
        tr.Commit();
        Near(3, Secs(st, "2026-12-02", "2026-12-02"), "gap not counted");

        // Idle: the idle interval is credited to the previous app up to the tick that notices.
        tr.Tick(1001, t0.AddSeconds(901), S("b.exe", "", 400));
        Eq("idle", tr.State, "idle state");
        tr.Tick(1002, t0.AddSeconds(902), S("b.exe", "", 401));
        tr.Commit();
        Near(4, Secs(st, "2026-12-02", "2026-12-02"), "idle not credited after it is detected");

        // Pause.
        tr.Tick(1003, t0.AddSeconds(903), S("b.exe"));
        tr.Paused = true;
        tr.Tick(1004, t0.AddSeconds(904), S("b.exe"));
        Eq("paused", tr.State, "paused state");
        tr.Tick(1005, t0.AddSeconds(905), S("b.exe"));
        tr.Paused = false;
        tr.Commit();
        Near(5, Secs(st, "2026-12-02", "2026-12-02"), "pause stops counting");

        // No window.
        tr.Tick(1006, t0.AddSeconds(906), null);
        Eq("none", tr.State, "none state");
        Check(tr.Current == null, "no current when none");

        // Ignored apps are not tracked.
        st.SetIgnored("secret.exe", true);
        tr.Reload();
        double before = Secs(st, "2026-12-02", "2026-12-02");
        tr.Tick(1007, t0.AddSeconds(907), S("secret.exe"));
        tr.Tick(1008, t0.AddSeconds(908), S("secret.exe"));
        tr.Commit();
        Eq("ignored", tr.State, "ignored state");
        Near(before, Secs(st, "2026-12-02", "2026-12-02"), "ignored not counted");

        // Idle limit 0 = never idle.
        st.SetIdleMinutes(0);
        tr.Reload();
        tr.Tick(1009, t0.AddSeconds(909), S("b.exe", "", 99999));
        Eq("active", tr.State, "idle limit 0 never pauses");

        // Flush persists and survives a reload.
        tr.Flush();
        var st2 = new UsageStore(dir);
        Near(Secs(st, "2026-12-02", "2026-12-02"), Secs(st2, "2026-12-02", "2026-12-02"), "persisted");

        // Midnight rollover credits the day the interval ends in; nothing is lost.
        var tr2 = MakeTracker(new UsageStore(NewDir()));
        tr2.Tick(1, new DateTime(2026, 12, 2, 23, 59, 59), S("a.exe"));
        tr2.Tick(2, new DateTime(2026, 12, 3, 0, 0, 0), S("a.exe"));
        tr2.Commit();

        // Thread start/stop works and flushes.
        var st3 = new UsageStore(NewDir());
        int n = 0;
        var tr3 = new Tracker(st3, () => { n++; return S("t.exe"); }, null, 0.05);
        tr3.Start();
        System.Threading.Thread.Sleep(400);
        tr3.Stop();
        Check(n >= 3, "sampler ran in thread");
        Check(Secs(st3, null, null) > 0.1, "thread credited time");
        Check(Secs(new UsageStore(st3.Dir), null, null) > 0.1, "thread data on disk after Stop");
    }

    static void TestTitles()
    {
        var st = new UsageStore(NewDir());
        st.SetTrackTitles(true);
        var tr = MakeTracker(st);
        DateTime t0 = new DateTime(2026, 12, 2, 10, 0, 0);
        double now = 0;
        for (int i = 0; i < 300; i++) { tr.Tick(now++, t0.AddSeconds(i), S("game.exe", "FPS " + i)); }
        tr.Commit();
        var titles = st.Titles("game.exe", null, null, 1000);
        Check(titles.Count <= Tracker.MaxTitles + 1, "title cap holds (" + titles.Count + ")");
        bool other = false;
        foreach (var t in titles) if (t.Title == Tracker.OtherTitles) other = true;
        Check(other, "overflow folds into (other titles)");
        Near(299, Secs(st, null, null), "totals unaffected by title cap");

        var st2 = new UsageStore(NewDir());
        var tr2 = MakeTracker(st2);
        tr2.Tick(0, t0, S("a.exe", "secret title"));
        tr2.Tick(1, t0.AddSeconds(1), S("a.exe", "secret title"));
        tr2.Commit();
        Eq(0, st2.Titles("a.exe", null, null, 10).Count, "titles off = none stored");
    }

    static void TestPad()
    {
        PadState[] state = { null };
        var pad = new PadMonitor(() => state);
        Check(double.IsPositiveInfinity(pad.IdleSeconds(10)), "never used = infinity");
        state = new[] { new PadState() };
        Check(double.IsPositiveInfinity(pad.IdleSeconds(11)), "connected but untouched");
        state = new[] { new PadState { Buttons = 4 } };
        Near(0, pad.IdleSeconds(12), "button press");
        state = new[] { new PadState() };
        Near(0, pad.IdleSeconds(13), "releasing a button counts as activity");
        state = new[] { new PadState { LX = 5000 } };
        Near(1, pad.IdleSeconds(14), "stick inside deadzone ignored");
        state = new[] { new PadState { LX = 20000 } };
        Near(0, pad.IdleSeconds(15), "stick beyond deadzone");
        state = new[] { new PadState { RightTrigger = 20 } };
        Near(5, pad.IdleSeconds(20), "light trigger ignored");
        state = new[] { new PadState { RightTrigger = 200 } };
        Near(0, pad.IdleSeconds(21), "trigger pressed");
        var bad = new PadMonitor(() => { throw new InvalidOperationException(); });
        Check(double.IsPositiveInfinity(bad.IdleSeconds(1)), "read failure is safe");
    }

    // ------------------------------------------------------------------
    static void TestStore()
    {
        string dir = NewDir();
        var st = new UsageStore(dir);
        st.AddUsage("2026-12-02", 9, "a.exe", "t\tab\nc", 60);
        st.AddUsage("2026-12-02", 9, "a.exe", "", 40);
        st.AddUsage("2026-12-02", 10, "b.exe", "", 30);
        st.AddUsage("2026-11-30", 23, "a.exe", "", 20);
        st.Save();
        Check(File.Exists(Path.Combine(dir, "usage-2026-12.tsv")), "month file written");
        Check(File.Exists(Path.Combine(dir, "usage-2026-11.tsv")), "second month file written");
        Check(Directory.GetFiles(dir, "*.tmp").Length == 0, "no temp files left");

        var st2 = new UsageStore(dir);
        Near(150, Secs(st2, null, null), "reload total");
        Near(30, Secs(st2, "2026-11-01", "2026-11-30") + 10, "range filter");
        Eq("2026-11-30", st2.FirstDay(), "first day");
        Eq(1, st2.Titles("a.exe", null, null, 5).Count, "title kept with tabs/newlines flattened");
        Check(st2.Titles("a.exe", null, null, 5)[0].Title == "t ab c", "title sanitized");
        Check(st2.IgnoredSet().Contains("lockapp.exe"), "default ignored apps");

        // Corrupt lines are skipped, not fatal.
        File.AppendAllText(Path.Combine(dir, "usage-2026-12.tsv"), "garbage\n2026-13-45\t1\tx\t\t5\n2026-12-02\t99\tx\t\t5\n2026-12-02\t1\tx\t\t-5\n2026-12-02\t1\tx\t\tNaN\n");
        var st3 = new UsageStore(dir);
        Near(150, Secs(st3, null, null), "corrupt rows ignored");

        // SetDayTotal: raise, lower, zero.
        st3.SetDayTotal("a.exe", "2026-12-02", 200);
        Near(200, Secs(st3, "2026-12-02", "2026-12-02") - 30, "raise inserts the difference");
        st3.SetDayTotal("a.exe", "2026-12-02", 50);
        Near(50, Secs(st3, "2026-12-02", "2026-12-02") - 30, "lower scales down");
        st3.SetDayTotal("a.exe", "2026-12-02", 0);
        Near(30, Secs(st3, "2026-12-02", "2026-12-02"), "zero removes");
        st3.SetDayTotal("new.exe", "2026-12-01", 600);
        Near(600, Secs(st3, "2026-12-01", "2026-12-01"), "set on empty day");
        Check(st3.GetApps().ContainsKey("new.exe"), "new app registered");

        // Delete + clear remove the files when they become empty.
        st3.DeleteUsage("a.exe", null);
        st3.Save();
        Check(!File.Exists(Path.Combine(dir, "usage-2026-11.tsv")), "empty month file removed");
        st3.ClearUsage();
        st3.Save();
        Eq(0, new UsageStore(dir).Rows(null, null).Count, "clear all");

        // Settings and names persist.
        st3.SetIdleMinutes(12);
        st3.SetTrackTitles(true);
        st3.SetCustomName("a.exe", "My A");
        st3.SetIgnored("a.exe", true);
        st3.Save();
        var st4 = new UsageStore(dir);
        Eq(12, st4.GetSettings().IdleMinutes, "idle persisted");
        Check(st4.GetSettings().TrackTitles, "titles persisted");
        Eq("My A", st4.GetApps()["a.exe"].DisplayName, "custom name persisted");
        Check(st4.GetApps()["a.exe"].Ignored, "ignored persisted");
        Throws(() => st4.SetIdleMinutes(-1), "negative idle");
        Throws(() => st4.SetIdleMinutes(241), "idle too large");

        // Concurrency smoke test: writers and saver at once.
        var st5 = new UsageStore(NewDir());
        var threads = new List<System.Threading.Thread>();
        for (int i = 0; i < 4; i++)
        {
            var th = new System.Threading.Thread(() =>
            {
                for (int j = 0; j < 500; j++) { st5.AddUsage("2026-12-02", j % 24, "x.exe", "", 1); if (j % 100 == 0) st5.Save(); }
            });
            threads.Add(th); th.Start();
        }
        foreach (var th in threads) th.Join();
        st5.Save();
        Near(2000, Secs(new UsageStore(st5.Dir), null, null), "concurrent writers lose nothing");
    }

    // ------------------------------------------------------------------
    static void TestService()
    {
        var st = new UsageStore(NewDir());
        DateTime today = new DateTime(2026, 12, 2);
        var tr = MakeTracker(st);
        var svc = new Service(st, tr, () => today);

        st.AddUsage("2026-12-02", 9, "a.exe", "", 3600);
        st.AddUsage("2026-12-02", 14, "b.exe", "", 1800);
        st.AddUsage("2026-12-01", 9, "a.exe", "", 600);

        // Single day -> hourly buckets.
        var day = svc.GetSummary("2026-12-02", "2026-12-02");
        Eq("hour", day.Kind, "hour kind");
        Eq(24, day.Buckets.Count, "24 hour buckets");
        Near(5400, day.Total, "day total");
        Eq("a.exe", day.Apps[0].Exe, "biggest first");
        Eq("A", day.Apps[0].Name, "fallback name");
        Near(3600, B(day, "9").Apps["a.exe"], "hour 9 bucket");

        // Range -> daily buckets with empty days filled in.
        var wk = svc.GetSummary("2026-11-28", "2026-12-02");
        Eq("day", wk.Kind, "day kind");
        Eq(5, wk.Buckets.Count, "5 day buckets");
        Eq("2026-11-28", wk.Buckets[0].Key, "first day bucket");
        Near(0, wk.Buckets[0].Total, "empty day bucket");

        // Long range -> weekly buckets, week starts Monday.
        st.AddUsage("2026-03-04", 10, "a.exe", "", 100);   // a Wednesday
        var yr = svc.GetSummary("2026-01-01", "2026-12-02");
        Eq("week", yr.Kind, "week kind");
        Eq("2025-12-29", yr.Buckets[0].Key, "first week starts on a Monday");
        bool found = false;
        foreach (var b in yr.Buckets) if (b.Key == "2026-03-02") { found = true; Near(100, b.Total, "week bucket total"); }
        Check(found, "Monday of March 4 week present");

        // Daily average counts only days since first use.
        var all = svc.GetSummary(null, null);
        Eq("2026-03-04", all.Start, "default start is first day");
        Eq(274, all.Days, "days elapsed since first use");
        Throws(() => svc.GetSummary("2026-12-03", "2026-12-02"), "start after end");
        Throws(() => svc.GetSummary("nonsense", null), "bad date");

        // Average does not dilute days before first use.
        var st2 = new UsageStore(NewDir());
        var svc2 = new Service(st2, MakeTracker(st2), () => today);
        st2.AddUsage("2026-12-02", 1, "a.exe", "", 7200);
        var s2 = svc2.GetSummary("2026-11-01", "2026-12-02");
        Eq(1, s2.Days, "only one recordable day");
        Near(7200, s2.DailyAvg, "average over recordable days");

        // Editing.
        svc.SetUsage("A.EXE ", "2026-12-01", "2h");
        Near(7200, Secs(st, "2026-12-01", "2026-12-01"), "set usage");
        Throws(() => svc.SetUsage("a.exe", "2026-12-03", "1h"), "future");
        Throws(() => svc.SetUsage("a.exe", "2026-12-01", "25h"), "over 24h");
        Throws(() => svc.SetUsage("a.exe", "2026-12-01", "xyz"), "bad duration");
        Throws(() => svc.SetUsage("", "2026-12-01", "1h"), "bad app");
        svc.Rename("a.exe", "  Alpha  ");
        Eq("Alpha", svc.GetSummary("2026-12-02", "2026-12-02").Apps[0].Name, "rename shows up");
        svc.Rename("a.exe", "");
        Eq("A", svc.GetSummary("2026-12-02", "2026-12-02").Apps[0].Name, "rename cleared");

        var detail = svc.GetAppDetail("a.exe", null, null);
        Check(detail.Days.Count >= 2, "detail has days");
        Check(string.CompareOrdinal(detail.Days[0].Day, detail.Days[1].Day) > 0, "newest day first");

        svc.SetIgnored("b.exe", true);
        Check(st.IgnoredSet().Contains("b.exe"), "ignored set");
        svc.DeleteUsage("a.exe", "2026-12-01");
        Near(0, Secs(st, "2026-12-01", "2026-12-01"), "delete one day");

        // CSV.
        st.SetCustomName("a.exe", "=evil");
        string csv = svc.ExportCsv();
        string[] lines = csv.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
        Eq("date,app,exe,seconds,hh:mm:ss", lines[0], "csv header");
        Check(csv.Contains("'=evil"), "csv formula guarded");
        Check(csv.Contains(",3600,1:00:00"), "csv duration column");

        // Live data shows up in status without waiting for a flush.
        DateTime t0 = new DateTime(2026, 12, 2, 12, 0, 0);
        tr.Tick(0, t0, S("live.exe", "Window"));
        tr.Tick(1, t0.AddSeconds(1), S("live.exe", "Window"));
        var status = svc.GetStatus();
        Eq("active", status.State, "status active");
        Eq("live.exe", status.Exe, "status exe");
        Check(status.TodaySeconds >= 5400 + 1 - 1e-6, "status includes unflushed time");

        svc.ClearAll();
        Near(0, svc.GetSummary("2026-12-02", "2026-12-02").Total, "clear all");

        // Settings round trip.
        bool auto = false;
        svc.GetAutostart = () => auto;
        svc.SetAutostart = v => auto = v;
        svc.UpdateSettings(10, true, true);
        var sv = svc.GetSettings();
        Eq(10, sv.IdleMinutes, "idle via service");
        Check(sv.TrackTitles && sv.Autostart, "titles + autostart via service");
        Check(sv.IgnoredApps.Exists(a => a.Exe == "lockapp.exe"), "ignored list");
        Throws(() => svc.UpdateSettings(999, null, null), "idle out of range");
    }

    // ------------------------------------------------------------------ new features
    static Service Svc(UsageStore st, DateTime today) { return new Service(st, MakeTracker(st), () => today); }

    static void TestCategories()
    {
        Eq("Browsing", Categories.Guess("chrome.exe", null), "guess browser");
        Eq("Games", Categories.Guess("eldenring.exe", @"D:\SteamLibrary\steamapps\common\ELDEN RING\Game\eldenring.exe"), "guess game by folder");
        Eq("Other", Categories.Guess("mystery.exe", @"C:\Tools\mystery.exe"), "unknown = Other");

        string dir = NewDir();
        var st = new UsageStore(dir);
        var svc = Svc(st, new DateTime(2026, 12, 2));
        st.AddUsage("2026-12-02", 9, "chrome.exe", "", 600);
        st.AddUsage("2026-12-02", 9, "firefox.exe", "", 300);
        st.AddUsage("2026-12-02", 10, "code.exe", "", 900);
        st.AddUsage("2026-12-02", 11, "mygame.exe", "", 1200);
        var sum = svc.GetSummary("2026-12-02", "2026-12-02", true);
        var by = new Dictionary<string, double>();
        foreach (var a in sum.Apps) by[a.Name] = a.Seconds;
        Near(900, by["Browsing"], "browsers grouped");
        Near(900, by["Work"], "work grouped");
        Near(1200, by["Other"], "unknown in Other");
        Check(sum.Apps[0].Exe.StartsWith("cat:"), "category keys");
        Near(1800, B(sum, "9").Total + B(sum, "10").Total, "buckets keep totals");

        svc.SetCategory("mygame.exe", "games");   // reuses the built-in spelling
        Eq("Games", svc.GetAppDetail("mygame.exe", null, null).Category, "category set");
        Check(!svc.GetAppDetail("mygame.exe", null, null).CategoryIsAuto, "not auto after set");
        svc.SetCategory("code.exe", "Side projects");
        Check(svc.AllCategories().Contains("Side projects"), "custom category listed");
        st.Save();
        Eq("Side projects", new UsageStore(dir).GetApps()["code.exe"].Category, "category persisted");
        svc.SetCategory("code.exe", "");
        Check(svc.GetAppDetail("code.exe", null, null).CategoryIsAuto, "cleared back to auto");

        // old apps.tsv (5 columns) still loads
        string d2 = NewDir();
        File.WriteAllText(Path.Combine(d2, "apps.tsv"), "x.exe\t\tX App\t\t0\n");
        Eq("X App", new UsageStore(d2).GetApps()["x.exe"].DisplayName, "old apps file loads");
    }

    static void TestSegments()
    {
        string dir = NewDir();
        var st = new UsageStore(dir);
        st.EditSettings(x => x.DayStartHour = 0);
        var tr = MakeTracker(st);
        DateTime t0 = new DateTime(2026, 12, 2, 9, 0, 0);
        double now = 0;
        for (int i = 0; i <= 60; i++) tr.Tick(now++, t0.AddSeconds(i), S("a.exe"));
        for (int i = 61; i <= 90; i++) tr.Tick(now++, t0.AddSeconds(i), S("b.exe"));
        for (int i = 91; i <= 100; i++) tr.Tick(now++, t0.AddSeconds(i), S("a.exe"));
        var segs = st.Segments("2026-12-02");
        Eq(3, segs.Count, "three stretches");
        Eq("a.exe", segs[0].Exe, "first app");
        Near(61, segs[0].Length, "first stretch length");
        Near(9 * 3600, segs[0].Start, "starts at 9:00");
        Near(30, segs[1].Length, "second stretch");

        // away for a while = a new stretch, even in the same app
        tr.Tick(now++, t0.AddSeconds(101), S("a.exe", "", 9999));
        tr.Tick(now++, t0.AddSeconds(500), S("a.exe"));
        tr.Tick(now++, t0.AddSeconds(501), S("a.exe"));
        Eq(4, st.Segments("2026-12-02").Count, "gap splits stretches");

        tr.Flush();
        var st2 = new UsageStore(dir);
        Eq(4, st2.Segments("2026-12-02").Count, "segments persisted");
        string day;
        Segment longest = st2.LongestSegment(null, null, out day);
        Near(61, longest.Length, "longest found");
        Eq("2026-12-02", day, "longest day");
        st2.DeleteUsage("a.exe", null);
        Eq(1, st2.Segments("2026-12-02").Count, "deleting an app removes its stretches");
        st2.ClearUsage();
        Eq(0, st2.Segments("2026-12-02").Count, "clear all removes stretches");
    }

    static void TestComparison()
    {
        var st = new UsageStore(NewDir());
        DateTime now = new DateTime(2026, 12, 2, 14, 30, 0);
        var svc = Svc(st, now.Date);
        st.AddUsage("2026-12-01", 9, "a.exe", "", 3600);    // yesterday morning
        st.AddUsage("2026-12-01", 14, "a.exe", "", 1800);   // yesterday 2-3pm: half counts at 2:30
        st.AddUsage("2026-12-01", 20, "a.exe", "", 3600);   // yesterday evening: not yet
        st.AddUsage("2026-12-02", 10, "a.exe", "", 1200);
        var c = svc.GetComparison("2026-12-02", "2026-12-02", now);
        Near(1200, c.Current, "today so far");
        Near(3600 + 900, c.Previous, "yesterday cut at the same time");
        Eq("vs yesterday at this time", c.Label, "label today");

        var past = svc.GetComparison("2026-12-01", "2026-12-01", now);
        Check(past == null, "nothing recorded the day before the first day");

        st.AddUsage("2026-11-20", 9, "a.exe", "", 100);
        var wk = svc.GetComparison("2026-11-26", "2026-12-02", now);
        Eq("vs the 7 days before", wk.Label, "week label");
        Near(100, wk.Previous, "previous week");
        Check(svc.GetComparison(null, "2026-12-02", now) == null, "no comparison for all time");
    }

    static void TestLimits()
    {
        string dir = NewDir();
        var st = new UsageStore(dir);
        DateTime now = new DateTime(2026, 12, 2, 15, 0, 0);
        var svc = Svc(st, now.Date);
        svc.SetLimit("chrome.exe", "1h");
        svc.SetLimit("cat:Games", "2h");
        Throws(() => svc.SetLimit("chrome.exe", "30s"), "too small");
        Throws(() => svc.SetLimit("chrome.exe", "25h"), "too big");
        Throws(() => svc.SetLimit("", "1h"), "no key");
        Eq(2, new UsageStore(dir).GetLimits().Count, "limits persisted");

        st.AddUsage("2026-12-02", 9, "chrome.exe", "", 3000);
        Eq(0, svc.NewlyReachedLimits(now).Count, "under limit");
        st.AddUsage("2026-12-02", 10, "chrome.exe", "", 700);
        var hit = svc.NewlyReachedLimits(now);
        Eq(1, hit.Count, "limit reached");
        Eq("chrome.exe", hit[0].Key, "which limit");
        Eq(0, svc.NewlyReachedLimits(now).Count, "only reported once");
        svc.SetLimit("chrome.exe", "2h");
        st.AddUsage("2026-12-02", 11, "chrome.exe", "", 4000);
        Eq(1, svc.NewlyReachedLimits(now).Count, "new limit value reported again");
        Eq(0, svc.NewlyReachedLimits(now.AddDays(1)).Count, "new day starts clean");

        st.SetCategory("eldenring.exe", "Games");
        st.AddUsage("2026-12-02", 12, "eldenring.exe", "", 7300);
        var statuses = svc.GetLimitStatuses(now.Date);
        LimitStatus g = statuses.Find(x => x.Key == "cat:Games");
        Check(g != null && g.Over && Math.Abs(g.UsedSeconds - 7300) < 1e-6, "category limit counts its apps");
        svc.SetLimit("cat:Games", "");
        Eq(1, svc.GetLimitStatuses(now.Date).Count, "limit removed");
    }

    static void TestRecapRecords()
    {
        var st = new UsageStore(NewDir());
        DateTime now = new DateTime(2026, 12, 2, 12, 0, 0);    // a Wednesday
        var svc = Svc(st, now.Date);
        Check(svc.DueRecap(now) == null, "no recap without data");
        Check(svc.DueRecap(now) == null, "still none");

        var st2 = new UsageStore(NewDir());
        var svc2 = Svc(st2, now.Date);
        st2.AddUsage("2026-11-24", 9, "chrome.exe", "", 3600);    // last week (Mon Nov 23 - Sun Nov 29)
        st2.AddUsage("2026-11-25", 9, "code.exe", "", 7200);
        st2.AddUsage("2026-11-18", 9, "code.exe", "", 1800);      // the week before
        st2.AddSegment("2026-11-25", "code.exe", 3600, 3600 + 5000);
        Recap r = svc2.DueRecap(now);
        Check(r != null, "recap due (catch-up later in the week)");
        DateTime monEarly = new DateTime(2026, 11, 30, 7, 59, 0), monMorning = new DateTime(2026, 11, 30, 8, 0, 0);
        var st3 = new UsageStore(NewDir());
        var svc3 = Svc(st3, monEarly.Date);
        st3.AddUsage("2026-11-24", 9, "chrome.exe", "", 3600);
        Check(svc3.DueRecap(monEarly) == null, "not before Monday 8 AM");
        Check(svc3.DueRecap(new DateTime(2026, 11, 29, 20, 0, 0)) == null, "not on Sunday");
        Check(svc3.DueRecap(monMorning) != null, "due Monday 8 AM");
        Eq("2026-11-23", r.WeekStart, "recap week starts Monday");
        Near(10800, r.Total, "recap total");
        Near(1800, r.PrevTotal, "previous week");
        Eq("code.exe", r.TopApps[0].Exe, "top app");
        Eq("2026-11-25", r.BusiestDay.Day, "busiest day");
        Near(5000, r.LongestSession.Length, "longest session in recap");
        svc2.MarkRecapShown(now);
        Check(svc2.DueRecap(now) == null, "shown once per week");

        st2.AddUsage("2026-12-01", 9, "chrome.exe", "", 600);
        st2.AddUsage("2026-12-02", 9, "chrome.exe", "", 600);
        var rec = svc2.GetRecords(now.Date);
        Near(10800 + 1800 + 1200, rec.AllTime, "all time");
        Eq("2026-11-25", rec.BusiestDay.Day, "busiest day ever");
        Eq("code.exe", rec.MostUsedApp.Exe, "most used ever");
        Eq(5, rec.TopDays.Count, "top 5 days");
        Eq("2026-11-25", rec.TopDays[0].Day, "biggest day first");
        Eq("Code", rec.TopDays[0].TopApp, "top app of that day");
        Check(rec.TopDays[1].Seconds >= rec.TopDays[2].Seconds && rec.TopDays[3].Seconds >= rec.TopDays[4].Seconds, "sorted");
        Eq(2, rec.ActiveStreak, "active streak: Dec 1-2");
        Check(!rec.HasLimits && rec.CurrentStreak == 0, "no limit streak without limits");

        svc2.SetLimit("chrome.exe", "15m");
        st2.AddUsage("2026-11-30", 9, "chrome.exe", "", 2000);   // over the limit on Nov 30
        rec = svc2.GetRecords(now.Date);
        Check(rec.HasLimits, "has limits");
        Eq(2, rec.CurrentStreak, "under limits Dec 1 and Dec 2");
        Eq(6, rec.BestStreak, "best: Nov 18-23 (Nov 24 was over too)");
    }

    static void TestBackups()
    {
        string dir = NewDir();
        var st = new UsageStore(dir);
        var svc = Svc(st, new DateTime(2026, 12, 2));
        st.AddUsage("2026-12-02", 9, "a.exe", "", 600);
        st.SetLimit("a.exe", 3600);
        Check(svc.AutoBackup(new DateTime(2026, 12, 2)), "backup made");
        Check(!svc.AutoBackup(new DateTime(2026, 12, 2)), "once per day");
        Check(File.Exists(Path.Combine(dir, "backups", "2026-12-02", "usage-2026-12.tsv")), "backup has data");

        st.AddUsage("2026-12-02", 10, "b.exe", "", 900);
        st.ClearUsage();
        st.Save();
        Near(0, Secs(st, null, null), "data cleared");
        svc.RestoreBackup("2026-12-02");
        Near(600, Secs(st, null, null), "restored");
        Eq(1, st.GetLimits().Count, "limits restored");
        Check(Directory.Exists(Path.Combine(dir, "backups", "before-restore")), "pre-restore copy kept");
        Throws(() => svc.RestoreBackup("../etc"), "bad name rejected");
        Throws(() => svc.RestoreBackup("2020-01-01"), "missing backup");

        for (int i = 1; i <= 20; i++) st.AutoBackup(new DateTime(2026, 12, 2).AddDays(i));
        var list = svc.ListBackups();
        Eq(UsageStore.KeepBackups, list.Count, "old backups pruned");
        Eq("2026-12-22", list[0], "newest first");
        Check(Directory.Exists(Path.Combine(dir, "backups", "before-restore")), "named backups are not pruned");
        Check(new UsageStore(dir).GetSettings().LastBackup == "2026-12-22", "last backup remembered");

        // the extra copy: every backup also goes to <folder>/Time Tracker backups, pruned the same way
        string outer = NewDir();
        string mine = Path.Combine(outer, "2026-01-01");   // a dated folder of the user's own, next to ours: never touched
        Directory.CreateDirectory(mine);
        Throws(() => svc.SetBackupCopy(Path.Combine(outer, "nope")), "a missing folder is refused");
        Throws(() => svc.SetBackupCopy(Path.Combine(dir, "backups")), "the data folder itself is refused");
        svc.SetBackupCopy(outer);
        string root = Path.Combine(outer, UsageStore.CopyFolderName);
        Check(File.Exists(Path.Combine(root, "2026-12-22", "usage-2026-12.tsv")), "turning it on copies the newest backup");
        st.Save();
        Eq(Path.GetFullPath(outer), new UsageStore(dir).GetSettings().BackupCopy, "the folder is remembered");
        for (int i = 21; i <= 40; i++) st.AutoBackup(new DateTime(2026, 12, 2).AddDays(i));
        var copies = svc.ListBackupCopies();
        Eq(UsageStore.KeepBackups, copies.Count, "copies are pruned to " + UsageStore.KeepBackups);
        Eq("2027-01-11", copies[0], "each daily backup is copied");
        Check(Directory.Exists(mine), "nothing outside our own subfolder is touched");
        Check(svc.BackupCopyError == null, "no error");
        Directory.Delete(outer, true);                       // like an unplugged USB drive
        Check(!st.AutoBackup(new DateTime(2027, 1, 11)) && svc.BackupCopyError == null, "no backup twice a day");
        svc.BackupNow(new DateTime(2027, 1, 12));
        Check(svc.BackupCopyError != null && !Directory.Exists(outer), "a missing folder is reported, never made up");
        Check(File.Exists(Path.Combine(dir, "backups", "2027-01-12", "usage-2026-12.tsv")), "the normal backup still works");
        svc.SetBackupCopy("");
        Eq("", svc.BackupCopy, "turned off");
        Check(svc.BackupCopyRoot == null && svc.ListBackupCopies().Count == 0, "off: no copies");
    }

    // ------------------------------------------------------------------ v1.3 features
    static void TestCalendar()
    {
        var st = new UsageStore(NewDir());
        st.SetCategory("code.exe", "Work"); st.SetCategory("game.exe", "Games"); st.SetCategory("chrome.exe", "Browsing");
        st.AddUsage("2025-12-30", 10, "chrome.exe", "", 600);                 // last year: only sets the first year
        st.AddUsage("2026-01-05", 9, "code.exe", "", 3600); st.AddUsage("2026-01-05", 10, "code.exe", "", 3600); st.AddUsage("2026-01-05", 11, "code.exe", "", 1800);
        st.AddUsage("2026-01-06", 20, "game.exe", "", 3600); st.AddUsage("2026-01-06", 21, "game.exe", "", 3600);
        st.AddUsage("2026-01-07", 12, "chrome.exe", "", 3600);
        st.AddUsage("2026-01-07", 13, "hidden.exe", "", 9000);
        st.SetIgnored("hidden.exe", true);
        st.AddUsage("2026-01-09", 12, "chrome.exe", "", 30);                    // under a minute: not a used day
        var svc = Svc(st, new DateTime(2026, 1, 10));
        CalendarYear cy = svc.GetCalendar(2026);
        Eq(2025, cy.FirstYear, "calendar: the first year with data");
        Eq(2026, cy.LastYear, "calendar: up to this year");
        Near(9000, cy.At(new DateTime(2026, 1, 5), 0), "calendar: a day's total");
        Near(9000, cy.At(new DateTime(2026, 1, 5), 1), "calendar: a day's Work");
        Near(7200, cy.At(new DateTime(2026, 1, 6), 2), "calendar: a day's games");
        Near(3600, cy.At(new DateTime(2026, 1, 7), 0), "calendar: ignored apps don't count");
        Eq(0, CalendarYear.Level(30, 0), "level 0 under a minute");
        Eq(1, CalendarYear.Level(3600, 0), "level 1: under 2 h");
        Eq(3, CalendarYear.Level(6 * 3600, 0), "level 3: 5-8 h");
        Eq(4, CalendarYear.Level(9 * 3600, 0), "level 4: 8 h+");
        Eq(4, CalendarYear.Level(5 * 3600, 1), "Work steps are smaller: 5 h is the top");
        int used, run; double total, best; string bestDay;
        cy.Facts(0, out used, out total, out bestDay, out best, out run);
        Eq(3, used, "calendar: days used");
        Eq(3, run, "calendar: longest run");
        Eq("2026-01-05", bestDay, "calendar: best day");
        Near(9000 + 7200 + 3600 + 30, total, "calendar: total");
        cy.Facts(2, out used, out total, out bestDay, out best, out run);
        Check(used == 1 && bestDay == "2026-01-06", "calendar: games only");
        Eq(0, svc.GetCalendar(2025).Days.ContainsKey("2026-01-05") ? 1 : 0, "calendar: another year is separate");
    }

    static void TestExtract()
    {
        Eq("YouTube", Extract.SiteOf("chrome.exe", "Cat video compilation - YouTube - Google Chrome"), "youtube");
        Eq("YouTube", Extract.SiteOf("msedge.exe", "Lofi beats - YouTube and 3 more pages - Profile 1 - Microsoft\u200b Edge"), "edge suffix");
        Eq("The Verge", Extract.SiteOf("firefox.exe", "Some article headline - The Verge \u2014 Mozilla Firefox"), "last part = site");
        Eq("Reddit", Extract.SiteOf("chrome.exe", "r/pcgaming on Reddit: New GPU - Google Chrome"), "reddit");
        Check(Extract.SiteOf("chrome.exe", "New Tab - Google Chrome") == null, "new tab ignored");
        Check(Extract.SiteOf("code.exe", "file.cs - YouTube") == null, "not a browser");
        Eq("report.docx", Extract.DocOf("winword.exe", "report.docx - Word"), "word");
        Eq("Tests.cs", Extract.DocOf("code.exe", "\u25cf Tests.cs - TimeTrackerNative - Visual Studio Code"), "vs code dirty marker");
        Eq("notes.txt", Extract.DocOf("notepad++.exe", "C:\\Users\\me\\notes.txt - Notepad++"), "notepad++ path");
        Eq("art.psd", Extract.DocOf("photoshop.exe", "art.psd @ 66.7% (RGB/8) - Adobe Photoshop"), "photoshop");
        Check(Extract.DocOf("chrome.exe", "x.docx - Word") == null, "not an editor");

        // private windows: their pages are never stored
        Check(Extract.IsPrivateWindow("firefox.exe", "Secret page — Mozilla Firefox Private Browsing"), "firefox private");
        Check(Extract.IsPrivateWindow("chrome.exe", "Secret page - Google Chrome (Incognito)"), "chrome incognito");
        Check(Extract.IsPrivateWindow("msedge.exe", "Secret page - [InPrivate] - Microsoft​ Edge"), "edge inprivate");
        Check(Extract.IsPrivateWindow("msedge.exe", "Secret page and 2 more pages - [InPrivate] - Microsoft Edge"), "edge inprivate, several tabs");
        Check(Extract.IsPrivateWindow("brave.exe", "Secret page - Brave (Private)"), "brave private");
        Check(!Extract.IsPrivateWindow("firefox.exe", "What is Private Browsing? — Mozilla Firefox"), "a page about private browsing isn't private");
        Check(!Extract.IsPrivateWindow("chrome.exe", "Incognito - Wikipedia - Google Chrome"), "an article called Incognito isn't private");
        Check(!Extract.IsPrivateWindow("chrome.exe", "Cat video - YouTube - Google Chrome"), "a normal window");
        Check(!Extract.IsPrivateWindow("code.exe", "notes - Private"), "not a browser");

        var st = new UsageStore(NewDir());
        st.EditSettings(x => { x.DayStartHour = 0; x.TrackTitles = true; });
        var svc = Svc(st, new DateTime(2026, 12, 2));
        var tr = MakeTracker(st);
        DateTime t0 = new DateTime(2026, 12, 2, 20, 0, 0);
        double now = 0;
        for (int i = 0; i <= 10; i++) tr.Tick(now++, t0.AddSeconds(i), S("firefox.exe", "Secret page - Reddit — Mozilla Firefox Private Browsing"));
        for (int i = 11; i <= 20; i++) tr.Tick(now++, t0.AddSeconds(i), S("firefox.exe", "Open page - GitHub — Mozilla Firefox"));
        tr.Tick(now++, t0.AddSeconds(21), null);
        tr.Commit();
        double secs = 0; bool leaked = false, placeholder = false;
        foreach (UsageRow r in st.Rows("2026-12-02", "2026-12-02")) secs += r.Seconds;
        foreach (TitleTotal t in st.Titles("firefox.exe", "2026-12-02", "2026-12-02", 50))
        {
            if ((t.Title ?? "").Contains("Secret")) leaked = true;
            if (t.Title == Tracker.PrivateTitle && t.Seconds >= 9) placeholder = true;
        }
        Check(Math.Abs(secs - 21) < 0.5, "a private window's time still counts (" + secs + " s)");
        Check(!leaked && placeholder, "its page titles are stored as \"" + Tracker.PrivateTitle + "\"");
        var sites = st.StatsByDay("2026-12-02", "2026-12-02", "site" + UsageStore.Sep);
        bool redditSite = false, githubSite = false;
        foreach (var e in sites) { if (e.Value.Key.EndsWith("Reddit")) redditSite = true; if (e.Value.Key.EndsWith("GitHub")) githubSite = true; }
        Check(!redditSite && githubSite, "no site is recorded for a private window");
    }

    static void TestRulesShift()
    {
        // title rules move matching time into another category without changing the app's total
        var st = new UsageStore(NewDir());
        st.EditSettings(x => x.DayStartHour = 0);
        var svc = Svc(st, new DateTime(2026, 12, 2));
        svc.AddRule("YouTube", "", "Entertainment");
        Throws(() => svc.AddRule("", "", "Games"), "empty rule");
        var tr = MakeTracker(st);
        DateTime t0 = new DateTime(2026, 12, 2, 20, 0, 0);
        double now = 0;
        for (int i = 0; i <= 10; i++) tr.Tick(now++, t0.AddSeconds(i), S("chrome.exe", "Video - YouTube - Google Chrome"));
        for (int i = 11; i <= 20; i++) tr.Tick(now++, t0.AddSeconds(i), S("chrome.exe", "Docs - Google Docs - Google Chrome"));
        tr.Tick(now++, t0.AddSeconds(21), null);
        tr.Commit();
        var cats = svc.GetSummary("2026-12-02", "2026-12-02", true);
        var by = new Dictionary<string, double>();
        foreach (var a in cats.Apps) by[a.Name] = a.Seconds;
        Near(11, by["Entertainment"], "rule category");
        Near(10, by["Browsing"], "rest stays Browsing");
        Near(21, svc.GetSummary("2026-12-02", "2026-12-02").Apps[0].Seconds, "app total unchanged");
        var sites = svc.GetSites(null, null);
        Eq("YouTube", sites[0].Name, "site recorded");
        Near(11, sites[0].Seconds, "site time");
        Eq("Google Docs", sites[1].Name, "second site");
        Check(st.Segments("2026-12-02")[0].Cat == "Entertainment", "timeline knows the rule category");
        Near(21, st.StatSums(null, null, "on")["on"], "PC-on time");
        svc.RemoveRule(0);
        Eq(0, svc.GetRules().Count, "rule removed");

        // late-night shift: 1 AM still counts as the previous day; hours run 4 AM .. 3 AM
        var st2 = new UsageStore(NewDir());
        st2.EditSettings(x => x.DayStartHour = 4);
        var tr2 = MakeTracker(st2);
        DateTime late = new DateTime(2026, 12, 3, 1, 0, 0);
        tr2.Tick(0, late, S("game.exe"));
        tr2.Tick(1, late.AddSeconds(1), S("game.exe"));
        tr2.Commit();
        Near(1, Secs(st2, "2026-12-02", "2026-12-02"), "1 AM counts as the previous day");
        Near(0, Secs(st2, "2026-12-03", "2026-12-03"), "not the calendar day");
        Near(25 * 3600 + 1, st2.Segments("2026-12-02")[0].End, "timeline counts from midnight (1 AM next day = 25h)");
        var svc2 = Svc(st2, new DateTime(2026, 12, 2));
        var day = svc2.GetSummary("2026-12-02", "2026-12-02");
        Eq("4", day.Buckets[0].Key, "first hour 4 AM");
        Eq("3", day.Buckets[23].Key, "last hour 3 AM");
        Eq(new DateTime(2026, 12, 2), Tracker.LogicalDay(new DateTime(2026, 12, 3, 3, 59, 0), 4), "3:59 AM is still yesterday");
        Eq(new DateTime(2026, 12, 3), Tracker.LogicalDay(new DateTime(2026, 12, 3, 4, 0, 0), 4), "4 AM starts the new day");
        Throws(() => svc2.UpdateSettings2(7, null, null, null, null, null), "day start too late");
    }

    static void TestFocusInput()
    {
        DateTime t0 = new DateTime(2026, 12, 2, 10, 0, 0);
        var f = new FocusSession(t0, 25, new[] { "Social", "Entertainment" });
        for (int i = 1; i <= 60; i++) f.Tick(t0.AddSeconds(i), "Code", "Work");
        bool entered = f.Tick(t0.AddSeconds(61), "Discord", "Social");
        Check(entered, "switching to Discord is a distraction");
        for (int i = 62; i <= 90; i++) Check(!f.Tick(t0.AddSeconds(i), "Discord", "Social"), "only reported once");
        for (int i = 91; i <= 100; i++) f.Tick(t0.AddSeconds(i), null, null);   // away: not counted
        Near(59, f.Focused, "focused seconds");
        Near(30, f.Distracted, "distracted seconds");
        Eq(1, f.Distractions, "one distraction");
        Check(f.Summary().Contains("Discord"), "summary names the distraction");
        Check(!f.IsOver(t0.AddMinutes(24)) && f.IsOver(t0.AddMinutes(25)), "ends after 25 minutes");

        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 12, 2));
        Throws(() => svc.StartFocus(0, null, t0), "bad length");
        svc.StartFocus(1, new[] { "Social" }, t0);
        Check(svc.FocusTick(t0.AddSeconds(30)) == null, "nothing yet");
        var ev = svc.FocusTick(t0.AddSeconds(61));
        Check(ev != null && ev.Kind == "finished", "finishes");
        Check(svc.Focus == null, "session cleared");
        Eq(1, st.GetFocus().Count, "focus saved");
        Eq(1, svc.GetRecords(new DateTime(2026, 12, 2)).FocusSessions, "records count focus sessions");

        var agg = new InputAggregator();
        string cur = "code.exe";
        agg.CurrentExe = () => cur;
        agg.KeyDown(65); agg.KeyDown(65); agg.KeyUp(65); agg.KeyDown(65); agg.KeyUp(65);   // held key repeats count once
        agg.KeyDown(32); agg.KeyUp(32);
        cur = "chrome.exe";
        agg.Click(0, 0.5, 0.5); agg.Click(1, 0.0, 0.0); agg.Click(0, 0.99, 0.99);
        agg.Scroll(3); agg.Scroll(-2);
        agg.Move(0, 0); agg.Move(300, 400); agg.Move(5000, 5000);   // the last one is a warp: ignored
        var counts = agg.Drain(0.25);
        Near(3, counts["in.keys"], "keys");
        Near(2, counts["in.vk\u001f65"], "A pressed twice");
        Near(2, counts["in.lc"], "left clicks");
        Near(5, counts["in.scroll"], "scroll ticks");
        Near(125, counts["in.mm"], "distance 500px * 0.25mm");
        Near(3, counts["in.ak\u001fcode.exe"], "keys per app");
        Eq(0, agg.Drain(0.25).Count, "drain resets");
        svc.AddInput(new DateTime(2026, 12, 2, 12, 0, 0), counts);
        var inp = svc.GetInput("2026-12-02", "2026-12-02");
        Near(3, inp.Keys, "input stored");
        Near(3, inp.Clicks, "clicks stored");
        Eq("Code", inp.PerAppKeys[0].Name, "per-app keys named");
        Near(2, inp.KeyCounts[65], "key counts");
        Check(inp.Heat.ContainsKey(18 * InputAggregator.GridW + 32), "heatmap cell for centre click");
        st.DeleteUsage("code.exe", null);
        Check(svc.GetInput(null, null).PerAppKeys.Count == 0, "deleting an app removes its input stats");
    }

    static void TestSearchGamesDay()
    {
        var st = new UsageStore(NewDir());
        st.EditSettings(x => { x.DayStartHour = 0; x.TrackTitles = true; });
        var svc = Svc(st, new DateTime(2026, 12, 2));
        var tr = MakeTracker(st);
        tr.Reload();
        DateTime t0 = new DateTime(2026, 12, 2, 9, 0, 0);
        double now = 0;
        for (int i = 0; i <= 30; i++) tr.Tick(now++, t0.AddSeconds(i), S("winword.exe", "Budget plan.docx - Word"));
        tr.Tick(now++, t0.AddSeconds(31), null);
        tr.Commit();
        var hits = svc.Search("budget", 50);
        Check(hits.Exists(h => h.Kind == "Title" && h.Text.Contains("Budget plan")), "title found");
        Check(hits.Exists(h => h.Kind == "Document" && h.Text == "Budget plan.docx"), "document found");
        Throws(() => svc.Search("x", 10), "too short");
        Eq("Budget plan.docx", svc.GetDocuments(null, null)[0].Name, "documents list");

        // games: segments within 15 min join into one play session
        st.SetCategory("eldenring.exe", "Games");
        st.AddUsage("2026-12-01", 20, "eldenring.exe", "", 3000);
        st.AddUsage("2026-12-02", 20, "eldenring.exe", "", 1800);
        st.AddSegment("2026-12-01", "eldenring.exe", 20 * 3600, 20 * 3600 + 1500);
        st.AddSegment("2026-12-01", "discord.exe", 20 * 3600 + 1500, 20 * 3600 + 1600);
        st.AddSegment("2026-12-01", "eldenring.exe", 20 * 3600 + 1700, 20 * 3600 + 3200);   // back after a short break
        st.AddSegment("2026-12-02", "eldenring.exe", 20 * 3600, 20 * 3600 + 1800);
        st.AddUsage("2026-12-02", 20, "steam.exe", "", 600);
        var games = svc.GetGames();
        Eq(1, games.Count, "launchers are not games");
        Eq("eldenring.exe", games[0].Exe, "game listed");
        Eq(2, games[0].Sessions, "two play sessions");
        Near(3200, games[0].Longest, "longest session spans the short break");
        Eq("2026-12-01", games[0].FirstDay, "first played");
        Eq("2026-12-02", games[0].LastDay, "last played");
        var sessions = svc.GetPlaySessions("eldenring.exe");
        Check(sessions[0].Start > sessions[1].Start, "newest first");

        var dl = svc.GetDayLength("2026-12-01");
        Eq(new DateTime(2026, 12, 1, 20, 0, 0), dl.First.Value, "first activity");
        Eq(new DateTime(2026, 12, 1, 20, 53, 20), dl.Last.Value, "last activity");
        Near(3000, dl.ActiveSeconds, "active time");
    }

    static void TestHourAxis()
    {
        Check(HourAxis.IsNight(0, 0, 8) && HourAxis.IsNight(7, 0, 8) && !HourAxis.IsNight(8, 0, 8), "night 12-8 AM");
        Check(HourAxis.IsNight(23, 22, 6) && HourAxis.IsNight(3, 22, 6) && !HourAxis.IsNight(12, 22, 6), "night range wraps past midnight");
        Check(!HourAxis.IsNight(3, -1, 8) && !HourAxis.IsNight(3, 5, 5), "off, or start == end, means no night");

        var lin = HourAxis.Linear(4);
        Near(0.5, lin.At(12 * 3600), "linear axis: halfway is halfway");
        Near(1 / 24.0, lin.Width(0), "linear hour width");

        // day starts 4 AM, night 12-8 AM: 4-8 AM at the left, 12-4 AM at the right, 8 narrow hours of 24
        var ax = new HourAxis(4, 0, 8);
        double total = 16 + 8 * HourAxis.NightWeight;
        Check(ax.IsNightSlot(0) && ax.IsNightSlot(3) && !ax.IsNightSlot(4) && ax.IsNightSlot(20) && ax.IsNightSlot(23), "night slots at both ends");
        Eq(8, ax.ClockHour(4), "slot 4 is 8 AM");
        Eq(20, ax.SlotOf(0), "midnight is slot 20");
        Near(HourAxis.NightWeight / total, ax.Width(0), "night hour is narrow");
        Near(1 / total, ax.Width(4), "day hour is wide");
        Near(4 * HourAxis.NightWeight / total, ax.At(4 * 3600), "8 AM sits after the four narrow hours");
        Near(ax.Left(4) + 0.5 * ax.Width(4), ax.At(4.5 * 3600), "within an hour, time is linear");
        Near(0, ax.At(-50), "before the day clamps to the left");
        Near(1, ax.At(90000), "after the day clamps to the right");
        double sum = 0;
        for (int i = 0; i < 24; i++) sum += ax.Width(i);
        Near(1, sum, "widths add up to the whole axis");
        Eq(4, ax.SlotAt(ax.Left(4) + 1e-9), "slot under a position");
        Eq(-1, ax.SlotAt(1.0), "outside the axis");
        for (int i = 0; i < 24; i++) Check(ax.SlotAt(ax.At(i * 3600 + 1800)) == i, "middle of hour " + i + " maps back to its slot");

        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 12, 2));
        Eq(0, st.GetSettings().NightStart, "night starts at 12 AM by default");
        Eq(8, st.GetSettings().NightEnd, "night ends at 8 AM by default");
        svc.SetNightHours(23, 7);
        Eq(23, new UsageStore(st.Dir).GetSettings().NightStart, "night hours saved");
        Check(svc.GetHourAxis().IsNightSlot(svc.GetHourAxis().SlotOf(23)), "service axis uses the saved night hours");
        Throws(() => svc.SetNightHours(5, 5), "start and end must differ");
        Throws(() => svc.SetNightHours(24, 3), "hour out of range");
        svc.SetNightHours(-1, 8);
        Check(!svc.GetHourAxis().IsNightSlot(svc.GetHourAxis().SlotOf(2)), "night squeeze can be turned off");
    }

    static void TestCategoryApps()
    {
        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 12, 2));
        st.AddUsage("2026-12-02", 10, "code.exe", "", 3000);
        st.AddUsage("2026-12-02", 11, "excel.exe", "", 600);
        st.AddUsage("2026-12-02", 12, "chrome.exe", "", 900);
        st.AddUsage("2026-12-02", 13, "chrome.exe", "Docs", "Work", 300);   // counted as Work by a title rule
        st.AddUsage("2026-12-01", 10, "notepad.exe", "", 200);               // another day
        var work = svc.AppsInCategory("Work", "2026-12-02", "2026-12-02");
        Eq(3, work.Count, "apps in Work today (incl. one via a title rule)");
        Eq("code.exe", work[0].Exe, "biggest first");
        CategoryApp chrome = work.Find(a => a.Exe == "chrome.exe");
        Check(chrome != null && chrome.OnlyByRule && chrome.Category == "Browsing", "chrome is in Work only by a title rule");
        Check(!work[0].OnlyByRule, "code is in Work by its own category");
        Eq(4, svc.AppsInCategory("cat:Work", null, null).Count, "accepts a cat: key, all time includes other days");

        svc.SetCategory("excel.exe", "Games");
        var work2 = svc.AppsInCategory("Work", "2026-12-02", "2026-12-02");
        Check(work2.Find(a => a.Exe == "excel.exe") == null, "moved app leaves the category");
        Eq(1, svc.AppsInCategory("Games", "2026-12-02", "2026-12-02").Count, "and joins the new one");
        Eq(0, svc.AppsInCategory("Social", "2026-12-02", "2026-12-02").Count, "empty category");
    }

    static void TestDetailsByApp()
    {
        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 12, 2));
        string S = UsageStore.Sep.ToString();
        st.AddStat("2026-12-02", "site" + S + "chrome.exe" + S + "YouTube", 600);
        st.AddStat("2026-12-02", "site" + S + "chrome.exe" + S + "GitHub", 900);
        st.AddStat("2026-12-01", "site" + S + "chrome.exe" + S + "youtube", 500);   // other day, other case
        st.AddStat("2026-12-02", "doc" + S + "chrome.exe" + S + "Report.pdf", 100);
        st.AddStat("2026-12-02", "doc" + S + "code.exe" + S + "Program.cs", 1200);
        var today = svc.DetailsByApp("2026-12-02", "2026-12-02");
        Eq(2, today.Count, "details for two apps");
        Eq(3, today["chrome.exe"].Count, "chrome: two sites and a document");
        Eq("GitHub", today["chrome.exe"][0].Name, "biggest first");
        Eq("doc", today["chrome.exe"][2].Detail, "kind kept");
        var all = svc.DetailsByApp(null, null);
        Eq("youtube", all["chrome.exe"][0].Name.ToLowerInvariant(), "same site in another case is merged (600 + 500)");
        Near(1100, all["chrome.exe"][0].Seconds, "merged time");
        Check(!all.ContainsKey("notepad.exe"), "apps without details are absent");
    }


    static void TestChangeAndTone()
    {
        Eq(1, Categories.Tone("Work"), "Work is productive");
        Eq(0, Categories.Tone("cat:Games"), "Games is neutral (cat: key accepted)");
        Eq(-1, Categories.Tone("cat:Entertainment"), "Entertainment is distracting (cat: key accepted)");
        Eq(-1, Categories.Tone("social"), "case-insensitive");
        Eq(0, Categories.Tone("Browsing"), "Browsing is neutral");
        Eq(0, Categories.Tone(null), "no category");

        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 12, 2));
        st.AddUsage("2026-12-01", 10, "code.exe", "", 1800);
        st.AddUsage("2026-12-01", 11, "steam.exe", "", 600);
        st.AddUsage("2026-12-02", 10, "code.exe", "", 3600);
        Comparison c = svc.GetComparison("2026-12-02", "2026-12-02", new DateTime(2026, 12, 3, 12, 0, 0));   // a finished day
        Check(c != null, "comparison for a past day");
        if (c == null) return;
        Near(1800, c.PreviousOf("code.exe"), "previous seconds per app");
        Near(0, c.PreviousOf("never.exe"), "unknown app = 0");
        Near(1800, c.PreviousOf(Categories.KeyOf(Service.CategoryOf(st.GetApps(), "code.exe"))), "previous seconds per category");
        Near(2400, c.Previous, "total still adds up");
    }

    // found by the stress harness (scratch Stress.cs): corrupt values, nameless windows, the per-day row cache
    static void TestStressFixes()
    {
        string dir = NewDir();
        File.WriteAllText(Path.Combine(dir, "usage-2026-11.tsv"), "2026-11-01\t10\tcode.exe\t\t1e308\n2026-11-01\t11\tcode.exe\t\t60\n");
        File.WriteAllText(Path.Combine(dir, "stats-2026-11.tsv"), "2026-11-01\ton\t1e300\n2026-11-01\tin.keys\t500\n");
        var st = new UsageStore(dir);
        double tot = 0; foreach (UsageRow r in st.Rows(null, null)) tot += r.Seconds;
        Near(60, tot, "an absurd seconds value on a corrupt line is skipped");
        Check(!st.StatSums(null, null, "on").ContainsKey("on"), "an absurd stat value is skipped");
        Near(500, st.StatSums(null, null, "in.keys")["in.keys"], "normal stats still load");

        // a window with no exe name (Windows refused to tell) counts as nothing in front, without throwing
        var tr = MakeTracker(st);
        DateTime when = new DateTime(2026, 11, 2, 10, 0, 0);
        tr.Tick(0, when, new Sample(null, null, "x", 0));
        tr.Tick(1, when.AddSeconds(1), new Sample("", null, "x", 0));
        tr.Tick(2, when.AddSeconds(2), new Sample(null, null, "x", 0));
        Eq("none", tr.State, "nameless window = none");
        tr.Commit();
        double day2 = 0; foreach (UsageRow r in st.Rows("2026-11-02", "2026-11-02")) day2 += r.Seconds;
        Near(0, day2, "no time credited to a nameless window");

        // the merged-rows cache follows every kind of change
        st.AddUsage("2026-11-05", 9, "a.exe", "t1", 100);
        st.AddUsage("2026-11-05", 9, "a.exe", "t2", 50);
        Func<double> day5 = () => { double s = 0; foreach (UsageRow r in st.Rows("2026-11-05", "2026-11-05")) s += r.Seconds; return s; };
        Near(150, day5(), "titles merged");
        List<UsageRow> got = st.Rows("2026-11-05", "2026-11-05");
        got[0].Seconds = 99999;
        Near(150, day5(), "callers can't corrupt the cache");
        st.AddUsage("2026-11-05", 10, "a.exe", "", 30);
        Near(180, day5(), "cache drops a day when usage is added");
        st.SetDayTotal("a.exe", "2026-11-05", 90);
        Near(90, day5(), "cache drops a day when its total is edited");
        st.DeleteUsage("a.exe", "2026-11-05");
        Near(0, day5(), "cache drops a day when usage is deleted");
        st.AddUsage("2026-11-05", 9, "a.exe", "", 40);
        Near(40, day5(), "and fills again");
        st.ClearUsage();
        Near(0, day5(), "cache is cleared with the data");

        TestSlowDiskDoesNotStallTicks();
    }

    // A save stuck on the disk (antivirus, a waking drive) must not hold up ticking: the tracker drops gaps over
    // 5 s as sleep, so a stall would lose tracked time. Simulate the stall by holding the store's save lock.
    static void TestSlowDiskDoesNotStallTicks()
    {
        string dir = NewDir();
        var st = new UsageStore(dir);
        var tr = MakeTracker(st);
        object saveLock = typeof(UsageStore).GetField("_saveLock",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(st);
        DateTime when = new DateTime(2026, 11, 3, 10, 0, 0);
        System.Threading.Monitor.Enter(saveLock);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            for (int i = 0; i <= 20; i++)
            {
                tr.Tick(i, when.AddSeconds(i), new Sample("code.exe", null, "a.cs", 0));
                if (i % 10 == 0) tr.FlushInBackground();
            }
            Check(sw.ElapsedMilliseconds < 1000, "ticks and flushes return at once while the disk is stuck (" + sw.ElapsedMilliseconds + " ms)");
            System.Threading.Thread.Sleep(50);
            Check(tr.Saving, "the stuck save is still pending");
        }
        finally { System.Threading.Monitor.Exit(saveLock); }
        for (int i = 0; i < 200 && tr.Saving; i++) System.Threading.Thread.Sleep(10);
        Check(!tr.Saving, "the background save finishes once the disk frees up");
        tr.FlushInBackground();
        for (int i = 0; i < 200 && tr.Saving; i++) System.Threading.Thread.Sleep(10);
        double got = 0; foreach (UsageRow r in new UsageStore(dir).Rows("2026-11-03", "2026-11-03")) got += r.Seconds;
        Near(20, got, "every second reaches the disk, including those committed during the stall");
    }

    // the hero's "click a category" narrows the list with GetSummary(..., onlyCategory); window placement / view are remembered
    static void TestOnlyCategoryAndView()
    {
        string dir = NewDir();
        var st = new UsageStore(dir);
        st.SetCategory("eldenring.exe", "Games");
        st.AddUsage("2026-11-10", 9, "code.exe", "", 3600);
        st.AddUsage("2026-11-10", 20, "eldenring.exe", "", 1800);
        st.AddUsage("2026-11-10", 21, "chrome.exe", "Lofi - YouTube", "Entertainment", 600);   // a title rule moved this part
        st.AddUsage("2026-11-10", 22, "chrome.exe", "Docs", 900);
        var svc = Svc(st, new DateTime(2026, 11, 10));

        Summary games = svc.GetSummary("2026-11-10", "2026-11-10", false, "cat:Games");
        Eq(1, games.Apps.Count, "only the Games app");
        Near(1800, games.Total, "only Games time");
        Summary ent = svc.GetSummary("2026-11-10", "2026-11-10", false, "cat:entertainment");
        Check(ent.Apps.Count == 1 && ent.Apps[0].Exe == "chrome.exe", "a title rule's part of an app counts in its category (case ignored)");
        Near(600, ent.Total, "just the YouTube part of Chrome");
        Summary browsing = svc.GetSummary("2026-11-10", "2026-11-10", false, "cat:Browsing");
        Near(900, browsing.Total, "the rest of Chrome stays in Browsing");
        Near(600, ent.Buckets.Find(b => b.Key == "21").Total, "hour buckets are narrowed too");
        Near(0, ent.Buckets.Find(b => b.Key == "22").Total, "other hours are empty");
        Near(6900, svc.GetSummary("2026-11-10", "2026-11-10", false, null).Total, "no filter = everything");
        Near(0, svc.GetSummary("2026-11-10", "2026-11-10", false, "cat:Nothing").Total, "an unused category = nothing");

        Check(svc.WindowPlacement == null && svc.LastView == null, "no placement or view saved at first");
        svc.SetWindowPlacement("100,120,1600,1700,1.92,0");
        svc.SetLastView("30,categories");
        st.Save();
        var again = new UsageStore(dir);
        Eq("100,120,1600,1700,1.92,0", again.GetSettings().WindowPlacement, "window placement is saved");
        Eq("30,categories", again.GetSettings().LastView, "last view is saved");
        svc.SetProgressSize("700,900");
        st.Save();
        Eq("700,900", new UsageStore(dir).GetSettings().ProgressSize, "the Progress window's size is saved");
        svc.SetLastView("");
        svc.SetProgressSize(null);
        st.Save();
        Check(new UsageStore(dir).GetSettings().LastView == null, "clearing the view removes it");
        Check(new UsageStore(dir).GetSettings().ProgressSize == null, "clearing the Progress size removes it");
        File.WriteAllText(Path.Combine(dir, "settings.ini"), "window=" + new string('9', 200) + "\n");
        Check(new UsageStore(dir).GetSettings().WindowPlacement == null, "an absurd placement line is ignored");
    }

    static void TestUiScale()
    {
        string dir = NewDir();
        var st = new UsageStore(dir);
        Eq(120, st.GetSettings().UiScale, "window size defaults to 120%");
        var svc = Svc(st, new DateTime(2026, 12, 2));
        int changed = 0;
        svc.SettingsChanged += delegate { changed++; };
        svc.SetUiScale(150);
        Eq(1, changed, "size change raises SettingsChanged (the app rebuilds its window)");
        Eq(150, new UsageStore(dir).GetSettings().UiScale, "size is saved");
        Throws(() => svc.SetUiScale(137), "only listed sizes");
        Eq(150, st.GetSettings().UiScale, "a refused size changes nothing");
        foreach (int p in Service.UiScales) Check(p >= 50 && p <= 300, "listed size " + p + " loads back");

        Check(!svc.ChartFolded, "the hourly chart starts unfolded");
        svc.SetChartFolded(true);
        Check(svc.ChartFolded && new UsageStore(dir).GetSettings().ChartFolded, "chart fold is saved");
        Eq(0, changed - 1, "folding the chart doesn't rebuild the window");
        svc.SetChartFolded(false);
        Check(!new UsageStore(dir).GetSettings().ChartFolded, "unfold is saved");

        File.WriteAllText(Path.Combine(dir, "settings.ini"), "ui_scale=900\n");
        Eq(120, new UsageStore(dir).GetSettings().UiScale, "out-of-range size in settings.ini is ignored");
        File.WriteAllText(Path.Combine(dir, "settings.ini"), "ui_scale=140\n");
        Eq(140, new UsageStore(dir).GetSettings().UiScale, "a hand-typed size in range is kept");
    }

    static void TestMilestonesSummaryReport()
    {
        var st = new UsageStore(NewDir());
        st.EditSettings(x => x.DayStartHour = 0);
        DateTime now = new DateTime(2026, 12, 2, 22, 30, 0);
        var svc = Svc(st, now.Date);
        st.AddUsage("2026-11-01", 10, "a.exe", "", 30 * 3600);
        Eq(0, svc.NewMilestones().Count, "milestones passed before are remembered quietly");
        st.AddUsage("2026-12-02", 10, "a.exe", "", 21 * 3600);   // 51h total
        var ms = svc.NewMilestones();
        Eq(1, ms.Count, "one new milestone");
        Eq(50, ms[0].Value, "50 hours");
        Eq(0, svc.NewMilestones().Count, "not repeated");

        // an app that passed the old 25h step before 20h existed: 20h is filled in quietly
        var stO = new UsageStore(NewDir());
        var svcO = Svc(stO, now.Date);
        stO.EditSettings(x => x.MilestonesSeeded = true);
        stO.AddMilestone("c.exe|10"); stO.AddMilestone("c.exe|25");
        stO.AddUsage("2026-11-01", 10, "c.exe", "", 30 * 3600);
        Eq(0, svcO.NewMilestones().Count, "no late notification for a step below one already reached");
        Check(stO.HasMilestone("c.exe|20"), "the new step is remembered");
        stO.AddUsage("2026-12-02", 10, "c.exe", "", 21 * 3600);
        Eq(50, svcO.NewMilestones()[0].Value, "the next one still notifies");

        st.AddUsage("2026-12-02", 21, "b.exe", "", 600);
        Check(svc.DueDaySummary(new DateTime(2026, 12, 2, 21, 0, 0)) == null, "not before 10 PM");
        string sum = svc.DueDaySummary(now);
        Check(sum != null && sum.Contains("today") && sum.Contains("Top:"), "summary due at 10 PM");
        svc.MarkDaySummaryShown(now);
        Check(svc.DueDaySummary(now.AddMinutes(30)) == null, "once a day");
        svc.UpdateSettings2(null, null, null, null, null, -1);
        Check(svc.DueDaySummary(now.AddDays(1)) == null, "can be turned off");

        string html = Report.Period(svc, "2026-11-26", "2026-12-02", "Weekly report");
        Check(html.StartsWith("<!DOCTYPE html>") && html.Contains("Weekly report") && html.Contains("<svg"), "period report");
        Check(html.Contains("A") , "report lists apps");
        string year = Report.Year(svc, 2026);
        Check(year.Contains("Your 2026 in review") && year.Contains("Top 5 apps") && year.Contains("Busiest day"), "year in review");
        Check(Report.Year(svc, 2019).Contains("Nothing was recorded"), "empty year");
        Check(!Report.Period(svc, "2026-12-02", "2026-12-02", "<b>x</b>").Contains("<b>x</b>"), "html escaped");
    }
    // ------------------------------------------------------------------ XP, levels, quests, streaks, badges
    /// <summary>Work in one stretch from 9 AM: every Work quest is done on such a day (4+ hours).</summary>
    static void WorkDay(UsageStore st, string day, double hours)
    {
        for (int h = 0; h < Math.Ceiling(hours); h++) st.AddUsage(day, 9 + h, "code.exe", "", Math.Min(3600, hours * 3600 - h * 3600));
        st.AddSegment(day, "code.exe", 9 * 3600, 9 * 3600 + hours * 3600);
    }

    static void TestBadges()
    {
        // five weeks of 9-hour Work days, Monday Nov 2 to Sunday Dec 6, games at weekends
        var st = new UsageStore(NewDir());
        st.SetCategory("game.exe", "Games");
        var svc = Svc(st, new DateTime(2026, 12, 7));
        for (DateTime d = new DateTime(2026, 11, 2); d <= new DateTime(2026, 12, 6); d = d.AddDays(1))
        {
            string k = Fmt.Iso(d);
            WorkDay(st, k, 9);
            if (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday)
            {
                st.AddUsage(k, 20, "game.exe", "", 3600); st.AddUsage(k, 21, "game.exe", "", 3600); st.AddUsage(k, 22, "game.exe", "", 3600);
                st.AddSegment(k, "game.exe", 20 * 3600, 23 * 3600);
            }
        }
        st.AddStat("2026-11-10", "in.vk" + UsageStore.Sep + "8", 10000);
        st.AddStat("2026-11-10", "in.keys", 12000);
        GameState g = svc.GetGame();
        Func<string, Badge> B = id => g.Badges.Find(b => b.Id == id);
        Check(B("perfectweek|2").Earned && !B("perfectweek|3").Earned, "Perfect Week: 5 weeks with a quest every day");
        Check(B("workweek|2").Earned, "Workweek Warrior: 40+ hours of Work, 4+ weeks");
        Check(B("fullweek|2").Earned, "Full Week");
        Check(B("monday|1").Earned && B("monday|1").EarnedDay == "2026-11-23", "Monday Motivation on the 4th Monday");
        Check(B("bigday|3").Earned && B("bigday|3").EarnedDay == "2026-11-07", "Big Day: the first 12-hour day (Work and games on a Saturday)");
        Check(B("ninefive|2").Earned, "Nine to Five: every hour from 9 to 5");
        Check(B("friday13|1").Earned && B("friday13|1").EarnedDay == "2026-11-13" && B("friday13|1").Tier == Game.SpecialTier, "Friday the 13th, a one-off");
        Check(!B("perfectmonth|1").Earned, "no Perfect Month: November 1 is missing");
        Check(B("raid|2").Earned && B("weekendgame|1").Earned && !B("weekendgame|2").Earned, "Raid Night and Weekend Gamer from 3-hour weekend evenings (10 of them)");
        Check(B("workplay|1").Earned, "Work Hard, Play Hard");
        Check(B("olympian|3").Earned, "XP Olympian: 5,000+ XP in a week");
        Check(B("levelup|1").Earned, "Level Up");
        Check(B("backspace|1").Earned && B("backspace|1").Secret, "a secret badge (Backspace Regret)");
        Check(B("kbwarrior|1").Earned, "Keyboard Warrior: 12,000 keys in a day");
        Check(!B("tidy|1").Earned, "Tidy Up needs a renamed app");
        long badgeXp = 0; foreach (Badge b in g.Badges) if (b.Earned) badgeXp += b.Xp;
        Eq(badgeXp, g.BadgeXp, "badge XP adds up");
        Eq(50, B("friday13|1").Xp, "one-offs give 50 XP");
        Eq(100, B("perfectweek|3").Xp, "gold gives 100 XP");

        st.SetCustomName("code.exe", "VS Code");
        st.SetLimit("code.exe", 10 * 3600);
        g = svc.GetGame();
        Check(B("tidy|1").Earned && B("tidy|1").NoDate, "Tidy Up after renaming an app (no date)");
        Check(B("selfcontrol|1").Earned, "Self-Control after setting a limit");
        Check(B("limits|2").Earned, "Within Limits: replayed with the current limits");
        st.SetLimit("code.exe", 3600);
        g = svc.GetGame();
        Check(!B("limits|1").Earned, "a lower limit re-scores it");

        // secrets and day-to-day badges
        var st2 = new UsageStore(NewDir());
        var svc2 = Svc(st2, new DateTime(2026, 11, 5));
        st2.AddUsage("2026-11-02", 10, "a.exe", "", 71 * 60);   // 1:11
        st2.AddUsage("2026-11-03", 10, "a.exe", "", 71 * 60);   // the same again
        st2.AddUsage("2026-11-04", 10, "a.exe", "", 2 * 3600);
        GameState g2 = svc2.GetGame();
        Check(g2.Badges.Find(b => b.Id == "palindrome|1").Earned, "Palindrome: 1:11");
        Check(g2.Badges.Find(b => b.Id == "clockwork|1").EarnedDay == "2026-11-03", "Clockwork: the same total two days running");
        Check(g2.Badges.Find(b => b.Id == "hello|1").Earned, "Hello World");
        var st3 = new UsageStore(NewDir());
        st3.SetCategory("game.exe", "Games");
        var svc3 = Svc(st3, new DateTime(2026, 11, 10));
        st3.AddUsage("2026-10-01", 20, "game.exe", "", 3600);
        st3.AddUsage("2026-11-05", 20, "game.exe", "", 3600);
        Check(svc3.GetGame().Badges.Find(b => b.Id == "comeback|1").EarnedDay == "2026-11-05", "Comeback Quest: back after 30+ days");
        st3.AddUsage("2026-11-10", 13, "a.exe", "", 600);
        Check(svc3.GetGame().Badges.Find(b => b.Id == "palindrome|1").EarnedDay == null, "today can't make a palindrome: it isn't over");

        // every family has an icon, a section and sensible tiers
        var bad = new List<string>();
        foreach (Badge b in g.Badges)
            if (string.IsNullOrEmpty(b.Section) || Array.IndexOf(Game.Sections, b.Section) < 0 || b.Target <= 0 || string.IsNullOrEmpty(b.Text)) bad.Add(b.Id);
        Eq("", string.Join(", ", bad.ToArray()), "every badge has a section, a target and text");
        var ids = new HashSet<string>();
        var dupes = new List<string>();
        foreach (Badge b in g.Badges) if (!ids.Add(b.Id)) dupes.Add(b.Id);
        Eq("", string.Join(", ", dupes.ToArray()), "badge ids are unique");
        Check(Game.BadgeCount >= 300, "lots and lots of badges (" + Game.BadgeCount + ")");

        // tiers: bronze up to legend, each harder than the last; one-offs sit apart
        Eq(Game.SpecialTier + 1, Game.TierNames.Length, "a name for every tier");
        Eq(Game.SpecialTier + 1, Game.TierXp.Length, "XP for every tier");
        Check(Game.TierXp[6] > Game.TierXp[5] && Game.TierXp[Game.TopTier] > Game.TierXp[6], "master and legend give more XP than diamond");
        var lastTarget = new Dictionary<string, double>();
        var lastTier = new Dictionary<string, int>();
        bool rising = true, inOrder = true, capped = true;
        int legends = 0;
        foreach (Badge b in g.Badges)
        {
            if (b.Tier == Game.SpecialTier) continue;
            double t; int k;
            if (lastTarget.TryGetValue(b.Family, out t) && b.Target <= t) rising = false;
            if (b.Tier != (lastTier.TryGetValue(b.Family, out k) ? k + 1 : 1)) inOrder = false;
            if (b.Tier > Game.TopTier) capped = false;
            if (b.Tier == Game.TopTier) legends++;
            lastTarget[b.Family] = b.Target; lastTier[b.Family] = b.Tier;
        }
        Check(rising, "every tier needs more than the one before");
        Check(inOrder, "tiers count up from bronze");
        Check(capped, "nothing above legend");
        Check(legends >= 3, "the longest families reach legend (" + legends + ")");
        foreach (Badge b in g.Badges)
            if (b.Family == "mousetour" || b.Family == "doomscroll" || b.Family == "novelist")
                Check(b.Text.Contains(":") || b.Text.Contains("("), "a named milestone: " + b.Text);
    }

    /// <summary>The round 3 and 4 badges: window-title flags, more keys, timeline facts, odd dates, setup and badges about badges.</summary>
    /// <summary>Everything the game shows, as one string, to compare a resumed replay with a full one.</summary>
    static string GameFingerprint(GameState g)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(g.Xp).Append('|').Append(g.TodayXp).Append('|').Append(g.Level).Append('|').Append(g.TimeXp).Append('|').Append(g.QuestXp)
          .Append('|').Append(g.BadgeXp).Append('|').Append(g.FocusXp).Append('|').Append(g.StreakXp).Append('|').Append(g.Streak).Append('|')
          .Append(g.BestStreak).Append('|').Append(g.Freezes).Append('|').Append(g.FreezesUsed).Append('|').Append(g.QuestsDone).Append('\n');
        foreach (Quest q in g.Quests) sb.Append(q.Done).Append(' ');
        foreach (Badge b in g.Badges) sb.Append(b.Id).Append('=').Append(b.EarnedDay).Append('/').Append(b.Progress.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
        foreach (MilestoneHit h in g.Milestones) sb.Append(h.Exe).Append(h.Hours).Append(h.Day).Append(';');
        return sb.ToString();
    }

    /// <summary>The docs quote numbers from the code (badge counts) and README.txt is kept in two places: catch drift.</summary>
    static void TestDocs()
    {
        // tests.exe runs from source\build (Windows) or build/ (Mono): source\ is one up, the top folder two up
        string source = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
        string top = Path.GetFullPath(Path.Combine(source, ".."));
        string readme = Path.Combine(source, "README.txt"), topReadme = Path.Combine(top, "README.txt"), claude = Path.Combine(top, "CLAUDE.md");
        if (!File.Exists(readme)) { Console.WriteLine("(docs not found next to the tests: skipped)"); return; }
        string text = File.ReadAllText(readme);
        if (File.Exists(topReadme)) Check(text == File.ReadAllText(topReadme), "docs: source\\README.txt is an identical copy of README.txt");
        var m = System.Text.RegularExpressions.Regex.Match(text, @"(\d[\d,]*) badges in (\d+) families");
        Check(m.Success, "docs: README says how many badges there are");
        if (m.Success)
        {
            Eq(Game.BadgeCount.ToString(), m.Groups[1].Value.Replace(",", ""), "docs: README's badge count matches the code");
            Eq(Game.FamilyCount.ToString(), m.Groups[2].Value, "docs: README's family count matches the code");
        }
        if (File.Exists(claude))
        {
            var c = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(claude), @"\((\d+) families, (\d+) badges, (\d+) secret");
            Check(c.Success, "docs: CLAUDE.md says how many badges there are");
            if (c.Success)
                Eq(Game.FamilyCount + "/" + Game.BadgeCount + "/" + Game.SecretFamilyCount, c.Groups[1].Value + "/" + c.Groups[2].Value + "/" + c.Groups[3].Value,
                   "docs: CLAUDE.md's families/badges/secret counts match the code");
        }
    }

    static void TestGameResume()
    {
        // 14 months of varied days: work, games, browsing, late nights, keys, sites, focus sessions
        var st = new UsageStore(NewDir());
        st.SetCategory("game.exe", "Games");
        var rnd = new Random(42);
        DateTime start = new DateTime(2025, 10, 6), today = new DateTime(2026, 12, 10);
        string sitesKey = "site" + UsageStore.Sep + "chrome.exe" + UsageStore.Sep;
        for (DateTime d = start; d < today.AddDays(1); d = d.AddDays(1))
        {
            if (rnd.Next(9) == 0) continue;   // a missed day now and then
            string ds = Fmt.Iso(d);
            WorkDay(st, ds, 1 + rnd.NextDouble() * 8);
            if (rnd.Next(3) == 0) { st.AddUsage(ds, 20, "game.exe", "", 1200 + rnd.Next(2400)); st.AddSegment(ds, "game.exe", 20 * 3600, 20.9 * 3600); }
            if (rnd.Next(4) == 0) st.AddUsage(ds, 1, "chrome.exe", "", 900 + rnd.Next(1800));
            st.AddUsage(ds, 18, "chrome.exe", "", 600 + rnd.Next(3000));
            st.AddStat(ds, sitesKey + (rnd.Next(2) == 0 ? "YouTube" : "GitHub"), 300 + rnd.Next(900));
            st.AddStat(ds, "in.keys", 1000 + rnd.Next(9000));
            if (rnd.Next(5) == 0) st.AddFocus(new FocusRecord { Start = d.AddHours(10), Minutes = 25, Focused = 1500, Completed = true });
        }
        DateTime now = today;
        var svc = new Service(st, MakeTracker(st), () => now);
        Func<string> fresh = () => GameFingerprint(new Service(st, MakeTracker(st), () => now).GetGame());

        string a = GameFingerprint(svc.GetGame());
        Check(svc.GameDaysReplayed > 400, "resume: the first look replays everything (" + svc.GameDaysReplayed + " days)");
        Eq(fresh(), a, "resume: the first look matches a full replay");
        svc.GetGame();
        Eq(0, svc.GameDaysReplayed, "resume: nothing new, nothing replayed");

        st.AddUsage(Fmt.Iso(now), 15, "code.exe", "", 600);
        svc.GetGame();
        Eq(0, svc.GameDaysReplayed, "resume: more time today replays no past day");

        now = now.AddDays(1); st.AddUsage(Fmt.Iso(now), 9, "code.exe", "", 1800);
        a = GameFingerprint(svc.GetGame());
        Eq(1, svc.GameDaysReplayed, "resume: a new day adds just yesterday");
        Eq(fresh(), a, "resume: and matches a full replay");

        now = now.AddDays(3);
        a = GameFingerprint(svc.GetGame());
        Eq(3, svc.GameDaysReplayed, "resume: three days away adds three");
        Eq(fresh(), a, "resume: and matches a full replay after the gap");

        // a change to a past day replays from the start of its month, and gets the same answer as replaying everything
        DateTime past = new DateTime(2026, 3, 17);
        WorkDay(st, Fmt.Iso(past), 10);
        st.AddUsage(Fmt.Iso(now), 10, "code.exe", "", 60);   // the tracker writing today again
        a = GameFingerprint(svc.GetGame());
        int span = (int)(now - new DateTime(2026, 3, 1)).TotalDays;
        Eq(span, svc.GameDaysReplayed, "resume: an edit in March replays from March 1");
        Eq(fresh(), a, "resume: and matches a full replay after the edit");

        st.AddFocus(new FocusRecord { Start = new DateTime(2026, 9, 2, 11, 0, 0), Minutes = 90, Focused = 5400, Completed = true });
        a = GameFingerprint(svc.GetGame());
        Check(svc.GameDaysReplayed > 0 && svc.GameDaysReplayed <= (int)(now - new DateTime(2026, 9, 1)).TotalDays, "resume: a focus session replays from its month (" + svc.GameDaysReplayed + ")");
        Eq(fresh(), a, "resume: and matches a full replay after a focus session");

        st.SetCategory("chrome.exe", "Work");
        a = GameFingerprint(svc.GetGame());
        Check(svc.GameDaysReplayed > 400, "resume: a category change replays everything");
        Eq(fresh(), a, "resume: and matches a full replay");

        st.EditSettings(x => x.TrackSites = !x.TrackSites);
        a = GameFingerprint(svc.GetGame());
        Check(svc.GameDaysReplayed > 400, "resume: a settings change replays everything");
        Eq(fresh(), a, "resume: and matches a full replay with the new settings");

        now = now.AddDays(-2);
        a = GameFingerprint(svc.GetGame());
        Eq(fresh(), a, "resume: the clock going back still gives the right answer");
    }

    static void TestBadges2()
    {
        // ---- window-title flags: only these words are ever stored
        Func<string, string, string> flags = (exe, title) => { string[] f = Extract.TitleFlags(exe, title); return f == null ? "" : string.Join(",", f); };
        Eq("newtab", flags("chrome.exe", "New Tab - Google Chrome"), "a new tab");
        Eq("404", flags("msedge.exe", "404 Not Found - Microsoft Edge"), "a 404 page");
        Eq("", flags("chrome.exe", "Route 4040 - Google Maps - Google Chrome"), "4040 isn't a 404");
        Eq("untitled", flags("notepad.exe", "*Untitled - Notepad"), "an untitled document");
        Eq("hung", flags("dwm.exe", "Report.docx - Word (Not Responding)"), "a frozen window");
        Eq("error", flags("app.exe", "Error"), "an error window");
        Eq("", flags("app.exe", "Terrorform"), "error inside a word doesn't count");
        Eq("localhost", flags("firefox.exe", "localhost:3000/ — Mozilla Firefox"), "localhost");
        Eq("conflict", flags("code.exe", "Merge Conflict: app.cs - repo - Visual Studio Code"), "a merge conflict in an editor");
        Eq("", flags("winword.exe", "Conflict resolution.docx - Word"), "not in a code editor");
        Eq("rick", flags("chrome.exe", "Rick Astley - Never Gonna Give You Up (Official Video) - YouTube - Google Chrome"), "Rickrolled");
        Eq("cat", flags("chrome.exe", "Funny cats compilation - YouTube - Google Chrome"), "a cat video");
        Eq("", flags("chrome.exe", "Concatenate strings - Stack Overflow - Google Chrome"), "concatenate isn't a cat");
        Eq("99plus", flags("chrome.exe", "(99+) Inbox - Gmail - Google Chrome"), "a notification avalanche");
        Eq("", flags("chrome.exe", ""), "nothing for an empty title");

        // the tracker writes them as stats, but never for a private window or with websites turned off
        var stT = new UsageStore(NewDir());
        stT.EditSettings(x => x.DayStartHour = 0);
        var trT = MakeTracker(stT);
        DateTime t0 = new DateTime(2026, 12, 2, 20, 0, 0);
        double now = 0;
        for (int i = 0; i <= 10; i++) trT.Tick(now++, t0.AddSeconds(i), S("chrome.exe", "New Tab - Google Chrome"));
        for (int i = 11; i <= 20; i++) trT.Tick(now++, t0.AddSeconds(i), S("chrome.exe", "New Tab - Google Chrome (Incognito)"));
        trT.Tick(now++, t0.AddSeconds(21), null);
        trT.Commit();
        double tabSecs = 0;
        foreach (var e in stT.StatsByDay("2026-12-02", "2026-12-02", "tf" + UsageStore.Sep)) if (e.Value.Key.EndsWith("newtab")) tabSecs += e.Value.Value;
        Near(11, tabSecs, "eleven seconds on a new tab, none from the private window");

        // ---- a busy fake history
        var st = new UsageStore(NewDir());
        st.SetCategory("game.exe", "Games");
        var svc = Svc(st, new DateTime(2026, 12, 7));
        Func<GameState> game = () => svc.GetGame();
        GameState g = game();
        Func<string, Badge> B = id => g.Badges.Find(b => b.Id == id);
        Check(B("gotcha|1") != null && B("gotcha|1").Name == "Overtime" && B("gotcha|1").Text.Contains("25 hours"), "Gotcha hides behind an impossible goal");

        // April 1 gives it away; Easter (April 5, 2026) and Lunar New Year (February 17, 2026) too
        st.AddUsage("2026-04-01", 10, "a.exe", "", 1800);
        st.AddUsage("2026-04-05", 10, "a.exe", "", 1800);
        st.AddUsage("2026-02-17", 10, "a.exe", "", 1800);
        st.AddUsage("2026-02-16", 10, "a.exe", "", 1800);
        // Tau Day: active at 6:28 PM on June 28
        st.AddUsage("2026-06-28", 18, "a.exe", "", 600);
        st.AddSegment("2026-06-28", "a.exe", 18 * 3600 + 20 * 60, 18 * 3600 + 30 * 60);
        // a siesta and a power nap: 9:00-12:30, back 13:45-14:00, a nap until 14:25, then on to 16:30
        st.AddUsage("2026-06-29", 9, "code.exe", "", 3 * 3600 + 1800);
        st.AddSegment("2026-06-29", "code.exe", 9 * 3600, 12.5 * 3600);
        st.AddSegment("2026-06-29", "code.exe", 13.75 * 3600, 14 * 3600);
        st.AddSegment("2026-06-29", "code.exe", 14 * 3600 + 25 * 60, 16.5 * 3600);
        // keys: Ctrl, all twelve F-keys, 70 different keys, and Insert
        string kd = "2026-11-10";
        st.AddStat(kd, "in.keys", 9500);
        st.AddStat(kd, "in.vk" + UsageStore.Sep + "162", 400);
        for (int vk = 112; vk <= 123; vk++) st.AddStat(kd, "in.vk" + UsageStore.Sep + vk, 2);
        for (int vk = 48; vk < 48 + 60; vk++) st.AddStat(kd, "in.vk" + UsageStore.Sep + vk, 5);
        st.AddStat(kd, "in.vk" + UsageStore.Sep + "45", 1);
        st.AddStat(kd, "in.heat" + UsageStore.Sep + (InputAggregator.GridW - 1), 120);   // the top-right corner: close buttons
        st.AddUsage(kd, 10, "a.exe", "", 3600);
        // websites, documents and title flags
        st.AddStat(kd, "site" + UsageStore.Sep + "chrome.exe" + UsageStore.Sep + "Stack Overflow", 300);
        st.AddStat(kd, "site" + UsageStore.Sep + "chrome.exe" + UsageStore.Sep + "ChatGPT", 7200);
        st.AddStat(kd, "doc" + UsageStore.Sep + "winword.exe" + UsageStore.Sep + "Report final_FINAL.docx", 120);
        st.AddStat(kd, "doc" + UsageStore.Sep + "winword.exe" + UsageStore.Sep + "Copy of Copy of plan.docx", 120);
        st.AddStat(kd, "doc" + UsageStore.Sep + "notepad.exe" + UsageStore.Sep + "asdf.txt", 30);
        st.AddStat(kd, "tf" + UsageStore.Sep + "chrome.exe" + UsageStore.Sep + "newtab", 700);
        st.AddStat(kd, "tf" + UsageStore.Sep + "chrome.exe" + UsageStore.Sep + "rick", 200);
        // ten apps tried once for a few seconds (One-Hit Wonder, a month later)
        for (int i = 0; i < 10; i++) st.AddUsage("2026-10-01", 15, "try" + i + ".exe", "", 20);
        // welcome back after a long break, and a day off after five long days
        st.AddUsage("2026-10-02", 10, "a.exe", "", 1800);
        st.AddUsage("2026-10-15", 10, "a.exe", "", 1800);
        for (int i = 0; i < 5; i++) st.AddUsage(Fmt.Iso(new DateTime(2026, 10, 20).AddDays(i)), 9, "a.exe", "", 7 * 3600);
        // Epoch Witness can't happen before 2027: it's still listed (and secret)
        g = game();
        Check(B("gotcha|1").Earned && B("gotcha|1").Name == "Gotcha" && B("gotcha|1").EarnedDay == "2026-04-01", "Gotcha on April 1");
        Check(B("easter|1").EarnedDay == "2026-04-05", "Easter Egg on Easter Sunday");
        Check(B("lunar|1").EarnedDay == "2026-02-17", "Lunar New Year");
        Check(B("tau|1").EarnedDay == "2026-06-28", "Tau Day at 6:28 PM");
        DayFacts nap = svc.GetDayFacts("2026-06-29");
        Check(nap.Siesta && nap.PowerNap, "a siesta and a power nap from the timeline");
        Check(nap.At(10, 0) && !nap.At(13, 0) && nap.At(16, 29), "minutes of the clock with activity");
        Check(B("siesta|1").Earned && B("powernap|1").Earned, "Siesta and Power Nap");
        DayFacts kf = svc.GetDayFacts(kd);
        Check(kf.FKeys == 12 && kf.KeyKinds >= 70 && Math.Abs(kf.Ctrl - 400) < 0.5 && kf.Insert == 1 && kf.CornerClicks == 120, "the extra key counts");
        Check(B("fkeys|1").Earned && B("fullkb|1").Earned && B("insertcoin|1").Earned && B("over9000|1").Earned && B("hotcorner|1").Earned, "keyboard oddities");
        Near(400, B("ctrl|1").Progress, "Ctrl Freak counts Ctrl presses");
        Check(B("so|1").Progress == 1 && B("ai|1").Progress >= 7200, "Stack Overflow days and AI chat hours from website names");
        Check(B("finalfinal|1").Earned && B("copyof|1").Earned && B("smash|1").Earned, "document name jokes");
        Check(B("void|1").Earned && B("rickroll|1").Earned, "title flags: a long stare at a new tab, and a Rickroll");
        Check(B("onehit|1").EarnedDay == "2026-10-31", "One-Hit Wonder: ten apps never used again, a month on");
        Check(B("welcomeback|1").EarnedDay == "2026-04-01", "Welcome Back after six weeks away");
        Check(B("touchgrass|1").EarnedDay == "2026-10-25", "Touch Grass: a day off after five long days");
        Check(B("epoch|1") != null && !B("epoch|1").Earned && B("epoch|1").Secret, "Epoch Witness is listed until its day");

        // ---- badges about badges add up
        int secrets = 0, gold = 0;
        var sections = new HashSet<string>();
        foreach (Badge b in g.Badges)
        {
            if (!b.Earned) continue;
            if (b.Secret && b.Family != "dst" && b.Family != "epoch") secrets++;
            if (b.Tier >= 3 && b.Tier != Game.SpecialTier) gold++;
            sections.Add(b.Section);
        }
        Near(Math.Min(secrets, 3), B("secretagent|1").Progress, "Secret Agent counts the secrets found");
        Near(Math.Min(gold, 10), B("goldrush|1").Progress, "Gold Rush counts gold-or-better badges");
        Near(sections.Count, B("grandslam|1").Progress, "Grand Slam counts the sections with a badge");
        int lastLook = 1;
        foreach (Reward r in Game.Rewards) if (r.Kind == "color" || r.Kind == "frame") lastLook = Math.Max(lastLook, r.Level);
        Eq(lastLook, (int)B("wardrobe|1").Target, "Wardrobe waits for the last colour or frame");

        // ---- setup badges, from settings and little flags
        Check(!B("timelord|1").Earned && !B("cheese|1").Earned && !B("offrecord|1").Earned, "no setup badges yet");
        st.EditSettings(x => { x.DayStartHour = 5; x.BackupCopy = "D:\\Backups"; });
        svc.NoteCardSaved();
        for (int i = 0; i < 5; i++) st.AddMilestone("look|color|test" + i);
        var tr = MakeTracker(st);
        tr.Paused = true;
        g = game();
        Check(B("timelord|1").Earned && B("belt|1").Earned && B("cheese|1").Earned && B("offrecord|1").Earned, "Time Lord, Belt and Braces, Say Cheese, Off the Record");
        Check(B("fashion|1").Earned && B("dressup|1").Earned && B("fashion|1").NoDate, "Fashion Week and Dress Up from looks tried");

        // ---- Epoch Witness: the moment Unix time hit 1,800,000,000, wherever this runs
        var stE = new UsageStore(NewDir());
        DateTime local = new DateTime(2027, 1, 15, 8, 0, 0, DateTimeKind.Utc).ToLocalTime();
        DateTime logical = Tracker.LogicalDay(local, 4);
        double at = (local - logical).TotalSeconds;
        string ed = Fmt.Iso(logical);
        stE.AddUsage(ed, local.Hour, "a.exe", "", 600);
        stE.AddSegment(ed, "a.exe", at - 300, at + 300);
        GameState gE = Svc(stE, logical.AddDays(2)).GetGame();
        Check(gE.Badges.Find(b => b.Id == "epoch|1").EarnedDay == ed, "Epoch Witness at 1,800,000,000");
        var stE2 = new UsageStore(NewDir());
        stE2.AddUsage("2027-01-20", 10, "a.exe", "", 600);
        Check(Svc(stE2, new DateTime(2027, 2, 1)).GetGame().Badges.Find(b => b.Id == "epoch|1") == null, "and gone once it can't happen any more");

        // ---- Creature of Habit: the same start on weekdays; the weekend between doesn't break the run
        var stH = new UsageStore(NewDir());
        for (DateTime d = new DateTime(2026, 11, 2); d <= new DateTime(2026, 11, 13); d = d.AddDays(1))
            if (d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday) WorkDay(stH, Fmt.Iso(d), 2);
        Near(10, Svc(stH, new DateTime(2026, 11, 16)).GetGame().Badges.Find(b => b.Id == "habit|4").Progress, "Creature of Habit: ten weekdays in a row");

        // ---- Daylight Saver, where the clocks change
        if (TimeZoneInfo.Local.SupportsDaylightSavingTime)
        {
            string change = null;
            for (DateTime d = new DateTime(2026, 1, 1); d.Year == 2026 && change == null; d = d.AddDays(1))
                if (TimeZoneInfo.Local.GetUtcOffset(d.AddHours(0.5)) != TimeZoneInfo.Local.GetUtcOffset(d.AddHours(23.5))) change = Fmt.Iso(d);
            if (change != null)
            {
                var stD = new UsageStore(NewDir());
                stD.AddUsage(change, 12, "a.exe", "", 1800);
                Check(Svc(stD, new DateTime(2026, 12, 31)).GetGame().Badges.Find(b => b.Id == "dst|1").EarnedDay == change, "Daylight Saver on " + change);
            }
        }
    }

    // ------------------------------------------------------------------ level rewards (CoreRewards.cs)
    static void TestRewards()
    {
        // the table: sorted, unique, known kinds, one default per look
        bool sorted = true, known = true;
        var ids = new HashSet<string>();
        for (int i = 0; i < Game.Rewards.Length; i++)
        {
            Reward r = Game.Rewards[i];
            if (i > 0 && r.Level < Game.Rewards[i - 1].Level) sorted = false;
            if (Array.IndexOf(Game.LookKinds, r.Kind) < 0 && r.Kind != "perk") known = false;
            ids.Add(r.Id);
        }
        Check(sorted, "rewards are listed in level order");
        Check(known, "every reward is a known kind");
        Eq(Game.Rewards.Length, ids.Count, "reward ids are unique");
        foreach (string kind in Game.LookKinds)
        {
            int defaults = 0;
            foreach (Reward r in Game.RewardsOf(kind)) if (r.IsDefault) defaults++;
            Eq(1, defaults, "one default " + kind);
        }
        Eq(0, Game.RewardsOf("perk").FindAll(r => r.IsDefault).Count, "no perk at level 1");
        Eq(26, Game.Rewards.Length - Game.LookKinds.Length, "26 rewards beyond the defaults");

        // lookups
        Eq(5, Game.NextReward(1).Level, "the first reward comes at level 5");
        Eq(5, Game.NextReward(4).Level, "level 4: next at 5");
        Eq(10, Game.NextReward(5).Level, "level 5: next at 10");
        Check(Game.NextReward(100) == null, "nothing after level 100");
        var b = Game.RewardsBetween(4, 10);
        Check(b.Count == 3 && b[0].Key == "teal" && b[1].Key == "bronze" && b[2].Key == "violet", "levels 5 to 10 unlock Lagoon, Bronze and Amethyst");
        Eq(0, Game.RewardsBetween(10, 11).Count, "nothing at level 11");
        Eq(3, Game.RewardsAt(25).Count, "three rewards at level 25");
        Eq(5, Game.RewardLevels()[0], "reward levels start at 5");
        Eq(100, Game.RewardLevels()[Game.RewardLevels().Count - 1], "and end at 100");
        Eq("default", Game.Equipped("color", "gold", 10), "a locked colour falls back to the default");
        Eq("teal", Game.Equipped("color", "teal", 10), "an unlocked colour is used");
        Eq("default", Game.Equipped("color", "nope", 99), "an unknown colour falls back");
        Eq("classic", Game.Equipped("confetti", null, 99), "no choice = default");
        Eq("Time Lord", Game.TitleWord("timelord"), "title words");
        Check(Game.TitleWord("auto") == null, "the automatic title has no fixed word");
        foreach (Reward r in Game.RewardsOf("title")) if (!r.IsDefault) Check(Game.TitleWord(r.Key) != null, "a word for title " + r.Key);
        Eq("Rose colour, Stars confetti and 1 more", Game.RewardList(new List<Reward> { Game.FindReward("color", "rose"), Game.FindReward("confetti", "stars"), Game.FindReward("frame", "gold") }, 2), "reward list text");

        // the state knows the next reward, and a level-up names what it unlocked
        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 11, 5));
        st.EditSettings(x => x.GameLevel = 4);   // as if level 4 was already announced
        WorkDay(st, "2026-11-05", 8);
        GameState g = svc.GetGame();
        Check(g.Level >= 5 && g.Level < 10, "an 8-hour day reaches level 5-9 (" + g.Level + ")");
        Check(g.NextReward != null && g.NextReward.Level == Game.NextReward(g.Level).Level, "the state has the next reward");
        var evs = svc.NewGameEvents();
        Check(evs.Count > 0 && evs[0].Kind == "level" && evs[0].Text.StartsWith("Unlocked: Lagoon colour, Bronze frame"), "the level-up names its rewards: " + (evs.Count > 0 ? evs[0].Text : ""));

        // looks: choices are stored, checked against the level, and kept while locked
        Look look = svc.GetLook(g);
        Check(look.Color == "default" && look.Confetti == "classic" && look.Frame == "plain" && look.Title == "auto", "defaults to begin with");
        svc.SetLook("color", "teal");
        svc.SetLook("frame", "bronze");
        Eq("teal", svc.GetLook(svc.GetGame()).Color, "an unlocked colour is used");
        Throws(() => svc.SetLook("color", "gold"), "a locked colour can't be chosen");
        Throws(() => svc.SetLook("color", "nope"), "an unknown colour can't be chosen");
        Throws(() => svc.SetLook("hat", "x"), "an unknown kind can't be chosen");
        var reopened = new UsageStore(st.Dir);
        Check(reopened.GetSettings().GameColor == "teal" && reopened.GetSettings().GameFrame == "bronze", "choices survive a restart");
        svc.SetLook("frame", "plain");
        Eq("", st.GetSettings().GameFrame, "choosing the default stores nothing");
        File.AppendAllText(Path.Combine(st.Dir, "settings.ini"), "game_title=Bad Value!\ngame_confetti=nope\n");
        var odd = new UsageStore(st.Dir);
        Eq("", odd.GetSettings().GameTitle, "a garbled choice is ignored");
        Eq("classic", Svc(odd, new DateTime(2026, 11, 5)).GetLook(g).Confetti, "an unknown confetti falls back to the default");
        Eq("default", svc.GetLook(new GameState { Level = 3 }).Color, "a choice above the level falls back to the default");
        Eq("teal", st.GetSettings().GameColor, "but the choice itself is kept");

        // titles: a chosen title word replaces the habit part, after the rank
        st.EditSettings(x => x.GameTitle = "timekeeper");
        var gt = new GameState { Level = 12 };
        PlayerCard pc = svc.GetPlayerCard(gt);
        Check(pc.Title == "Rising Timekeeper" && !string.IsNullOrEmpty(pc.HabitTitle), "a title reward: " + pc.Title);
        Check(svc.GetPlayerCard(new GameState { Level = 6 }).Title == "Rising " + pc.HabitTitle, "a locked title falls back to the habit title");

        // the bonus quest: a fourth, optional quest, stable per day, not one already picked
        var facts = new DayFacts { Work = 7300, Keys = 2500, Sites = 6, FocusDone = 1, FirstStart = 9 * 3600, HadBreak = true };
        bool four = true, distinct = true, stable = true, three = true;
        for (int i = 0; i < 60; i++)
        {
            facts.Day = Fmt.Iso(new DateTime(2026, 3, 1).AddDays(i));
            var q = Game.QuestsFor(facts, true, true, true, true);
            if (q.Count != 4 || !q[3].Bonus || q[3].Xp != Game.BonusQuestXp || q[0].Bonus || q[1].Bonus || q[2].Bonus) four = false;
            for (int k = 0; k < 3; k++) if (q[k].Id == q[3].Id) distinct = false;
            if (Game.QuestsFor(facts, true, true, true, true)[3].Id != q[3].Id) stable = false;
            if (Game.QuestsFor(facts, true, true, true, false).Count != 3) three = false;
        }
        Check(four, "with the perk: 4 quests, the last a 25 XP bonus");
        Check(distinct, "the bonus quest is never one of the day's three");
        Check(stable, "the same day always gets the same bonus quest");
        Check(three, "without the perk: 3 quests");
        var gs = new GameState();
        gs.Quests.Add(new Quest { Target = 1 }); gs.Quests.Add(new Quest { Target = 1 }); gs.Quests.Add(new Quest { Target = 1 });
        gs.Quests.Add(new Quest { Target = 1, Progress = 1, Bonus = true });
        Check(gs.TodayCounts && gs.QuestsDoneToday == 0 && gs.MainQuestCount == 3 && gs.BonusQuest != null, "the bonus quest alone keeps the streak, but isn't one of the 3");

        // perks from history: more freezes from level 25, the bonus quest from the day after level 30
        var st2 = new UsageStore(NewDir());
        DateTime today2 = new DateTime(2026, 10, 1);
        var svc2 = new Service(st2, MakeTracker(st2), () => today2);
        int prevLevel = 1, bonusFrom = -1, maxFreezes = 0;
        bool rule = true, cap = true;
        for (int i = 0; i < 34; i++)
        {
            today2 = new DateTime(2026, 10, 1).AddDays(i);
            WorkDay(st2, Fmt.Iso(today2), 8);
            GameState gd = svc2.GetGame();
            bool hasBonus = gd.BonusQuest != null;
            if (hasBonus != (prevLevel >= Game.BonusQuestLevel)) rule = false;   // decided by the level at the start of the day
            if (hasBonus && bonusFrom < 0) bonusFrom = i;
            if (gd.Freezes > Game.FreezeMaxFor(prevLevel)) cap = false;
            if (gd.FreezeMax != Game.FreezeMaxFor(prevLevel)) cap = false;
            maxFreezes = Math.Max(maxFreezes, gd.Freezes);
            prevLevel = gd.Level;
        }
        Check(rule, "the bonus quest comes with the level at the start of the day");
        Check(bonusFrom > 0, "8-hour days reach the bonus quest within 34 days (day " + bonusFrom + ", level " + prevLevel + ")");
        Check(cap, "freezes never pass the cap for the level");
        Eq(3, maxFreezes, "a third freeze slot from level 25");
        Eq(3, svc2.GetGame().FreezeMax, "the state knows the bigger freeze cap");
    }

    static void TestGame()
    {
        // levels: each costs 50 XP more than the one before
        Eq(0L, Game.XpForLevel(1), "level 1 is free");
        Eq(100L, Game.XpForLevel(2), "level 2 at 100 XP");
        Eq(250L, Game.XpForLevel(3), "level 3 at 250 XP");
        Eq(2700L, Game.XpForLevel(10), "level 10 at 2,700 XP");
        Eq(1, Game.LevelFor(0), "no XP = level 1");
        Eq(1, Game.LevelFor(99), "99 XP = level 1");
        Eq(2, Game.LevelFor(100), "100 XP = level 2");
        Eq(2, Game.LevelFor(249), "249 XP = level 2");
        bool round = true;
        for (int lv = 2; lv <= 400; lv++) if (Game.LevelFor(Game.XpForLevel(lv)) != lv || Game.LevelFor(Game.XpForLevel(lv) - 1) != lv - 1) round = false;
        Check(round, "level thresholds round-trip up to level 400");
        Eq(0, Game.FlameTier(0), "no flame at 0"); Eq(1, Game.FlameTier(2), "small flame at 1-2 days"); Eq(2, Game.FlameTier(3), "flame grows at 3");
        Eq(3, Game.FlameTier(7), "gold at 7"); Eq(4, Game.FlameTier(30), "blue at 30"); Eq(5, Game.FlameTier(100), "purple at 100");

        // quests: three a day, picked from the date
        var facts = new DayFacts { Work = 7300, WorkStretch = 2800, MorningWork = 3700, Games = 3700, Keys = 2500, Sites = 6, FocusDone = 1, FirstStart = 9 * 3600, HadBreak = true };
        facts.Apps["a.exe"] = 100; facts.Apps["b.exe"] = 100; facts.Apps["c.exe"] = 30;
        var expect = new Dictionary<string, double> { { "work2h", 7300 }, { "work3h", 7300 }, { "deep45", 2800 }, { "morning", 3700 }, { "games1h", 3700 },
            { "apps5", 2 }, { "sites5", 6 }, { "focus", 1 }, { "early", 1 }, { "break", 1 }, { "keys", 2500 } };
        var seen = new HashSet<string>();
        int gamesDays = 0; bool same = true, shape = true, measured = true, nonGamer = true, optional = true;
        for (int i = 0; i < 120; i++)
        {
            facts.Day = Fmt.Iso(new DateTime(2026, 1, 1).AddDays(i));
            var q = Game.QuestsFor(facts, true, true, true);
            var again = Game.QuestsFor(facts, true, true, true);
            for (int k = 0; k < q.Count; k++) if (q[k].Id != again[k].Id) same = false;
            if (q.Count != 3 || !(q[0].Id.StartsWith("work") || q[0].Id == "deep45" || q[0].Id == "morning")) shape = false;
            foreach (Quest x in q) { seen.Add(x.Id); if (!expect.ContainsKey(x.Id) || Math.Abs(expect[x.Id] - x.Progress) > 1e-6) measured = false; }
            if (q[1].Id == "games1h") gamesDays++;
            foreach (Quest x in Game.QuestsFor(facts, false, true, true)) if (x.Id == "games1h") nonGamer = false;
            foreach (Quest x in Game.QuestsFor(facts, true, false, false)) if (x.Id == "sites5" || x.Id == "keys") optional = false;
        }
        Check(same, "the same day always gets the same quests");
        Check(shape, "three quests, the first a Work quest");
        Check(measured, "each quest measures the right thing");
        Eq(expect.Count, seen.Count, "every quest comes up in 120 days");
        Check(gamesDays >= 60 && gamesDays <= 100, "gamers get the games quest on most days (" + gamesDays + " of 120)");
        Check(nonGamer, "no games quest without recent games");
        Check(optional, "no site or key quests when those aren't tracked");
        Eq("1h of 2h", new Quest { Target = 7200, IsTime = true, Progress = 3600 }.ProgressText, "time quest progress");
        Eq("45m of 2h", new Quest { Target = 7200, IsTime = true, Progress = 2700 }.ProgressText, "minutes of hours");
        Eq("239h", Game.Span(239.5 * 3600), "long spans in whole hours");
        Eq("5h 21m", Game.Span(5 * 3600 + 21 * 60), "short spans in hours and minutes");
        Eq("Not yet", new Quest { Target = 1 }.ProgressText, "yes/no quest progress");
        Check(new Quest { Target = 3600, IsTime = true, Progress = 3700 }.Done, "a quest past its target is done");

        // time XP: a point a minute, Work counts twice; ignored apps count for nothing
        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 11, 10));
        st.AddUsage("2026-11-10", 13, "code.exe", "", 7200);
        st.AddUsage("2026-11-10", 15, "chrome.exe", "", 3600);
        st.AddUsage("2026-11-10", 16, "secret.exe", "", 3600);
        st.SetIgnored("secret.exe", true);
        GameState g = svc.GetGame();
        Eq(120L * 2 + 60, g.TimeXp, "Work minutes count twice, ignored apps not at all");
        Eq(g.Xp, g.TodayXp, "all of it is from today");
        Eq(g.TimeXp + g.QuestXp + g.BadgeXp + g.FocusXp + g.StreakXp, g.Xp, "XP adds up");
        Check(g.Level >= 2 && g.LevelStart <= g.Xp && g.Xp < g.NextLevel, "level matches XP");
        Eq(3, g.Quests.Count, "three quests today");
        st.AddFocus(new FocusRecord { Start = new DateTime(2026, 11, 10, 14, 0, 0), Minutes = 25, Focused = 25 * 60, Completed = true });
        st.AddFocus(new FocusRecord { Start = new DateTime(2026, 11, 10, 15, 0, 0), Minutes = 25, Focused = 10 * 60, Completed = false });
        Eq(50L, svc.GetGame().FocusXp, "a finished 25-minute focus session = 50 XP, a stopped one none");

        // what a day looked like
        var st2 = new UsageStore(NewDir());
        var svc2 = Svc(st2, new DateTime(2026, 11, 10));
        string d = "2026-11-10";
        st2.SetCategory("eldenring.exe", "Games");
        st2.AddSegment(d, "code.exe", 9 * 3600, 9.5 * 3600);
        st2.AddSegment(d, "discord.exe", 9.5 * 3600, 9.5 * 3600 + 60);           // a 1-minute detour stays inside the stretch
        st2.AddSegment(d, "code.exe", 9.5 * 3600 + 60, 10 * 3600);
        st2.AddSegment(d, "code.exe", 10 * 3600 + 600, 10.5 * 3600);            // 10 minutes away: a new stretch, not a break
        st2.AddSegment(d, "eldenring.exe", 11 * 3600 + 600, 13 * 3600 + 600);   // 40 minutes away: a break
        st2.AddUsage(d, 9, "code.exe", "", 3540); st2.AddUsage(d, 9, "discord.exe", "", 60);
        st2.AddUsage(d, 10, "code.exe", "", 1200);
        st2.AddUsage(d, 11, "eldenring.exe", "", 3000); st2.AddUsage(d, 12, "eldenring.exe", "", 3600); st2.AddUsage(d, 13, "eldenring.exe", "", 600);
        st2.AddUsage(d, 1, "eldenring.exe", "", 2000);   // after midnight (still this day with a 4 AM start)
        st2.AddUsage(d, 5, "code.exe", "", 1900);        // early
        st2.AddStat(d, "in.keys", 2100);
        st2.AddStat(d, "site" + UsageStore.Sep + "chrome.exe" + UsageStore.Sep + "GitHub", 120);
        st2.AddStat(d, "site" + UsageStore.Sep + "msedge.exe" + UsageStore.Sep + "github", 30);
        st2.AddStat(d, "site" + UsageStore.Sep + "chrome.exe" + UsageStore.Sep + "Short", 20);
        DayFacts f = svc2.GetDayFacts(d);
        Near(3600, f.WorkStretch, "a 1-minute detour doesn't end a stretch of Work");
        Near(7200, f.Longest, "longest unbroken stretch in one app");
        Near(9 * 3600, f.FirstStart, "first activity");
        Check(f.HadBreak, "40 minutes away is a break");
        Near(3540 + 1200 + 1900, f.Work, "Work seconds");
        Near(3540 + 1200 + 1900, f.MorningWork, "Work from the day's start until noon");
        Near(3000 + 3600 + 600 + 2000, f.Games, "Games seconds");
        Near(2000, f.Night, "after midnight");
        Near(1900, f.Early, "between 5 and 7 AM");
        Near(2100, f.Keys, "keys");
        Eq(1, f.Sites, "a site counts once across browsers, short visits not at all");
        Eq(3, f.AppsUsed, "apps used for a minute or more");
        st2.AddSegment("2026-11-09", "code.exe", 9 * 3600, 10 * 3600);
        st2.AddSegment("2026-11-09", "code.exe", 10 * 3600 + 600, 11 * 3600);
        Check(!svc2.GetDayFacts("2026-11-09").HadBreak, "10 minutes away isn't a break");

        // streaks: a day counts when a quest is done; a freeze, earned every 7 days, covers a missed day
        var st3 = new UsageStore(NewDir());
        DateTime today3 = new DateTime(2026, 11, 10);
        var svc3 = new Service(st3, MakeTracker(st3), () => today3);
        for (int i = 1; i <= 7; i++) WorkDay(st3, "2026-11-0" + i, 4);
        WorkDay(st3, "2026-11-09", 4);   // Nov 8 missed
        g = svc3.GetGame();
        Eq(8, g.Streak, "an 8-day streak through yesterday (a freeze covered Nov 8)");
        Check(!g.TodayCounts, "today doesn't count yet, and doesn't break the streak");
        Eq(0, g.Freezes, "the freeze is used up");
        Eq(1, g.FreezesUsed, "one freeze used");
        Eq(200L, g.StreakXp, "bonus XP at 3 and 7 days");
        Badge fire1 = g.Badges.Find(b => b.Id == "onfire|1"), fire2 = g.Badges.Find(b => b.Id == "onfire|2"), fire3 = g.Badges.Find(b => b.Id == "onfire|3");
        Check(fire1 != null && fire1.EarnedDay == "2026-11-03", "3-day streak badge, earned on day 3");
        Check(fire2 != null && fire2.EarnedDay == "2026-11-07", "7-day streak badge, on day 7");
        Check(fire3 != null && !fire3.Earned && Math.Abs(fire3.Progress - 8) < 1e-9 && fire3.ProgressText == "8 of 30", "30-day badge locked: 8 of 30");
        WorkDay(st3, "2026-11-10", 4);
        g = svc3.GetGame();
        Check(g.TodayCounts && g.Streak == 9 && g.QuestsDoneToday >= 1, "today counts once a quest is done: 9 days");
        today3 = new DateTime(2026, 11, 13);   // Nov 11 and 12 missed, no freeze left
        g = svc3.GetGame();
        Eq(0, g.Streak, "missed days with no freeze break the streak");
        Eq(9, g.BestStreak, "the best streak stays");

        var st4 = new UsageStore(NewDir());
        var svc4 = Svc(st4, new DateTime(2026, 11, 23));
        for (int i = 0; i < 22; i++) WorkDay(st4, Fmt.Iso(new DateTime(2026, 11, 1).AddDays(i)), 4);
        g = svc4.GetGame();
        Eq(22, g.Streak, "22 days in a row");
        Eq(2, g.Freezes, "freezes stop at 2");

        // badges come from history, with the day they were earned
        Badge ded1 = g.Badges.Find(b => b.Id == "dedicated|1");
        Check(ded1.Earned && ded1.EarnedDay == "2026-11-03", "10 hours tracked by day 3 (4 hours a day)");
        Check(g.Badges.Find(b => b.Id == "marathon|1").EarnedDay == "2026-11-01", "Marathon bronze: 2 hours unbroken on day 1");
        Check(g.Badges.Find(b => b.Id == "marathon|2").Earned, "Marathon silver: 4 hours unbroken");
        Check(!g.Badges.Find(b => b.Id == "marathon|3").Earned, "not Marathon gold (8 hours)");
        Check(g.Badges.Find(b => b.Id == "regular|1").EarnedDay == "2026-11-07", "Regular: 7 days");
        int hiddenHere = TimeZoneInfo.Local.SupportsDaylightSavingTime ? 0 : 1;   // Daylight Saver is left out where the clocks never change
        Eq(Game.BadgeCount - hiddenHere, g.Badges.Count, "every badge is listed");
        long badgeXp = 0; foreach (Badge b in g.Badges) if (b.Earned) badgeXp += b.Xp;
        Eq(badgeXp, g.BadgeXp, "badge XP");
        Check(g.Milestones.Count == 3 && g.Milestones[0].Hours == 50 && g.Milestones[0].Day == "2026-11-13" && g.Milestones[2].Day == "2026-11-03",
              "app milestones with their days, newest first");
        Eq("Code", g.Milestones[0].Name, "milestone app name");
        int prev, next;
        double tot = svc4.AppMilestone("code.exe", out prev, out next);
        Check(Math.Abs(tot - 88 * 3600) < 1 && prev == 50 && next == 100, "an app's next milestone");
        Check(Math.Abs(g.AppTotals["code.exe"] - tot) < 1, "the game's all-time app totals match");
        Service.MilestoneAround(0, out prev, out next);
        Check(prev == 0 && next == 10, "no milestone yet");
        Service.MilestoneAround(6000 * 3600.0, out prev, out next);
        Check(prev == 5000 && next == 0, "every milestone passed");
        Check(Service.MilestoneTier(0) == 0 && Service.MilestoneTier(10) == 1 && Service.MilestoneTier(19.9) == 1 && Service.MilestoneTier(20) == 2
              && Service.MilestoneTier(50) == 3 && Service.MilestoneTier(100) == 4 && Service.MilestoneTier(200) == 5 && Service.MilestoneTier(5000) == 5, "milestone medal tiers");

        var st5 = new UsageStore(NewDir());
        var svc5 = Svc(st5, new DateTime(2026, 11, 3));
        st5.AddUsage("2026-11-01", 1, "a.exe", "", 1900);
        st5.AddUsage("2026-11-02", 6, "a.exe", "", 1900);
        for (int i = 0; i < 10; i++) st5.AddUsage("2026-11-02", 12, "app" + i + ".exe", "", 300);
        g = svc5.GetGame();
        Eq("2026-11-01", g.Badges.Find(b => b.Id == "nightowl|1").EarnedDay, "Night owl");
        Eq("2026-11-02", g.Badges.Find(b => b.Id == "earlybird|1").EarnedDay, "Early bird");
        Check(g.Badges.Find(b => b.Id == "explorer|1").Earned, "Explorer: 10 apps");
        Near(11, g.Badges.Find(b => b.Id == "explorer|2").Progress, "Explorer silver: 11 of 25 apps");

        // the games quest: playing over an hour earns XP, for anyone who played lately
        DateTime gd = new DateTime(2026, 11, 1);
        while (Game.QuestsFor(new DayFacts { Day = Fmt.Iso(gd) }, true, true, true)[1].Id != "games1h") gd = gd.AddDays(1);
        var st6 = new UsageStore(NewDir());
        st6.SetCategory("eldenring.exe", "Games");
        var svc6 = Svc(st6, gd);
        st6.AddUsage(Fmt.Iso(gd.AddDays(-1)), 20, "eldenring.exe", "", 1800);
        st6.AddUsage(Fmt.Iso(gd), 20, "eldenring.exe", "", 3000);
        Quest gq = svc6.GetGame().Quests.Find(q => q.Id == "games1h");
        Check(gq != null && !gq.Done, "the games quest is up today, not done at 50 minutes");
        st6.AddUsage(Fmt.Iso(gd), 21, "eldenring.exe", "", 900);
        g = svc6.GetGame();
        gq = g.Quests.Find(q => q.Id == "games1h");
        Check(gq != null && gq.Done && g.QuestXp >= gq.Xp && g.TodayCounts, "over an hour of games completes it, earns XP and keeps the streak");

        // edits to past days are picked up (the past is cached by the store's epoch)
        long before = svc4.GetGame().TimeXp;
        st4.SetCategory("code.exe", "Other");
        long after = svc4.GetGame().TimeXp;
        Eq(before - 88 * 60, after, "moving an app out of Work changes past XP at once");
        st4.DeleteUsage("code.exe", "2026-11-01");
        Eq(after - 4 * 60, svc4.GetGame().TimeXp, "deleting a past day's time is picked up");
        st4.AddUsage("2026-11-23", 10, "code.exe", "", 60);
        int ep = st4.Epoch;
        st4.AddUsage("2026-11-23", 11, "code.exe", "", 60);
        Eq(ep, st4.Epoch, "more writes to the same day keep the cache");
        st4.AddUsage("2026-11-02", 10, "code.exe", "", 60);
        Check(st4.Epoch != ep, "a write to another day drops it");

        // notifications: what history already earned is remembered quietly, then new things are announced once
        var st7 = new UsageStore(NewDir());
        var svc7 = Svc(st7, new DateTime(2026, 11, 5));
        for (int i = 1; i <= 4; i++) WorkDay(st7, "2026-11-0" + i, 4);
        Eq(0, svc7.NewGameEvents().Count, "the first check is quiet");
        Check(st7.GetSettings().GameLevel > 1, "the level is remembered");
        WorkDay(st7, "2026-11-05", 8);
        var evs = svc7.NewGameEvents();
        Check(evs.Count > 0 && evs[0].Kind == "level", "a level-up is announced, first");
        Check(evs.Exists(e => e.Kind == "badge" && (e.Title + e.Text).Contains("Marathon") && e.Tier >= 3), "a new badge is announced (8 hours unbroken: gold Marathon)");
        Check(evs.Count <= 4, "several badges at once make one notification, not a pile");
        Eq(0, svc7.NewGameEvents().Count, "and only once");
        svc7.ClearAll();
        Eq(0, st7.GetSettings().GameLevel, "clearing all data starts the game over, quietly");

        var st8 = new UsageStore(NewDir());
        var svc8 = Svc(st8, new DateTime(2026, 11, 5));
        var allBadges = svc8.GetGame().Badges;
        Eq(Game.BadgeCount - (TimeZoneInfo.Local.SupportsDaylightSavingTime ? 0 : 1), allBadges.Count, "every badge with key counting on");
        svc8.UpdateSettings2(null, null, null, null, false, null);
        var noKeys = svc8.GetGame().Badges;
        Eq(allBadges.FindAll(b => !b.Input).Count, noKeys.Count, "no keyboard and mouse badges with key counting off");
        Check(!noKeys.Exists(b => b.Family == "typist") && allBadges.Exists(b => b.Family == "typist"), "Typist is one of them");

        string dir9 = NewDir();
        var st9 = new UsageStore(dir9);
        var svc9 = Svc(st9, new DateTime(2026, 11, 5));
        Check(svc9.Celebrate, "celebrations are on by default");
        svc9.SetCelebrate(false);
        st9.EditSettings(x => x.GameLevel = 12);
        st9.Save();
        var st9b = new UsageStore(dir9);
        Check(!st9b.GetSettings().Celebrate && st9b.GetSettings().GameLevel == 12, "celebrations and the level seen are saved");

        // the player card
        var st10 = new UsageStore(NewDir());
        var svc10 = Svc(st10, new DateTime(2026, 11, 23));
        for (int i = 0; i < 22; i++) WorkDay(st10, Fmt.Iso(new DateTime(2026, 11, 1).AddDays(i)), 4);
        g = svc10.GetGame();
        PlayerCard card = svc10.GetPlayerCard(g);
        Check(card.Title == Game.Rank(g.Level) + " Code Wizard", "a coder's title, ranked by level (" + card.Title + ")");
        Eq("Code", card.TopApp, "top app");
        Near(88 * 3600, card.TotalSeconds, "all-time hours");
        Check(card.Showcase.Count == 3 && Game.TierWeight(card.Showcase[0].Tier) >= Game.TierWeight(card.Showcase[1].Tier)
              && Game.TierWeight(card.Showcase[1].Tier) >= Game.TierWeight(card.Showcase[2].Tier), "three badges, best first (a one-off counts as gold)");
        Check(card.Showcase.Count == 3 && card.Showcase[0].Family != card.Showcase[1].Family && card.Showcase[1].Family != card.Showcase[2].Family
              && card.Showcase[0].Family != card.Showcase[2].Family, "one badge per family");
        st10.SetCategory("code.exe", "Games");
        Check(svc10.GetPlayerCard(svc10.GetGame()).Title.EndsWith(" Gamer"), "a gamer's title");
        Eq("Rookie Newcomer", Svc(new UsageStore(NewDir()), new DateTime(2026, 11, 23)).GetPlayerCard(new GameState { Level = 1 }).Title, "little data: a newcomer");
    }
}
