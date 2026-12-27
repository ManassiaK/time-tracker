using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TimeTracker;

static partial class T
{
    // ------------------------------------------------------------------
    static void TestAppNames()
    {
        // generic exe names
        Check(AppNames.IsGeneric("Game"), "Game is generic");
        Check(AppNames.IsGeneric("game"), "game is generic");
        Check(AppNames.IsGeneric("Launcher"), "Launcher is generic");
        Check(AppNames.IsGeneric("UE4Game-Win64-Shipping"), "Unreal's default exe is generic");
        Check(AppNames.IsGeneric("Game64"), "Game64 is generic");
        Check(AppNames.IsGeneric(""), "no name is generic");
        Check(AppNames.IsGeneric(null), "null is generic");
        Check(!AppNames.IsGeneric("Google Chrome"), "Chrome is not generic");
        Check(!AppNames.IsGeneric("Hades-Win64-Shipping"), "an Unreal exe with a project name is not generic");
        Check(!AppNames.IsGeneric("Doom64"), "Doom64 is not generic");
        Check(!AppNames.IsGeneric("Python"), "Python is not generic");

        // the folder names the game
        Eq("Castlevania Anniversary Collection",
            AppNames.Better("Game", @"D:\SteamLibrary\steamapps\common\Castlevania Anniversary Collection\game.exe"), "Steam library folder");
        Eq("Castlevania Anniversary Collection",
            AppNames.Better("Game", @"C:\Program Files (x86)\Steam\steamapps\common\Castlevania Anniversary Collection\bin\x64\game.exe"), "Steam, exe deeper inside");
        Eq("Some Quest", AppNames.Better("UE4Game-Win64-Shipping", @"C:\Program Files\Epic Games\Some Quest\Binaries\Win64\UE4Game-Win64-Shipping.exe"), "Epic library");
        Eq("Little Adventure", AppNames.Better("Game", @"E:\Games\Little Adventure\v1.2\Game.exe"), "nearest meaningful folder");
        Eq("Pixel Farm", AppNames.Better("Game", @"C:\Users\x\Downloads\pixel-farm\game.exe"), "folder in lower case with dashes");
        Eq("Game", AppNames.Better("Game", @"C:\game.exe"), "nothing better at a drive root");
        Eq("Game", AppNames.Better("Game", @"D:\Games\game.exe"), "a folder of many games names nothing");
        Eq("Game", AppNames.Better("Game", null), "no path, the name stays");
        Eq("Google Chrome", AppNames.Better("Google Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe"), "good names stay");
        Eq("Castlevania Anniversary Collection",
            new AppInfo { Exe = "game.exe", Path = @"D:\steamapps\common\Castlevania Anniversary Collection\game.exe" }.DisplayName, "unnamed app shows its folder");

        // the key time is stored under: two games shipped as game.exe must be two apps
        Eq(@"castlevania anniversary collection\game.exe", AppNames.KeyFor("game.exe", @"D:\SteamLibrary\steamapps\common\Castlevania Anniversary Collection\game.exe"), "key: folder in front of a generic exe");
        Eq(@"gal gun returns\game.exe", AppNames.KeyFor("game.exe", @"D:\SteamLibrary\steamapps\common\Gal Gun Returns\game.exe"), "key: another game.exe is another key");
        Eq(@"some quest\ue4game-win64-shipping.exe", AppNames.KeyFor("ue4game-win64-shipping.exe", @"C:\Program Files\Epic Games\Some Quest\Binaries\Win64\UE4Game-Win64-Shipping.exe"), "key: Unreal's default exe");
        Eq("chrome.exe", AppNames.KeyFor("chrome.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe"), "key: a real name is the key");
        Eq("hades-win64-shipping.exe", AppNames.KeyFor("hades-win64-shipping.exe", @"C:\Games\Hades\Hades-Win64-Shipping.exe"), "key: an Unreal exe with a project name stays");
        Eq("game.exe", AppNames.KeyFor("game.exe", @"D:\Games\game.exe"), "key: no naming folder, the bare name stays");
        Eq("game.exe", AppNames.KeyFor("game.exe", null), "key: no path, the bare name stays");
        Eq(@"gal gun returns\game.exe", AppNames.KeyFor(@"gal gun returns\game.exe", @"D:\Other\game.exe"), "key: a key stays a key");
        Eq("game.exe", AppNames.FileOf(@"castlevania anniversary collection\game.exe"), "the file name out of a key");
        Eq("chrome.exe", AppNames.FileOf("chrome.exe"), "a plain exe is its own file name");
        Eq("Castlevania Anniversary Collection", new AppInfo { Exe = @"castlevania anniversary collection\game.exe" }.DisplayName, "a keyed app with no path shows its folder");
        Check(AppNames.Alike("pixel-farm", "Pixel Farm") && AppNames.Alike("Some Game", "some_game") && !AppNames.Alike("Gal Gun Returns", "Castlevania Anniversary Collection"), "alike names");
        CheckStoredNames();
        CheckNameFallbacks();
    }

