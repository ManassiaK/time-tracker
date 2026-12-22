using System;
using System.Collections.Generic;
using System.IO;
using TimeTracker;

static partial class T
{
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
        Eq("2026-12-02,2026-12-01,2026-03-04", string.Join(",", detail.Days.ConvertAll(d => d.Day).ToArray()), "its days, newest first");

        svc.SetIgnored("b.exe", true);
        Check(st.IgnoredSet().Contains("b.exe"), "ignored set");
        svc.DeleteUsage("a.exe", "2026-12-01");
        Near(0, Secs(st, "2026-12-01", "2026-12-01"), "delete one day");

        // CSV.
        st.SetCustomName("a.exe", "=evil");
        string csv = svc.ExportCsv();
        string[] lines = csv.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
        Eq("date,app,exe,seconds,hh:mm:ss", lines[0], "csv header");
        Check(Array.IndexOf(lines, "2026-12-02,'=evil,a.exe,3600,1:00:00") > 0, "csv: a row, its name guarded: " + csv);

        // Live data shows up in status without waiting for a flush.
        DateTime t0 = new DateTime(2026, 12, 2, 12, 0, 0);
        tr.Tick(0, t0, S("live.exe", "Window"));
        tr.Tick(1, t0.AddSeconds(1), S("live.exe", "Window"));
        var status = svc.GetStatus();
        Eq("active", status.State, "status active");
        Eq("live.exe", status.Exe, "status exe");
        Near(5401, status.TodaySeconds, "status includes unflushed time, once");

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
    // the quests' clock (deadlines, "new quests in") is set off today: the real one would make a test depend on the date it runs
    static Service Svc(UsageStore st, DateTime today) { return new Service(st, MakeTracker(st), () => today) { Clock = () => today.AddYears(-1) }; }

