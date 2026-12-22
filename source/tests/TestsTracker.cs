using System;
using System.Collections.Generic;
using System.IO;
using TimeTracker;

static partial class T
{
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

        // A generic exe nothing names takes its window title; a real exe keeps its own name; a title is never taken twice.
        var st4 = new UsageStore(NewDir());
        var tr4 = new Tracker(st4, () => null, p => "Game", 1.0);
        tr4.Tick(1, new DateTime(2026, 12, 3, 10, 0, 0), new Sample("game.exe", @"D:\Games\a7f3c9e2\game.exe", "Gal*Gun Returns v1.02 (64-bit)", 0));
        tr4.Tick(2, new DateTime(2026, 12, 3, 10, 0, 1), new Sample("game.exe", @"D:\Games\a7f3c9e2\game.exe", "Loading...", 0));
        tr4.Tick(3, new DateTime(2026, 12, 3, 10, 0, 2), new Sample("notepad++.exe", @"C:\Apps\notepad++.exe", "readme.txt - Notepad++", 0));
        tr4.Commit();
        Eq("Gal*Gun Returns", st4.GetApps()["game.exe"].Name, "a generic exe in a cryptic folder is named by its title");
        Eq("Game", st4.GetApps()["notepad++.exe"].Name, "a real exe keeps what describe said");
        var st5 = new UsageStore(NewDir());
        var tr5 = new Tracker(st5, () => null, p => "Game", 1.0);
        tr5.Tick(1, new DateTime(2026, 12, 3, 10, 0, 0), new Sample("game.exe", @"D:\Games\a7f3c9e2\game.exe", "Loading...", 0));
        tr5.Commit();
        Eq("Game", st5.GetApps()["game.exe"].Name, "a loading screen names nothing: the generic name stays");

        // Thread start/stop works and flushes.
        var st3 = new UsageStore(NewDir());
        int n = 0;
        var tr3 = new Tracker(st3, () => { n++; return S("t.exe"); }, null, 0.05);
        tr3.Start();
        for (int i = 0; i < 500 && System.Threading.Thread.VolatileRead(ref n) < 5; i++) System.Threading.Thread.Sleep(10);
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
        // projects: the workspace or folder in the title, never the path
        Eq("TimeTracker", Extract.ProjectOf("code.exe", "\u25cf Tests.cs - TimeTracker - Visual Studio Code"), "vs code workspace");
        Eq("TimeTracker", Extract.ProjectOf("cursor.exe", "Tests.cs - TimeTracker (Workspace) - Cursor"), "a multi-root workspace");
        Check(Extract.ProjectOf("code.exe", "Tests.cs - Visual Studio Code") == null, "no folder open");
        Check(Extract.ProjectOf("code.exe", "Welcome - Visual Studio Code") == null, "the welcome page");
        Eq("Shop", Extract.ProjectOf("devenv.exe", "Shop (Running) - Microsoft Visual Studio"), "visual studio solution");
        Eq("Shop", Extract.ProjectOf("devenv.exe", "Program.cs - Shop - Microsoft Visual Studio"), "visual studio with a file first");
        Eq("api", Extract.ProjectOf("rider64.exe", "api [C:\\src\\api] \u2013 Program.cs"), "jetbrains project");
        Check(Extract.ProjectOf("rider64.exe", "Welcome to JetBrains Rider") == null, "jetbrains welcome");
        Eq("notes", Extract.ProjectOf("sublime_text.exe", "todo.md (notes) - Sublime Text"), "sublime project");
        Check(Extract.ProjectOf("sublime_text.exe", "todo.md - Sublime Text") == null, "sublime without a project");
        Eq("notes", Extract.ProjectOf("notepad++.exe", "*C:\\Users\\me\\notes\\todo.txt - Notepad++"), "the folder of a path (notepad++)");
        Check(Extract.ProjectOf("notepad++.exe", "C:\\todo.txt - Notepad++") == null, "a file in a drive's root");
        Check(Extract.ProjectOf("winword.exe", "report.docx - Word") == null, "office shows no folder");
        Check(Extract.ProjectOf("chrome.exe", "x - TimeTracker - Visual Studio Code") == null, "not an editor");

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
        // Chrome's title doesn't say it, its accessible name does (WinBrowser asks for it)
        Check(Extract.IsPrivateName("Secret page - Google Chrome (Incognito)"), "name: chrome incognito");
        Check(Extract.IsPrivateName("Secret page - Google Chrome (Inkognito)"), "name: the word is translated");
        Check(Extract.IsPrivateName("Secret page - Google Chrome\uff08\u65e0\u75d5\u6a21\u5f0f\uff09"), "name: wide brackets");
        Check(Extract.IsPrivateName("Secret page - Google Chrome Beta (Incognito)"), "name: a beta browser");
        Check(Extract.IsPrivateName("Secret page - Microsoft Edge (InPrivate)"), "name: edge inprivate");
        Check(Extract.IsPrivateName("Secret page - Brave (Private)"), "name: brave private");
        Check(!Extract.IsPrivateName("Example - Google Chrome"), "name: a normal window");
        Check(!Extract.IsPrivateName("Example - Google Chrome - Work"), "name: a profile");
        Check(!Extract.IsPrivateName("Google Chrome (browser) - Wikipedia - Google Chrome"), "name: a page about Chrome");
        Check(!Extract.IsPrivateName("Example (draft)") && !Extract.IsPrivateName(null), "name: no browser in it");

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

