using System;
using System.Collections.Generic;
using System.IO;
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
        st.AddStat("2026-11-02", "call" + sep + "teams.exe", 600);                       // 2026.12.3.10
        st.AddStat("2026-11-02", "aud" + sep + "spotify.exe", 900);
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
