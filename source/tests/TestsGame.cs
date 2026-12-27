using System;
using System.Collections.Generic;
using System.IO;
using TimeTracker;

/// <summary>The game tests: XP, quests, streaks, badges, the replay cache, rewards and the docs counts (Tests.cs has the harness and Main).</summary>
static partial class T
{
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

    /// <summary>Everything the game shows, as one string, to compare a resumed replay with a full one.</summary>
    static string GameFingerprint(GameState g)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(g.Xp).Append('|').Append(g.TodayXp).Append('|').Append(g.Level).Append('|').Append(g.TimeXp).Append('|').Append(g.QuestXp)
          .Append('|').Append(g.BadgeXp).Append('|').Append(g.FocusXp).Append('|').Append(g.StreakXp).Append('|').Append(g.Streak).Append('|')
          .Append(g.BestStreak).Append('|').Append(g.Freezes).Append('|').Append(g.FreezesUsed).Append('|').Append(g.QuestsDone).Append('\n');
        foreach (Quest q in g.Quests)
            sb.Append(q.Id).Append(' ').Append(q.Target.ToString("R", Fmt.Inv)).Append(' ').Append(q.Progress.ToString("R", Fmt.Inv)).Append(' ').Append(q.Done).Append('\n');
        foreach (var kv in new SortedDictionary<string, double>(g.AppTotals, StringComparer.Ordinal)) sb.Append(kv.Key).Append('=').Append(kv.Value.ToString("0.######", Fmt.Inv)).Append('\n');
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
        string readme = Path.Combine(source, "README.txt"), topReadme = Path.Combine(top, "README.txt"), claude = Path.Combine(top, "CLAUDE.md"),
            game = Path.Combine(Path.Combine(top, "docs"), "GAME.md");
        if (!File.Exists(readme)) { Console.WriteLine("(docs not found next to the tests: skipped)"); return; }
        string text = File.ReadAllText(readme);
        if (File.Exists(topReadme)) Check(text == File.ReadAllText(topReadme), "docs: source\\README.txt is an identical copy of README.txt");
        var m = System.Text.RegularExpressions.Regex.Match(text, @"(\d[\d,]*) badges in (\d+) families");
        Check(m.Success, "docs: README says how many badges there are");
        if (m.Success)
        {
            // the spicy badges are left out of the README on purpose (off unless turned on)
            Eq((Game.BadgeCount - Game.SpicyBadgeCount).ToString(), m.Groups[1].Value.Replace(",", ""), "docs: README's badge count matches the code (without the spicy ones)");
            Eq((Game.FamilyCount - Game.SpicyFamilyCount).ToString(), m.Groups[2].Value, "docs: README's family count matches the code (without the spicy ones)");
        }
        // what the phone view's page says is sent and what isn't is in the manual word for word
        string says = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");
        var unsaid = new List<string>();
        foreach (string[] card in new[] { Service.PhoneGets, Service.PhoneKeeps, new[] { Service.PhoneRelaySees } })
            foreach (string line in card) if (!says.Contains("- " + line)) unsaid.Add(line);
        if (File.Exists(topReadme)) Eq("", string.Join(" | ", unsaid.ToArray()), "docs: the privacy text says what the phone's page says");
        if (File.Exists(game))
        {
            var c = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(game), @"\((\d+) families, (\d+) badges, (\d+) secret");
            Check(c.Success, "docs: docs/GAME.md says how many badges there are");
            if (c.Success)
                Eq(Game.FamilyCount + "/" + Game.BadgeCount + "/" + Game.SecretFamilyCount, c.Groups[1].Value + "/" + c.Groups[2].Value + "/" + c.Groups[3].Value,
                   "docs: docs/GAME.md's families/badges/secret counts match the code");
        }
        // every source file is named in a file map (CLAUDE.md, or any docs\*.md: GAME.md for the game, DATA.md, TESTS.md), by name
        // or by a pattern like `Dialogs*.cs`
        string src = Path.Combine(source, "src"), docs = Path.Combine(top, "docs");
        if (File.Exists(claude) && File.Exists(game) && Directory.Exists(src))
        {
            string maps = File.ReadAllText(claude);
            foreach (string doc in Directory.GetFiles(docs, "*.md")) maps += File.ReadAllText(doc);
            var named = new List<string>();
            foreach (System.Text.RegularExpressions.Match t in System.Text.RegularExpressions.Regex.Matches(maps, @"`([A-Za-z0-9*]+\.cs)`"))
                named.Add(t.Groups[1].Value);
            foreach (string path in Directory.GetFiles(src, "*.cs"))
            {
                string name = Path.GetFileName(path);
                if (name == "AssemblyInfo.cs") continue;
                bool found = false;
                foreach (string n in named)
                {
                    int star = n.IndexOf('*');
                    if (star < 0 ? n == name
                                 : name.Length >= n.Length - 1 && name.StartsWith(n.Substring(0, star), StringComparison.Ordinal)
                                   && name.EndsWith(n.Substring(star + 1), StringComparison.Ordinal)) { found = true; break; }
                }
                Check(found, "docs: " + name + " is in the file map of CLAUDE.md or a docs\\*.md");
            }
        }
        // the web page: every file it names is there, every file there is used, and Download gives the newest release
        string site = Path.Combine(top, "site"), page = Path.Combine(site, "index.html");
        if (File.Exists(page))
        {
            string html = File.ReadAllText(page), used = html + File.ReadAllText(Path.Combine(site, "style.css"));
            var missing = new List<string>(); var unused = new List<string>();
            foreach (System.Text.RegularExpressions.Match t in System.Text.RegularExpressions.Regex.Matches(used, @"(?:src=""|href=""|url\()([\w./-]+\.\w+)"))
                if (!File.Exists(Path.Combine(site, t.Groups[1].Value))) missing.Add(t.Groups[1].Value);
            foreach (string path in Directory.GetFiles(site, "*.*", SearchOption.AllDirectories))
            {
                string name = path.Substring(site.Length + 1).Replace('\\', '/');
                if (name != "index.html" && name != ".nojekyll" && name != "fonts/OFL.txt" && !name.StartsWith("app/", StringComparison.Ordinal)
                    && !used.Contains(name)) unused.Add(name);   // app/ is the phone's page: phone\test looks at that one
            }
            Eq("", string.Join(", ", missing.ToArray()), "site: every picture, font and script the page names is there");
            Eq("", string.Join(", ", unused.ToArray()), "site: no file the page doesn't use");
            int gets = System.Text.RegularExpressions.Regex.Matches(html, @"class=""btn[^""]* get""").Count;
            Check(gets >= 2 && gets == System.Text.RegularExpressions.Regex.Matches(html,
                  @"class=""btn[^""]* get"" href=""https://github\.com/ManassiaK/time-tracker/releases/latest/download/TimeTrackerSetup\.exe""").Count,
                  "site: every Download button gives the newest release's setup");
        }
        // UI rule (CLAUDE.md): a control placed directly in the main window's _root is never hidden, or every row below it
        // shifts up. The UI tests check the states they visit (RootLayoutProblem); this catches code paths they don't reach.
        string mainForm = Path.Combine(src, "MainForm.cs");
        if (File.Exists(mainForm))
        {
            var children = new List<string>();
            foreach (System.Text.RegularExpressions.Match t in System.Text.RegularExpressions.Regex.Matches(
                         File.ReadAllText(mainForm), @"\broot\.Controls\.Add\((_?\w+)\)"))
                children.Add(t.Groups[1].Value);
            Check(children.Contains("_list") && children.Contains("_timeline"), "code: the main window's rows are found in MainForm.cs");
            var hidden = new List<string>();
            foreach (string path in Directory.GetFiles(src, "*.cs"))
            {
                string file = Path.GetFileName(path);
                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    string code = lines[i];
                    int comment = code.IndexOf("//", StringComparison.Ordinal);
                    if (comment >= 0) code = code.Substring(0, comment);
                    foreach (string c in children)
                    {
                        if (!c.StartsWith("_") && file != "MainForm.cs") continue;   // a local of Build: only there
                        if (System.Text.RegularExpressions.Regex.IsMatch(code, @"(?<![\w.])" + c + @"\.Visible\s*=(?!=)"))
                            hidden.Add(file + ":" + (i + 1) + " " + c);
                    }
                }
            }
            Check(hidden.Count == 0, "code: no control placed directly in the main window's _root is hidden (size its row to 0 instead): " + string.Join(", ", hidden.ToArray()));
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
        st.AddFocus(new FocusRecord { Start = new DateTime(2026, 10, 1, 1, 0, 0), Minutes = 25, Focused = 1500, Completed = true });
        a = GameFingerprint(svc.GetGame());
        Eq(fresh(), a, "resume: a session at 1 AM on October 1 belongs to September 30");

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

        // in the background (the app's choice): the earlier result shows until the new one is in, which equals a full replay
        var bg = new Service(st, MakeTracker(st), () => now) { ReplayInBackground = true };
        string before = GameFingerprint(bg.GetGame());
        Check(!bg.GameReplaying, "background: the first look is synchronous (nothing to show before it)");
        Eq(fresh(), before, "background: and matches a full replay");
        st.SetCategory("chrome.exe", "Browsing");
        Eq(before, GameFingerprint(bg.GetGame()), "background: a category change shows the earlier result at once");
        Check(bg.WaitForGameReplay(30000), "background: the replay finishes");
        Check(!bg.GameReplaying, "background: and says so");
        a = GameFingerprint(bg.GetGame());
        Eq(0, bg.GameDaysReplayed, "background: its result is the cache: nothing replayed after it");
        Eq(fresh(), a, "background: the new result matches a full replay");
        Check(a != before, "background: and differs from the one before the change");

        // a past day edited while the worker runs: resumed from its month afterwards, like any change
        object storeLock = typeof(UsageStore).GetField("_lock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(st);
        st.SetCategory("chrome.exe", "Work");
        lock (storeLock)   // the worker waits for the data until the edit is in
        {
            bg.GetGame();
            WorkDay(st, Fmt.Iso(new DateTime(2026, 5, 20)), 11);
            st.AddUsage(Fmt.Iso(now), 10, "code.exe", "", 60);
        }
        Check(bg.WaitForGameReplay(30000), "background: the second replay finishes");
        a = GameFingerprint(bg.GetGame());
        Eq(fresh(), a, "background: an edit made during the replay is still counted");

        // the first replay after start: the window's refresh (GetGameIfCounted) doesn't wait for a long history
        int told = 0;
        var boot = new Service(st, MakeTracker(st), () => now) { ReplayInBackground = true, FirstReplayWaitMs = 0 };
        boot.GameReplayed += () => System.Threading.Interlocked.Increment(ref told);
        GameState soon;
        lock (storeLock)   // the worker can't get at the data meanwhile: a look that waited for it would never return
        {
            soon = boot.GetGameIfCounted();
            Check(soon == null && boot.GameReplaying, "start: the window's first look returns at once, the replay running");
        }
        Eq(fresh(), GameFingerprint(boot.GetGame()), "start: any other caller waits for the replay and gets the whole game");
        Check(boot.WaitForGameReplay(30000) && !boot.GameReplaying, "start: the replay finishes");
        Eq(1, told, "start: and says so once");
        soon = boot.GetGameIfCounted();
        Check(soon != null && GameFingerprint(soon) == fresh(), "start: the window's next look has it");
        Eq(0, boot.GameDaysReplayed, "start: from the cache: nothing replayed again");

        // a short history (here: given the time) is counted before the first look returns: the window opens with the game
        var quick = new Service(st, MakeTracker(st), () => now) { ReplayInBackground = true, FirstReplayWaitMs = 30000 };
        soon = quick.GetGameIfCounted();
        Check(soon != null && GameFingerprint(soon) == fresh(), "start: a history counted in time is there at the first look");

        // without the worker (tests, tools, pictures) the window's look is GetGame
        var plain = new Service(st, MakeTracker(st), () => now);
        soon = plain.GetGameIfCounted();
        Check(soon != null && !plain.GameReplaying && GameFingerprint(soon) == fresh(), "start: with no worker the first look replays on the spot");

        // the first day of use: there is no day to replay, and saying so once is enough (the window looks again each time it is
        // told: replaying nothing over and over kept a new user's processor busy all day)
        var stNew = new UsageStore(NewDir());
        var firstDay = new Service(stNew, MakeTracker(stNew), () => now) { ReplayInBackground = true, FirstReplayWaitMs = 30000 };
        int again = 0;
        firstDay.GameReplayed += () => System.Threading.Interlocked.Increment(ref again);
        for (int i = 0; i < 5; i++)
        {
            Check(firstDay.GetGameIfCounted() != null && firstDay.WaitForGameReplay(30000), "first day: the game is there, look " + i);
            stNew.AddUsage(Fmt.Iso(now), 10, "code.exe", "", 60);
        }
        Eq(1, again, "first day: one replay, not one for every look");
        now = now.AddDays(1);
        firstDay.GetGame();
        Check(firstDay.WaitForGameReplay(30000), "first day: the next morning it is replayed");
        Eq(GameFingerprint(new Service(stNew, MakeTracker(stNew), () => now).GetGame()), GameFingerprint(firstDay.GetGame()), "first day: and counts");
    }

    /// <summary>The round 3 and 4 badges: window-title flags, more keys, timeline facts, odd dates, setup and badges about badges.</summary>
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
        Check(B("gotcha|1").Art == "gotcha.decoy" && B("dedicated|1").Art == "dedicated", "a badge's picture is its family's, a prank's its decoy's until it's earned");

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
        Eq("gotcha", B("gotcha|1").Art, "earned, the prank shows its own picture");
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
        Eq(lastLook, (int)B("couturier|1").Target, "Couturier waits for the last colour or frame");
        Eq(100, (int)B("wardrobe|1").Target, "Wardrobe stays at level 100, so nobody loses it");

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

    /// <summary>The top tiers added on 2026-12-27: the day that reaches one earns it, a day that just misses doesn't.</summary>
    static void TestTopTiers()
    {
        var st = new UsageStore(NewDir());
        st.EditSettings(x => x.InputStats = true);
        var svc = Svc(st, new DateTime(2026, 11, 20));
        GameState g = null;
        Func<string, Badge> top = family => g.Badges.FindLast(b => b.Family == family);
        Action<string, string, int> just = (day, exe, secs) => { for (int h = 0; h * 3600 < secs; h++) st.AddUsage(day, 5 + h, exe, "", Math.Min(3600, secs - h * 3600)); };
        just("2026-11-09", "a.exe", 15 * 3600 - 60);
        just("2026-11-10", "a.exe", 15 * 3600);
        st.AddStat("2026-11-09", "in.keys", 59999);
        st.AddStat("2026-11-10", "in.keys", 60000);
        for (int day = 9; day <= 10; day++)   // one switch short of the goal, then exactly it
            for (int i = 0; i < 3072 + day - 9; i++) st.AddSegment("2026-11-" + day.ToString("00"), i % 2 == 0 ? "a.exe" : "b.exe", 5 * 3600 + i * 10, 5 * 3600 + i * 10 + 10);
        for (char c = 'a'; c < 'z'; c++) st.AddUsage("2026-11-11", 9, c + ".exe", "", 300);
        st.AddUsage("2026-11-12", 9, "z.exe", "", 300);
        g = svc.GetGame();
        Eq("2026-11-10", top("bigday").EarnedDay, "Big Day: 15 hours, not a minute less");
        Eq("2026-11-10", top("kbwarrior").EarnedDay, "Keyboard Warrior: 60,000 keys in a day, not 59,999");
        Eq("2026-11-10", top("juggler").EarnedDay, "Juggler: 3,072 switches in a day, not 3,071");
        Eq("2026-11-12", top("apphabet").EarnedDay, "App-habet: all 26 letters, the last one a day later");
        Check(top("apphabet").Text.Contains("A to Z"), "App-habet's last tier says A to Z: " + top("apphabet").Text);
        foreach (string family in new[] { "bigday", "kbwarrior", "juggler", "apphabet", "olympian" })
            Eq("Master", top(family).TierName, family + " goes up to master");

        // XP Olympian: a week of long Work days gets there, a week of ordinary ones doesn't
        Func<double, Badge> olympian = hours =>
        {
            var s = new UsageStore(NewDir());
            for (int i = 0; i < 7; i++) WorkDay(s, Fmt.Iso(new DateTime(2026, 11, 9).AddDays(i)), hours);
            return Svc(s, new DateTime(2026, 11, 16)).GetGame().Badges.FindLast(b => b.Family == "olympian");
        };
        Check(olympian(14).Earned, "XP Olympian: 12,500 XP in a week of 14-hour Work days");
        Check(!olympian(5).Earned, "XP Olympian: not in a week of 5-hour days");

        // Quest Tourist's last tier is every kind of quest there is: a quest taken out of the book would leave it out of reach
        var kinds = new HashSet<string>();
        for (int i = 0; i < 400; i++)
            foreach (Quest q in Game.QuestsFor(new DayFacts { NewQuests = true, Day = Fmt.Iso(new DateTime(2026, 12, 21).AddDays(i)) }, true, true, true, true, null)) kinds.Add(q.Id);
        Eq(kinds.Count, (int)top("questtourist").Target, "Quest Tourist's last tier: every kind of quest");
    }

    // ------------------------------------------------------------------ level rewards (CoreRewards.cs)
    static Badge MadeBadge(string family, int index, int tier, string section, string earned)
    {
        return new Badge { Id = family + "|" + index, Family = family, Name = Fmt.TitleCase(family), Text = family + " goal " + index, Glyph = "star", Section = section, Tier = tier, Target = index, Xp = Game.TierXp[tier], EarnedDay = earned };
    }

    static void TestBadgeNews()
    {
        // what the notification and the card say about a badge, and the badges earned last (CoreGameNews.cs)
        DateTime today = new DateTime(2026, 12, 15);
        Eq("Today", Game.WhenText("2026-12-15", today), "a badge from today");
        Eq("Yesterday", Game.WhenText("2026-12-14", today), "from yesterday");
        Eq("6 days ago", Game.WhenText("2026-12-09", today), "from this week");
        Eq(Fmt.ShortDay(new DateTime(2026, 12, 8)), Game.WhenText("2026-12-08", today), "older: the day");
        Check(Game.WhenText("2025-12-08", today).Contains("2025") && Game.WhenText(null, today) == "", "another year says so; no day, no text");

        var all = new List<Badge>
        {
            MadeBadge("runner", 1, 1, "Time", "2026-11-01"), MadeBadge("runner", 2, 2, "Time", "2026-11-22"), MadeBadge("runner", 3, 3, "Time", "2026-12-15"), MadeBadge("runner", 4, 4, "Time", null),
            MadeBadge("reader", 1, 1, "Apps & web", "2026-12-14"), MadeBadge("reader", 2, 2, "Apps & web", "2026-12-14"),
            MadeBadge("oneoff", 1, Game.SpecialTier, "Time", "2026-12-14"),
            MadeBadge("hush", 1, Game.SpecialTier, "Secret", "2026-12-02"), MadeBadge("hush2", 1, Game.SpecialTier, "Secret", null),
            MadeBadge("setup", 1, Game.SpecialTier, "Setup", "2026-12-15"), MadeBadge("locked", 1, 1, "Time", null),
        };
        all[7].Secret = all[8].Secret = true;
        all[9].NoDate = true;
        Func<List<Badge>, string> ids = l => string.Join(" ", l.ConvertAll(b => b.Id).ToArray());
        Eq("runner|3 oneoff|1 reader|2 hush|1", ids(Game.RecentBadges(all, 8)), "recent: newest first, then the better tier, one per family, none from the setup");
        Eq("runner|3 oneoff|1", ids(Game.RecentBadges(all, 2)), "recent: no more than asked for");
        Eq(0, Game.RecentBadges(new List<Badge>(), 5).Count, "recent: nothing earned yet");
        Eq(4, Game.EarnedInLast(all, 7, today), "every tier of the last 7 days counts");
        Eq(1, Game.EarnedInLast(all, 1, today), "one day = today");

        Func<Badge, string> story = b => string.Join(" | ", Game.BadgeEvent(b, all).Details.ToArray());
        GameEvent ev = Game.BadgeEvent(all[2], all);
        Check(ev.Kind == "badge" && ev.Title == "Badge unlocked: Runner (Gold)" && ev.Name == "Runner (Gold)" && ev.Text == "runner goal 3. +100 XP" && ev.Glyph == "star" && ev.Tier == 3, "a badge's news: " + ev.Title + " / " + ev.Text);
        Eq("Tier 3 of 4 · 23 days after Silver · your first Gold badge! | Next, Platinum: runner goal 4 | 8 of 11 badges · 4 of 6 in Time", story(all[2]), "its story: the tier, the wait, the next goal, the collection");
        Eq("Tier 2 of 2 | That was the last tier: Reader is complete! | 8 of 11 badges · 2 of 2 in Apps & web", story(all[5]), "the last tier, on the day of the one before");
        Eq("One-off badge: 2 of 2 earned | 8 of 11 badges · 4 of 6 in Time", story(all[6]), "a one-off has no next tier");
        Eq("Secret badge: 1 of 2 found | 8 of 11 badges", story(all[7]), "a secret one counts the secrets");
        all[3].IsTime = true; all[3].Target = 1000 * 3600;
        Check(story(all[3]).Contains("That's 41 days around the clock") && story(all[3]).Contains("9 of 11 badges"), "a long time in days; a badge not marked earned yet counts: " + story(all[3]));

        // the notification: the first event, the badge that came with a level-up, the others by name, then the details
        var level = new GameEvent { Kind = "level", Level = 5, Title = "Level up! You're level 5", Text = "90 XP to level 6." };
        Eq("runner goal 3. +100 XP\n" + string.Join("\n", ev.Details.ToArray()), Service.GameText(new List<GameEvent> { ev }), "one badge: its text and story");
        string both = Service.GameText(new List<GameEvent> { level, ev, Game.BadgeEvent(all[6], all) });
        Check(both.StartsWith("90 XP to level 6.\nBadge unlocked: Runner (Gold)\nrunner goal 3. +100 XP\nAlso: Oneoff\nTier 3 of 4"), "a level-up with badges: " + both);
        Eq("90 XP to level 6.", Service.GameText(new List<GameEvent> { level }), "a level-up alone");
        GameEvent many = Game.BadgesEvent(all.GetRange(0, 5).ConvertAll(b => Game.BadgeEvent(b, all)), all);
        Eq("many", many.Art, "several badges at once have a picture of their own");
        Check(many.Title == "5 badges unlocked!" && many.Text == "Runner (Bronze), Runner (Silver), Runner (Gold) and 2 more" && many.Tier == 4, "a big day in one: " + many.Text);
        Eq("+450 XP in all | 8 of 11 badges", string.Join(" | ", many.Details.ToArray()), "with its XP added up");

        // every real badge fits a notification (Windows cuts a title at 63 characters), in whole lines
        List<Badge> real = Svc(new UsageStore(NewDir()), today).GetGame().Badges;
        var tooLong = new List<string>();
        foreach (Badge b in real)
        {
            GameEvent e = Game.BadgeEvent(b, real);
            string text = Service.GameText(new List<GameEvent> { e });
            if (e.Title.Length > 63 || text.Length > Notice.MaxText || !text.Contains("\n" + e.Details[0])) tooLong.Add(b.Id);
        }
        Eq("", string.Join(", ", tooLong.ToArray()), "every badge's news fits a notification");
    }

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
        Eq(33, Game.Rewards.Length - Game.LookKinds.Length, "33 rewards beyond the defaults");

        // lookups
        Eq(5, Game.NextReward(1).Level, "the first reward comes at level 5");
        Eq(5, Game.NextReward(4).Level, "level 4: next at 5");
        Eq(10, Game.NextReward(5).Level, "level 5: next at 10");
        Eq(110, Game.NextReward(100).Level, "past 100 they go on: next at 110");
        Check(Game.NextReward(170) == null, "nothing after level 170");
        var b = Game.RewardsBetween(4, 10);
        Check(b.Count == 3 && b[0].Key == "teal" && b[1].Key == "bronze" && b[2].Key == "violet", "levels 5 to 10 unlock Lagoon, Bronze and Amethyst");
        Eq(0, Game.RewardsBetween(10, 11).Count, "nothing at level 11");
        Eq(3, Game.RewardsAt(25).Count, "three rewards at level 25");
        Eq(5, Game.RewardLevels()[0], "reward levels start at 5");
        Eq(170, Game.RewardLevels()[Game.RewardLevels().Count - 1], "and end at 170 (about 2 years for a regular user)");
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
        st2.EditSettings(x => x.QuestsFrom = "2999-01-01");   // the first book: its Work quests keep these Work-only days' streak going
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
        int gamesDays = 0; bool same = true, shape = true, measured = true, nonGamer = true, optional = true, brief = true;
        for (int i = 0; i < 120; i++)
        {
            facts.Day = Fmt.Iso(new DateTime(2026, 1, 1).AddDays(i));
            var q = Game.QuestsFor(facts, true, true, true);
            var again = Game.QuestsFor(facts, true, true, true);
            for (int k = 0; k < q.Count; k++) if (q[k].Id != again[k].Id) same = false;
            if (q.Count != 3 || !(q[0].Id.StartsWith("work") || q[0].Id == "deep45" || q[0].Id == "morning")) shape = false;
            foreach (Quest x in q) { seen.Add(x.Id); if (string.IsNullOrEmpty(x.Short) || x.Short.Length > 16) brief = false; if (!expect.ContainsKey(x.Id) || Math.Abs(expect[x.Id] - x.Progress) > 1e-6) measured = false; }
            if (q[1].Id == "games1h") gamesDays++;
            foreach (Quest x in Game.QuestsFor(facts, false, true, true)) if (x.Id == "games1h") nonGamer = false;
            foreach (Quest x in Game.QuestsFor(facts, true, false, false)) if (x.Id == "sites5" || x.Id == "keys") optional = false;
        }
        Check(same, "the same day always gets the same quests");
        Check(shape, "three quests, the first a Work quest");
        Check(measured, "each quest measures the right thing");
        Check(brief, "each has a short name that fits its box on Progress");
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
        st3.AddUsage("2026-11-08", 12, "notepad.exe", "", 120);   // Nov 8: at the PC, no quest done
        WorkDay(st3, "2026-11-09", 4);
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
        today3 = new DateTime(2026, 11, 13);   // Nov 11 and 12 with the PC off
        g = svc3.GetGame();
        Eq(9, g.Streak, "days with the PC off pause the streak");
        Eq(1, g.FreezesUsed, "and use no freeze");
        st3.AddUsage("2026-11-12", 12, "notepad.exe", "", 120);   // at the PC with no quest done, no freeze left
        g = svc3.GetGame();
        Eq(0, g.Streak, "a day at the PC with no quest and no freeze breaks the streak");
        Eq(9, g.BestStreak, "the best streak stays");

        // back after days with the PC off: the streak goes on, and three or more of them earn a badge
        var stL = new UsageStore(NewDir());
        var svcL = Svc(stL, new DateTime(2026, 11, 20));
        foreach (int d5 in new[] { 1, 2, 3, 6, 7 }) WorkDay(stL, "2026-11-" + d5.ToString("00"), 4);   // Nov 4-5 off: only two days
        g = svcL.GetGame();
        Badge left = g.Badges.Find(b => b.Id == "leftoff|1");
        Check(left != null && !left.Earned, "two days off are not enough for Right Where You Left Off");
        WorkDay(stL, "2026-11-11", 4);   // Nov 8-10 off
        stL.AddStat("2026-11-11", StatKeys.Of(StatKeys.Screen, "discord.exe"), 7200);
        stL.AddStat("2026-11-11", StatKeys.Of(StatKeys.Screen, "chrome.exe"), 99 * 3600.0);
        stL.AddStat("2026-11-11", StatKeys.Of(StatKeys.Call, "teams.exe"), 1800);
        stL.AddStat("2026-11-11", StatKeys.Of(StatKeys.Sound, "spotify.exe"), 3600);
        g = svcL.GetGame();
        left = g.Badges.Find(b => b.Id == "leftoff|1");
        Check(left.EarnedDay == "2026-11-11", "Right Where You Left Off: back after three days off with the streak alive");
        Near(4 * 3600, g.Badges.Find(b => b.Id == "dual|1").Progress, "Dual Wielder: other-screen time, never more than the day itself");
        Near(1800, g.Badges.Find(b => b.Id == "onair|1").Progress, "On Air counts call time");
        Near(3600, g.Badges.Find(b => b.Id == "bgmusic|1").Progress, "Background Music counts sound behind another app");
        var stN = new UsageStore(NewDir());
        var svcN = Svc(stN, new DateTime(2026, 11, 20));
        WorkDay(stN, "2026-11-10", 4);
        Check(!svcN.GetGame().Badges.Find(b => b.Id == "leftoff|1").Earned, "a first day is not a comeback");

        // the 2026-12-04 round: idle time, a day of background sound, weekday badges, two special days, the export flag
        var stR = new UsageStore(NewDir());
        var svcR = Svc(stR, new DateTime(2026, 12, 1));
        string tue = "2026-11-24", thu = "2026-11-26", fri = "2026-11-27", sat = "2026-11-28";
        stR.AddUsage(tue, 9, "code.exe", "", 3600); stR.AddSegment(tue, "code.exe", 9 * 3600, 12 * 3600);       // 9 to 12, lunch, 1 to 3
        stR.AddUsage(tue, 13, "code.exe", "", 3600); stR.AddSegment(tue, "code.exe", 13 * 3600, 15 * 3600);
        WorkDay(stR, thu, 4);                                                                                      // 9 to 1: done well before 6 PM
        stR.AddStat(thu, StatKeys.On, 10 * 3600.0);                                                                // on for 10 hours, used for 4
        stR.AddStat(thu, StatKeys.Of(StatKeys.Sound, "spotify.exe"), 4 * 3600.0);
        WorkDay(stR, fri, 2);
        stR.AddStat(fri, StatKeys.Of(StatKeys.Site, "chrome.exe", "Amazon"), 900);
        stR.AddUsage(sat, 9, "vlc.exe", "", 2400); stR.AddSegment(sat, "vlc.exe", 9 * 3600, 9 * 3600 + 2400);
        stR.AddUsage("2026-08-08", 10, "chrome.exe", "", 600);
        stR.AddStat("2026-08-08", StatKeys.Of(StatKeys.TitleFlag, "chrome.exe", "cat"), 300);
        g = svcR.GetGame();
        Func<string, Badge> R = id => g.Badges.Find(b => b.Id == id);
        Near(6 * 3600, R("screensaver|1").Progress, "Screensaver: the time the PC was on beyond the time it was used");
        Check(R("soundtrack|1").EarnedDay == thu, "Soundtrack: four hours of background sound in a day");
        Eq(1, (int)R("tacotuesday|1").Progress, "Taco Tuesday: a lunch break on a Tuesday");
        Eq(1, (int)R("fridayeve|1").Progress, "Friday Eve: done by 6 PM on a Thursday");
        Eq(1, (int)R("cartoons|1").Progress, "Saturday Morning Cartoons: Entertainment before noon on a Saturday");
        Check(R("catday|1").EarnedDay == "2026-08-08", "International Cat Day: a cat video on August 8");
        Check(R("blackfriday|1").EarnedDay == fri, "Black Friday: shopping sites on the Friday after the fourth Thursday of November");
        Check(!R("papertrail|1").Earned, "Paper Trail waits for an export");
        svcR.NoteExported();
        g = svcR.GetGame();
        Check(R("papertrail|1").Earned, "Paper Trail: exported a CSV");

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
        int hiddenHere = (TimeZoneInfo.Local.SupportsDaylightSavingTime ? 0 : 1)   // Daylight Saver is left out where the clocks never change
                       + Game.SpicyBadgeCount;                                     // and the spicy badges until there is some (TestSpicy)
        Eq(Game.BadgeCount - hiddenHere, g.Badges.Count, "every badge is listed");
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
        Check(evs.TrueForAll(e => e.Kind == "level" || e.Details.Count >= 2 && e.Glyph != null), "each badge's news has its story and its icon");
        Eq(0, svc7.NewGameEvents().Count, "and only once");
        svc7.ClearAll();
        Eq(0, st7.GetSettings().GameLevel, "clearing all data starts the game over, quietly");

        var st8 = new UsageStore(NewDir());
        st8.EditSettings(x => x.QuestsFrom = "2999-01-01");   // with the new book Work Quest Master isn't listed (TestQuests)
        var svc8 = Svc(st8, new DateTime(2026, 11, 5));
        var allBadges = svc8.GetGame().Badges;
        Eq(Game.BadgeCount - (TimeZoneInfo.Local.SupportsDaylightSavingTime ? 0 : 1) - Game.SpicyBadgeCount, allBadges.Count, "every badge with key counting on");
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
        Func<List<Badge>, string> names = l => string.Join(" ", l.ConvertAll(b => b.Id).ToArray());
        Eq(names(Game.RecentBadges(g.Badges, 3)), names(card.Recent), "the three newest badges too");
        Eq(new DateTime(2026, 11, 23), card.Today, "told from today");
        var few = new GameState { Level = 2 };
        few.Badges.Add(MadeBadge("runner", 1, 1, "Time", "2026-11-20"));
        few.Badges.Add(MadeBadge("reader", 1, 2, "Time", "2026-11-22"));
        card = svc10.GetPlayerCard(few);
        Eq("reader|1 runner|1", names(card.Showcase), "two badges: both are the highest");
        Eq(0, card.Recent.Count, "and they are not listed twice");
        for (int i = 0; i < 3; i++) few.Badges.Add(MadeBadge("abc".Substring(i, 1), 1, 3, "Time", "2026-11-0" + (i + 1)));
        card = svc10.GetPlayerCard(few);
        Eq("c|1 b|1 a|1", names(card.Showcase), "better badges take the first row");
        Eq("reader|1 runner|1 c|1", names(card.Recent), "the newest row is by day, whatever the tier");
        st10.SetCategory("code.exe", "Games");
        Check(svc10.GetPlayerCard(svc10.GetGame()).Title.EndsWith(" Gamer"), "a gamer's title");
        Eq("Rookie Newcomer", Svc(new UsageStore(NewDir()), new DateTime(2026, 11, 23)).GetPlayerCard(new GameState { Level = 1 }).Title, "little data: a newcomer");
    }
}