    static void TestCategories()
    {
        Eq("Browsing", Categories.Guess("chrome.exe", null), "guess browser");
        Eq("Games", Categories.Guess("eldenring.exe", @"D:\SteamLibrary\steamapps\common\ELDEN RING\Game\eldenring.exe"), "guess game by folder");
        Eq("Other", Categories.Guess("mystery.exe", @"C:\Tools\mystery.exe"), "nothing known at all = Other, the last resort");
        Eq("Other", Categories.Guess("mystery.exe", null), "no path, no name = Other");
        // known program files, also with a 64 / 32 ending and in any case
        Eq("Work", Categories.Guess("PyCharm64.exe", null), "guess: a 64 ending is dropped");
        Eq("Work", Categories.Guess("obs64.exe", null), "guess: obs64");
        Eq("Work", Categories.Guess("Code - Insiders.exe", null), "guess: a name with spaces");
        Eq("Social", Categories.Guess("DiscordPTB.exe", null), "guess: Discord's test build");
        Eq("Entertainment", Categories.Guess("foobar2000.exe", null), "guess: a music player");
        Eq("Games", Categories.Guess("cs2.exe", null), "guess: a game by its file");
        Eq("System", Categories.Guess("7zFM.exe", null), "guess: a tool");
        // the folder: game libraries, then Windows itself
        Eq("Games", Categories.Guess("hades.exe", @"E:\Epic Games\Hades\x64\Hades.exe"), "guess: Epic library");
        Eq("System", Categories.Guess("mspmsnsv.exe", @"C:\Windows\System32\mspmsnsv.exe"), "guess: in the Windows folder");
        Eq("Work", Categories.Guess("notepad.exe", @"C:\Windows\System32\notepad.exe"), "guess: a known app wins over the Windows folder");
        Eq("Games", Categories.Guess("x.exe", @"D:\Games\Windows\x.exe"), "guess: a game folder wins over a folder called Windows");
        // words in the publisher's name, the file and the folders
        Eq("Entertainment", Categories.Guess("zplayer.exe", @"C:\Program Files\ZPlayer\zplayer.exe", "Z Media Player"), "guess: a player by its name");
        Eq("Entertainment", Categories.Guess("mediaplayer.exe", null), "guess: a word ending in the file name");
        Eq("System", Categories.Guess("vs_installer.exe", @"C:\Program Files (x86)\Microsoft Visual Studio\Installer\vs_installer.exe", "Visual Studio Installer"),
           "guess: an installer is System whatever it installs");
        Eq("System", Categories.Guess("whatever.exe", @"C:\Program Files\NVIDIA Corporation\Thing\whatever.exe"), "guess: a hardware maker's folder");
        Eq("Work", Categories.Guess("vidcut.exe", null, "Simple Video Editor"), "guess: an editor of videos is Work");
        Eq("Work", Categories.Guess("thing64.exe", @"C:\Users\me\AppData\Local\JetBrains\Toolbox\thing64.exe"), "guess: a publisher's folder");
        Eq("Games", Categories.Guess("launcher.exe", @"C:\Program Files\Some Studio\launcher.exe"), "guess: a launcher is a game's");
        Eq("Games", Categories.Guess("Abc-Win64-Shipping.exe", @"D:\Stuff\Abc\Binaries\Win64\Abc-Win64-Shipping.exe"), "guess: an Unreal game outside a library");
        Eq("Social", Categories.Guess("app.exe", @"C:\Users\me\AppData\Local\Programs\superchat\app.exe", "Super Chat"), "guess: chat");
        Eq("Browsing", Categories.Guess("thing.exe", null, "Thing Browser"), "guess: a browser by its name");
        Eq("Other", Categories.Guess("abc.exe", @"C:\Users\me\Documents\Downloads\abc.exe", "Abc"), "guess: ordinary folders say nothing");
        var named = new AppInfo { Exe = "zz.exe", Path = @"C:\Apps\zz.exe", Name = "ZZ Music" };
        Eq("Entertainment", named.CategoryName, "guess: an app's stored name is used");
        named.Category = "Work";
        Eq("Work", named.CategoryName, "guess: the user's own choice wins");
        // the built-in list of programs (CategoryGuess.Known): long, and each file in one place only (Put throws otherwise)
        Check(CategoryGuess.KnownCount >= 1200, "guess: the programs list knows many: " + CategoryGuess.KnownCount);
        Eq("Games", Categories.Guess("TslGame.exe", @"C:\Program Files\PUBG\TslGame.exe"), "guess: a game outside a library, by its file");
        Eq("Work", Categories.Guess("Cubase14.exe", null), "guess: a version in the file name");
        Eq("System", Categories.Guess("aida64.exe", null), "guess: a tool whose name ends in 64");
        // names for program files that go by a code name
        Eq("PUBG: Battlegrounds", AppNames.KnownName(@"C:\Program Files\PUBG\TslGame\Binaries\Win64\TslGame.exe"), "named: from a path");
        Eq("Steam", AppNames.KnownName("steamwebhelper.exe"), "named: a part of a program is the program");
        Eq("Fortnite", AppNames.KnownName("FortniteClient-Win64-Shipping.exe"), "named: in any case");
        Eq(null, AppNames.KnownName("hl2.exe"), "named: a file many games share is not");
        Eq(null, AppNames.KnownName("chrome.exe"), "named: one whose own name is good is not");
        Eq(null, AppNames.KnownName(null), "named: nothing");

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

    /// <summary>A period from before the app was there isn't compared with, nor one it only saw the end of.</summary>
    static void TestNothingToCompare()
    {
        var st = new UsageStore(NewDir());
        DateTime now = new DateTime(2026, 12, 23, 12, 0, 0);   // a Wednesday
        var svc = Svc(st, now.Date);
        st.AddUsage("2026-12-16", 9, "a.exe", "", 7200);
        st.AddUsage("2026-12-20", 9, "a.exe", "", 7200);
        st.AddUsage("2026-12-22", 9, "a.exe", "", 7200);
        Recap last = svc.GetRecap(new DateTime(2026, 12, 14));
        Eq("", last.PrevLabel, "the first week has no week before");
        Near(14400.0 / 5, last.DailyAvg, "a day on average: from the first day recorded, not the Monday before it");
        Check(!svc.GetRecap("week", now.Date).PrevLabel.Contains("last week"), "two days missing of three: too little to compare with");
        Check(svc.GetComparison("2026-12-17", "2026-12-23", now) == null, "one recorded day of the seven before is too little");
        Eq("", svc.GetRecap("day", new DateTime(2026, 12, 16)).PrevLabel, "nor the day before the first");
        st.AddUsage("2026-12-11", 9, "a.exe", "", 60);
        Check(svc.GetComparison("2026-12-17", "2026-12-23", now) != null, "all but one of the seven days: compared");
    }

    /// <summary>A title rule that makes part of the browser a game: only that part is play, and its category is offered.</summary>
    static void TestGamesByRule()
    {
        var st = new UsageStore(NewDir());
        var svc = Svc(st, new DateTime(2026, 12, 3));
        st.SetCategory("game.exe", "Games");
        svc.AddRule("Cloud Gaming", "chrome.exe", "Games");
        svc.AddRule("Lecture", "", "Study");
        Check(svc.AllCategories().Contains("Study"), "a category only a rule gives is in the lists");
        svc.AddRule("Notes", "", "study");
        Eq("Study", svc.GetRules().Find(r => r.Contains == "Notes").Category, "typed another way it is the same one");
        st.AddUsage("2026-12-02", 9, "chrome.exe", "News", 3600);
        st.AddUsage("2026-12-02", 10, "chrome.exe", "Cloud Gaming", "Games", 1800);
        st.AddUsage("2026-12-02", 11, "game.exe", "", 600);
        st.AddSegment("2026-12-02", "chrome.exe", 9 * 3600, 10 * 3600);
        st.AddSegment("2026-12-02", "chrome.exe", "Games", 10 * 3600, 10.5 * 3600);
        List<PlaySession> play = svc.GetPlaySessions("chrome.exe");
        Check(play.Count == 1 && Math.Abs(play[0].Length - 1800) < 1, "the hour of news before it is no play session");
        List<NameTime> times = svc.GetGameTimes("2026-01-01", "2026-12-31");
        Eq(2, times.Count, "the year's games: the browser's too");
        Near(1800, times[0].Seconds, "with its play time only");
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
        Eq(0, Svc(new UsageStore(dir), now.Date).NewlyReachedLimits(now).Count, "nor again after a restart the same day");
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
        Eq("", svc.DayLimitsText("chrome.exe"), "no limit for some days only");
        svc.SetLimit("chrome.exe", "3h", LimitScope.Weekends);
        Eq(Fmt.Dur(3 * 3600) + " on weekends", svc.GetAppDetail("chrome.exe", null, null).DayLimits, "the details say which limit replaces the every-day one");
        svc.SetLimit("chrome.exe", "", LimitScope.Weekends);

        // a website: its time is the site stats of every browser, however the name is spelt
        svc.SetLimit("site:YouTube", "1h");
        Throws(() => svc.SetLimit("site:  ", "1h"), "no site name");
        st.AddStat("2026-12-02", StatKeys.Of(StatKeys.Site, "chrome.exe", "YouTube"), 2000);
        st.AddStat("2026-12-02", StatKeys.Of(StatKeys.Site, "firefox.exe", "youtube"), 1500);
        LimitStatus yt = svc.GetLimitStatuses(now.Date).Find(x => x.Key == "site:YouTube");
        Check(yt != null && !yt.Over && Math.Abs(yt.UsedSeconds - 3500) < 1e-6, "a website limit adds up its browsers");
        Eq("YouTube (website)", yt.Name, "website limit name");
        st.AddStat("2026-12-02", StatKeys.Of(StatKeys.Site, "chrome.exe", "YouTube"), 200);
        hit = svc.NewlyReachedLimits(now);   // (chrome's limit is reported again too: the day moved back)
        Check(hit.Exists(x => x.Key == "site:YouTube"), "website limit reached");
        Check(!svc.NewlyReachedLimits(now).Exists(x => x.Key == "site:YouTube"), "reported once");
        Check(new UsageStore(dir).GetLimits().ContainsKey("site:YouTube"), "website limit persisted");

        // weekdays and weekends: Dec 2, 2026 is a Wednesday, Dec 5 a Saturday
        svc.SetLimit("chrome.exe", "30m", LimitScope.Weekdays);
        Near(1800, svc.Store.GetLimits(now.Date)["chrome.exe"], "the weekday limit holds on a Wednesday");
        Near(7200, svc.Store.GetLimits(new DateTime(2026, 12, 5))["chrome.exe"], "the every-day one on a Saturday");
        var sts = svc.GetLimitStatuses(now.Date);
        LimitStatus wd = sts.Find(x => x.Key == "chrome.exe" && x.Scope == LimitScope.Weekdays);
        LimitStatus every = sts.Find(x => x.Key == "chrome.exe" && x.Scope == LimitScope.All);
        Check(wd != null && wd.Today && wd.Over, "the weekday limit is today's, and reached");
        Check(every != null && !every.Today && !every.Over, "the every-day one is not today's");
        Check(svc.NewlyReachedLimits(now).Exists(x => x.Key == "chrome.exe" && x.Scope == LimitScope.Weekdays), "a weekday limit is notified");
        Check(File.ReadAllText(Path.Combine(dir, "limits.tsv")).Contains("chrome.exe\t1800\tweekdays"), "written as a third column");
        Eq(2, new UsageStore(dir).GetLimits().Count, "GetLimits() stays the every-day ones: what an older build reads");
        Eq(3, new UsageStore(dir).GetLimitRules().Count, "every rule reloads");
        svc.SetLimit("chrome.exe", "", LimitScope.Weekdays);
        Near(7200, svc.Store.GetLimits(now.Date)["chrome.exe"], "weekday limit removed");

        // what an older build does with a key it doesn't know: keeps it and never reaches it
        File.WriteAllText(Path.Combine(dir, "limits.tsv"), "chrome.exe\t7200\nodd:Thing\t600\n");
        var old = new UsageStore(dir);
        Check(old.GetLimits().ContainsKey("odd:Thing"), "an unknown limit key is kept");
        old.SetLimit("chrome.exe", 3600); old.Save();
        Check(File.ReadAllText(Path.Combine(dir, "limits.tsv")).Contains("odd:Thing\t600"), "and written back as it was");
        Check(!Svc(old, now.Date).GetLimitStatuses(now.Date).Find(x => x.Key == "odd:Thing").Over, "never reached");
    }

    // a single day's chart: each hour spread over its quarters by the timeline's segments, adding up to the hour
    static void TestQuarterBars()
    {
        var st = new UsageStore(NewDir());
        DateTime today = new DateTime(2026, 12, 2);
        var svc = new Service(st, MakeTracker(st), () => today);
        st.AddUsage("2026-12-02", 9, "code.exe", "", 1800);
        st.AddUsage("2026-12-02", 9, "chrome.exe", "", 600);
        st.AddUsage("2026-12-02", 14, "code.exe", "", 1200);
        Check(svc.GetSummary("2026-12-02", "2026-12-02").Quarters == null, "no timeline: the hours stay");
        Check(svc.GetSummary("2026-12-01", "2026-12-02").Quarters == null, "a range has no quarters");

        st.AddSegment("2026-12-02", "code.exe", 9 * 3600, 9 * 3600 + 900);            // 9:00-9:15
        st.AddSegment("2026-12-02", "code.exe", 9 * 3600 + 2700, 9 * 3600 + 3600);     // 9:45-10:00
        st.AddSegment("2026-12-02", "chrome.exe", 9 * 3600 + 900, 9 * 3600 + 1200);    // 9:15-9:20
        Summary s = svc.GetSummary("2026-12-02", "2026-12-02");
        Check(s.Quarters != null && s.Quarters.Count == 96, "a day with a timeline has 96 quarters");
        Eq("4:00", s.Quarters[0].Key, "quarters start at the day-start hour");
        Eq("9:15", s.Quarters[(9 - 4) * 4 + 1].Key, "a quarter's key is its clock time");
        Func<string, Bucket> q = key => s.Quarters.Find(b => b.Key == key);
        Near(900, q("9:00").Apps["code.exe"], "code's half hour goes where its segments were: the first quarter");
        Near(900, q("9:45").Apps["code.exe"], "and the last");
        Check(!q("9:15").Apps.ContainsKey("code.exe") && !q("9:30").Apps.ContainsKey("code.exe"), "nothing in between");
        Near(600, q("9:15").Apps["chrome.exe"], "chrome's 10 minutes sit in the quarter it was in front");
        Near(600, q("9:15").Total, "a quarter's total");
        foreach (string k in new[] { "14:00", "14:15", "14:30", "14:45" }) Near(300, q(k).Apps["code.exe"], "an hour without segments spreads evenly: " + k);
        double sum = 0;
        foreach (Bucket b in s.Quarters) sum += b.Total;
        Near(s.Total, sum, "the quarters add up to the day");
        Near(0, q("4:00").Total + q("3:45").Total, "empty quarters at both ends");

        // by category and one category: the ids and the filter as the hours have them
        Summary c = svc.GetSummary("2026-12-02", "2026-12-02", true);
        Near(900, c.Quarters.Find(b => b.Key == "9:00").Apps["cat:Work"], "by category: code's quarter is Work's");
        Summary only = svc.GetSummary("2026-12-02", "2026-12-02", false, "cat:Browsing");
        Near(600, only.Quarters.Find(b => b.Key == "9:15").Apps["chrome.exe"], "one category: only its app");
        Check(!only.Quarters.Find(b => b.Key == "9:00").Apps.ContainsKey("code.exe"), "the other app is filtered out");

        // the late night: a segment past midnight (25h) lands on the 1 AM quarters
        st.AddUsage("2026-12-02", 1, "game.exe", "", 600);
        st.AddSegment("2026-12-02", "game.exe", 25 * 3600 + 1800, 25 * 3600 + 2400);
        Near(600, svc.GetSummary("2026-12-02", "2026-12-02").Quarters.Find(b => b.Key == "1:30").Apps["game.exe"], "1:30 AM, the next calendar day, is this day's quarter");

        // one stretch over several quarters, and over the hour
        st.AddUsage("2026-12-02", 16, "code.exe", "", 300);
        st.AddUsage("2026-12-02", 17, "code.exe", "", 1200);
        st.AddSegment("2026-12-02", "code.exe", 16 * 3600 + 3300, 17 * 3600 + 1200);   // 16:55-17:20
        List<Bucket> qs = svc.GetSummary("2026-12-02", "2026-12-02").Quarters;
        Near(300, qs.Find(b => b.Key == "16:45").Apps["code.exe"], "a stretch over the hour: 5 minutes before it");
        Near(900, qs.Find(b => b.Key == "17:00").Apps["code.exe"], "a whole quarter after it");
        Near(300, qs.Find(b => b.Key == "17:15").Apps["code.exe"], "and 5 minutes of the next");
        Check(!qs.Find(b => b.Key == "17:30").Apps.ContainsKey("code.exe"), "nothing after its end");
    }

    static void TestTidyHistory()
    {
        string dir = NewDir();
        var st = new UsageStore(dir);
        DateTime now = new DateTime(2026, 12, 12, 15, 0, 0);
        Service svc = Svc(st, now.Date);
        Eq(0, svc.TitleMonths, "titles are kept for ever by default");
        st.AddUsage("2026-08-03", 9, "code.exe", "old.cs - Code", 600);
        st.AddUsage("2026-08-03", 9, "code.exe", "other.cs - Code", 300);
        st.AddUsage("2026-08-03", 9, "code.exe", "", 100);
        st.AddUsage("2026-08-03", 10, "chrome.exe", "Reddit", 50);
        st.AddStat("2026-08-03", StatKeys.Of(StatKeys.Site, "chrome.exe", "Reddit"), 50);
        st.AddUsage("2026-11-20", 9, "code.exe", "fresh.cs - Code", 500);
        st.AddUsage("2026-08-31", 9, "code.exe", "aug.cs - Code", 60);
        st.AddUsage("2026-09-01", 9, "code.exe", "sep.cs - Code", 60);
        st.Save();
        Eq(0, svc.TidyHistory(now), "nothing to do while titles are kept");
        Check(svc.ForgetsTitles(3) && !svc.ForgetsTitles(0), "keeping them for a while forgets some, keeping them all none");
        svc.SetTitleMonths(3);
        Check(!svc.ForgetsTitles(12) && File.ReadAllText(Path.Combine(dir, "backups", UsageStore.BeforeDelete, "usage-2026-08.tsv")).Contains("old.cs"), "a safety copy from before still has them");
        Eq(3, new UsageStore(dir).GetSettings().TitleMonths, "the months survive a restart");
        Throws(() => svc.SetTitleMonths(5), "only the offered choices");
        Eq(2, svc.TidyHistory(now), "two old days tidied: with 3 months on Dec 12, September on is kept");
        Eq(1, st.Titles("code.exe", "2026-09-01", "2026-09-01", 10).Count, "September 1 keeps its titles, August 31 doesn't");
        Eq(0, st.Titles("code.exe", "2026-08-01", "2026-08-31", 10).Count, "its titles are gone");
        Near(1050, Secs(st, "2026-08-03", "2026-08-03"), "its time stays");
        Eq(1, st.Titles("code.exe", "2026-11-01", "2026-11-30", 10).Count, "a recent day keeps its titles");
        string file = File.ReadAllText(Path.Combine(dir, "usage-2026-08.tsv"));
        Check(!file.Contains("old.cs") && file.Contains("2026-08-03\t9\tcode.exe\t\t1000\n"), "the month's file is rewritten with the rows folded: " + file);
        // the user asked: websites are never forgotten, only the window titles are
        var sites = svc.GetSites("2026-08-01", "2026-08-31");
        Check(sites.Count == 1 && sites[0].Name == "Reddit" && Math.Abs(sites[0].Seconds - 50) < 0.01, "an old day keeps its websites");
        sites = Svc(new UsageStore(dir), now.Date).GetSites("2026-08-01", "2026-08-31");
        Check(sites.Count == 1 && sites[0].Name == "Reddit", "and still has them after a restart");
        st.AddUsage("2026-07-01", 10, "chrome.exe", "Reddit", 60);
        Eq(0, svc.TidyHistory(now), "once a day");
        Eq(1, svc.TidyHistory(now.AddDays(1)), "the next day tidies again");
        svc.SetTitleMonths(0);
        st.AddUsage("2026-06-01", 10, "chrome.exe", "Reddit", 60);
        Eq(0, svc.TidyHistory(now.AddDays(2)), "off again: titles stay");
        long backups, data = svc.DataBytes(out backups);
        Check(data > 0 && backups > 0, "the data size counts the files, the backups apart (the copy from before titles were forgotten)");
        Eq("12 B", Fmt.Bytes(12), "bytes"); Eq("840 KB", Fmt.Bytes(840 * 1024), "KB"); Eq("12.3 MB", Fmt.Bytes(12900000), "MB"); Eq("1.2 GB", Fmt.Bytes(1288490189), "GB");
    }

    static void TestRecap()
    {
        var st = new UsageStore(NewDir());
        DateTime now = new DateTime(2026, 12, 2, 12, 0, 0);    // a Wednesday
        var svc = Svc(st, now.Date);
        Check(svc.DueRecap(now) == null, "no recap without data");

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
        var stSun = new UsageStore(NewDir());
        stSun.AddUsage("2026-11-17", 9, "chrome.exe", "", 1800);
        stSun.AddUsage("2026-11-24", 9, "chrome.exe", "", 3600);
        Recap su = Svc(stSun, new DateTime(2026, 11, 29)).DueRecap(new DateTime(2026, 11, 29, 20, 0, 0));
        Check(su != null && su.Start == "2026-11-16" && su.Total == 1800, "a Sunday belongs to the week that is ending: the recap is the one before");
        Check(svc3.DueRecap(monMorning) != null, "due Monday 8 AM");
        Eq("2026-11-23", r.Start, "recap week starts Monday");
        Near(10800, r.Total, "recap total");
        Near(1800, r.PrevTotal, "previous week");
        Eq("code.exe", r.TopApps[0].Exe, "top app");
        Eq("2026-11-25", r.BusiestDay.Day, "busiest day");
        Near(5000, r.LongestSession.Length, "longest session in recap");
        svc2.MarkRecapShown(now);
        Check(svc2.DueRecap(now) == null, "shown once per week");
    }

    static void TestRecords()
    {
        DateTime now = new DateTime(2026, 12, 2, 12, 0, 0);
        var st2 = new UsageStore(NewDir());
        var svc2 = Svc(st2, now.Date);
        st2.AddUsage("2026-11-24", 9, "chrome.exe", "", 3600);
        st2.AddUsage("2026-11-25", 9, "code.exe", "", 7200);
        st2.AddUsage("2026-11-18", 9, "code.exe", "", 1800);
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
        Eq("2026-12-02", st2.GetSettings().LimitsFrom, "the first limit notes its day");
        Check(rec.CurrentStreak == 1 && rec.BestStreak == 1, "the streak starts with the first limit, not in the years before it");
        svc2.SetLimit("code.exe", "9h");
        st2.EditSettings(x => x.LimitsFrom = "2026-11-01");
        svc2.SetLimit("code.exe", "");
        Eq("2026-11-01", st2.GetSettings().LimitsFrom, "later limits don't move it");
        st2.EditSettings(x => x.LimitsFrom = null);   // limits from before this was noted: every day counts, as it did
        rec = svc2.GetRecords(now.Date);
        Eq(2, rec.CurrentStreak, "under limits Dec 1 and Dec 2");
        Eq(6, rec.BestStreak, "best: Nov 18-23 (Nov 24 was over too)");
        svc2.SetLimit("site:Reddit", "10m");
        st2.AddStat("2026-12-01", StatKeys.Of(StatKeys.Site, "chrome.exe", "Reddit"), 400);
        st2.AddStat("2026-12-01", StatKeys.Of(StatKeys.Site, "edge.exe", "reddit"), 300);   // 700 s over two browsers: over
        rec = svc2.GetRecords(now.Date);
        Eq(1, rec.CurrentStreak, "a website limit breaks the streak (Dec 1 over, Dec 2 fine)");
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
        // metrics: 0 = all time, then every real category in Service.AllCategories order
        Eq(string.Join(",", Categories.Defaults), string.Join(",", cy.Categories.ToArray()), "calendar: the metrics are the real categories");
        Check(cy.MetricOf("Work") > 0 && cy.CategoryOf(cy.MetricOf("Work")) == "Work" && cy.MetricOf("Nope") == 0 && cy.CategoryOf(0) == null, "calendar: metric <-> category");
        Near(9000, cy.At(new DateTime(2026, 1, 5), cy.MetricOf("Work")), "calendar: a day's Work");
        Near(7200, cy.At(new DateTime(2026, 1, 6), cy.MetricOf("Games")), "calendar: a day's games");
        Near(3600, cy.At(new DateTime(2026, 1, 7), cy.MetricOf("Browsing")), "calendar: any category, not only Work and games");
        Near(0, cy.At(new DateTime(2026, 1, 7), cy.MetricOf("Social")), "calendar: a category with nothing that day");
        Near(12600, cy.At(new DateTime(2026, 1, 7), 0), "calendar: an app no longer tracked still counts, as on every page");
        Eq(0, CalendarYear.Level(30, 0), "level 0 under a minute");
        Eq(1, CalendarYear.Level(3600, 0), "level 1: under 2 h");
        Eq(3, CalendarYear.Level(6 * 3600, 0), "level 3: 5-8 h");
        Eq(4, CalendarYear.Level(9 * 3600, 0), "level 4: 8 h+");
        Eq(4, CalendarYear.Level(5 * 3600, 1), "Work steps are smaller: 5 h is the top");
        int used, run; double total, best; string bestDay;
        cy.Facts(0, out used, out total, out bestDay, out best, out run);
        Eq(3, used, "calendar: days used");
        Eq(3, run, "calendar: longest run");
        Eq("2026-01-07", bestDay, "calendar: best day");
        Near(9000 + 7200 + 12600 + 30, total, "calendar: total");
        cy.Facts(cy.MetricOf("Games"), out used, out total, out bestDay, out best, out run);
        Check(used == 1 && bestDay == "2026-01-06", "calendar: games only");
        Eq(0, svc.GetCalendar(2025).Days.ContainsKey("2026-01-05") ? 1 : 0, "calendar: another year is separate");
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
        Eq("Focus · 24:30 left", f.LeftText(t0.AddSeconds(30)), "the state line counts down");
        Eq("Focus · 0:00 left", f.LeftText(t0.AddMinutes(30)), "and stops at zero");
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

        var off = new InputAggregator { Off = () => true };
        off.KeyDown(65); off.Click(0, 0.5, 0.5); off.Scroll(3); off.Move(10, 10); off.Move(500, 500);
        Eq(0, off.Drain(1).Count, "nothing is counted while tracking is paused");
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

    static void TestShareFile()
    {
        // the summary for other apps: off by default; per day and thing, games apart from launchers, under a minute left out
        string dir = NewDir();
        var st = new UsageStore(dir);
        Service svc = Svc(st, new DateTime(2026, 12, 2));
        Check(!svc.ShareSummary, "off by default");
        Check(!svc.ShareDue(DateTime.Now), "not due while off");
        st.SetCategory("eldenring.exe", "Games");
        st.AddUsage("2026-12-01", 20, "eldenring.exe", "", 3000);
        st.AddUsage("2026-12-01", 21, "eldenring.exe", "", 600);
        st.AddUsage("2026-12-01", 20, "steam.exe", "", 600);
        st.AddUsage("2026-12-02", 9, "code.exe", "", 7200);
        st.AddUsage("2026-12-02", 10, "notepad.exe", "", 30);
        st.AddUsage("2026-12-02", 10, "hidden.exe", "", 900);
        st.SetIgnored("hidden.exe", true);
        st.AddStat("2026-12-02", StatKeys.Of(StatKeys.Project, "code.exe", "TimeTracker"), 3600);
        st.AddStat("2026-12-02", StatKeys.Of(StatKeys.Site, "chrome.exe", "YouTube"), 1200.4);
        st.AddStat("2026-12-02", StatKeys.Of(StatKeys.Site, "chrome.exe", "GitHub"), 20);
        string[] lines = svc.ShareText(new DateTime(2026, 12, 2, 10, 0, 0)).TrimEnd('\n').Split('\n');
        Eq("# TimeTracker summary\tv1\twritten=2026-12-02T10:00:00\ttoday=2026-12-02\tday_start=4", lines[0], "first line");
        Eq("day\tkind\tkey\tname\tcategory\tseconds", lines[1], "columns");
        var meta = st.GetApps();
        Func<string, string> name = exe => new AppInfo { Exe = exe }.DisplayName;
        string code = Service.CategoryOf(meta, "code.exe"), chrome = Service.CategoryOf(meta, "chrome.exe");
        Eq(7, lines.Length, "five rows: no notepad (under a minute), no ignored app, no GitHub");
        Eq("2026-12-01\tgame\teldenring.exe\t" + name("eldenring.exe") + "\tGames\t3600", lines[2], "a game's hours added up");
        Check(lines[3].StartsWith("2026-12-01\tapp\tsteam.exe\t"), "a launcher is an app, not a game: " + lines[3]);
        Eq("2026-12-02\tapp\tcode.exe\t" + name("code.exe") + "\t" + code + "\t7200", lines[4], "an app");
        Eq("2026-12-02\tproject\tcode.exe\tTimeTracker\t" + code + "\t3600", lines[5], "a project, with its editor");
        Eq("2026-12-02\tsite\tchrome.exe\tYouTube\t" + chrome + "\t1200", lines[6], "a site, whole seconds");

        // the file: written when due, three times a day, gone when switched off; the setting is kept
        DateTime now = DateTime.Now;
        svc.SetShareSummary(true);
        Check(svc.ShareDue(now), "due once switched on");
        svc.WriteShareFile(now);
        Check(File.Exists(Path.Combine(dir, "summary.tsv")), "written in the data folder");
        Check(!svc.ShareDue(now.AddHours(1)), "not again an hour later");
        Check(svc.ShareDue(now.AddHours(8)), "again 8 hours later");
        Service again = Svc(new UsageStore(dir), new DateTime(2026, 12, 2));
        Check(again.ShareSummary, "the setting survives a restart");
        Check(!again.ShareDue(DateTime.Now.AddHours(1)), "a restart goes by the file's age");
        svc.SetShareSummary(false);
        Check(!File.Exists(Path.Combine(dir, "summary.tsv")), "removed when switched off");
        Check(!svc.ShareDue(now.AddHours(9)), "never due while off");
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

        st.AddStat("2026-12-01", StatKeys.On, 7200);
        var dl = svc.GetDayLength("2026-12-01");
        Eq(new DateTime(2026, 12, 1, 20, 0, 0), dl.First.Value, "first activity");
        Eq(new DateTime(2026, 12, 1, 20, 53, 20), dl.Last.Value, "last activity");
        Near(3000, dl.ActiveSeconds, "active time");
        Near(7200, dl.OnSeconds, "PC-on time");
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
        Check(ax.IsNarrow(0) && ax.IsNarrow(3) && !ax.IsNarrow(4) && ax.IsNarrow(20) && ax.IsNarrow(23), "night slots at both ends");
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
        Check(svc.GetHourAxis(null).IsNarrow(svc.GetHourAxis(null).SlotOf(23)), "service axis uses the saved night hours");
        Throws(() => svc.SetNightHours(5, 5), "start and end must differ");
        Throws(() => svc.SetNightHours(24, 3), "hour out of range");
        svc.SetNightHours(-1, 8);
        Check(!svc.GetHourAxis(null).IsNarrow(svc.GetHourAxis(null).SlotOf(2)), "night squeeze can be turned off");
    }

    /// <summary>The day's axis follows the hours used: they get the room, the others and those to come fold up.</summary>
    static void TestFittedAxis()
    {
        Func<int[], double[]> used = slots => { var s = new double[24]; foreach (int i in slots) s[i] = 1800; return s; };
        Func<HourAxis, int, int, double> width = (a, from, to) => a.At(to * 3600) - a.At(from * 3600);

        Eq(null, HourAxis.Fit(4, new double[24], -1), "an empty day has nothing to fit");
        HourAxis two = HourAxis.Fit(4, used(new[] { 5, 6 }), 7 * 3600);   // 9 and 10 AM, at 11 AM
        Check(width(two, 5, 7) > 0.85, "two hours used fill the chart: " + width(two, 5, 7));
        Near(two.Width(5), two.Width(6), "both the same");
        Check(two.IsNarrow(4) && !two.IsNarrow(5) && !two.IsNarrow(6) && two.IsNarrow(7) && two.IsNarrow(23), "the hours before and still to come are folded");
        Check(width(two, 0, 5) > 0.03 && width(two, 7, 24) > 0.03, "but there: each side keeps a strip");

        // the hour being used widens as it passes, and never jumps
        double was = 0;
        for (int m = 1; m <= 60; m++)
        {
            double w = HourAxis.Fit(4, used(new[] { 5, 6, 7 }), 7 * 3600 + m * 60).Width(7);
            Check(w >= was - 1e-9 && (m == 1 || w - was < 0.02), "minute " + m + " of the hour: " + w + " after " + was);
            was = w;
        }
        Near(HourAxis.Fit(4, used(new[] { 5, 6, 7 }), -1).Width(7), was, "a whole hour is as wide as the others");
        Near(HourAxis.Fit(4, used(new[] { 5, 6, 7 }), -1).Width(5), HourAxis.Fit(4, used(new[] { 5, 6, 7 }), 6.5 * 3600).Width(5), "a last use outside the last hour changes nothing");

        // more hours: less room each, a break folds up as well, and every hour stays wider than an empty one
        HourAxis day = HourAxis.Fit(4, used(new[] { 5, 6, 7, 10, 11, 12 }), -1);
        Check(day.Width(5) < two.Width(5) && day.IsNarrow(8) && day.IsNarrow(9) && day.Width(8) < day.Width(7) / 2 + 1e-9, "a break folds up");
        var every = new List<int>(); for (int i = 0; i < 24; i += 2) every.Add(i);
        HourAxis comb = HourAxis.Fit(4, used(every.ToArray()), -1);
        Check(comb.Width(1) <= comb.Width(0) / 2 + 1e-9 && width(comb, 0, 24) > 0.999, "many short gaps don't take over");
        var all = new int[24]; for (int i = 0; i < 24; i++) all[i] = i;
        Near(1 / 24.0, HourAxis.Fit(4, used(all), -1).Width(3), "a day used around the clock is even");
        foreach (HourAxis a in new[] { two, day, comb })
            for (int i = 0; i < 24; i++) Check(a.Width(i) > 0 && a.SlotAt(a.At(i * 3600 + 1800)) == i, "hour " + i + " can still be found under the mouse");

        // a few seconds don't open an hour, except in the first minute of a day
        double[] brief = used(new[] { 5 }); brief[9] = 30;
        Check(HourAxis.Fit(4, brief, -1).IsNarrow(9), "half a minute doesn't open an hour");
        var first = new double[24]; first[5] = 20;
        Check(!HourAxis.Fit(4, first, -1).IsNarrow(5), "but the day's first seconds do");

        // the service: today's and a past day's summary, and the setting
        var st = new UsageStore(NewDir());
        var today = new DateTime(2026, 12, 2);
        st.AddUsage("2026-12-02", 9, "a.exe", "", 3600); st.AddSegment("2026-12-02", "a.exe", 9 * 3600, 10 * 3600);
        st.AddUsage("2026-12-02", 10, "b.exe", "", 900); st.AddSegment("2026-12-02", "b.exe", 10 * 3600, 10.25 * 3600);
        st.AddUsage("2026-12-01", 1, "a.exe", "", 900); st.AddSegment("2026-12-01", "a.exe", 25 * 3600, 25.25 * 3600);
        st.AddUsage("2026-12-01", 20, "a.exe", "", 900);
        var svc = Svc(st, today);
        Func<string, HourAxis> of = d => svc.GetHourAxis(svc.GetSummary(d, d, false));
        HourAxis now = of("2026-12-02"), past = of("2026-12-01");
        Check(now.Width(now.SlotOf(10)) < now.Width(now.SlotOf(9)) * 0.3, "today's hour in progress is still small");
        Near(past.Width(past.SlotOf(1)), past.Width(past.SlotOf(20)), "a past day's hours are all whole, after midnight too");
        Check(past.IsNarrow(past.SlotOf(12)) && !past.IsNarrow(past.SlotOf(1)), "a used night hour isn't narrow");
        Check(st.GetSettings().FitHours, "on by default");
        svc.SetFitHours(false);
        Check(!new UsageStore(st.Dir).GetSettings().FitHours, "saved");
        Check(!of("2026-12-02").IsNarrow(now.SlotOf(12)) && of("2026-12-02").IsNarrow(now.SlotOf(2)), "off: every hour in its place, the night hours narrow");
        svc.SetFitHours(true);
        Check(new UsageStore(st.Dir).GetSettings().FitHours, "and on again");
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
        foreach (int p in Service.UiScales)
        {
            string sd = NewDir();
            File.WriteAllText(Path.Combine(sd, "settings.ini"), "ui_scale=" + p + "\n");
            Eq(p, new UsageStore(sd).GetSettings().UiScale, "listed size " + p + " loads back");
        }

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
        Check(html.Contains("<tr><td>A</td>") && html.Contains("<td class=\"r\">21h 00m</td>")
              && html.Contains("<tr><td>B</td>") && html.Contains("<td class=\"r\">10m</td>"), "report lists the apps with their times");
        string year = Report.Year(svc, 2026);
        Check(year.Contains("Your 2026 in review") && year.Contains("Top 5 apps") && year.Contains("Busiest day"), "year in review");
        Check(Report.Year(svc, 2019).Contains("Nothing was recorded"), "empty year");
        Check(!Report.Period(svc, "2026-12-02", "2026-12-02", "<b>x</b>").Contains("<b>x</b>"), "html escaped");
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
        Near(80 * 60, bd.BreakTime, "80 minutes of breaks in all");
        Near(3600, bd.Longest, "longest break an hour");
        Near(2 * 3600, bd.LongestStretch, "longest stretch 9:00-11:00, the short gap inside it counts");
        Near(9 * 3600, bd.First, "first activity");
        Near(14 * 3600, bd.Last, "last activity");
        Eq(0, Service.BreaksOf("x", new List<Segment>()).Breaks.Count, "no segments, no breaks");

        // a gap of 2 hours or more (out, asleep) is time away: it ends the stretch but is no break
        segs.Add(new Segment { Exe = "a.exe", Start = 19 * 3600, End = 20 * 3600 });
        bd = Service.BreaksOf("2026-12-02", segs);
        Eq(3, bd.Breaks.Count, "the 5-hour gap is listed");
        Check(bd.Breaks[2].Long && !bd.Breaks[1].Long, "and marked long; an hour is not");
        Eq(2, bd.Count, "but not counted as a break");
        Near(80 * 60, bd.BreakTime, "nor as break time");
        Near(3600, bd.Longest, "nor as the longest break");
        Near(2 * 3600, bd.LongestStretch, "it still ends a stretch");
        segs.RemoveAt(segs.Count - 1);

        // through the service: today and yesterday, newest first; "without a break" right after use, not when away
        var st = new UsageStore(NewDir());
        DateTime today = new DateTime(2026, 12, 2);
        foreach (Segment g in segs) st.AddSegment("2026-12-02", g.Exe, g.Start, g.End);
        st.AddSegment("2026-12-01", "a.exe", 8 * 3600, 9 * 3600);
        Service svc = Svc(st, today);
        BreakInfo info = svc.GetBreaks(30, today.AddHours(14).AddMinutes(1));
        Eq(2, info.Days.Count, "two days with use");
        Eq("2026-12-02", info.Days[0].Day, "today first");
        Check(info.Today != null && info.Today.Count == 2, "today's breaks");
        Near(61 * 60, info.SinceBreak, "without a break since 13:00");
        Eq("2 breaks today (" + Fmt.Dur(info.Today.BreakTime) + "). Longest stretch " + Fmt.Dur(info.Today.LongestStretch) + "; without a break now for 1h 01m.", info.Facts(), "the facts line");
        Eq("Nothing tracked yet today.", new BreakInfo().Facts(), "facts with nothing today");
        var one = new BreakInfo { Today = Service.BreaksOf("2026-12-02", new List<Segment> { new Segment { Exe = "a.exe", Start = 0, End = 3600 }, new Segment { Exe = "a.exe", Start = 5 * 3600, End = 6 * 3600 } }) };
        Check(one.Facts().StartsWith("No breaks yet today, but 1 longer time away. "), "a long time away is named, not counted: " + one.Facts());
        Near(0, svc.GetBreaks(30, today.AddHours(15)).SinceBreak, "away for an hour: no stretch running");
        Func<double, int> gap = s => Service.BreaksOf("x", new List<Segment> { new Segment { Exe = "a", Start = 0, End = 100 }, new Segment { Exe = "a", Start = 100 + s, End = 200 + s } }).Count;
        Eq(0, gap(179), "under 3 minutes is no break"); Eq(1, gap(180), "3 minutes is");
        Eq(1, gap(7199), "just under 2 hours is a break"); Eq(0, gap(7200), "2 hours is time away");
        Check(svc.GetBreaks(30, today.AddHours(15)).Days.Count == 2 && Svc(new UsageStore(NewDir()), today).GetBreaks(30, today).Today == null, "nothing tracked: no today");
    }

    static void TestPeriods()
    {
        DateTime today = new DateTime(2026, 12, 3);
        Eq("2026-12-03", Period.Find("today").Start(today), "today starts today");
        Eq("2026-11-27", Period.Find("7").Start(today), "7 days: today and the 6 before");
        Eq("2026-11-04", Period.Find("30").Start(today), "30 days");
        Check(Period.Find("all").Start(today) == null, "all time has no start");
        Eq("2026-12-03", Period.Find("all").End(today), "every period ends today");
        Eq(2, Period.IndexOf("30"), "index");
        Check(Period.Find("day") == null && Period.IndexOf("day") == -1, "a past day is not a period");
        Eq("Today|7 days|30 days|All time", string.Join("|", Period.Labels()), "labels in order");
    }

    static void TestYearReviewTiming()
    {
        // pinned before the notices moved to CoreNotices: from Dec 31, 6 PM through Jan 7, once, and only with an hour of use
        var st = new UsageStore(NewDir());
        st.AddUsage("2026-06-01", 10, "a.exe", "", 2 * 3600);
        Service svc = Svc(st, new DateTime(2026, 12, 31));
        Eq(0, svc.DueYearReview(new DateTime(2026, 12, 31, 17, 59, 0)), "not before Dec 31, 6 PM");
        Eq(0, svc.DueYearReview(new DateTime(2026, 12, 30, 20, 0, 0)), "not on Dec 30");
        Eq(2026, svc.DueYearReview(new DateTime(2026, 12, 31, 18, 0, 0)), "Dec 31 from 6 PM");
        Eq(2026, svc.DueYearReview(new DateTime(2027, 1, 7, 23, 0, 0)), "still in the first week of January");
        Eq(0, svc.DueYearReview(new DateTime(2027, 1, 8, 9, 0, 0)), "not after Jan 7");
        svc.MarkYearReviewShown(2026);
        Eq(0, svc.DueYearReview(new DateTime(2027, 1, 2, 9, 0, 0)), "once a year");
        var quiet = new UsageStore(NewDir());
        quiet.AddUsage("2026-06-01", 10, "a.exe", "", 600);
        Service svcQ = Svc(quiet, new DateTime(2026, 12, 31));
        Eq(0, svcQ.DueYearReview(new DateTime(2026, 12, 31, 19, 0, 0)), "under an hour in the year: no review");
        Eq(2026, quiet.GetSettings().YearReviewShown, "and it is marked, so it isn't checked again");
        foreach (bool on in new[] { true, false })   // the notice itself
        {
            var ys = new UsageStore(NewDir());
            ys.AddUsage("2026-06-01", 10, "a.exe", "", 7200);
            Service yv = Svc(ys, new DateTime(2026, 12, 31));
            yv.SetNotify("recap", on);
            Check(DrainNotices(yv, new DateTime(2026, 12, 31, 18, 0, 0)).Contains("year") == on, "the year notice, with recaps " + (on ? "on" : "off"));
            Eq(2026, ys.GetSettings().YearReviewShown, "marked either way");
        }
    }

    static List<string> DrainNotices(Service svc, DateTime now)
    {
        var kinds = new List<string>();
        for (int i = 0; i < 20; i++) { Notice n = svc.NextNotice(now); if (n == null) break; kinds.Add(n.Kind); }
        return kinds;
    }

    static void TestNotices()
    {
        // one notice per call, the most important first; each is marked shown, so the next call gives the next one
        var st = new UsageStore(NewDir());
        st.EditSettings(x => x.DayStartHour = 0);
        DateTime now = new DateTime(2026, 12, 2, 22, 30, 0);   // a Wednesday, after the 10 PM day summary
        Service svc = Svc(st, now.Date);
        svc.NewGameEvents(); svc.NewMilestones();               // an empty history is remembered quietly
        st.AddUsage("2026-11-24", 9, "chrome.exe", "", 3600);   // last week: a recap is due
        svc.SetLimit("chrome.exe", "1h");
        st.AddUsage("2026-12-02", 21, "chrome.exe", "", 3700);  // today: over the limit, and a day to sum up
        Notice first = svc.NextNotice(now);
        Check(first != null && first.Kind == "limit" && first.Warning && first.Text.StartsWith("Chrome") && first.Text.Contains("limit 1h"),
              "the limit comes first, as a warning: " + (first == null ? "none" : first.Text));
        Notice recap = svc.NextNotice(now);
        Check(recap != null && recap.Kind == "recap" && recap.Recap != null && recap.Text.StartsWith("1h 00m last week."), "then the weekly recap");
        Notice sum = svc.NextNotice(now);
        Check(sum != null && sum.Kind == "summary" && sum.Title == "Your day", "then the day summary");
        List<string> rest = DrainNotices(svc, now);
        Check(!rest.Contains("limit") && !rest.Contains("recap") && !rest.Contains("summary"), "each shown once: " + string.Join(",", rest.ToArray()));

        var two = new UsageStore(NewDir());
        Service svcTwo = Svc(two, now.Date);
        svcTwo.SetLimit("a.exe", "10m"); svcTwo.SetLimit("b.exe", "10m");
        two.AddUsage("2026-12-02", 9, "a.exe", "", 600); two.AddUsage("2026-12-02", 9, "b.exe", "", 600);
        Notice both = svcTwo.NextNotice(now);
        Eq("A: 10m today, limit 10m (+1 more)", both == null ? null : both.Text, "two limits, reached exactly, in one notice");
        Check(!DrainNotices(svcTwo, now).Contains("limit"), "and not again one by one");

        // milestones are looked at every 5 minutes, not on every 30-second chore
        st.AddUsage("2026-12-02", 22, "a.exe", "", 60 * 3600);
        Check(!DrainNotices(svc, now.AddMinutes(1)).Contains("milestone"), "a minute later: milestones not looked at yet");
        Check(DrainNotices(svc, now.AddMinutes(6)).Contains("milestone"), "after 5 minutes: the milestone");

        // switched off: nothing in the tray, but it is noted as shown, so switching on again doesn't bring up old news
        svc.SetNotify("milestones", false); svc.SetNotify("recap", false); svc.SetNotify("game", false);
        Throws(() => { try { svc.SetNotify("nonsense", true); } catch (ArgumentException ex) { throw new UserException(ex.Message); } }, "an unknown group is refused");
        st.AddUsage("2026-12-02", 20, "b.exe", "", 60 * 3600);
        Check(!DrainNotices(svc, now.AddMinutes(20)).Contains("milestone"), "milestones off: none shown");
        svc.SetNotify("milestones", true);
        Check(!DrainNotices(svc, now.AddMinutes(40)).Contains("milestone"), "back on: not the one passed meanwhile");
        DateTime monday = new DateTime(2026, 12, 7, 12, 0, 0);
        Check(!DrainNotices(svc, monday).Contains("recap"), "recap off: none on Monday");
        svc.SetNotify("recap", true);
        Check(!DrainNotices(svc, monday.AddHours(1)).Contains("recap"), "back on: from next week");
        var gst = new UsageStore(NewDir());
        gst.EditSettings(x => x.DayStartHour = 0);
        Service gsvc = Svc(gst, now.Date);
        gsvc.NewGameEvents();
        gsvc.SetNotify("game", false);
        gst.AddUsage("2026-12-02", 9, "code.exe", "", 5 * 3600);
        Notice g = null;
        for (int i = 0; i < 20 && (g == null || g.Kind != "game"); i++) { g = gsvc.NextNotice(now); if (g == null) break; }
        Check(g != null && g.Silent && g.Events.Count > 0, "levels and badges off: no balloon, but the window still gets its confetti");
    }

    static void TestWelcome()
    {
        // a PC with nothing tracked: the welcome is owed until it has been shown, also across restarts
        string dir = NewDir();
        var store = new UsageStore(dir);
        var svc = Svc(store, new DateTime(2026, 12, 4));
        Check(svc.WelcomeDueAtStart(), "welcome: owed on a fresh PC");
        Check(Svc(new UsageStore(dir), new DateTime(2026, 12, 4)).WelcomeDueAtStart(),
              "welcome: still owed after a restart without it showing");
        svc.SetWelcomeShown();
        var again = new UsageStore(dir);
        Eq(2, again.GetSettings().Welcome, "welcome: shown is remembered");
        Check(!Svc(again, new DateTime(2026, 12, 4)).WelcomeDueAtStart(), "welcome: never twice");

        // the how-to lines: on for a new PC and through the first week of tracked time
        Check(svc.HintsWanted, "hints: shown with nothing tracked");
        var week = new UsageStore(NewDir());
        week.AddUsage("2026-11-28", 9, "code.exe", "", 600);
        Check(Svc(week, new DateTime(2026, 12, 4)).HintsWanted, "hints: still shown on day 7");
        Check(!Svc(week, new DateTime(2026, 12, 5)).HintsWanted, "hints: gone after the first week");

        // someone who already has tracked time never sees it
        string used = NewDir();
        var old = new UsageStore(used);
        old.AddUsage("2026-12-01", 9, "code.exe", "", 600);
        old.Save();
        var oldStore = new UsageStore(used);
        Check(!Svc(oldStore, new DateTime(2026, 12, 4)).WelcomeDueAtStart(), "welcome: not for a PC with history");
        Eq(2, new UsageStore(used).GetSettings().Welcome, "welcome: and that is settled for good");
    }

    static string SignedBy(System.Security.Cryptography.RSACryptoServiceProvider key, string manifest)
    {
        return Convert.ToBase64String(key.SignHash(Updates.SignedHash(Updates.Parse(manifest)), System.Security.Cryptography.CryptoConfig.MapNameToOID("SHA256")));
    }

    static void TestGlanceHotkey()
    {
        // the choice only: the key itself is registered by the app (WinPlatform), never here
        string dir = NewDir();
        Service svc = Svc(new UsageStore(dir), new DateTime(2026, 12, 12));
        Check(!svc.GlanceHotkey, "the shortcut key is off by default");
        int changed = 0;
        svc.SettingsChanged += delegate { changed++; };
        svc.SetGlanceHotkey(true);
        Check(svc.GlanceHotkey && changed == 1, "turning it on is stored and tells the app");
        Check(new UsageStore(dir).GetSettings().GlanceHotkey, "on survives a restart");
        svc.SetGlanceHotkey(false);
        Check(!new UsageStore(dir).GetSettings().GlanceHotkey && changed == 2, "and off again");
    }

    static void TestWhatsNew()
    {
        // the table: newest first, real versions (only the first row may still wait for one), short enough for a notification
        string prev = null;
        for (int i = 0; i < WhatsNew.All.Length; i++)
        {
            WhatsNewEntry e = WhatsNew.All[i];
            Check(e.Summary.Length > 20 && e.Summary.Length <= WhatsNew.MaxSummary, "what's new: " + e.Version + " has a short summary (" + e.Summary.Length + ")");
            if (e.Version.Length == 0) { Check(i == 0, "what's new: only the first row may wait for its version"); continue; }
            Check(Updates.Compare(e.Version, "0.0") > 0, "what's new: " + e.Version + " is a version");
            if (prev != null) Check(Updates.Compare(prev, e.Version) > 0, "what's new: " + prev + " comes before " + e.Version);
            prev = e.Version;
        }
        Eq(2, WhatsNew.Since("2026.12.5.5", "2026.12.5.7").Count, "what's new: the two versions after the one seen");
        Eq("2026.12.5.7", WhatsNew.Since("2026.12.5.5", "2026.12.5.7")[0].Version, "what's new: newest first");
        Eq(1, WhatsNew.Since("", "2026.12.5.6").Count, "what's new: nothing seen = this version only");
        Eq(0, WhatsNew.Since("2026.12.5.7", "2026.12.5.7").Count, "what's new: nothing after the same version");
        Eq(0, WhatsNew.Since("2026.12.5.6", "").Count, "what's new: a build without a version says nothing");
        Eq("2026.12.5.6", WhatsNew.UpTo("2026.12.5.6")[0].Version, "what's new: the page starts with this build");
        foreach (WhatsNewEntry e in WhatsNew.UpTo("2026.12.5.6"))
            Check(e.Version.Length > 0 && Updates.Compare(e.Version, "2026.12.5.6") <= 0, "what's new: the page lists nothing newer than this build");

        // the newest version in CHANGELOG.md has its row (the release step that is easy to forget)
        string log = Path.GetFullPath(Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."), Path.Combine("..", "CHANGELOG.md")));
        if (File.Exists(log))
        {
            var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(log), @"^## (\S+)", System.Text.RegularExpressions.RegexOptions.Multiline);
            Check(m.Success && Array.Exists(WhatsNew.All, e => e.Version == m.Groups[1].Value),
                  "what's new: CHANGELOG.md's newest version (" + m.Groups[1].Value + ") has a row in WhatsNew.All");
        }

        DateTime now = new DateTime(2026, 12, 7, 12, 0, 0);
        // a new install: nothing to say, and the version is remembered
        string dir = NewDir();
        var st = new UsageStore(dir);
        Service svc = Svc(st, now.Date);
        svc.CurrentVersion = "2026.12.5.6";
        Check(!DrainNotices(svc, now).Contains("whatsnew"), "what's new: quiet on a new install");
        Eq("2026.12.5.6", new UsageStore(dir).GetSettings().SeenVersion, "what's new: the version is remembered");

        // the next version: one notice with its summary, once, also after a restart
        svc = Svc(new UsageStore(dir), now.Date);
        svc.CurrentVersion = "2026.12.5.7";
        Notice n = null;
        for (int i = 0; i < 10 && (n == null || n.Kind != "whatsnew"); i++) n = svc.NextNotice(now);
        Check(n != null && n.Kind == "whatsnew" && n.Title.EndsWith("2026.12.5.7") && n.Text.StartsWith("Games whose file"),
              "what's new: one notice after the update: " + (n == null ? "none" : n.Title + " | " + n.Text));
        Check(!DrainNotices(svc, now).Contains("whatsnew"), "what's new: once");
        svc = Svc(new UsageStore(dir), now.Date);
        svc.CurrentVersion = "2026.12.5.7";
        Check(!DrainNotices(svc, now).Contains("whatsnew"), "what's new: not again after a restart");
        Eq("2026.12.5.7", svc.WhatsNewList()[0].Version, "what's new: the page starts with this version");

        // going back to an older version says nothing
        svc = Svc(new UsageStore(dir), now.Date);
        svc.CurrentVersion = "2026.12.5.5";
        Check(!DrainNotices(svc, now).Contains("whatsnew"), "what's new: quiet after going back a version");

        // several versions at once: the newest summary, and how many more
        svc = Svc(new UsageStore(dir), now.Date);
        svc.CurrentVersion = "2026.12.5.7";
        n = null;
        for (int i = 0; i < 10 && (n == null || n.Kind != "whatsnew"); i++) n = svc.NextNotice(now);
        Check(n != null && n.Kind == "whatsnew" && n.Text.Contains("(and 1 more"), "what's new: two versions in one notice: " + (n == null ? "none" : n.Text));

        // someone who used a build from before this existed: tracked time from earlier days means an update
        var old = new UsageStore(NewDir());
        old.AddUsage("2026-12-01", 9, "code.exe", "", 600);
        svc = Svc(old, now.Date);
        svc.CurrentVersion = "2026.12.5.7";
        Check(DrainNotices(svc, now).Contains("whatsnew"), "what's new: told on the first build that has it");

        // a build without a version (the tests' core.dll) never says or stores anything
        var plain = new UsageStore(NewDir());
        plain.AddUsage("2026-12-01", 9, "code.exe", "", 600);
        Check(!DrainNotices(Svc(plain, now.Date), now).Contains("whatsnew"), "what's new: nothing without a version");
        Eq("", plain.GetSettings().SeenVersion, "what's new: and nothing stored");
    }

    static void TestUpdates()
    {
        string sha = new string('a', 64);
        UpdateInfo p = Updates.Parse(Updates.Manifest("2026.12.5", sha.ToUpperInvariant()));
        Check(p != null && p.Version == "2026.12.5" && p.Sha256 == sha, "version.txt reads back");
        Check(Updates.Parse("2026.12.5\r\n" + sha + "\r\n") != null, "Windows line endings are fine");
        Check(Updates.Parse(null) == null && Updates.Parse("") == null && Updates.Parse("<html>Not Found</html>") == null, "an error page is not a release");
        Check(Updates.Parse("2026.12.5\n" + sha.Substring(1)) == null && Updates.Parse("2026.12.5\n" + sha.Substring(1) + "z") == null, "a bad fingerprint is refused");
        Check(Updates.Parse("v2026\n" + sha) == null && Updates.Parse("1.2.3.4.5\n" + sha) == null, "a bad version is refused");
        Check(Updates.Compare("2026.12.4.10", "2026.12.4.9") > 0, "parts compare as numbers, not text");
        Check(Updates.Compare("2026.12.5", "2026.12.4.9") > 0 && Updates.Compare("2026.12.4", "2026.12.4.2") < 0, "a missing part counts as 0");
        Check(Updates.Compare("2026.12.4", "2026.12.4.0") == 0 && Updates.Compare("2027.1.1", "junk") > 0, "equal versions; junk is the oldest");

        string dir = NewDir();
        var st = new UsageStore(dir);
        DateTime now = new DateTime(2026, 12, 4, 12, 0, 0);
        Service svc = Svc(st, now.Date);
        svc.CurrentVersion = "2026.12.4.6";
        svc.NewGameEvents(); svc.NewMilestones();
        Check(svc.UpdateCheck, "checking for updates is on by default");
        Check(svc.UpdateCheckDue(now), "the first look is due at once");
        Check(!svc.UpdateCheckDue(now.AddHours(23)), "not again within a day");
        Check(svc.UpdateCheckDue(now.AddHours(24)), "again a day later");
        svc.UpdateCheckFailed(now.AddHours(24));   // offline, as right after the PC started
        Check(!svc.UpdateCheckDue(now.AddHours(24.9)), "a check that failed isn't repeated at once");
        Check(svc.UpdateCheckDue(now.AddHours(25)), "but in an hour, not a day later");
        // the shipped key, before the tests swap in their own (the real private half is never used here)
        string shipped = Updates.PublicKey;
        using (var real = new System.Security.Cryptography.RSACryptoServiceProvider())
        {
            real.PersistKeyInCsp = false;
            real.FromXmlString(shipped);
            Check(real.PublicOnly && real.KeySize >= 3072, "the built-in release key is a public key of 3072 bits or more");
        }
        using (var key = new System.Security.Cryptography.RSACryptoServiceProvider(2048))
        using (var other = new System.Security.Cryptography.RSACryptoServiceProvider(2048))
        try
        {
        key.PersistKeyInCsp = false; other.PersistKeyInCsp = false;
        Updates.PublicKey = key.ToXmlString(false);
        string m5 = Updates.Manifest("2026.12.5", sha), s5 = SignedBy(key, m5);
        Check(Updates.Verify(Updates.Parse(m5), s5) && Updates.Verify(Updates.Parse(m5.Replace("\n", "\r\n")), s5 + "\r\n"), "a signed version.txt checks out, whatever its line endings");
        Check(!Updates.Verify(Updates.Parse(m5), null) && !Updates.Verify(Updates.Parse(m5), "") && !Updates.Verify(Updates.Parse(m5), "not base64!")
              && !Updates.Verify(null, s5), "no signature, or junk, is refused");
        Check(!Updates.Verify(Updates.Parse(m5), SignedBy(other, m5)), "a signature made with another key is refused");
        Check(!Updates.Verify(Updates.Parse(Updates.Manifest("2026.12.5", new string('b', 64))), s5), "a signature does not fit another setup file");
        Check(!Updates.Verify(Updates.Parse(Updates.Manifest("2026.12.6", sha)), s5), "... or another version");
        Updates.PublicKey = "";
        Check(!Updates.Verify(Updates.Parse(m5), s5), "without a key nothing is accepted");
        Updates.PublicKey = key.ToXmlString(false);

        string m46 = Updates.Manifest("2026.12.4.6", sha), m3 = Updates.Manifest("2026.12.3", sha);
        Check(svc.TakeManifest(m46, SignedBy(key, m46)) == null && svc.AvailableUpdate == null, "the same version is no update");
        Check(svc.TakeManifest(m3, SignedBy(key, m3)) == null, "an older version is no update");
        Check(svc.TakeManifest("garbage", s5) == null && svc.AvailableUpdate == null, "garbage is no update");
        Check(svc.TakeManifest(m5, null) == null && svc.TakeManifest(m5, SignedBy(other, m5)) == null && svc.AvailableUpdate == null,
              "a newer version that is unsigned, or signed by someone else, is never offered");
        Check(!DrainNotices(svc, now).Contains("update"), "no notice without an update");
        UpdateInfo u = svc.TakeManifest(m5, s5);
        Check(u != null && svc.AvailableUpdate != null && svc.AvailableUpdate.Version == "2026.12.5", "a newer version is an update");
        Check(DrainNotices(svc, now).Contains("update"), "a new version is announced");
        Check(!DrainNotices(svc, now.AddDays(1)).Contains("update"), "only once");
        Eq("2026.12.5", new UsageStore(dir).GetSettings().UpdateNotified, "the announced version is remembered across restarts");
        string m6 = Updates.Manifest("2026.12.6", sha);
        svc.TakeManifest(m6, SignedBy(key, m6));
        Check(DrainNotices(svc, now.AddDays(2)).Contains("update"), "the next version is announced again");
        }
        finally { Updates.PublicKey = shipped; }

        svc.SetUpdateCheck(false);
        Check(!svc.UpdateCheckDue(now.AddDays(9)) && svc.AvailableUpdate == null, "off: no look and nothing offered");
        Check(!new UsageStore(dir).GetSettings().UpdateCheck, "off survives a restart");
        svc.SetUpdateCheck(true);
        Check(svc.UpdateCheckDue(now.AddDays(9)), "turning it on looks straight away");
    }

    /// <summary>What is in release\ is what a v-tag publishes: it must carry the release key's signature, or every
    /// installed copy would refuse it.</summary>
    static void TestReleaseFiles()
    {
        string top = Path.GetFullPath(Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."), ".."));
        string txt = Path.Combine(Path.Combine(top, "release"), "version.txt"), sig = Path.Combine(Path.Combine(top, "release"), "version.sig");
        if (!File.Exists(txt)) { Console.WriteLine("(release folder not found next to the tests: skipped)"); return; }
        UpdateInfo u = Updates.Parse(File.ReadAllText(txt));
        Check(u != null, "release: version.txt is a version file");
        Check(File.Exists(sig) && Updates.Verify(u, File.ReadAllText(sig)), "release: version.sig is the release key's signature of version.txt");
    }

    static void TestBreakReminder()
    {
        // off by default; once on, one notice per stretch without a break, and again after a real break
        string dir = NewDir();
        var st = new UsageStore(dir);
        DateTime today = new DateTime(2026, 12, 2);
        Service svc = Svc(st, today);
        st.AddSegment("2026-12-02", "code.exe", 9 * 3600, 10.5 * 3600);
        DateTime at = today.AddHours(10.5);
        Eq(0, svc.BreakReminder, "off by default");
        Near(0, svc.DueBreakReminder(at), "off: never due");
        Throws(() => svc.SetBreakReminder(-5), "bad value");
        svc.SetBreakReminder(90);
        Eq(90, new UsageStore(dir).GetSettings().BreakReminder, "kept in settings.ini");
        Near(0, svc.DueBreakReminder(today.AddHours(10.4)), "not before 90 minutes");
        Notice n = svc.NextNotice(at);
        Check(n != null && n.Kind == "break" && n.Text.StartsWith("1h 30m without a break"), "due after 90 minutes: " + (n == null ? "none" : n.Text));
        st.AddSegment("2026-12-02", "code.exe", 10.5 * 3600, 11 * 3600);
        Near(0, svc.DueBreakReminder(today.AddHours(11)), "the same stretch: once");
        st.AddSegment("2026-12-02", "code.exe", 11.1 * 3600, 12.7 * 3600);   // a 6-minute break, then 1h 36m more
        Check(svc.DueBreakReminder(today.AddHours(12.7)) > 0, "a new stretch reminds again");
        Near(0, svc.DueBreakReminder(today.AddHours(13)), "away for 18 minutes: no stretch running");
        svc.SetBreakReminder(0);
        Eq(0, new UsageStore(dir).GetSettings().BreakReminder, "turned off again");
    }

    static void TestRhythm()
    {
        // weekday x hour averages over whole past days, from the first day recorded; today isn't counted
        var st = new UsageStore(NewDir());
        DateTime today = new DateTime(2026, 12, 3);   // a Thursday; the day starts at 4 AM, so column 0 is 4 AM
        st.SetCategory("game.exe", "Games");
        st.AddUsage("2026-11-24", 10, "code.exe", "", 1800);   // Tuesday
        st.AddUsage("2026-12-01", 10, "code.exe", "", 3600);   // Tuesday
        st.AddUsage("2026-11-28", 21, "game.exe", "", 7200);   // Saturday
        st.AddUsage("2026-12-03", 10, "code.exe", "", 900);    // today
        Service svc = Svc(st, today);
        Rhythm r = svc.GetRhythm(4);
        Eq(4, r.FirstHour, "column 0 is the day-start hour");
        Eq("2026-12-02", r.End, "up to yesterday");
        Eq(2, r.DaysCounted[1], "two Tuesdays since the first day recorded");
        Near(2700, r.Of("")[1, 6], "Tuesday 10 AM: 5400 s over two Tuesdays");
        Near(7200, r.Of("Games")[5, 17], "Saturday 9 PM, games only");
        Near(0, r.Of("Games")[1, 6], "Tuesday has no games");
        Near(0, r.Of("")[3, 6], "today (a Thursday) isn't counted");
        Eq("Games,Work", string.Join(",", r.Categories.ToArray()), "categories, most first");
        Check(r.Facts("").StartsWith("Busiest on Saturdays (2h 00m on average), most of all 9 PM"), "facts: " + r.Facts(""));
        Check(r.Facts("Social").StartsWith("Nothing recorded for Social"), "facts for a category with nothing");
        int hits = svc.RhythmCacheHits;
        svc.GetRhythm(4);
        Eq(hits + 1, svc.RhythmCacheHits, "counted once, then cached");
        st.AddUsage("2026-11-24", 10, "code.exe", "", 1800);   // a past day changes
        Near(3600, svc.GetRhythm(4).Of("")[1, 6], "a change to a past day counts again");
        Eq(0, Svc(new UsageStore(NewDir()), today).GetRhythm(12).Categories.Count, "no data: an empty grid");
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
            Eq("Everything: 1h 50m a day this past month, 27% less than a year ago (2h 30m)", t.Notes[3].Text, "trends: the year on year change of everything");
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
