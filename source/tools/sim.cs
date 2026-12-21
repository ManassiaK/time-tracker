using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TimeTracker;

/// <summary>Badge pacing: writes years of made-up history for three personas (Regular ~8 h a day, Heavy, Light) into temp
/// stores and asks the real game (Service.GetGame) when each badge would be earned. The pacing rule: for a Regular user the
/// tier below the top takes about a year and the top about two (calendar facts are exempt).
/// Usage: sim.exe outDir [years=5] [seeds=2] [family,family...]</summary>
static class Sim
{
    static readonly char Sep = UsageStore.Sep;

    sealed class Persona
    {
        public string Name;
        public double UseWeekday = 0.97, UseWeekend = 0.85;
        public double WorkHoursWeekday, WorkHoursWeekend, WorkWeekendChance;
        public double GameWeekday, GameWeekdayChance, GameWeekend, GameWeekendChance;
        public double BrowseHours, SocialHours, EntHours;
        public double StartHour, LateChance, VeryLateChance, EarlyChance;
        public double FocusChance, KeysPerWorkHour, KeysPerOtherHour;
        public double NewSitesPerHour, NewDocsPerWeek, NewGamesPerYear, NewAppsPerYear;
        public double LunchChance;
    }

    static readonly string[] WorkApps = { "code.exe", "windowsterminal.exe", "excel.exe", "winword.exe", "figma.exe", "notion.exe" };
    static readonly double[] WorkMix = { 0.5, 0.15, 0.08, 0.07, 0.05, 0.15 };

    static Random rnd;
    static UsageStore st;
    static Dictionary<string, double> usage;   // "hour|exe" -> secs for the current day
    static List<string> games = new List<string>();
    static List<string> favGames = new List<string>();
    static List<string> sitePool = new List<string>();
    static int siteCounter, docCounter, gameCounter, appCounter;
    static List<string> docs = new List<string>();
    static List<string> extraApps = new List<string>();

    static double N(double mean, double sd) { double u1 = 1 - rnd.NextDouble(), u2 = rnd.NextDouble(); return mean + sd * Math.Sqrt(-2 * Math.Log(u1)) * Math.Sin(2 * Math.PI * u2); }
    static double Pos(double mean, double sd) { return Math.Max(0, N(mean, sd)); }
    static bool P(double p) { return rnd.NextDouble() < p; }
    static string Pick(string[] a, double[] w) { double x = rnd.NextDouble() * w.Sum(); for (int i = 0; i < a.Length; i++) { x -= w[i]; if (x <= 0) return a[i]; } return a[a.Length - 1]; }

    static void Seg(string day, string exe, double a, double b)
    {
        if (b - a < 1) return;
        st.AddSegment(day, exe, a, b);
        double t = a;
        while (t < b)
        {
            double next = Math.Min(b, (Math.Floor(t / 3600) + 1) * 3600);
            int hour = ((int)Math.Floor(t / 3600)) % 24;
            string k = hour + "|" + exe; double c; usage.TryGetValue(k, out c); usage[k] = c + (next - t);
            t = next;
        }
    }