    /// <summary>When the folder is cryptic too: Steam's manifest, the Apps list match, and the window title.</summary>
    static void CheckNameFallbacks()
    {
        Check(AppNames.IsCryptic("a7f3c9e2") && AppNames.IsCryptic("12345") && AppNames.IsCryptic("xqzt") && AppNames.IsCryptic("Publisher.Game_8wekyb3d8bbwe"),
            "cryptic: hashes, ids, no vowels, Store package folders");
        Check(!AppNames.IsCryptic("Castlevania Anniversary Collection") && !AppNames.IsCryptic("Hades") && !AppNames.IsCryptic("Fallout4") && !AppNames.IsCryptic("pixel-farm"),
            "cryptic: real names are not");
        Eq(null, AppNames.FromFolder(@"D:\SteamLibrary\steamapps\common\a7f3c9e2\game.exe"), "a cryptic folder names nothing");
        Eq("Game", AppNames.Better("Game", @"D:\SteamLibrary\steamapps\common\a7f3c9e2\game.exe"), "a cryptic folder leaves the generic name");
        Eq(@"a7f3c9e2\game.exe", AppNames.KeyFor("game.exe", @"D:\SteamLibrary\steamapps\common\a7f3c9e2\game.exe"), "but still tells the game's key apart");

        // the window title, cleaned
        Eq("Gal*Gun Returns", AppNames.FromTitle("Gal*Gun Returns v1.02 (64-bit)"), "title: version and brackets go");
        Eq("Portal 2", AppNames.FromTitle("Portal 2"), "title: a number that is part of the name stays");
        Eq("Some Quest", AppNames.FromTitle("  Some Quest - 1.4.0 [DX12] "), "title: trailing separators go");
        Eq("Some Quest", AppNames.FromTitle("Some Quest Build 1234"), "title: build numbers go");
        Eq(null, AppNames.FromTitle("Game"), "title: a generic title is no name");
        Eq(null, AppNames.FromTitle("UE4Game"), "title: Unreal's default title is no name");
        Eq(null, AppNames.FromTitle("Loading..."), "title: a loading screen is no name");
        Eq(null, AppNames.FromTitle(""), "title: nothing");
        Eq(null, AppNames.FromTitle(new string('x', 80)), "title: too long to be a name");

        // the Apps list: the icon is the exe, or the install location holds it, with no store library in between
        Check(AppNames.InstalledAt(@"D:\Games\Some Quest\game.exe", null, @"""D:\Games\Some Quest\game.exe"",0"), "apps list: the icon is the exe");
        Check(AppNames.InstalledAt(@"D:\Games\Some Quest\bin\game.exe", @"D:\Games\Some Quest", null), "apps list: installed in that folder");
        Check(AppNames.InstalledAt(@"D:\Games\Some Quest\bin\game.exe", @"""D:\Games\Some Quest\""", null), "apps list: a quoted location with a trailing slash");
        Check(!AppNames.InstalledAt(@"D:\Steam\steamapps\common\Some Quest\game.exe", @"D:\Steam", null), "apps list: Steam's own entry names no game");
        Check(!AppNames.InstalledAt(@"D:\Games\Some Quest\game.exe", @"D:\Games\Some Quest 2", null), "apps list: a folder with a longer name is another");
        Check(!AppNames.InstalledAt(@"D:\Games\Some Quest\game.exe", @"D:\", null) && !AppNames.InstalledAt(@"D:\Games\Some Quest\game.exe", "", ""), "apps list: a drive or nothing holds nothing");

        // Steam's manifest names the install folder
        string lib = NewDir();
        string steamapps = Path.Combine(lib, "steamapps");
        Directory.CreateDirectory(Path.Combine(Path.Combine(steamapps, "common"), "xyz123"));
        File.WriteAllText(Path.Combine(steamapps, "appmanifest_1001.acf"),
            "\"AppState\"\n{\n\t\"appid\"\t\t\"1001\"\n\t\"name\"\t\t\"Gal*Gun Returns\"\n\t\"installdir\"\t\t\"xyz123\"\n\t\"UserConfig\"\n\t{\n\t\t\"language\"\t\t\"english\"\n\t}\n}\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(steamapps, "appmanifest_1002.acf"), "\"AppState\"\n{\n\t\"name\"\t\t\"Other Game\"\n\t\"installdir\"\t\t\"Other Game\"\n}\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(steamapps, "appmanifest_1003.acf"), "not a manifest at all", Encoding.UTF8);
        Eq("Gal*Gun Returns", AppNames.FromSteam(Path.Combine(Path.Combine(Path.Combine(steamapps, "common"), "xyz123"), "game.exe")), "steam: the manifest's name for the install folder");
        Eq("Gal*Gun Returns", AppNames.FromSteam(Path.Combine(Path.Combine(Path.Combine(Path.Combine(steamapps, "common"), "XYZ123"), "bin"), "game.exe")), "steam: deeper inside, any case");
        Eq(null, AppNames.FromSteam(Path.Combine(Path.Combine(Path.Combine(steamapps, "common"), "unknown"), "game.exe")), "steam: no manifest for that folder");
        Eq(null, AppNames.FromSteam(@"D:\Games\xyz123\game.exe"), "steam: not in a Steam library");
        Eq(null, AppNames.FromSteam(@"D:\Nowhere\steamapps\common\xyz123\game.exe"), "steam: a library that does not exist");
        Eq(null, AppNames.FromSteam(null), "steam: no path");
    }

    /// <summary>RPG Maker games: the player they all ship calls itself "RGSS3 Player", and mkxp plays them in its place.</summary>
    static void TestRpgMakerGames()
    {
        Check(AppNames.IsGeneric("RGSS Player") && AppNames.IsGeneric("RGSS2 Player") && AppNames.IsGeneric("RGSS3 Player"), "rpg maker: the players name no game");
        Check(AppNames.IsGeneric("mkxp") && AppNames.IsGeneric("mkxp-z") && AppNames.IsGeneric("mkxp-z.i686") && AppNames.IsGeneric("mkxp-z.x86_64"), "rpg maker: nor does mkxp, in any build");
        Check(!AppNames.IsGeneric("Quest i686") && !AppNames.IsGeneric("VLC media player"), "rpg maker: other names stay names");

        // the title in Game.ini, from the game's own exe and from a player deeper inside
        string game = Path.Combine(NewDir(), "Some Quest v1.10 ENG"), player = Path.Combine(Path.Combine(game, "mkxp-z"), "windows");
        Directory.CreateDirectory(player);
        string exe = Path.Combine(game, "Game.exe"), mkxp = Path.Combine(player, "mkxp-z.i686.exe"), ini = Path.Combine(game, "Game.ini");
        Eq(null, AppNames.FromGameIni(exe), "game.ini: none there");
        File.WriteAllText(ini, "[Other]\r\ntitle=Wrong\r\n[Game]\r\nlibrary = System\\RGSS301.dll\r\nTitle = Some Quest ver.1.10 // English translation ver.1.1.0\r\n", new UTF8Encoding(true));
        Eq("Some Quest", AppNames.FromGameIni(exe), "game.ini: the title, without the version and the notes behind it");
        Eq("Some Quest", AppNames.FromGameIni(mkxp), "game.ini: found from the player's folder");
        Eq(null, AppNames.FromGameIni(Path.Combine(Path.Combine(game, "Tools"), "tool.exe")), "game.ini: not from any other folder inside");
        File.WriteAllText(ini, "[Game]\r\nTitle=Game\r\n", Encoding.ASCII);
        Eq(null, AppNames.FromGameIni(exe), "game.ini: a title that says nothing");
        File.WriteAllBytes(ini, new byte[] { (byte)'[', (byte)'G', (byte)'a', (byte)'m', (byte)'e', (byte)']', 10, (byte)'T', (byte)'i', (byte)'t', (byte)'l', (byte)'e', (byte)'=', 0x83, 0x51, 0x81, 0x5B, 0x83, 0x80 });
        Eq(null, AppNames.FromGameIni(exe), "game.ini: an old code page names nothing");
        Eq(null, AppNames.FromGameIni(null), "game.ini: no path");
        Eq("Some Quest", AppNames.FromTitle("Some Quest v1.2b - Chapter 3"), "title: what follows a version goes with it");
        Eq("Quest v2: Returns", AppNames.FromTitle("Quest v2: Returns"), "title: a v2 inside the name stays");

        // one app, whichever of the two plays it
        string key = @"some quest\game.exe", own = @"D:\Games\Some Quest\Game.exe", other = @"D:\Games\Some Quest\mkxp-z\windows\mkxp-z.i686.exe";
        Eq(key, AppNames.KeyFor("game.exe", own), "rpg maker: the game's key");
        Eq(key, AppNames.KeyFor("mkxp-z.i686.exe", other), "rpg maker: mkxp has the same one");
        Eq("mkxp-z.i686.exe", AppNames.KeyFor("mkxp-z.i686.exe", @"D:\Games\mkxp-z\mkxp-z.i686.exe"), "rpg maker: with no game's folder it stays itself");
        Eq("mkxp-z.i686.exe", new Sample(key, other, "", 0).FileName, "rpg maker: the file that runs is still known");
        Eq("game.exe", new Sample(key, null, "", 0).FileName, "rpg maker: without a path the key says it");

        // what earlier builds stored joins, and gets its name when the game runs again
        string dir = NewDir();
        File.WriteAllText(Path.Combine(dir, "apps.tsv"), key + "\t" + own + "\tRGSS3 Player\t\t0\t\nmkxp-z.i686.exe\t" + other + "\tmkxp-z\t\t0\t\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(dir, "usage-2026-12.tsv"), "2026-12-01\t20\t" + key + "\t\t600\n2026-12-01\t20\tmkxp-z.i686.exe\t\t300\n", Encoding.UTF8);
        var st = new UsageStore(dir);
        Check(!st.GetApps().ContainsKey("mkxp-z.i686.exe"), "rpg maker: the player is no app of its own any more");
        Near(900, SecsOf(st, key, "2026-12-01"), "rpg maker: its time went to the game");
        Eq("Some Quest", st.GetApps()[key].DisplayName, "rpg maker: the folder names it until then");
        st.UpsertApp(key, other, "Some Quest: The Title");
        Eq("Some Quest: The Title", st.GetApps()[key].DisplayName, "rpg maker: then its title does");
        Eq(own, st.GetApps()[key].Path, "rpg maker: the game's own exe stays the one with the icon");

        // the sound of the game in front isn't sound from behind it
        Tracker tr = MakeTracker(st);
        tr.Collectors.Add(new AppProbeCollector(StatKeys.Sound, () => new[] { "mkxp-z.i686.exe" }, true));
        DateTime t0 = new DateTime(2026, 12, 2, 10, 0, 0);
        for (int i = 0; i <= 5; i++) tr.Tick(i, t0.AddSeconds(i), new Sample(key, other, "", 0));
        tr.Commit();
        Eq(0, st.StatSums("2026-12-02", "2026-12-02", StatKeys.Prefix(StatKeys.Sound)).Count, "rpg maker: its own sound isn't background listening");
    }

    /// <summary>An app whose folder has its version in it is one app across updates, and data stored under the versions joins.</summary>
    static void TestVersionedFolders()
    {
        Eq("Publisher.Quest", AppNames.Versionless("Publisher.Quest_1.2.3.0_x64__8wekyb3d8bbwe"), "a Store app's folder");
        Eq("app", AppNames.Versionless("app-1.0.9182"), "app-1.0.9182");
        Eq("Some Tool", AppNames.Versionless("Some Tool 4.12.0"), "a version after the name");
        Eq("Quest 1.2", AppNames.Versionless("Quest 1.2"), "two numbers may be the name");
        Eq("Quest 2", AppNames.Versionless("Quest 2"), "a sequel's number is the name");
        string a = AppNames.KeyFor("game.exe", @"C:\Program Files\WindowsApps\Publisher.Quest_1.2.3.0_x64__8wek\game.exe");
        Eq(a, AppNames.KeyFor("game.exe", @"C:\Program Files\WindowsApps\Publisher.Quest_1.3.0.0_x64__8wek\game.exe"), "the same key after an update");
        Eq(AppNames.KeyFor("launcher.exe", @"C:\Apps\Quest\app-1.0.1\launcher.exe"), AppNames.KeyFor("launcher.exe", @"C:\Apps\Quest\app-1.0.2\launcher.exe"), "so is one that puts each version in its own folder");
        Check(AppNames.KeyFor("launcher.exe", @"C:\Apps\Quest\app-1.0.1\launcher.exe").StartsWith("quest"), "named by the folder that says what it is");

        string dir = NewDir();
        File.WriteAllText(Path.Combine(dir, "apps.tsv"),
            "some tool 4.12.0\\launcher.exe\tC:\\Apps\\Some Tool 4.12.0\\launcher.exe\tSome Tool\tMy Tool\t0\tWork\n" +
            "some tool 4.13.1\\launcher.exe\tC:\\Apps\\Some Tool 4.13.1\\launcher.exe\tSome Tool\t\t0\t\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(dir, "usage-2026-12.tsv"), "2026-12-01\t20\tsome tool 4.12.0\\launcher.exe\t\t3600\n2026-12-02\t20\tsome tool 4.13.1\\launcher.exe\t\t600\n", Encoding.UTF8);
        var st = new UsageStore(dir);
        Predicate<UsageStore> joined = s => new List<string>(s.GetApps().Keys).FindAll(k => k.IndexOf("some tool", StringComparison.Ordinal) == 0).Count == 1;   // (two of Windows' own are always listed)
        Check(joined(st) && st.GetApps().ContainsKey("some tool\\launcher.exe"), "both versions are one app");
        Near(4200, SecsOf(st, "some tool\\launcher.exe", "2026-12-01") + SecsOf(st, "some tool\\launcher.exe", "2026-12-02"), "with the time of both");
        Check(st.GetApps()["some tool\\launcher.exe"].CustomName == "My Tool", "and the name you gave it");
        st.Save();
        Check(joined(new UsageStore(dir)), "it stays so");
    }

    /// <summary>Data stored by a build that keyed every game.exe alike moves under the new keys when loaded.</summary>
    static void TestRekeyGenericApps()
    {
        string dir = NewDir();
        string sep = UsageStore.Sep.ToString();
        // Castlevania was played under game.exe for days, then Gal Gun (also game.exe) ran on top and replaced the path
        File.WriteAllText(Path.Combine(dir, "apps.tsv"),
            "game.exe\tD:\\SteamLibrary\\steamapps\\common\\Gal Gun Returns\\game.exe\tCastlevania Anniversary Collection\t\t0\tGames\n" +
            "launcher.exe\tC:\\Program Files\\Epic Games\\Some Quest\\launcher.exe\tSome Quest\t\t0\t\n" +
            "launcher64.exe\tD:\\Downloads\\pixel-farm\\launcher64.exe\tPixel Farm\tFarm\t0\t\n" +
            "game.exe\tD:\\Games\\game.exe\tSome Game\t\t0\t\n".Replace("game.exe\tD:\\Games", "other.exe\tD:\\Games") +     // not generic: stays
            "chrome.exe\tC:\\Apps\\Chrome\\chrome.exe\tGoogle Chrome\t\t0\t\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(dir, "usage-2026-12.tsv"),
            "2026-12-01\t20\tgame.exe\t\t3600\n2026-12-01\t21\tgame.exe\tLevel 2\t1800\n2026-12-02\t20\tgame.exe\t\t600\n" +
            "2026-12-02\t20\tlauncher.exe\t\t300\n2026-12-02\t20\tchrome.exe\tGitHub\t200\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(dir, "sessions-2026-12.tsv"), "2026-12-01\t72000\t77400\tgame.exe\n2026-12-02\t72000\t72300\tlauncher.exe\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(dir, "stats-2026-12.tsv"), "2026-12-01\tscr" + sep + "game.exe\t900\n2026-12-01\tin.keys\t50\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(dir, "limits.tsv"), "game.exe\t7200\nchrome.exe\t3600\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(dir, "rules.tsv"), "Level\tgame.exe\tGames\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(dir, "milestones.tsv"), "game.exe|10\nchrome.exe|50\nbadge|regular|1\n", Encoding.UTF8);

        string cv = @"castlevania anniversary collection\game.exe", quest = @"some quest\launcher.exe", farm = @"pixel farm\launcher64.exe";
        var st = new UsageStore(dir);
        Dictionary<string, AppInfo> apps = st.GetApps();
        Check(!apps.ContainsKey("game.exe") && !apps.ContainsKey("launcher.exe") && !apps.ContainsKey("launcher64.exe"), "rekey: no bare generic keys are left");
        Check(apps.ContainsKey(cv) && apps[cv].Name == "Castlevania Anniversary Collection" && apps[cv].Path == null && apps[cv].Category == "Games",
            "rekey: the named game keeps its name and category, the other game's path is dropped");
        Eq("Castlevania Anniversary Collection", apps[cv].DisplayName, "rekey: still shown by its name");
        Check(apps.ContainsKey(quest) && apps[quest].Path == @"C:\Program Files\Epic Games\Some Quest\launcher.exe", "rekey: name and folder agree, the path stays");
        Check(apps.ContainsKey(farm) && apps[farm].CustomName == "Farm", "rekey: a name alike the folder counts as the folder's");
        Check(apps.ContainsKey("other.exe") && apps.ContainsKey("chrome.exe"), "rekey: real names stay");
        Near(5400, SecsOf(st, cv, "2026-12-01"), "rekey: usage rows moved");
        Near(600, SecsOf(st, cv, "2026-12-02"), "rekey: every day moved");
        Near(0, SecsOf(st, "game.exe", "2026-12-01"), "rekey: nothing left under the old key");
        Near(300, SecsOf(st, quest, "2026-12-02"), "rekey: the second app moved too");
        Check(st.Titles(cv, "2026-12-01", "2026-12-01", 10).Exists(t => t.Title == "Level 2"), "rekey: titles kept");
        Check(st.Segments("2026-12-01").Exists(g => g.Exe == cv) && !st.Segments("2026-12-01").Exists(g => g.Exe == "game.exe"), "rekey: timeline moved");
        var stats = st.StatSums("2026-12-01", "2026-12-01", "");
        Check(stats.ContainsKey("scr" + sep + cv) && !stats.ContainsKey("scr" + sep + "game.exe") && stats["in.keys"] == 50, "rekey: stat keys naming the app moved");
        Dictionary<string, double> lim = st.GetLimits();
        Check(lim.Count == 2 && lim[cv] == 7200 && lim["chrome.exe"] == 3600, "rekey: limits moved");
        Check(st.GetRules()[0].Exe == cv, "rekey: title rules moved");
        Check(st.HasMilestone(cv + "|10") && !st.HasMilestone("game.exe|10") && st.HasMilestone("chrome.exe|50") && st.HasMilestone("badge|regular|1"), "rekey: milestones moved");

        // the move is saved, and loading the saved files changes nothing more
        st.Save();
        Check(File.ReadAllText(Path.Combine(dir, "usage-2026-12.tsv")).Contains(cv) && !File.ReadAllText(Path.Combine(dir, "limits.tsv")).Contains("\ngame.exe")
              && File.ReadAllText(Path.Combine(dir, "apps.tsv")).Contains(cv + "\t\tCastlevania"), "rekey: written to the files");
        var again = new UsageStore(dir);
        Check(again.GetApps().ContainsKey(cv) && again.GetApps().Count == apps.Count, "rekey: a second load keeps the keys");
        Near(5400, SecsOf(again, cv, "2026-12-01"), "rekey: usage read back under the new key");

        // from now on the two games are two apps
        again.UpsertApp(AppNames.KeyFor("game.exe", @"D:\SteamLibrary\steamapps\common\Gal Gun Returns\game.exe"), @"D:\SteamLibrary\steamapps\common\Gal Gun Returns\game.exe", "Gal Gun Returns");
        again.UpsertApp(AppNames.KeyFor("game.exe", @"D:\SteamLibrary\steamapps\common\Castlevania Anniversary Collection\game.exe"), @"D:\SteamLibrary\steamapps\common\Castlevania Anniversary Collection\game.exe", "Castlevania Anniversary Collection");
        apps = again.GetApps();
        Check(apps[@"gal gun returns\game.exe"].Name == "Gal Gun Returns" && apps[cv].Name == "Castlevania Anniversary Collection"
              && apps[cv].Path == @"D:\SteamLibrary\steamapps\common\Castlevania Anniversary Collection\game.exe", "rekey: each game under its own key, the path back when it runs");
    }

    static double SecsOf(UsageStore st, string exe, string day)
    {
        double s = 0;
        foreach (UsageRow r in st.Rows(day, day)) if (r.Exe == exe) s += r.Seconds;
        return s;
    }

    /// <summary>The rest of TestAppNames: how a stored name changes.</summary>
    static void CheckStoredNames()
    {
        // a "Game" stored by an older build gives way; a real name never does; a custom name always wins
        var st = new UsageStore(NewDir());
        st.UpsertApp("game.exe", @"D:\steamapps\common\Castlevania Anniversary Collection\game.exe", "Game");
        Eq("Castlevania Anniversary Collection", st.GetApps()["game.exe"].DisplayName, "stored generic name shows the folder");
        st.UpsertApp("game.exe", null, "Castlevania Anniversary Collection");
        Eq("Castlevania Anniversary Collection", st.GetApps()["game.exe"].Name, "generic stored name replaced");
        st.UpsertApp("game.exe", null, "Other Thing");
        Eq("Castlevania Anniversary Collection", st.GetApps()["game.exe"].Name, "a real name is kept");
        st.SetCustomName("game.exe", "CV");
        Eq("CV", st.GetApps()["game.exe"].DisplayName, "custom name wins");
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
        Near(20, Secs(st2, "2026-11-01", "2026-11-30"), "range filter");
        Eq("2026-11-30", st2.FirstDay(), "first day");
        Eq(1, st2.Titles("a.exe", null, null, 5).Count, "title kept with tabs/newlines flattened");
        Check(st2.Titles("a.exe", null, null, 5)[0].Title == "t ab c", "title sanitized");
        Check(st2.IgnoredSet().Contains("lockapp.exe"), "default ignored apps");

        // Corrupt lines are skipped, not fatal.
        File.AppendAllText(Path.Combine(dir, "usage-2026-12.tsv"), "garbage\n2026-13-45\t1\tx\t\t5\n2026-12-02\t99\tx\t\t5\n2026-12-02\t1\tx\t\t-5\n2026-12-02\t1\tx\t\tNaN\n");
        var st3 = new UsageStore(dir);
        Near(150, Secs(st3, null, null), "corrupt rows ignored");

        // SetDayTotal: raise, lower, zero.
        Func<int, double> hour = h => { double t = 0; foreach (UsageRow r in st3.Rows("2026-12-02", "2026-12-02")) if (r.Exe == "a.exe" && r.Hour == h) t += r.Seconds; return t; };
        st3.SetDayTotal("a.exe", "2026-12-02", 200);
        Near(100, hour(9), "raise: what was there stays"); Near(100, hour(12), "raise: the difference goes to noon");
        st3.SetDayTotal("a.exe", "2026-12-02", 50);
        Near(25, hour(9), "lower: every hour shrinks alike"); Near(25, hour(12), "lower: the noon one too");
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

    static void TestBackups()
    {
        string dir = NewDir();
        var st = new UsageStore(dir);
        var svc = Svc(st, new DateTime(2026, 12, 2));
        st.AddUsage("2026-12-02", 9, "a.exe", "", 600);
        st.SetLimit("a.exe", 3600);
        UsageStore.FlushToDisk = true;   // saved as the app saves, flushed to the disk (the other tests skip that: it's slow)
        try { Check(svc.AutoBackup(new DateTime(2026, 12, 2)), "backup made"); }
        finally { UsageStore.FlushToDisk = false; }
        Near(600, Secs(new UsageStore(dir), null, null), "saved with the flush to the disk, and read back");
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
        Check(!Directory.Exists(Path.Combine(dir, "backups", "before-restore.new")), "under its own name, nothing left beside it");
        Throws(() => svc.RestoreBackup("../etc"), "bad name rejected");
        Throws(() => svc.RestoreBackup("2020-01-01"), "missing backup");
        svc.RestoreBackup(UsageStore.BeforeRestore);
        Near(0, Secs(st, null, null), "restoring the before-restore copy undoes the restore");
        svc.RestoreBackup(UsageStore.BeforeRestore);
        Near(600, Secs(st, null, null), "and doing it again redoes it: the two swap");

        // deleting data saves a way back first
        svc.ClearAll();
        Near(0, Secs(st, null, null), "all deleted");
        Eq(2, svc.ListSafetyCopies().Count, "the before-delete copy is listed with the before-restore one");
        svc.RestoreBackup(UsageStore.BeforeDelete);
        Near(600, Secs(st, null, null), "the before-delete copy brings everything back");
        svc.DeleteUsage("a.exe", null);
        Near(0, Secs(st, null, null), "an app deleted");
        svc.RestoreBackup(UsageStore.BeforeDelete);
        Near(600, Secs(st, null, null), "deleting all of an app's time saves a copy first too");

        for (int i = 1; i <= 20; i++) st.AutoBackup(new DateTime(2026, 12, 2).AddDays(i));
        var list = svc.ListBackups();
        // Dec 2 to 22: the last 14 days (Dec 9 to 22), and before them Sunday Dec 6, the last of its week
        Eq(UsageStore.KeepBackups + 1, list.Count, "old backups pruned");
        Check(list.Contains("2026-12-06") && !list.Contains("2026-12-05") && !list.Contains("2026-12-08"), "the last of an older week stays: " + string.Join(",", list.ToArray()));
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
        // Dec 22 to Jan 11: the last 14 days (Dec 29 on), and Sunday Dec 27 before them
        Eq(UsageStore.KeepBackups + 1, copies.Count, "copies are pruned like the backups");
        Check(copies.Contains("2026-12-27") && !copies.Contains("2026-12-28"), "the copies keep the last of a week too");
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

    /// <summary>Which backups stay: the last 14 days, the last of each of 8 weeks and of each of 12 months.</summary>
    static void TestBackupsKept()
    {
        Eq(0, UsageStore.BackupsToKeep(new List<string>()).Count, "none");
        var few = new List<string> { "2027-12-31", "2027-06-01", "2026-01-15" };
        Eq(3, UsageStore.BackupsToKeep(few).Count, "a few backups far apart all stay");

        // a backup every day for 400 days up to Friday Dec 31, 2027 (newest first)
        var all = new List<string>();
        for (int i = 0; i < 400; i++) all.Add(Fmt.Iso(new DateTime(2027, 12, 31).AddDays(-i)));
        HashSet<string> keep = UsageStore.BackupsToKeep(all);
        // 14 days (Dec 18-31); weeks ending Dec 12, 5, Nov 28, 21, 14 (Dec 31, 26, 19 are among the days); months ending
        // Nov 30 back to Jan 31 (Dec 31 is among the days)
        Eq(14 + 5 + 11, keep.Count, "kept: " + string.Join(",", new List<string>(keep).ToArray()));
        for (int i = 0; i < UsageStore.KeepBackups; i++) Check(keep.Contains(all[i]), "the last 14 days stay: " + all[i]);
        Check(!keep.Contains("2027-12-17"), "a Friday further back goes");
        Check(keep.Contains("2027-11-14") && !keep.Contains("2027-11-07"), "8 weeks: the 9th goes");
        Check(keep.Contains("2027-01-31") && !keep.Contains("2026-12-31"), "12 months: the 13th goes");
        Check(keep.Contains("2027-02-28") && !keep.Contains("2027-02-27"), "a month keeps its last day");

        // pruned a day at a time, as AutoBackup does, it ends the same
        var have = new List<string>();
        for (int i = all.Count - 1; i >= 0; i--)
        {
            have.Insert(0, all[i]);
            HashSet<string> k = UsageStore.BackupsToKeep(have);
            have.RemoveAll(n => !k.Contains(n));
        }
        Check(have.Count == keep.Count && have.TrueForAll(keep.Contains), "pruning every day keeps the same ones");
        Check(UsageStore.KeptText.Contains(UsageStore.KeepBackups + " days") && UsageStore.KeptText.Contains(UsageStore.KeepWeeks + " weeks")
              && UsageStore.KeepMonths == 12 && UsageStore.KeptText.Contains("a year"), "the text says what is kept");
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

        // a bad value for a known key isn't kept as an extra line: every key written must be one Load knows (that the value
        // itself is ignored: TestSettingsOutOfRange)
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
            Check(KeyCount(File.ReadAllText(Path.Combine(d, "settings.ini")), k) <= 1, "a bad " + k + " is not written twice");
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
        st.AddStat("2026-11-02", "call" + sep + "teams.exe", 600);                       // 2026.12.3.10
        st.AddStat("2026-11-02", "aud" + sep + "spotify.exe", 900);
        st.AddStat("2026-11-02", "prj" + sep + "code.exe" + sep + "TimeTracker", 2400);          // after 2026.12.12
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
}
