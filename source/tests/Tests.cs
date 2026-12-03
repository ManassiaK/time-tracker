using System;
using System.Collections.Generic;
using System.IO;
using TimeTracker;

static partial class T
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

    static void Main()
    {
        Run(TestParseDuration);
        Run(TestFmt);
        Run(TestTracker);
        Run(TestTitles);
        Run(TestPad);
        Run(TestStore);
        Run(TestService);
        Run(TestCategories);
        Run(TestSegments);
        Run(TestComparison);
        Run(TestLimits);
        Run(TestRecapRecords);
        Run(TestBackups);
        Run(TestExtract);
        Run(TestCalendar);
        Run(TestRulesShift);
        Run(TestFocusInput);
        Run(TestSearchGamesDay);
        Run(TestMilestonesSummaryReport);
        Run(TestUiScale);
        Run(TestOnlyCategoryAndView);
        Run(TestHourAxis);
        Run(TestCategoryApps);
        Run(TestDetailsByApp);
        Run(TestChangeAndTone);
        Run(TestStressFixes);
        Run(TestOtherVersions);
        Run(TestSampleFiles);
        Run(TestSummaryCache);
        Run(TestTrends);
        Run(TestBreaks);
        Run(TestOtherScreens);
        Run(TestGame);
        Run(TestBadges);
        Run(TestBadges2);
        Run(TestGameResume);
        Run(TestDocs);
        Run(TestRewards);
        CheckAllRan(typeof(T));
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

        Run(TestSlowDiskDoesNotStallTicks);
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

    // ------------------------------------------------------------------ data from other versions
    static string Snapshot(string dir)
    {
        var sb = new System.Text.StringBuilder();
        var files = new List<string>(Directory.GetFiles(dir, "*", SearchOption.AllDirectories));
        files.Sort(StringComparer.Ordinal);
        foreach (string f in files) sb.Append(f).Append('|').Append(Convert.ToBase64String(File.ReadAllBytes(f))).Append('\n');
        return sb.ToString();
    }

    static int KeyCount(string ini, string key)
    {
        int n = 0;
        foreach (string line in ini.Split('\n')) if (line.StartsWith(key + "=", StringComparison.Ordinal)) n++;
        return n;
    }

    static void TestOtherVersions()
    {
        // settings a newer build wrote survive this build saving
        string dir = NewDir(), ini = Path.Combine(dir, "settings.ini");
        File.WriteAllText(ini, "data_version=1\nidle_minutes=7\nfuture_thing=42\nfuture_list=a,b c\n");
        var st = new UsageStore(dir);
        Check(!st.ReadOnly, "data from this version isn't read-only");
        Eq(7, st.GetSettings().IdleMinutes, "known settings still load");
        st.SetIdleMinutes(9); st.Save();
        string text = File.ReadAllText(ini);
        Check(text.Contains("future_thing=42\n") && text.Contains("future_list=a,b c\n"), "settings this build doesn't know are written back");
        Check(text.Contains("idle_minutes=9\n") && text.StartsWith("data_version=" + UsageStore.DataVersion + "\n"), "and the data version is written first");
        new UsageStore(dir).Save();
        var st2 = new UsageStore(dir); st2.SetIdleMinutes(9); st2.Save();
        Eq(1, KeyCount(File.ReadAllText(ini), "future_thing"), "a kept setting isn't duplicated by later saves");

        // a bad value for a known key is dropped, not kept as an extra line: every key written must be one Load knows
        var full = new UsageStore(NewDir());
        full.EditSettings(s =>
        {
            s.RecapWeek = "2026-11-30"; s.LastBackup = "2026-12-01"; s.BackupCopy = @"D:\x"; s.LastSummaryDay = "2026-12-01";
            s.YearReviewShown = 2025; s.WindowPlacement = "1,2,3,4,1.25,0"; s.LastView = "7,apps"; s.ProgressSize = "800,600";
            s.GameLevel = 4; s.GameColor = "blue"; s.GameConfetti = "stars"; s.GameFrame = "gold"; s.GameTitle = "x1";
        });
        full.Save();
        var keys = new List<string>();
        foreach (string line in File.ReadAllText(Path.Combine(full.Dir, "settings.ini")).Split('\n'))
            if (line.IndexOf('=') > 0) keys.Add(line.Substring(0, line.IndexOf('=')));
        Check(keys.Count >= 28, "every setting is written when set (" + keys.Count + ")");
        foreach (string k in keys)
        {
            string d = NewDir();
            File.WriteAllText(Path.Combine(d, "settings.ini"), k + "=?bad value?\n");
            var bad = new UsageStore(d);
            bad.SetIdleMinutes(3); bad.Save();
            Check(KeyCount(File.ReadAllText(Path.Combine(d, "settings.ini")), k) <= 1, "a bad " + k + " is dropped, not kept twice");
        }

        // data from a newer build: read, never written
        string nd = NewDir();
        File.WriteAllText(Path.Combine(nd, "settings.ini"), "data_version=" + (UsageStore.DataVersion + 1) + "\nidle_minutes=6\n");
        File.WriteAllText(Path.Combine(nd, "usage-2026-12.tsv"), "2026-12-01\t10\tcode.exe\t\t3600\n");
        string before = Snapshot(nd);
        var ro = new UsageStore(nd);
        Check(ro.ReadOnly, "data with a newer data_version opens read-only");
        Near(3600, Secs(ro, "2026-12-01", "2026-12-01"), "and is still read");
        ro.AddUsage("2026-12-02", 9, "code.exe", "", 60);
        ro.SetIdleMinutes(10);
        ro.Save();
        Check(!ro.AutoBackup(new DateTime(2026, 12, 2)), "no daily backup of read-only data");
        Throws(() => ro.CreateBackup("2026-12-02"), "Back up now says why it can't");
        Eq(before, Snapshot(nd), "read-only data is left byte for byte as it was");
        File.WriteAllText(Path.Combine(nd, "settings.ini"), "data_version=banana\n");
        Check(!new UsageStore(nd).ReadOnly, "an unreadable data_version doesn't lock the data");
    }

    // ------------------------------------------------------------------ pinned sample files (tests\samples)
    /// <summary>One of everything the data files hold, written through the store. tests\samples has the files this wrote
    /// when the samples were made: see TestSampleFiles.</summary>
    static void WriteSampleData(UsageStore st)
    {
        string sep = UsageStore.Sep.ToString();
        st.UpsertApp("code.exe", @"C:\Apps\Code\code.exe", "Visual Studio Code");
        st.UpsertApp("chrome.exe", @"C:\Apps\Chrome\chrome.exe", "Google Chrome");
        st.UpsertApp("game.exe", @"D:\Games\game.exe", "Some Game");
        st.SetCustomName("code.exe", "VS Code");
        st.SetCategory("game.exe", "Games");
        st.SetIgnored("noise.exe", true);
        st.AddUsage("2026-11-02", 9, "code.exe", "Program.cs - TimeTracker", 3600);
        st.AddUsage("2026-11-02", 10, "chrome.exe", "GitHub - Chrome", 1800.5);
        st.AddUsage("2026-11-02", 10, "chrome.exe", "Docs - Chrome", "Work", 600);      // a title rule's category
        st.AddUsage("2026-11-03", 21, "game.exe", "", 5400);
        st.AddUsage("2026-12-01", 2, "code.exe", "late", 120);                           // a second month
        st.AddSegment("2026-11-02", "code.exe", 9 * 3600, 10 * 3600);
        st.AddSegment("2026-11-02", "chrome.exe", "Work", 10 * 3600, 10.5 * 3600);
        st.AddSegment("2026-11-03", "game.exe", 21 * 3600, 25.5 * 3600);                 // past the logical midnight
        st.AddStat("2026-11-02", "site" + sep + "chrome.exe" + sep + "github.com", 1800);
        st.AddStat("2026-11-02", "doc" + sep + "code.exe" + sep + "Program.cs", 3600);
        st.AddStat("2026-11-02", "in.keys", 12345);
        st.AddStat("2026-11-02", "tf" + sep + "chrome.exe" + sep + "404", 2);
        st.SetLimit("game.exe", 7200);
        st.SetLimit("cat:Social", 1800);
        st.SetRules(new List<TitleRule> { new TitleRule { Contains = "Docs", Exe = "chrome.exe", Category = "Work" } });
        st.AddMilestone("code.exe|50");
        st.AddMilestone("badge|regular|1");
        st.AddMilestone("flag|card");
        st.AddFocus(new FocusRecord { Start = new DateTime(2026, 11, 2, 9, 0, 0), Minutes = 25, Focused = 1500, Distracted = 30, Completed = true });
        st.EditSettings(s =>
        {
            s.IdleMinutes = 4; s.TrackSites = true; s.InputStats = true; s.GameLevel = 7; s.GameColor = "blue";
            s.WindowPlacement = "10,20,900,800,1.5,0"; s.LastBackup = "2026-11-30";
        });
    }

    /// <summary>Files from older versions must keep reading (a change that breaks them fails here), and today's format
    /// mustn't drift by accident: older builds read what this one writes. A deliberate format change: update the
    /// samples from the copy this test leaves in tools\out\samples-now, and think about data_version.</summary>
    static void TestSampleFiles()
    {
        string source = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
        string samples = Path.Combine(Path.Combine(source, "tests"), "samples");
        if (!Directory.Exists(Path.Combine(source, "tests"))) { Console.WriteLine("(sample files not found next to the tests: skipped)"); return; }

        // 1. writing the same data today gives the same bytes
        string fresh = NewDir();
        var w = new UsageStore(fresh);
        WriteSampleData(w);
        w.Save();
        bool same = true;
        foreach (string f in Directory.GetFiles(fresh))
        {
            string name = Path.GetFileName(f), pinned = Path.Combine(samples, name);
            bool ok = File.Exists(pinned) && Convert.ToBase64String(File.ReadAllBytes(pinned)) == Convert.ToBase64String(File.ReadAllBytes(f));
            Check(ok, "samples: " + name + " is written exactly as pinned in tests\\samples");
            same &= ok;
        }
        if (Directory.Exists(samples))
            foreach (string f in Directory.GetFiles(samples))
                Check(File.Exists(Path.Combine(fresh, Path.GetFileName(f))), "samples: " + Path.GetFileName(f) + " is still written");
        if (!same)
        {
            string now = Path.Combine(Path.Combine(Path.Combine(source, "tools"), "out"), "samples-now");
            Directory.CreateDirectory(now);
            foreach (string f in Directory.GetFiles(fresh)) File.Copy(f, Path.Combine(now, Path.GetFileName(f)), true);
            Console.WriteLine("(the files written now are in " + now + ")");
        }
        if (!Directory.Exists(samples)) return;

        // 2. the pinned files read back into the same data
        string dir = NewDir();
        foreach (string f in Directory.GetFiles(samples)) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)));
        var st = new UsageStore(dir);
        string sep = UsageStore.Sep.ToString();
        Check(!st.ReadOnly, "samples: open read-write");
        Near(3600 + 1800.5 + 600, Secs(st, "2026-11-02", "2026-11-02"), "samples: a day's usage");
        Near(120, Secs(st, "2026-12-01", "2026-12-01"), "samples: the second month");
        Check(st.Rows("2026-11-02", "2026-11-02").Exists(r => r.Exe == "chrome.exe" && r.Cat == "Work" && Math.Abs(r.Seconds - 600) < 0.01), "samples: a rule's category on usage");
        Check(st.Titles("chrome.exe", "2026-11-02", "2026-11-02", 10).Exists(t => t.Title == "GitHub - Chrome"), "samples: window titles");
        List<Segment> segs = st.Segments("2026-11-03");
        Check(segs.Count == 1 && Math.Abs(segs[0].End - 25.5 * 3600) < 1, "samples: a timeline past midnight");
        Check(st.Segments("2026-11-02").Exists(g => g.Exe == "chrome.exe" && g.Cat == "Work"), "samples: a rule's category on the timeline");
        var stats = st.StatSums("2026-11-02", "2026-11-02", "");
        Check(stats.ContainsKey("site" + sep + "chrome.exe" + sep + "github.com") && stats.ContainsKey("doc" + sep + "code.exe" + sep + "Program.cs")
              && Math.Abs(stats["in.keys"] - 12345) < 0.01 && stats.ContainsKey("tf" + sep + "chrome.exe" + sep + "404"), "samples: sites, documents, input and title flags");
        Dictionary<string, AppInfo> apps = st.GetApps();
        Check(apps["code.exe"].CustomName == "VS Code" && apps["code.exe"].Path == @"C:\Apps\Code\code.exe", "samples: app names and paths");
        Check(apps["game.exe"].Category == "Games" && apps["noise.exe"].Ignored, "samples: categories and ignored apps");
        Dictionary<string, double> lim = st.GetLimits();
        Check(lim.Count == 2 && lim["game.exe"] == 7200 && lim["cat:Social"] == 1800, "samples: app and category limits");
        List<TitleRule> rules = st.GetRules();
        Check(rules.Count == 1 && rules[0].Contains == "Docs" && rules[0].Exe == "chrome.exe" && rules[0].Category == "Work", "samples: title rules");
        Check(st.HasMilestone("code.exe|50") && st.HasMilestone("badge|regular|1") && st.CountMilestones("flag|") == 1, "samples: milestones and flags");
        List<FocusRecord> focus = st.GetFocus();
        Check(focus.Count == 1 && focus[0].Minutes == 25 && focus[0].Completed && focus[0].Distracted == 30, "samples: focus sessions");
        Settings set = st.GetSettings();
        Check(set.IdleMinutes == 4 && set.TrackSites && set.InputStats && set.GameLevel == 7 && set.GameColor == "blue"
              && set.WindowPlacement == "10,20,900,800,1.5,0" && set.LastBackup == "2026-11-30", "samples: settings");
        var svc = Svc(st, new DateTime(2026, 12, 3));
        string err = null;
        try { svc.GetGame(); svc.GetSummary("2026-11-01", "2026-12-03", false); }
        catch (Exception ex) { err = ex.GetType().Name + ": " + ex.Message; }
        Check(err == null, "samples: the game and a summary run on them " + err);
    }

    // ------------------------------------------------------------------ the cached past part of long summaries
    static string SummaryPrint(Summary s)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(s.Start).Append('|').Append(s.End).Append('|').Append(s.Kind).Append('|').Append(s.Total.ToString("0.###", Fmt.Inv))
          .Append('|').Append(s.Days).Append('\n');
        foreach (AppTotal a in s.Apps) sb.Append(a.Exe).Append('=').Append(a.Seconds.ToString("0.###", Fmt.Inv)).Append(' ');
        sb.Append('\n');
        foreach (Bucket b in s.Buckets)
        {
            sb.Append(b.Key).Append(':').Append(b.Total.ToString("0.###", Fmt.Inv));
            var keys = new List<string>(b.Apps.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string k in keys) sb.Append(' ').Append(k).Append('=').Append(b.Apps[k].ToString("0.###", Fmt.Inv));
            sb.Append('\n');
        }
        return sb.ToString();
    }

    static void TestBreaks()
    {
        // segments (seconds since midnight): 9:00-10:00, 10:01-11:00 (a 1-minute gap is no break), 11:20-12:00,
        // 13:00-13:30 and 13:32-14:00 (2 minutes: no break)
        var segs = new List<Segment>
        {
            new Segment { Exe = "b.exe", Start = 11 * 3600 + 1200, End = 12 * 3600 },   // out of order on purpose
            new Segment { Exe = "a.exe", Start = 9 * 3600, End = 10 * 3600 },
            new Segment { Exe = "a.exe", Start = 10 * 3600 + 60, End = 11 * 3600 },
            new Segment { Exe = "a.exe", Start = 13 * 3600, End = 13 * 3600 + 1800 },
            new Segment { Exe = "c.exe", Start = 13 * 3600 + 1920, End = 14 * 3600 },
        };
        BreakDay bd = Service.BreaksOf("2026-12-02", segs);
        Eq(2, bd.Breaks.Count, "two breaks: 11:00-11:20 and 12:00-13:00");
        Near(20 * 60, bd.Breaks[0].Length, "first break 20 minutes");
        Near(80 * 60, bd.Away, "80 minutes away in all");
        Near(3600, bd.Longest, "longest break an hour");
        Near(2 * 3600, bd.LongestStretch, "longest stretch 9:00-11:00, the short gap inside it counts");
        Near(9 * 3600, bd.First, "first activity");
        Near(14 * 3600, bd.Last, "last activity");
        Eq(0, Service.BreaksOf("x", new List<Segment>()).Breaks.Count, "no segments, no breaks");

        // through the service: today and yesterday, newest first; "without a break" right after use, not when away
        var st = new UsageStore(NewDir());
        DateTime today = new DateTime(2026, 12, 2);
        foreach (Segment g in segs) st.AddSegment("2026-12-02", g.Exe, g.Start, g.End);
        st.AddSegment("2026-12-01", "a.exe", 8 * 3600, 9 * 3600);
        Service svc = Svc(st, today);
        BreakInfo info = svc.GetBreaks(30, today.AddHours(14).AddMinutes(1));
        Eq(2, info.Days.Count, "two days with use");
        Eq("2026-12-02", info.Days[0].Day, "today first");
        Check(info.Today != null && info.Today.Breaks.Count == 2, "today's breaks");
        Near(61 * 60, info.SinceBreak, "without a break since 13:00");
        Near(0, svc.GetBreaks(30, today.AddHours(15)).SinceBreak, "away for an hour: no stretch running");
        Check(svc.GetBreaks(30, today.AddHours(15)).Days.Count == 2 && Svc(new UsageStore(NewDir()), today).GetBreaks(30, today).Today == null, "nothing tracked: no today");
    }

    static void TestOtherScreens()
    {
        // what the other screens show is credited like the app in front: per interval, only while you are there
        var st = new UsageStore(NewDir());
        Tracker tr = MakeTracker(st);
        st.SetIgnored("secret.exe", true);
        tr.Reload();
        DateTime t0 = new DateTime(2026, 12, 2, 10, 0, 0);
        string[] others = { "discord.exe", "secret.exe", "discord.exe", "spotify.exe" };
        for (int i = 0; i <= 10; i++) tr.Tick(i, t0.AddSeconds(i), new Sample("code.exe", null, "", 0, others));
        tr.Tick(11, t0.AddSeconds(11), new Sample("code.exe", null, "", 0));          // one screen again
        tr.Tick(12, t0.AddSeconds(12), new Sample("code.exe", null, "", 9999, others)); // away: idle
        tr.Tick(13, t0.AddSeconds(13), new Sample("code.exe", null, "", 9999, others));
        tr.Commit();
        Service svc = Svc(st, t0.Date);
        List<NameTime> list = svc.GetOtherScreens("2026-12-02", "2026-12-02");
        Eq(2, list.Count, "discord and spotify (ignored apps left out, repeats counted once)");
        Near(11, list.Find(n => n.Detail == "discord.exe").Seconds, "10 intervals plus the one ending on the one-screen sample");
        Near(12, Secs(st, "2026-12-02", "2026-12-02"), "the app in front keeps its own 12 seconds: totals unchanged");
        Eq(0, svc.GetOtherScreens("2026-12-01", "2026-12-01").Count, "other days empty");
        svc.DeleteUsage("discord.exe", null);
        Eq(1, svc.GetOtherScreens(null, null).Count, "deleting an app deletes its other-screen time too");
    }

    static void TestTrends()
    {
        // from Oct 15 2025: Code 2h a day, then 1h a day for the last 91 days; Chrome 30 min a day, plus 20 min a day of
        // YouTube (a title rule: Entertainment) in the last 91 days
        var st = new UsageStore(NewDir());
        DateTime today = new DateTime(2026, 11, 18), first = new DateTime(2025, 10, 15), recent = today.AddDays(-90);
        for (DateTime d = first; d <= today; d = d.AddDays(1))
        {
            string ds = Fmt.Iso(d);
            st.AddUsage(ds, 10, "code.exe", "", d < recent ? 7200 : 3600);
            st.AddUsage(ds, 15, "chrome.exe", "", 1800);
            if (d >= recent) st.AddUsage(ds, 20, "chrome.exe", "YouTube", "Entertainment", 1200);
        }
        DateTime now = today;
        var svc = new Service(st, MakeTracker(st), () => now);
        Trends t = svc.GetTrends(12);
        Eq(12, t.Months.Count, "trends: 12 months");
        Eq("2025-12", t.Months[0], "trends: oldest month first");
        Eq("2026-11", t.Months[11], "trends: the current month last");
        Near(18, t.Days[11], "trends: the current month counts the days so far");
        TrendSeries code = t.Apps.Find(s => s.Key == "code.exe"), work = t.Categories.Find(s => s.Key == "cat:Work");
        Check(code != null && work != null, "trends: the app and its category are listed");
        if (code == null || work == null) return;
        Eq("code.exe", t.Apps[0].Key, "trends: apps sorted by time");
        Near(3600, code.PerDay[11], "trends: an average a day in the current month");
        Near(7200, code.PerDay[0], "trends: and in an old one");
        Near(3600, code.Recent, "trends: the last 91 days");
        Near(7200, code.Before, "trends: the 91 before");
        Near(-0.5, code.Change, "trends: down 50%");
        Near(-0.5, code.YearChange, "trends: and 50% down on a year ago");
        Check(t.HasYear, "trends: a year ago was recorded");
        Eq(1, work.Tone, "trends: Work's tone");
        TrendSeries chrome = t.Apps.Find(s => s.Key == "chrome.exe"), ent = t.Categories.Find(s => s.Key == "cat:Entertainment");
        Check(chrome != null && chrome.Category == "Browsing", "trends: an app split by a title rule belongs to the category with most of its time");
        Check(ent != null && double.IsNaN(ent.Change) && Math.Abs(ent.Recent - 1200) < 1e-6, "trends: a category new lately has no percentage");
        Near(0, t.Categories.Find(s => s.Key == "cat:Browsing").Change, "trends: unchanged Browsing");

        var texts = t.Notes.ConvertAll(n => n.Text);
        Eq(4, t.Notes.Count, "trends: four notes: " + string.Join(" | ", texts.ToArray()));
        if (t.Notes.Count == 4)
        {
            Eq("Work: 1h 00m a day lately, down 50% from 2h 00m", t.Notes[0].Text, "trends: the biggest category change first");
            Check(t.Notes[0].Direction * t.Notes[0].Tone < 0, "trends: less Work is bad news");
            Eq("Entertainment: new lately, 20m a day", t.Notes[1].Text, "trends: a new category");
            Check(t.Notes[1].Direction * t.Notes[1].Tone < 0, "trends: more Entertainment is bad news");
            Check(t.Notes[2].Key == "code.exe" && t.Notes[2].Text.EndsWith("a day lately, down 50% from 2h 00m"), "trends: then the biggest app change: " + t.Notes[2].Text);
            Eq("All apps: 1h 50m a day this past month, 27% less than a year ago (2h 30m)", t.Notes[3].Text, "trends: the year on year change of everything");
        }
        Trends all = svc.GetTrends(0);
        Eq("2025-10", all.Months[0], "trends: all months from the first");
        Near(17, all.Days[0], "trends: the first month counts from the first day");
        Near(7200, all.Apps.Find(s => s.Key == "code.exe").PerDay[0], "trends: so its average isn't diluted");

        // the past is counted once: more time today shows without recounting, an edit to a past day recounts
        int hits = svc.TrendCacheHits;
        st.AddUsage(Fmt.Iso(today), 11, "code.exe", "", 1800);
        t = svc.GetTrends(12);
        Eq(hits + 1, svc.TrendCacheHits, "trends: today's time reuses the counted past");
        Near((18 * 3600 + 1800) / 18.0, t.Apps.Find(s => s.Key == "code.exe").PerDay[11], "trends: and shows today's new time");
        st.AddUsage("2026-11-02", 11, "code.exe", "", 18 * 60);
        t = svc.GetTrends(12);
        Eq(hits + 1, svc.TrendCacheHits, "trends: a past edit recounts");
        Near((18 * 3600 + 1800 + 1080) / 18.0, t.Apps.Find(s => s.Key == "code.exe").PerDay[11], "trends: and counts the edit");

        // short history: no year, no percentages, no notes
        var st2 = new UsageStore(NewDir());
        for (int i = 0; i < 40; i++) st2.AddUsage(Fmt.Iso(today.AddDays(-i)), 10, "code.exe", "", 3600);
        Trends s2 = new Service(st2, MakeTracker(st2), () => today).GetTrends(12);
        Check(!s2.HasYear && double.IsNaN(s2.Apps[0].YearChange) && double.IsNaN(s2.Apps[0].Before), "trends: 40 days: nothing to compare with");
        Eq(0, s2.Notes.Count, "trends: and nothing to say");
        Eq(2, s2.Months.Count, "trends: two months shown");
        var st3 = new UsageStore(NewDir());
        Trends s3 = new Service(st3, MakeTracker(st3), () => today).GetTrends(12);
        Check(s3.Months.Count == 1 && s3.Apps.Count == 0 && s3.Notes.Count == 0, "trends: no data at all");
    }

    static void TestSummaryCache()
    {
        var st = new UsageStore(NewDir());
        DateTime today = new DateTime(2026, 12, 3);
        Func<DateTime> now = () => today;
        var svc = new Service(st, MakeTracker(st), () => now());
        var rnd = new Random(7);
        string[] exes = { "code.exe", "chrome.exe", "game.exe", "discord.exe" };
        for (int d = 400; d >= 1; d--)
            for (int i = 0; i < 4; i++)
                st.AddUsage(Fmt.Iso(today.AddDays(-d)), rnd.Next(24), exes[rnd.Next(exes.Length)], "t" + rnd.Next(3), i == 3 ? "Work" : "", 60 + rnd.Next(3000));
        st.SetCategory("game.exe", "Games");
        st.AddUsage(Fmt.Iso(today), 10, "code.exe", "", 600);   // the last write goes to today, as while tracking

        // every view a long range can show, compared with a service that has nothing cached
        Action<string> same = what =>
        {
            var fresh = new Service(st, MakeTracker(st), () => now());
            string t = Fmt.Iso(now()), m = Fmt.Iso(now().AddDays(-29)), y = Fmt.Iso(now().AddDays(-200));
            Eq(SummaryPrint(fresh.GetSummary(null, t, false)), SummaryPrint(svc.GetSummary(null, t, false)), "summary cache, all time apps: " + what);
            Eq(SummaryPrint(fresh.GetSummary(null, t, true)), SummaryPrint(svc.GetSummary(null, t, true)), "summary cache, all time categories: " + what);
            Eq(SummaryPrint(fresh.GetSummary(null, t, false, "cat:Work")), SummaryPrint(svc.GetSummary(null, t, false, "cat:Work")), "summary cache, one category: " + what);
            Eq(SummaryPrint(fresh.GetSummary(m, t, false)), SummaryPrint(svc.GetSummary(m, t, false)), "summary cache, 30 days: " + what);
            Eq(SummaryPrint(fresh.GetSummary(y, m, true)), SummaryPrint(svc.GetSummary(y, m, true)), "summary cache, a past range: " + what);
        };
        same("first look");
        int hits = svc.SummaryCacheHits;
        same("second look");
        Check(svc.SummaryCacheHits >= hits + 5, "summary cache: the second look reuses the past part (" + (svc.SummaryCacheHits - hits) + " hits)");

        st.AddUsage(Fmt.Iso(today), 11, "chrome.exe", "", 900);
        hits = svc.SummaryCacheHits;
        same("more time today");
        Check(svc.SummaryCacheHits >= hits + 5, "summary cache: time added today doesn't rebuild the past");

        st.SetDayTotal("code.exe", Fmt.Iso(today.AddDays(-100)), 7200);
        same("a past day edited");
        st.SetCategory("discord.exe", "Work");
        same("an app's category changed");
        st.SetRules(new List<TitleRule> { new TitleRule { Contains = "t1", Exe = "chrome.exe", Category = "Games" } });
        same("title rules changed");
        st.DeleteUsage("game.exe", Fmt.Iso(today.AddDays(-50)));
        same("a day of an app deleted");
        st.SetIgnored("discord.exe", true);
        same("an app ignored");

        today = today.AddDays(1);
        same("the day rolled over");
        st.AddUsage(Fmt.Iso(today.AddDays(-1)), 23, "code.exe", "", 300);   // still writing yesterday, just after the rollover
        same("writing yesterday after the rollover");
        st.AddUsage(Fmt.Iso(today.AddDays(-1)), 23, "code.exe", "", 300);   // again: no Epoch bump this time
        same("writing yesterday again");
    }
}
