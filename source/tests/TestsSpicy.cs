using System;
using System.Collections.Generic;
using TimeTracker;

/// <summary>Spicy content (CoreSpicy.cs): what is recognised and what only looks alike, your marks, and the spicy badges.</summary>
static partial class T
{
    static void TestSpicy()
    {
        // websites and videos: by address, by the name a tab title gave, by word, by an age mark
        foreach (string s in new[] { "pornhub.com", "spankbang.com", "PMVHaven", "Pornhub", "somehentai.net", "xvideos.com", "kemono.su", "beeg.com",
                                     "example.xxx", "rule34.xxx", "nhentai.net", "OnlyFans", "r/NSFW", "Something Uncensored", "sex.com", "R-18 art",
                                     "Game 18+ patch", "[Subs] hentai ep 2.mp4" })
            Check(Spicy.IsName(s), "spicy: " + s);
        foreach (string s in new[] { "YouTube", "GitHub", "essex.ac.uk", "Sussex Uni", "Middlesex", "Wikipedia", "XXXTentacion", "Motherless Brooklyn",
                                     "Analytics", "milfoil.org", "Hitomi's blog", "Stack Overflow", "Discord", "Netflix", "Scunthorpe United",
                                     "118+ results", "R-180 engine", "Comic strip", "", "  " })
            Check(!Spicy.IsName(s), "not spicy: " + s);

        // games: the two that started it, by their name, their file and their folder
        var gal = new AppInfo { Exe = @"gal gun returns\game.exe", Path = @"D:\SteamLibrary\steamapps\common\Gal Gun Returns\game.exe", Name = "Gal Gun Returns" };
        var sk = new AppInfo { Exe = "skburstrenewal.exe", Path = @"D:\SteamLibrary\steamapps\common\Senran Kagura Burst ReNewal\SKBurstReNewal.exe", Name = "Skburstrenewal" };
        var skCracked = new AppInfo { Exe = "launcher64.exe", Path = @"D:\SENRAN KAGURA Peach Beach Splash\launcher64.exe", Name = "Launcher", Category = "Games" };
        var nsfw = new AppInfo { Exe = "bunnyquest.exe", Path = @"D:\Games\NSFW\Bunny Quest\bunnyquest.exe", Name = "Bunny Quest", Category = "Games" };
        var adult = new AppInfo { Exe = "dq.exe", Path = @"D:\Adult games\Dungeon Quest\dq.exe", Name = "Dungeon Quest", Category = "Games" };
        foreach (AppInfo a in new[] { gal, sk, skCracked, nsfw, adult }) Check(Spicy.IsApp(a.Exe, a), "spicy game: " + a.Path);
        Check(Spicy.IsApp(@"gal gun returns\game.exe", null), "known by its key alone");
        var tool = new AppInfo { Exe = "checksum.exe", Path = @"E:\Downloads\Senran Kagura Burst ReNewal\Tools\checksum.exe", Name = "Checksum", Category = "Other" };
        var elden = new AppInfo { Exe = "eldenring.exe", Path = @"D:\SteamLibrary\steamapps\common\ELDEN RING\Game\eldenring.exe", Name = "ELDEN RING", Category = "Games" };
        var essex = new AppInfo { Exe = "essexracing.exe", Path = @"C:\Games\Essex Racing\essexracing.exe", Name = "Essex Racing", Category = "Games" };
        var notes = new AppInfo { Exe = "notes.exe", Path = @"C:\Users\Someone\Adult Education\notes.exe", Name = "Notes", Category = "Work" };
        foreach (AppInfo a in new[] { tool, elden, essex, notes }) Check(!Spicy.IsApp(a.Exe, a), "not spicy: " + a.Path);
        gal.CustomName = "My game";
        Check(gal.SpicyGuess, "a name of yours doesn't hide what it is");

        // window titles: the tracker keeps only the flag
        Check(Spicy.IsTitle("vlc.exe", "something hentai.mp4 - VLC media player"), "a video in a player, by its file name");
        Check(Spicy.IsTitle("chrome.exe", "Hot video - Pornhub.com - Google Chrome"), "a page in a browser");
        Check(Spicy.IsTitle(@"gal gun returns\game.exe", "Gal*Gun Returns"), "a game's own title");
        Check(!Spicy.IsTitle("code.exe", "nsfw_filter.py - TimeTracker - Visual Studio Code"), "code editors are left out: their titles are files");
        Check(!Spicy.IsTitle("windowsterminal.exe", "grep pornhub stats.tsv"), "and terminals: commands");
        Check(!Spicy.IsTitle("chrome.exe", "Inbox (3) - Gmail - Google Chrome"), "an everyday title");
        string[] flags = Extract.TitleFlags("mpc-hc64.exe", "uncensored.mkv - MPC-HC");
        Check(flags != null && Array.IndexOf(flags, Spicy.Flag) >= 0, "the tracker's title flag");

        // your marks: kept only where they differ from the guess
        Dictionary<string, bool> marks = SpicyMarks.Parse("+mystery.exe|-site:pornhub.com|+site:a%7Cb| junk |+");
        Check(marks.Count == 3 && marks["mystery.exe"] && !marks["site:pornhub.com"] && marks["site:a|b"], "marks read back");
        Eq("+mystery.exe|+site:a%7Cb|-site:pornhub.com", SpicyMarks.Write(marks), "and are written in order");
        Check(!Service.IsSpicyName(marks, StatKeys.Site, "pornhub.com") && Service.IsSpicyApp(marks, "mystery.exe", null), "a mark wins over the guess");

        // the badges: a game, a website (its spicy title is the same time: counted once) and a video in a player
        string dir = NewDir();
        var st = new UsageStore(dir);
        var svc = Svc(st, new DateTime(2026, 11, 20));
        string d1 = "2026-11-18", gun = @"gal gun returns\game.exe", sep = UsageStore.Sep.ToString();
        st.UpsertApp(gun, @"D:\SteamLibrary\steamapps\common\Gal Gun Returns\game.exe", "Gal Gun Returns");
        st.SetCategory(gun, "Games");
        st.AddUsage(d1, 20, gun, "", 3600); st.AddUsage(d1, 21, gun, "", 3600);
        st.AddUsage(d1, 22, "chrome.exe", "", 3600);
        st.AddStat(d1, "site" + sep + "chrome.exe" + sep + "pornhub.com", 1800);
        st.AddStat(d1, "site" + sep + "chrome.exe" + sep + "GitHub", 600);
        st.AddStat(d1, "tf" + sep + "chrome.exe" + sep + Spicy.Flag, 1200);
        st.AddUsage(d1, 23, "vlc.exe", "", 1800);
        st.AddStat(d1, "tf" + sep + "vlc.exe" + sep + Spicy.Flag, 900);
        WorkDay(st, "2026-11-19", 2);
        GameState g = svc.GetGame();
        Func<string, Badge> badge = id => g.Badges.Find(b => b.Id == id);
        Check(!svc.SpicyOn, "spicy content is off unless you turn it on");
        Check(!g.Badges.Exists(b => Array.IndexOf(new[] { "scoville", "spicerack", "hotdays", "fanservice", "threealarm" }, b.Family) >= 0),
              "off: no spicy badges, even with spicy content");
        var tfc = new TitleFlagCollector();
        var keys = new List<string>();
        var sample = new Sample("vlc.exe", @"C:\x\vlc.exe", "uncensored.mkv - VLC media player", 0);
        tfc.Capture(sample, new CollectInfo { TrackSites = true }, keys);
        Check(!keys.Exists(k => k.EndsWith(sep + Spicy.Flag)), "off: the tracker keeps no spicy title flag");
        tfc.Capture(sample, new CollectInfo { TrackSites = true, Spicy = true }, keys);
        Check(keys.Exists(k => k.EndsWith(sep + Spicy.Flag)), "on: it does");
        svc.SetSpicyOn(true);
        Check(new UsageStore(dir).GetSettings().SpicyOn, "turned on in Settings, and saved");
        g = svc.GetGame();
        Check(badge("scoville|1") != null && badge("scoville|1").EarnedDay == d1, "Scoville Scale: an hour of spicy content");
        Near(2 * 3600 + 1800 + 900, badge("scoville|2").Progress, "the game, the site once and the video");
        Check(badge("scoville|1").Text.Contains("bell pepper") && badge("scoville|7").Text.Contains("Carolina Reaper"), "each tier a hotter pepper");
        Check(badge("fanservice|1").Earned && badge("fanservice|2").Progress == 7200, "Fan Service: 2 hours in a spicy game");
        Eq(1.0, badge("hotdays|1").Progress, "Some Like It Hot: one day");
        Eq(2.0, badge("spicerack|1").Progress, "Spice Rack: the game and the site (the video has no name)");
        Check(!badge("threealarm|1").Earned, "Three-Alarm Chili: not under 3 hours");

        // your mark takes the game out, and the same as the guess takes the mark away
        svc.MarkSpicy(gun, false);
        g = svc.GetGame();
        Check(g.Badges.Find(b => b.Family == "fanservice") == null, "no spicy game left: Fan Service isn't listed");
        Check(!badge("scoville|1").Earned, "45 minutes left");
        Eq("-" + gun, new UsageStore(dir).GetSettings().SpicyMarks, "the mark is saved");
        svc.MarkSpicy(gun, true);
        Eq("", st.GetSettings().SpicyMarks, "marking it back to the guess forgets the mark");
        svc.MarkSpicy(SpicyMarks.NameKey(StatKeys.Site, "GitHub"), true);
        Check(Service.IsSpicyName(svc.SpicyMarksNow(), StatKeys.Site, "GitHub"), "a website marked by hand");
        g = svc.GetGame();
        Near(2 * 3600 + 2400 + 900, badge("scoville|2").Progress, "a website marked by hand counts too");
        svc.SetSpicyOn(false);
        Check(!new UsageStore(dir).GetSettings().SpicyOn, "and can be switched off again");
        Check(svc.GetGame().Badges.Find(b => b.Family == "scoville") == null, "which takes the spicy badges away");
        Check(Service.IsSpicyName(svc.SpicyMarksNow(), StatKeys.Site, "GitHub"), "the marks are kept for next time");

        // nothing spicy: the spicy badges aren't listed at all
        var st2 = new UsageStore(NewDir());
        WorkDay(st2, "2026-11-18", 3);
        st2.EditSettings(x => x.SpicyOn = true);
        Check(!Svc(st2, new DateTime(2026, 11, 20)).GetGame().Badges.Exists(b => b.Family == "scoville" || b.Family == "threealarm"), "on, but no spicy content: no spicy badges");
    }
}