    /// <summary>A block of activity of one kind, broken into realistic app switches. Returns its end.</summary>
    static double Block(string day, string kind, double start, double secs)
    {
        double t = start, end = start + secs;
        string last = null;
        while (t < end)
        {
            string exe; double len;
            switch (kind)
            {
                case "work":
                    exe = P(0.12) ? "chrome.exe" : P(0.08) ? "discord.exe" : P(0.03) && extraApps.Count > 0 ? extraApps[rnd.Next(extraApps.Count)] : Pick(WorkApps, WorkMix);
                    len = Math.Min(1800, 20 + -Math.Log(1 - rnd.NextDouble()) * 160); break;
                case "browse": exe = P(0.85) ? "chrome.exe" : P(0.5) ? "discord.exe" : "explorer.exe"; len = 15 + -Math.Log(1 - rnd.NextDouble()) * 200; break;
                case "social": exe = P(0.8) ? "discord.exe" : "chrome.exe"; len = 15 + -Math.Log(1 - rnd.NextDouble()) * 180; break;
                case "ent": exe = P(0.6) ? "vlc.exe" : P(0.5) ? "spotify.exe" : "chrome.exe"; len = 120 + -Math.Log(1 - rnd.NextDouble()) * 900; break;
                default:   // a game session: mostly one game, a few alt-tabs
                    exe = kind; len = P(0.85) ? 300 + -Math.Log(1 - rnd.NextDouble()) * 1800 : 10 + rnd.NextDouble() * 60;
                    if (len < 100) exe = P(0.6) ? "discord.exe" : "chrome.exe";
                    break;
            }
            if (exe == last && kind != "work" && !kind.EndsWith(".exe")) exe = "explorer.exe";
            double b = Math.Min(end, t + len);
            Seg(day, exe, t, b);
            // tiny hops to the shell / task bar between some switches
            t = b;
            if (P(0.08) && t < end) { Seg(day, "explorer.exe", t, t + 3 + rnd.Next(10)); t += 4 + rnd.Next(10); }
            last = exe;
        }
        return end;
    }

    static void SiteStats(string day, double browseSecs)
    {
        // a few favourites take most of the time; new sites keep showing up
        string[] favs = { "YouTube", "Reddit", "GitHub", "Stack Overflow", "Google", "Gmail", "Twitch", "Amazon", "ChatGPT", "Wikipedia", "X", "Netflix" };
        double hours = browseSecs / 3600;
        int newSites = (int)Math.Round(Pos(cur.NewSitesPerHour * hours, 0.7));
        for (int i = 0; i < newSites; i++) sitePool.Add("site" + (++siteCounter) + ".com");
        double left = browseSecs;
        int nfav = 3 + rnd.Next(5);
        for (int i = 0; i < nfav && left > 0; i++)
        {
            string s = favs[rnd.Next(favs.Length)];
            double v = Math.Min(left, left * (0.2 + rnd.NextDouble() * 0.3));
            if (s == "Wikipedia") v = Math.Min(v, P(0.05) ? 3700 : 400);
            st.AddStat(day, "site" + Sep + "chrome.exe" + Sep + s, v); left -= v;
        }
        // revisit some of the long tail, and the new ones
        int tail = Math.Min(sitePool.Count, 2 + rnd.Next(6));
        for (int i = 0; i < tail; i++) st.AddStat(day, "site" + Sep + "chrome.exe" + Sep + sitePool[rnd.Next(sitePool.Count)], 60 + rnd.Next(400));
        for (int i = Math.Max(0, sitePool.Count - newSites); i < sitePool.Count; i++) st.AddStat(day, "site" + Sep + "chrome.exe" + Sep + sitePool[i], 60 + rnd.Next(600));
    }

    static void DocStats(string day, double workSecs)
    {
        if (workSecs < 1800) return;
        if (P(cur.NewDocsPerWeek / 5.0)) docs.Add("doc" + (++docCounter) + ".docx");
        if (docs.Count == 0) docs.Add("doc" + (++docCounter) + ".docx");
        int n = 1 + rnd.Next(3);
        for (int i = 0; i < n; i++)
        {
            // recent documents more likely
            int idx = Math.Max(0, docs.Count - 1 - (int)Math.Abs(N(0, 3)));
            st.AddStat(day, "doc" + Sep + "code.exe" + Sep + docs[idx], 600 + rnd.Next(5000));
        }
    }

