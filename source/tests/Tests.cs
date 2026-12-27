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

    /// <summary>This run's temp folders, all in here: Main deletes it at the end.</summary>
    static readonly string TempRoot = Path.Combine(Path.GetTempPath(), "tt-test-" + Guid.NewGuid().ToString("N"));
    static int dirs;

    static string NewDir()
    {
        string d = Path.Combine(TempRoot, (++dirs).ToString());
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
        UsageStore.FlushToDisk = false;   // throwaway files: TestBackups saves once with it on
        Run(TestParseDuration);
        Run(TestFmt);
        Run(TestAppNames);
        Run(TestTracker);
        Run(TestTitles);
        Run(TestPad);
        Run(TestStore);
        Run(TestRekeyGenericApps);
        Run(TestRpgMakerGames);
        Run(TestVersionedFolders);
        Run(TestService);
        Run(TestCategories);
        Run(TestSegments);
        Run(TestComparison);
        Run(TestLimits);
        Run(TestNothingToCompare);
        Run(TestGamesByRule);
        Run(TestTidyHistory);
        Run(TestQuarterBars);
        Run(TestRecap);
        Run(TestRecords);
        Run(TestBackups);
        Run(TestBackupsKept);
        Run(TestDataFolder);
        Run(TestExtract);
        Run(TestSites);
        Run(TestCalendar);
        Run(TestRulesShift);
        Run(TestFocusInput);
        Run(TestSearchGamesDay);
        Run(TestShareFile);
        Run(TestMilestonesSummaryReport);
        Run(TestUiScale);
        Run(TestOnlyCategoryAndView);
        Run(TestHourAxis);
        Run(TestFittedAxis);
        Run(TestCategoryApps);
        Run(TestDetailsByApp);
        Run(TestChangeAndTone);
        Run(TestStressFixes);
        Run(TestOtherVersions);
        Run(TestSampleFiles);
        Run(TestLoader);
        Run(TestTitlesOnDisk);
        Run(TestSummaryCache);
        Run(TestTrends);
        Run(TestBreaks);
        Run(TestPeriods);
        Run(TestYearReviewTiming);
        Run(TestNotices);
        Run(TestUpdates);
        Run(TestGlanceHotkey);
        Run(TestWhatsNew);
        Run(TestReleaseFiles);
        Run(TestWelcome);
        Run(TestBreakReminder);
        Run(TestRhythm);
        Run(TestOtherScreens);
        Run(TestCollectors);
        Run(TestProjects);
        Run(TestCallsAndSound);
        Run(TestRemoveTime);
        Run(TestRestoreIsWhole);
        Run(TestRemoveTimeStats);
        Run(TestWeekendLimits);
        Run(TestActiveStreak);
        Run(TestAfterMidnight);
        Run(TestRecapAcrossYears);
        Run(TestAllTimeFirstDay);
        Run(TestSummaryBuckets);
        Run(TestTrendNotes);
        Run(TestFocusStops);
        Run(TestPlaySessionEdges);
        Run(TestRhythmEdges);
        Run(TestYearReview);
        Run(TestDayRollover);
        Run(TestFailedSaves);
        Run(TestFailedBackups);
        Run(TestRestoreStuck);
        Run(TestRestoreNamedLater);
        Run(TestFullDiskBackup);
        Run(TestRestoreCutOff);
        Run(TestClockEdges);
        Run(TestSettingsOutOfRange);
        Run(TestStreakMinute);
        Run(TestTodaysReport);
        Run(TestEdgePages);
        Run(TestLateSwap);
        Run(TestUndoAppChanges);
        Run(TestRecapPeriods);
        Run(TestAppOverview);
        Run(TestTimelineGaps);
        Run(TestFlushPacing);
        Run(TestPauseForAWhile);
        Run(TestPrivateRules);
        Run(TestGame);
        Run(TestQuests);
        Run(TestBadges);
        Run(TestBadges2);
        Run(TestTopTiers);
        Run(TestGameResume);
        Run(TestSpicy);
        Run(TestDocs);
        Run(TestRewards);
        Run(TestBadgeNews);
        Run(TestGlanceRules);
        Run(TestPhoneCrypto);
        Run(TestQr);
        Run(TestPhoneFixtures);
        Run(TestPhoneNames);
        Run(TestPhoneNothingPrivate);
        Run(TestPhoneSpicy);
        Run(TestPhoneBounds);
        Run(TestPhoneOddStores);
        Run(TestPhoneIdsAndTitle);
        Run(TestPhoneRuns);
        CheckAllRan(typeof(T));
        Console.WriteLine(failed == 0 ? "ALL " + passed + " CHECKS PASSED" : failed + " FAILED, " + passed + " passed");
        try { Directory.Delete(TempRoot, true); } catch { }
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
        Eq("1h 00m", Fmt.Dur(3599.6), "Dur rounds before it splits"); Eq("2,031h 05m", Fmt.Dur(2031 * 3600 + 300), "Dur thousands");
        Eq("+1h 00m x", Fmt.Delta(7200, 3600, "x"), "Delta: more"); Eq("\u221230m x", Fmt.Delta(0, 1800, "x"), "Delta: less");
        Eq("About the same x", Fmt.Delta(3659, 3600, "x"), "Delta: under a minute"); Eq("", Fmt.Delta(0, 0, "x"), "Delta: nothing at all");
        Eq("abc\u2026", Fmt.Clip("abcdef", 4), "Clip");
        Eq("20m", Fmt.DurShort(1200), "DurShort minutes");
        Eq("1h", Fmt.DurShort(3600), "DurShort a whole hour");
        Eq("1h 30m", Fmt.DurShort(5400), "DurShort hours and minutes");
        Eq("45s", Fmt.DurShort(45), "DurShort seconds");
        Eq("'=cmd", Fmt.CsvSafe("=cmd"), "csv formula guard");
        Eq("\"a,b\"", Fmt.CsvCell("a,b"), "csv quote");
        Eq("\"say \"\"hi\"\"\"", Fmt.CsvCell("say \"hi\""), "csv quote escape");
        Eq("Chrome", Fmt.TitleCase(Fmt.Stem("chrome.exe")), "title case");
        Eq("12a", Fmt.HourLabel(0, true), "hour 0");
        Eq("12p", Fmt.HourLabel(12, true), "hour 12");
        Eq("11p", Fmt.HourLabel(23, true), "hour 23");

        double unit; List<double> ticks; double top; bool hours;
        Fmt.NiceTicks(0, out unit, out ticks, out top, out hours);
        Check(!hours && top == 1 && ticks.Count == 2, "NiceTicks: zero still has an axis, 0 and 1 minute");
        Fmt.NiceTicks(10 * 3600, out unit, out ticks, out top, out hours);
        Check(hours && top == 12 && ticks.Count == 5, "NiceTicks: 10 h = every 3 hours to 12");
        Fmt.NiceTicks(348 * 3600, out unit, out ticks, out top, out hours);
        Check(hours && top == 400 && ticks.Count == 5, "NiceTicks: 348 h = every 100 to 400");
    }
}