        // the same when only the browser itself said so (Sample.Private): no title, site or title flag of that page
        var st2 = new UsageStore(NewDir());
        st2.EditSettings(x => { x.DayStartHour = 0; x.TrackTitles = true; });
        var tr2 = MakeTracker(st2);
        for (int i = 0; i <= 10; i++) tr2.Tick(i, t0.AddSeconds(i), new Sample("chrome.exe", null, "Secret 404 - Reddit - Google Chrome", 0, null, true));
        tr2.Tick(11, t0.AddSeconds(11), null);
        tr2.Commit();
        List<TitleTotal> kept = st2.Titles("chrome.exe", null, null, 50);
        Check(kept.Count == 1 && kept[0].Title == Tracker.PrivateTitle && Math.Abs(kept[0].Seconds - 11) < 0.5, "incognito without a word in the title: the time, not the page");
        Eq(0, st2.StatSums(null, null, StatKeys.Prefix(StatKeys.Site)).Count + st2.StatSums(null, null, StatKeys.Prefix(StatKeys.TitleFlag)).Count, "and no site or title flag");
    }

    static string Site(string address, string title = "", SiteNames names = null) { return Sites.NameOf(Sites.HostOf(address), "chrome.exe", title + " - Google Chrome", names); }

    static void TestSites()
    {
        // the host in an address bar's text
        Eq("en.wikipedia.org", Sites.HostOf("en.wikipedia.org/wiki/Clock"), "host: as Chrome shows it");
        Eq("www.theverge.com", Sites.HostOf("https://www.theverge.com"), "host: as Edge shows it");
        Eq("example.com", Sites.HostOf("http://me:secret@Example.com:8080/a?b=c#d"), "host: without name, port and the rest");
        Eq("localhost", Sites.HostOf("localhost:3000/x") + "", "host: this PC");
        Eq("localhost", Sites.HostOf("http://[::1]:8080/"), "host: this PC, IPv6");
        Eq("192.168.1.1", Sites.HostOf("192.168.1.1/login"), "host: an address in numbers");
        foreach (string none in new[] { "", "chrome://settings", "edge://newtab/", "about:blank", "data:text/html,x", "file:///C:/a.html", "C:/Users/me/a.html", "chrome-extension://abc/p.html" })
            Eq("", Sites.HostOf(none), "no website: " + none);
        foreach (string typed in new[] { null, "how to cook rice", "netfl", "3.14", "what is c: drive", "a..b", "time: now" })
            Check(Sites.HostOf(typed) == null, "no address: " + typed);
        // the website it is part of
        Eq("python.org", Sites.DomainOf("docs.python.org"), "domain");
        Eq("example.co.uk", Sites.DomainOf("www.shop.example.co.uk"), "domain: two parts before it");
        Eq("gov.uk", Sites.DomainOf("www.gov.uk"), "domain: gov.uk");
        Eq("me.github.io", Sites.DomainOf("me.github.io"), "domain: everyone's own");
        Eq("192.168.1.1", Sites.DomainOf("192.168.1.1"), "domain: numbers");
        // its name
        Eq("YouTube", Site("youtube.com/watch?v=1", "Cats"), "name: whatever the title says");
        Eq("kottke.org", Site("kottke.org/x", "Why YouTube won"), "name: a title that only mentions a site");
        Eq("Reddit", Site("old.reddit.com/r/x"), "name: a subdomain");
        Eq("Hacker News", Site("news.ycombinator.com"), "name: a site on a subdomain");
        Eq("Amazon", Site("https://www.amazon.de/dp/1"), "name: a shop in any country");
        Eq("Google Sheets", Site("docs.google.com/spreadsheets/d/1", "YouTube plan - Google Sheets"), "name: Google's apps by title");
        Eq("Google Search", Site("google.com/search?q=cats", "cats - Google Search"), "name: a search");
        Eq("Google", Site("google.com", "Google"), "name: Google itself");
        Eq("paper.pdf", Site("arxiv.org/paper.pdf", "paper.pdf"), "name: a PDF keeps its file name");
        Check(Site("chrome://settings", "Settings") == null, "name: none for the browser's own pages");
        // names already in the data, and limits
        var mine = new SiteNames(new Dictionary<string, double> { { "The Kottke", 50 }, { "Kottke", 900 }, { "kottke.org", 60 }, { "Daring Fireball", 10 }, { "Other sites", 5000 } });
        Eq("Kottke", Site("kottke.org/x", "Links", mine), "name: the one you have");
        Eq("daringfireball.net", new string[] { Site("daringfireball.net", "", null) }[0], "name: the domain without one");
        Eq("Daring Fireball", Site("daringfireball.net", "", mine), "name: spelt with a space");
        mine.SetLimited(new[] { "BBC News", "YouTube" });
        Eq("BBC News", Site("bbc.com/news", "Rain - BBC News", mine), "name: one with a limit goes on counting");
        Eq("BBC", Site("bbc.com/sport", "Football", mine), "name: and only where the title gave it");
        Eq("kottke.org", Site("kottke.org", "Why YouTube won", new SiteNames(new Dictionary<string, double>())), "name: a limit on YouTube doesn't catch a mention");

        // sites put on the list later keep what your data already calls them, so their time isn't split and a limit goes on
        var empty = new SiteNames(new Dictionary<string, double>());
        Eq("SoundCloud", Site("soundcloud.com/artist", "", empty), "later: a new site gets the list's name");
        var had = new SiteNames(new Dictionary<string, double> { { "soundcloud.com", 500 }, { "YouTube", 900 }, { "nbcnews.com", 40 }, { "Bing", 30 } });
        Eq("soundcloud.com", Site("https://soundcloud.com/artist", "", had), "later: the address your data has it under stays");
        Eq("nbcnews.com", Site("www.nbcnews.com/politics", "", had), "later: and so a limit on it goes on counting");
        Eq("YouTube", Site("music.youtube.com/watch?v=1", "", had), "later: YouTube Music stays YouTube where YouTube had it");
        Eq("YouTube Music", Site("music.youtube.com/watch?v=1", "", empty), "later: YouTube Music on its own otherwise");
        Eq("Bing", Site("bing.com/search?q=x", "", had), "later: a title's spelling that is the list's name");
        Eq("CBS News", Site("cbsnews.com", "", had), "later: a site your data hasn't got");
        var both = new SiteNames(new Dictionary<string, double> { { "soundcloud.com", 500 }, { "SoundCloud", 5 } });
        Eq("SoundCloud", Site("soundcloud.com", "", both), "later: once the list's name is in your data, it is used");
        Eq("Reddit", Site("old.reddit.com", "", new SiteNames(new Dictionary<string, double> { { "reddit.com", 50 } })), "later: sites on the list before are as they were");
        Check(had.Has("YouTube") && !had.Has("Youtube") && !had.Has("SoundCloud"), "later: Has is the very name");

        // which well-known site a name in the data is, for its icon
        Eq("YouTube", Sites.KnownName("YouTube"), "icon: a name");
        Eq("SoundCloud", Sites.KnownName("soundcloud.com"), "icon: an address");
        Eq("Reddit", Sites.KnownName("old.reddit.com"), "icon: a subdomain");
        Eq("Amazon", Sites.KnownName("amazon.de"), "icon: a shop in another country");
        Eq("SoundCloud", Sites.KnownName("Soundcloud"), "icon: another spelling");
        Eq("Hacker News", Sites.KnownName("ycombinator.com"), "icon: the site's own address");
        Eq("Google Sheets", Sites.KnownName("Google Sheets"), "icon: one of Google's by title");
        Check(Sites.KnownName("kottke.org") == null && Sites.KnownName("Kottke") == null, "icon: none for a site not on the list");
        Check(Sites.KnownName("paper.pdf") == null && Sites.KnownName(Extract.OtherSites) == null && Sites.KnownName("") == null, "icon: none for a PDF or the rest");
        // the list itself: every name has an address its icon comes from, which is that site
        var known = Sites.Known();
        Check(known.Count >= 400, "list: about 400 well-known sites (" + known.Count + ")");
        var wrong = new List<string>();
        foreach (var kv in known)
        {
            string host = Sites.HostOf(kv.Value);
            if (string.IsNullOrEmpty(host)) { wrong.Add(kv.Key + ": " + kv.Value); continue; }
            if (kv.Value.IndexOf('/') < 0 && Sites.KnownName(kv.Value) != kv.Key) wrong.Add(kv.Key + " is " + Sites.KnownName(kv.Value) + " at " + kv.Value);
        }
        Check(wrong.Count == 0, "list: every site's address is that site (" + string.Join("; ", wrong.ToArray()) + ")");

        // typing in the address bar
        var g = new AddressGuard();
        Eq("a.com", g.Host("A", "a.com", false), "guard: a page");
        Eq("a.com", g.Host("A", null, true), "guard: typing");
        Eq("a.com", g.Host("A", "netflix.com", true), "guard: typing an address");
        Eq("a.com", g.Host("A", "netflix.com", false), "guard: left there, back on the page");
        Eq("b.com", g.Host("B", "b.com", false), "guard: the next page");
        Eq("b.com", g.Host("B2", "b.com", true), "guard: the same site goes on with the cursor up there");
        Check(g.Host("C", "c.com", true) == null, "guard: another page, not sure yet");
        Eq("c.com", g.Host("C", "c.com", false), "guard: sure");
        Eq("", g.Host("New Tab", "", false), "guard: no website");

        // the tracker: the address first, the title without one, nothing from a private window, your names and limits
        var st = new UsageStore(NewDir());
        st.EditSettings(x => x.DayStartHour = 0);
        st.AddStat("2026-11-01", StatKeys.Of(StatKeys.Site, "firefox.exe", "Kottke"), 500);
        Tracker tr = MakeTracker(st);
        var svc = new Service(st, tr, () => new DateTime(2026, 12, 2));
        svc.SetLimit("site:Weblog", "1h");
        DateTime t0 = new DateTime(2026, 12, 2, 20, 0, 0);
        double now = 0;
        Action<int, string, string, bool> stay = (n, host, title, secret) =>
        {
            for (int i = 0; i < n; i++) { tr.Tick(now, t0.AddSeconds(now), new Sample("chrome.exe", null, title + " - Google Chrome", 0, null, secret, host)); now++; }
        };
        stay(10, "example.org", "[1706.03762] Attention", false);
        stay(10, null, "Cats - YouTube", false);
        stay(10, "kottke.org", "Links", false);
        stay(10, "example.net", "Home - Weblog", false);
        stay(10, "reddit.com", "Secret", true);
        stay(10, "", "Settings", false);
        tr.Tick(now, t0.AddSeconds(now), null);
        tr.Commit();
        Dictionary<string, double> got = st.StatSums("2026-12-02", "2026-12-02", StatKeys.Prefix(StatKeys.Site));
        Eq(4, got.Count, "sites: four, none for the private window and the settings page");
        foreach (string n in new[] { "example.org", "YouTube", "Kottke", "Weblog" })
        {
            double secs;
            got.TryGetValue(StatKeys.Of(StatKeys.Site, "chrome.exe", n), out secs);
            Near(10, secs, "sites: " + n);
        }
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

    // found by the stress harness (stress\Stress.cs): nameless windows, a stuck disk
    static void TestStressFixes()
    {
        var st = new UsageStore(NewDir());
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
        // held by a thread of its own: a lock lets the thread that has it in again, so ticking here would prove nothing
        var held = new System.Threading.ManualResetEvent(false);
        var free = new System.Threading.ManualResetEvent(false);
        var holder = new System.Threading.Thread(() => { lock (saveLock) { held.Set(); free.WaitOne(); } }) { IsBackground = true };
        holder.Start(); held.WaitOne();
        try
        {
            var ticking = new System.Threading.Thread(() =>
            {
                for (int i = 0; i <= 20; i++)
                {
                    tr.Tick(i, when.AddSeconds(i), new Sample("code.exe", null, "a.cs", 0));
                    if (i % 10 == 0) tr.FlushInBackground();
                }
            }) { IsBackground = true };
            ticking.Start();
            Check(ticking.Join(10000), "ticks and flushes return while the disk is stuck");
            Check(tr.Saving, "the stuck save is still pending");
        }
        finally { free.Set(); holder.Join(); }
        for (int i = 0; i < 200 && tr.Saving; i++) System.Threading.Thread.Sleep(10);
        Check(!tr.Saving, "the background save finishes once the disk frees up");
        tr.FlushInBackground();
        for (int i = 0; i < 200 && tr.Saving; i++) System.Threading.Thread.Sleep(10);
        double got = 0; foreach (UsageRow r in new UsageStore(dir).Rows("2026-11-03", "2026-11-03")) got += r.Seconds;
        Near(20, got, "every second reaches the disk, including those committed during the stall");
    }

    static void TestFlushPacing()
    {
        var tr = MakeTracker(new UsageStore(NewDir()));
        DateTime when = new DateTime(2026, 11, 3, 10, 0, 0);
        var here = new Sample("code.exe", null, "a.cs", 0);
        var away = new Sample("code.exe", null, "a.cs", 100000);
        tr.Tick(0, when, here);
        Check(!tr.FlushDue(Tracker.FlushEvery - 1), "no write before the minute is up");
        Check(tr.FlushDue(Tracker.FlushEvery), "at the PC: a write every minute");
        tr.FlushInBackground();
        for (int i = 0; i < 200 && tr.Saving; i++) System.Threading.Thread.Sleep(10);
        tr.Tick(1, when.AddSeconds(1), away);
        Check(!tr.FlushDue(Tracker.FlushEvery * 2), "away since the last write: the files are left alone");
        Check(tr.FlushDue(Tracker.AwayFlushEvery), "... but PC-on time is still written now and then");
        tr.Tick(2, when.AddSeconds(2), here);
        Check(tr.FlushDue(Tracker.FlushEvery), "back at the PC: every minute again");
        tr.FlushInBackground();
        for (int i = 0; i < 200 && tr.Saving; i++) System.Threading.Thread.Sleep(10);
        tr.Paused = true;
        tr.Tick(3, when.AddSeconds(3), away);
        Check(tr.FlushDue(Tracker.FlushEvery), "paused counts as here (a pause or a setting is saved within the minute)");
    }

    static void TestPauseForAWhile()
    {
        DateTime now = new DateTime(2026, 12, 3, 15, 25, 0);
        Eq(new DateTime(2026, 12, 3, 15, 40, 0), Tracker.PauseEnd(15, now, 4), "15 minutes");
        Eq(new DateTime(2026, 12, 4, 4, 0, 0), Tracker.PauseEnd(-1, now, 4), "until tomorrow: when the next day starts");
        Eq(new DateTime(2026, 12, 3, 4, 0, 0), Tracker.PauseEnd(-1, now.Date.AddHours(1), 4), "at 1 AM it's still the day before, so 4 AM the same date");
        Check(Tracker.PauseEnd(0, now, 4) == null, "until I resume: no end");

        var st = new UsageStore(NewDir());
        Tracker tr = MakeTracker(st);
        tr.PauseFor(15, now);
        Check(tr.Paused && tr.PausedUntil == now.AddMinutes(15), "paused for 15 minutes");
        Eq("Paused until " + now.AddMinutes(15).ToString("h:mm tt", System.Globalization.CultureInfo.CurrentCulture), tr.PausedText(now), "the header says until when");
        Check(st.GetSettings().PauseUntil.StartsWith("2026-12-03T15:40"), "kept in settings.ini: " + st.GetSettings().PauseUntil);
        tr.Tick(0, now.AddMinutes(10), S("a.exe"));
        tr.Tick(1, now.AddMinutes(10).AddSeconds(1), S("a.exe"));
        Eq("paused", tr.State, "still paused after 10 minutes");
        tr.Tick(2, now.AddMinutes(15), S("a.exe"));
        Check(!tr.Paused && tr.PausedUntil == null && st.GetSettings().PauseUntil == "", "resumes by itself at the end, and forgets it");
        tr.Tick(3, now.AddMinutes(15).AddSeconds(1), S("a.exe"));
        tr.Commit();
        Near(1, Secs(st, null, null), "and counts again (only the second after it resumed)");

        tr.PauseFor(-1, now);
        Eq("Paused until tomorrow, " + new DateTime(2026, 12, 4, 4, 0, 0).ToString("h:mm tt", System.Globalization.CultureInfo.CurrentCulture), tr.PausedText(now), "until tomorrow");
        tr.Paused = false;
        Check(st.GetSettings().PauseUntil == "" && tr.PausedUntil == null, "resuming by hand forgets the end");
        tr.PauseFor(0, now);
        Check(tr.Paused && tr.PausedUntil == null && tr.PausedText(now) == "Paused", "until I resume");
        tr.Paused = false;

        // a restart during a timed pause keeps it; one that is over is dropped
        tr.PauseFor(60, DateTime.Now);
        Tracker again = MakeTracker(st);
        Check(again.Paused && again.PausedUntil != null, "a new run goes on with the pause");
        st.EditSettings(s => s.PauseUntil = DateTime.Now.AddMinutes(-5).ToString("yyyy-MM-ddTHH:mm:ss", Fmt.Inv));
        Tracker later = MakeTracker(st);
        Check(!later.Paused && st.GetSettings().PauseUntil == "", "a pause that ended while the app was closed is dropped");
        later.PauseFor(0, now);
        Tracker resumed = MakeTracker(st);
        Check(resumed.Paused && resumed.PausedUntil == null, "a pause until you resume is still on after a restart");
        resumed.PauseFor(60, DateTime.Now);
        Check(resumed.PausedUntil != null && st.GetSettings().PauseUntil.StartsWith("20"), "a timed one replaces it");
        resumed.Paused = false;
        Check(!MakeTracker(st).Paused && st.GetSettings().PauseUntil == "", "and resuming ends it for good");
    }

    /// <summary>A title rule doesn't look into a private window: its category would say what the page was.</summary>
    static void TestPrivateRules()
    {
        var st = new UsageStore(NewDir());
        st.SetRules(new List<TitleRule> { new TitleRule { Contains = "Casino", Exe = "", Category = "Games" } });
        Tracker tr = MakeTracker(st);
        DateTime t0 = new DateTime(2026, 12, 3, 10, 0, 0);
        for (int i = 0; i < 3; i++)
        {
            tr.Tick(i, t0.AddSeconds(i), new Sample("chrome.exe", null, "Casino night - Chrome", 0, null, true));
        }
        tr.Commit();
        foreach (UsageRow r in st.Rows(null, null)) Check(string.IsNullOrEmpty(r.Cat), "a private window gets no category from a rule: " + r.Cat);
        Check(tr.Current != null && !tr.Current[1].Contains("Casino"), "nor is its title handed on");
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

    static void TestProjects()
    {
        // the workspace in an editor's title is credited per interval, like a document; off with document tracking or in private
        var st = new UsageStore(NewDir());
        Tracker tr = MakeTracker(st);
        DateTime t0 = new DateTime(2026, 12, 2, 10, 0, 0);
        for (int i = 0; i <= 10; i++) tr.Tick(i, t0.AddSeconds(i), new Sample("code.exe", null, "Tests.cs - TimeTracker - Visual Studio Code", 0));
        for (int i = 11; i <= 15; i++) tr.Tick(i, t0.AddSeconds(i), new Sample("rider64.exe", null, "TimeTracker \u2013 Program.cs", 0));
        for (int i = 16; i <= 20; i++) tr.Tick(i, t0.AddSeconds(i), new Sample("code.exe", null, "Welcome - Visual Studio Code", 0));
        tr.Tick(21, t0.AddSeconds(21), new Sample("code.exe", null, "Tests.cs - Other - Visual Studio Code", 9999));   // away
        tr.Commit();
        Service svc = Svc(st, t0.Date);
        List<ProjectTime> list = svc.GetProjects("2026-12-02", "2026-12-02");
        Eq(1, list.Count, "one project across two editors");
        Eq("TimeTracker", list[0].Name, "its name");
        Near(16, list[0].Seconds, "11 intervals in Code plus 5 in Rider");
        Eq("Code, Rider64", string.Join(", ", list[0].Apps.ToArray()), "its apps, most time first");
        Eq(0, svc.GetProjects("2026-12-01", "2026-12-01").Count, "other days empty");
        svc.DeleteUsage("rider64.exe", null);
        Near(11, svc.GetProjects(null, null)[0].Seconds, "deleting an app deletes its project time too");

        st.EditSettings(x => x.TrackDocs = false);
        tr.Reload();
        for (int i = 30; i <= 35; i++) tr.Tick(i, t0.AddSeconds(i), new Sample("code.exe", null, "Tests.cs - TimeTracker - Visual Studio Code", 0));
        tr.Commit();
        Near(11, svc.GetProjects(null, null)[0].Seconds, "nothing with document tracking off");
    }

    static void TestCollectors()
    {
        // a probe collector credits what it returns, only while you are active; one that throws stops nothing else
        var st = new UsageStore(NewDir());
        Tracker tr = MakeTracker(st);
        tr.Collectors.Insert(0, new ProbeCollector("zz", s => { throw new InvalidOperationException("broken probe"); }));
        int calls = 0;
        tr.Collectors.Add(new ProbeCollector("song", s => { calls++; return new[] { "Tune", "", null }; }));
        DateTime t0 = new DateTime(2026, 12, 2, 10, 0, 0);
        string[] others = { "discord.exe" };
        for (int i = 0; i <= 5; i++) tr.Tick(i, t0.AddSeconds(i), new Sample("code.exe", null, "", 0, others));
        tr.Tick(6, t0.AddSeconds(6), new Sample("code.exe", null, "", 9999, others));   // away: no probe, no keys
        tr.Tick(7, t0.AddSeconds(7), new Sample("code.exe", null, "", 9999, others));
        tr.Commit();
        Eq(6, calls, "the probe runs only while active");
        Dictionary<string, double> songs = st.StatSums("2026-12-02", "2026-12-02", StatKeys.Prefix("song"));
        Eq(1, songs.Count, "empty names are left out");
        Near(6, songs[StatKeys.Of("song", "Tune")], "5 intervals plus the one ending on the away sample");
        Near(6, Svc(st, t0.Date).GetOtherScreens(null, null)[0].Seconds, "the broken collector stops nothing else");
    }

    static void TestCallsAndSound()
    {
        // calls count whichever app is in front; sound counts only apps behind it; ignored apps and repeats never
        var st = new UsageStore(NewDir());
        Tracker tr = MakeTracker(st);
        st.SetIgnored("secret.exe", true);
        tr.Reload();
        tr.Collectors.Add(new AppProbeCollector(StatKeys.Call, () => new[] { "teams.exe", "Teams.exe", "secret.exe", "" }, false));
        tr.Collectors.Add(new AppProbeCollector(StatKeys.Sound, () => new[] { "spotify.exe", "code.exe", null }, true));
        DateTime t0 = new DateTime(2026, 12, 2, 10, 0, 0);
        for (int i = 0; i <= 5; i++) tr.Tick(i, t0.AddSeconds(i), new Sample("code.exe", null, "", 0));
        tr.Tick(6, t0.AddSeconds(6), new Sample("code.exe", null, "", 9999));   // away: nothing more
        tr.Tick(7, t0.AddSeconds(7), new Sample("code.exe", null, "", 9999));
        tr.Commit();
        Service svc = Svc(st, t0.Date);
        List<AppCallsSound> list = svc.GetCallsAndSound(null, null);
        Eq(2, list.Count, "teams and spotify (the app in front and ignored apps left out)");
        AppCallsSound teams = list.Find(a => a.Exe == "teams.exe"), spotify = list.Find(a => a.Exe == "spotify.exe");
        Check(teams != null && spotify != null, "both listed");
        if (teams == null || spotify == null) return;
        Near(6, teams.Calls, "call time: 6 intervals, once though the name came twice");
        Near(0, teams.Sound, "no sound for teams");
        Near(6, spotify.Sound, "sound behind the app in front");
        Near(6, Secs(st, "2026-12-02", "2026-12-02"), "totals unchanged");
        Eq(0, svc.GetCallsAndSound("2026-12-01", "2026-12-01").Count, "other days empty");
        svc.DeleteUsage("spotify.exe", null);
        Eq(1, svc.GetCallsAndSound(null, null).Count, "deleting an app deletes its sound time too");
    }
}