    static void Input(string day, double workSecs, double otherSecs)
    {
        double keys = Pos(cur.KeysPerWorkHour * workSecs / 3600 + cur.KeysPerOtherHour * otherSecs / 3600, 800);
        double hours = (workSecs + otherSecs) / 3600;
        st.AddStat(day, "in.keys", Math.Round(keys));
        st.AddStat(day, "in.lc", Math.Round(Pos(550 * hours, 100)));
        st.AddStat(day, "in.rc", Math.Round(Pos(25 * hours, 10)));
        st.AddStat(day, "in.mc", Math.Round(Pos(2 * hours, 2)));
        st.AddStat(day, "in.scroll", Math.Round(Pos(1600 * hours, 400)));
        st.AddStat(day, "in.mm", Math.Round(Pos(200000 * hours, 40000)));   // 20 m of mouse travel an hour
        Action<int, double> vk = (code, share) => st.AddStat(day, "in.vk" + Sep + code, Math.Round(keys * share));
        vk(8, 0.059); vk(9, 0.0015); vk(13, 0.007); vk(160, 0.019); vk(27, 0.0024); vk(32, 0.158); vk(116, 0.0015);
        if (keys > 1500) for (int c = 65; c <= 90; c++) vk(c, 0.02);
        vk(162, 0.02); vk(164, 0.005); vk(91, 0.0005);
        for (int c = 37; c <= 40; c++) vk(c, 0.004);
        for (int c = 96; c <= 105; c++) vk(c, 0.0003);
        if (P(0.6)) st.AddStat(day, "in.vk" + Sep + "44", 1 + rnd.Next(2));
    }

    static Persona cur;

    static void Day(DateTime d)
    {
        string day = Fmt.Iso(d);
        bool weekend = d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday;
        bool vacation = d.DayOfYear % 120 < 6;   // a couple of breaks a year
        if (!P(weekend || vacation ? cur.UseWeekend : cur.UseWeekday)) return;
        usage = new Dictionary<string, double>();
        double t = (P(cur.EarlyChance) ? 6.3 : N(weekend ? cur.StartHour + 1.5 : cur.StartHour, 0.6)) * 3600;
        double work = 0, other = 0, browse = 0;
        Func<string, double, double> run = (kind, secs) => { double s0 = t; t = Block(day, kind, t, secs); if (kind == "work") work += secs; else other += secs; if (kind == "browse") browse += secs; return t; };

        double workH = weekend || vacation ? (P(cur.WorkWeekendChance) ? Pos(cur.WorkHoursWeekend, 0.8) : 0) : Pos(cur.WorkHoursWeekday, 1.2);
        // morning work, lunch, afternoon work with short breaks
        if (workH > 0)
        {
            double am = workH * 0.45;
            run("work", am * 3600);
            if (P(0.5)) run("browse", 600 + rnd.Next(900));
            double lunchAt = Math.Max(t, 12 * 3600 + rnd.Next(3600));
            t = P(cur.LunchChance) ? lunchAt + 1800 + rnd.Next(2400) : t + 300 + rnd.Next(400);
            double pm = workH - am;
            int pieces = 2 + rnd.Next(3);
            for (int i = 0; i < pieces; i++) { run("work", pm * 3600 / pieces); t += 300 + rnd.Next(800); }
        }
        else run("browse", Pos(cur.BrowseHours, 0.5) * 1800);
        // evening
        double gameH = weekend || vacation ? (P(cur.GameWeekendChance) ? Pos(cur.GameWeekend, 1.2) : 0) : (P(cur.GameWeekdayChance) ? Pos(cur.GameWeekday, 0.8) : 0);
        t = Math.Max(t, (weekend ? 13 : 18.5) * 3600 + rnd.Next(3600));
        run("browse", Pos(cur.BrowseHours, 0.5) * 3600);
        run("social", Pos(cur.SocialHours, 0.3) * 3600);
        if (gameH > 0.2)
        {
            if (P(cur.NewGamesPerYear / 365.0) || games.Count == 0) { string g = "game" + (++gameCounter) + ".exe"; games.Add(g); st.SetCategory(g, "Games"); favGames.Add(g); if (favGames.Count > 3) favGames.RemoveAt(0); }
            int sessions = P(0.25) ? 2 : 1;
            for (int i = 0; i < sessions; i++)
            {
                string g = P(0.08) ? games[rnd.Next(games.Count)] : favGames[rnd.Next(favGames.Count)];
                run(g, gameH * 3600 / sessions);
                t += 120 + rnd.Next(600);
            }
        }
        run("ent", Pos(cur.EntHours, 0.4) * 3600);
        if (P(cur.LateChance)) { t = Math.Max(t, 23.5 * 3600); run(P(0.5) && games.Count > 0 ? favGames[rnd.Next(favGames.Count)] : "browse", (0.6 + rnd.NextDouble()) * 3600); }
        if (P(cur.VeryLateChance)) { t = Math.Max(t, 26 * 3600); run(P(0.3) ? "work" : "browse", (0.5 + rnd.NextDouble() * 1.5) * 3600); }
        if (P(cur.NewAppsPerYear / 365.0)) { string a = "tool" + (++appCounter) + ".exe"; extraApps.Add(a); st.SetCategory(a, "Other"); }
        foreach (var kv in usage)
        {
            string[] p = kv.Key.Split('|');
            st.AddUsage(day, int.Parse(p[0]), p[1], "", kv.Value);
        }
        if (browse > 0) SiteStats(day, browse);
        if (P(0.15)) st.AddUsage(day, 11, "calculatorapp.exe", "", 30 + rnd.Next(120));
        if (P(0.5)) st.AddUsage(day, 20, "timetracker.exe", "", 30 + rnd.Next(200));
        if (P(0.3)) st.AddStat(day, "site" + Sep + "chrome.exe" + Sep + "AccuWeather", 60 + rnd.Next(120));
        if (P(0.25)) st.AddStat(day, "site" + Sep + "chrome.exe" + Sep + "BBC News", 120 + rnd.Next(600));
        DocStats(day, work);
        Input(day, work, other);
        // focus sessions on work days
        if (work > 3 * 3600 && P(cur.FocusChance))
        {
            int n = 1 + (P(0.35) ? 1 : 0) + (P(0.1) ? 2 : 0);
            for (int i = 0; i < n; i++)
            {
                int mins = P(0.75) ? 25 : P(0.6) ? 50 : 90;
                st.AddFocus(new FocusRecord { Start = d.Date.AddHours(9 + i * 1.5), Minutes = mins, Focused = mins * 60, Distracted = P(0.6) ? 0 : 120, Completed = P(0.9) });
            }
        }
    }

    static Dictionary<string, List<int>> RunPersona(Persona p, int seed, DateTime start, int years, out GameState g)
    {
        int[] levels;
        return RunPersona(p, seed, start, years, out g, out levels);
    }

    /// <summary>levels: the level at the end of each year (to pace the level rewards).</summary>
    static Dictionary<string, List<int>> RunPersona(Persona p, int seed, DateTime start, int years, out GameState g, out int[] levels)
    {
        cur = p; rnd = new Random(seed);
        games.Clear(); favGames.Clear(); sitePool.Clear(); docs.Clear(); extraApps.Clear();
        siteCounter = docCounter = gameCounter = appCounter = 0;
        string dir = Path.Combine(Path.GetTempPath(), "tt-badgesim-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(dir);
        st = new UsageStore(dir);
        st.SetTrackTitles(true);
        st.EditSettings(x => x.QuestsFrom = Fmt.Iso(start));   // the 2026-12 quests from the first day: they are the ones to pace
        string[] cats = { "code.exe|Work", "windowsterminal.exe|Work", "excel.exe|Work", "winword.exe|Work", "figma.exe|Work", "notion.exe|Work",
                          "chrome.exe|Browsing", "discord.exe|Social", "vlc.exe|Entertainment", "spotify.exe|Entertainment", "explorer.exe|System" };
        foreach (string c in cats) { string[] x = c.Split('|'); st.SetCategory(x[0], x[1]); }
        DateTime end = start.AddYears(years);
        for (DateTime d = start; d < end; d = d.AddDays(1)) Day(d);
        var svc = new Service(st, new Tracker(st, () => null, q => null, 1.0), () => end);
        g = svc.GetGame();
        levels = new int[years];
        for (int y = 1; y <= years; y++)
        {
            DateTime at = start.AddYears(y).AddDays(-1);
            levels[y - 1] = y == years ? g.Level : new Service(st, new Tracker(st, () => null, q => null, 1.0), () => at).GetGame().Level;
        }
        var res = new Dictionary<string, List<int>>();
        foreach (Badge b in g.Badges)
        {
            int days = b.EarnedDay == null ? -1 : (int)(DateTime.ParseExact(b.EarnedDay, "yyyy-MM-dd", null) - start).TotalDays + 1;
            res[b.Id] = new List<int> { days };
        }
        try { Directory.Delete(dir, true); } catch { }
        return res;
    }

    static Persona[] Personas()
    {
        return new[]
        {
            new Persona { Name = "Regular", WorkHoursWeekday = 6.5, WorkHoursWeekend = 1.5, WorkWeekendChance = 0.3, GameWeekday = 1.8, GameWeekdayChance = 0.5,
                GameWeekend = 3.5, GameWeekendChance = 0.75, BrowseHours = 1.2, SocialHours = 0.4, EntHours = 0.6, StartHour = 8.7, LateChance = 0.2,
                VeryLateChance = 0.03, EarlyChance = 0.04, FocusChance = 0.35, KeysPerWorkHour = 2600, KeysPerOtherHour = 500,
                NewSitesPerHour = 1.0, NewDocsPerWeek = 1.5, NewGamesPerYear = 8, NewAppsPerYear = 12, LunchChance = 0.7 },
            new Persona { Name = "Heavy", UseWeekend = 0.95, WorkHoursWeekday = 8.5, WorkHoursWeekend = 3, WorkWeekendChance = 0.5, GameWeekday = 2.5, GameWeekdayChance = 0.65,
                GameWeekend = 5, GameWeekendChance = 0.85, BrowseHours = 1.8, SocialHours = 0.8, EntHours = 1, StartHour = 8.2, LateChance = 0.35,
                VeryLateChance = 0.08, EarlyChance = 0.07, FocusChance = 0.55, KeysPerWorkHour = 3200, KeysPerOtherHour = 700,
                NewSitesPerHour = 1.5, NewDocsPerWeek = 3, NewGamesPerYear = 15, NewAppsPerYear = 20, LunchChance = 0.6 },
            new Persona { Name = "Light", UseWeekday = 0.8, UseWeekend = 0.75, WorkHoursWeekday = 2.5, WorkHoursWeekend = 0.5, WorkWeekendChance = 0.1, GameWeekday = 1, GameWeekdayChance = 0.3,
                GameWeekend = 2, GameWeekendChance = 0.6, BrowseHours = 1, SocialHours = 0.3, EntHours = 0.7, StartHour = 10, LateChance = 0.1,
                VeryLateChance = 0.01, EarlyChance = 0.01, FocusChance = 0.1, KeysPerWorkHour = 2000, KeysPerOtherHour = 400,
                NewSitesPerHour = 0.8, NewDocsPerWeek = 0.7, NewGamesPerYear = 4, NewAppsPerYear = 6, LunchChance = 0.5 },
        };
    }

    /// <summary>The median day a badge was earned over the seeds, or -1 when it was missed in at least half of them.</summary>
    static int Median(List<int> days)
    {
        var d = days.Select(x => x < 0 ? int.MaxValue : x).OrderBy(x => x).ToList();
        int m = d[(d.Count - 1) / 2];
        return m == int.MaxValue ? -1 : m;
    }

    static string DayText(int d) { return d < 0 ? "never" : d.ToString(); }

    static int Main(string[] args)
    {
        string outDir = args[0];
        int years = args.Length > 1 ? int.Parse(args[1]) : 5, seeds = args.Length > 2 ? int.Parse(args[2]) : 2;
        var only = args.Length > 3 ? new HashSet<string>(args[3].Split(','), StringComparer.OrdinalIgnoreCase) : null;
        var start = new DateTime(2022, 1, 3);
        var raw = new StringBuilder("persona\tid\tfamily\tname\ttier\ttarget\tisTime\tsection\tdays(seeds...)\n");
        // persona -> badge id -> days per seed; and the badge list in order
        var byPersona = new Dictionary<string, Dictionary<string, List<int>>>();
        List<Badge> badges = null;
        foreach (Persona p in Personas())
        {
            var all = new Dictionary<string, List<int>>();
            GameState last = null;
            var levelRuns = new List<int[]>();
            for (int s = 0; s < seeds; s++)
            {
                int[] lv;
                var r = RunPersona(p, 1000 + s * 7919, start, years, out last, out lv);
                levelRuns.Add(lv);
                foreach (var kv in r) { List<int> l; if (!all.TryGetValue(kv.Key, out l)) all[kv.Key] = l = new List<int>(); l.AddRange(kv.Value); }
            }
            var byYear = new List<string>();
            for (int y = 0; y < years; y++) byYear.Add(Median(levelRuns.Select(a => a[y]).ToList()).ToString());
            Console.WriteLine(p.Name + ": level " + last.Level + " after " + years + " years (" + seeds + " runs); at the end of each year: " +
                              string.Join(", ", byYear.ToArray()) + " (last level reward: " + Game.Rewards.Max(x => x.Level) + ")");
            byPersona[p.Name] = all;
            badges = last.Badges;
            foreach (Badge b in last.Badges)
                raw.Append(string.Join("\t", new[] { p.Name, b.Id, b.Family, b.Name, b.Tier.ToString(), b.Target.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    b.IsTime ? "1" : "0", b.Section, string.Join(",", all[b.Id].Select(x => x.ToString()).ToArray()) })).Append('\n');
        }
        File.WriteAllText(Path.Combine(outDir, "sim.tsv"), raw.ToString());

        // per family: the Regular user's days to the tier below the top and to the top, against the 1-year / 2-year rule
        var sum = new StringBuilder("family\tname\tsection\ttargets\tRegular below-top\tRegular top\tHeavy top\tLight top\tpace\n");
        int ok = 0, fast = 0, slow = 0, never = 0, shown = 0;
        var flagged = new List<string>();
        foreach (var fam in badges.GroupBy(b => b.Family))
        {
            var tiers = fam.ToList();
            if (tiers.Count < 3) continue;   // one-offs have no pace
            Badge below = tiers[tiers.Count - 2], top = tiers[tiers.Count - 1];
            int rb = Median(byPersona["Regular"][below.Id]), rt = Median(byPersona["Regular"][top.Id]);
            string pace = rb < 0 || rt < 0 ? "not reached" : rb < 200 || rt < 450 ? "fast" : rb > 540 || rt > 1100 ? "slow" : "ok";
            if (pace == "ok") ok++; else if (pace == "fast") fast++; else if (pace == "slow") slow++; else never++;
            if (pace == "fast" || pace == "slow") flagged.Add(fam.Key + " (" + pace + ")");
            string targets = string.Join(" ", tiers.Select(b => b.IsTime ? Game.Span(b.Target) : Game.Num(b.Target)).ToArray());
            string line = fam.Key + "\t" + tiers[0].Name + "\t" + tiers[0].Section + "\t" + targets + "\t" + DayText(rb) + "\t" + DayText(rt) + "\t"
                + DayText(Median(byPersona["Heavy"][top.Id])) + "\t" + DayText(Median(byPersona["Light"][top.Id])) + "\t" + pace;
            sum.Append(line).Append('\n');
            if (only != null && only.Contains(fam.Key)) { Console.WriteLine("  " + line.Replace("\t", " | ")); shown++; }
        }
        File.WriteAllText(Path.Combine(outDir, "sim-summary.tsv"), sum.ToString());
        Console.WriteLine("Pace (Regular, tier below the top ~1 year, top ~2): " + ok + " ok, " + fast + " fast, " + slow + " slow, " + never + " not reached in " + years + " years");
        if (only == null && flagged.Count > 0) Console.WriteLine("Off pace: " + string.Join(", ", flagged.ToArray()));
        if (only != null && shown < only.Count) Console.WriteLine("(some families asked for have fewer than 3 tiers or don't exist)");
        Console.WriteLine("Details: " + Path.Combine(outDir, "sim-summary.tsv") + " (raw days per run: sim.tsv)");
        return 0;
    }
}
