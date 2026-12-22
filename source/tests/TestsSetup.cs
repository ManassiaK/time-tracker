using System;
using System.Collections.Generic;
using System.IO;
using TimeTracker;

/// <summary>What the setup knows about tracked time without opening it (CoreSetup.cs).</summary>
static partial class T
{
    /// <summary>A data folder saved by the program: a few minutes on each of these days.</summary>
    static string Tracked(params string[] days)
    {
        string dir = NewDir();
        var st = new UsageStore(dir);
        foreach (string d in days) st.AddUsage(d, 9, "a.exe", "A title", 600);
        st.Save();
        return dir;
    }

    static string[] Files(string dir) { string[] f = Directory.GetFiles(dir); for (int i = 0; i < f.Length; i++) f[i] = Path.GetFileName(f[i]); Array.Sort(f, string.CompareOrdinal); return f; }

    static void TestDataFolder()
    {
        var today = new DateTime(2026, 12, 22);
        Eq(null, DataFolder.Look(null), "data folder: none");
        Eq(null, DataFolder.Look(Path.Combine(NewDir(), "gone")), "data folder: not there");
        string empty = NewDir();
        new UsageStore(empty).Save();
        Eq(null, DataFolder.Look(empty), "data folder: nothing tracked yet");
        File.WriteAllText(Path.Combine(empty, "usage-2026-12.tsv"), "not a day\t9\ta.exe\n\n2026-13-45\t9\ta.exe\t\t5\n");
        Eq(null, DataFolder.Look(empty), "data folder: a file with no day in it");

        string dir = Tracked("2026-12-20", "2026-05-03", "2026-12-01", "2026-12-20");
        string[] before = Files(dir);
        DataFolder d = DataFolder.Look(dir);
        Check(d != null && d.Days == 3 && d.First == "2026-05-03" && d.Last == "2026-12-20" && !d.Newer, "data folder: its days, over two files");
        Eq(string.Join("|", before), string.Join("|", Files(dir)), "looking makes and changes nothing");
        Eq("3 days, " + Fmt.ShortDay(new DateTime(2026, 5, 3)) + " to " + Fmt.ShortDay(new DateTime(2026, 12, 20)), d.Say(today), "said in words");
        Check(d.Say(new DateTime(2027, 1, 5)).Contains("2026"), "with the year once it is another one");
        Eq("1 day, " + Fmt.ShortDay(new DateTime(2026, 12, 1)), DataFolder.Look(Tracked("2026-12-01")).Say(today), "one day");
        using (new FileStream(Path.Combine(dir, "usage-2026-12.tsv"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            Eq(3, DataFolder.Look(dir).Days, "it can be read while the program has it open");

        // settings.ini, read without the store
        Eq(120, DataFolder.UiScale(NewDir()), "the usual window size when nothing is set");
        string set = Path.Combine(dir, "settings.ini");
        File.WriteAllText(set, "data_version=1\nui_scale=150\nbackup_copy=D:\\a=b\n");
        Eq(150, DataFolder.UiScale(dir), "the window size that is set");
        Eq("D:\\a=b", DataFolder.Setting(dir, "backup_copy"), "a value with a = in it");
        Eq(null, DataFolder.Setting(dir, "ui"), "part of a key is no key");
        File.WriteAllText(set, "ui_scale=9000\n");
        Eq(120, DataFolder.UiScale(dir), "a size that can't be is left out");
        File.WriteAllText(set, "data_version=" + (UsageStore.DataVersion + 1) + "\n");
        Check(DataFolder.Look(dir).Newer, "saved by a newer version");
        Throws(() => DataFolder.Look(dir).CopyTo(NewDir()), "which this one doesn't bring over");
        File.Delete(set);

        // whichever folder of the backups was picked
        string root = NewDir(), copies = Path.Combine(root, UsageStore.CopyFolderName);
        Eq(null, DataFolder.Find(root), "nothing in an empty folder");
        Directory.Move(Tracked("2026-12-01"), Dir(copies, "2026-12-01"));
        Directory.Move(Tracked("2026-12-01", "2026-12-02"), Dir(copies, "2026-12-02"));
        Directory.Move(NewDir(), Dir(copies, "2026-12-03"));   // an empty one is passed over
        Eq("2026-12-02", Path.GetFileName(DataFolder.Find(root).Dir), "the folder that was picked for the extra copy: the newest backup in it");
        Eq("2026-12-02", Path.GetFileName(DataFolder.Find(copies).Dir), "the folder of the backups");
        Eq("2026-12-01", Path.GetFileName(DataFolder.Find(Path.Combine(copies, "2026-12-01")).Dir), "one backup: that one");
        string appData = NewDir();
        Directory.Move(Tracked("2026-12-05"), Dir(appData, "TimeTracker"));
        Eq("TimeTracker", Path.GetFileName(DataFolder.Find(appData).Dir), "the folder around the data");
        Directory.CreateDirectory(Path.Combine(appData, "TimeTracker", "backups", "2026-12-09"));
        Eq("TimeTracker", Path.GetFileName(DataFolder.Find(Path.Combine(appData, "TimeTracker")).Dir), "the data itself comes before its backups");

        // bringing it over
        string from = Tracked("2026-12-01", "2026-12-02"), to = Path.Combine(NewDir(), "new");
        File.WriteAllText(Path.Combine(from, "notes.txt"), "not data");
        DataFolder.Look(from).CopyTo(to);
        Near(1200, Secs(new UsageStore(to), null, null), "all the tracked time is there");
        Check(!File.Exists(Path.Combine(to, "notes.txt")) && File.Exists(Path.Combine(from, "usage-2026-12.tsv")), "only data files, and the backup keeps them");
        Throws(() => DataFolder.Look(from).CopyTo(to), "never onto tracked time");
        Near(1200, Secs(new UsageStore(to), null, null), "which stays as it was");

        // settings from a first look at the program, with no time yet, make room, but are kept
        to = NewDir();
        File.WriteAllText(Path.Combine(to, "settings.ini"), "ui_scale=90\n");
        DataFolder.Look(from).CopyTo(to);
        Eq("ui_scale=90\n", File.ReadAllText(Path.Combine(to, "backups", UsageStore.BeforeRestore, "settings.ini")), "what was there is in the before-restore backup");
        Check(new UsageStore(to).SafetyCopies().Contains(UsageStore.BeforeRestore), "where Backups lists it");

        // all or nothing: a file that can't be read
        to = NewDir();
        File.WriteAllText(Path.Combine(to, "settings.ini"), "ui_scale=90\n");
        DataFolder source = DataFolder.Look(from);
        using (new FileStream(Path.Combine(from, "usage-2026-12.tsv"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Throws(() => source.CopyTo(to), "a backup that can't be read is not brought over");
        Eq("settings.ini", string.Join("|", Files(to)), "and nothing of it is left behind");
        Eq("ui_scale=90\n", File.ReadAllText(Path.Combine(to, "settings.ini")), "what was there stays");
        Directory.CreateDirectory(Path.Combine(to, "usage-2026-12.tsv"));   // in the way of the last file, when the others are in place
        Throws(() => source.CopyTo(to), "nor one that stops halfway");
        Eq("settings.ini", string.Join("|", Files(to)), "its files go again");
        Eq("ui_scale=90\n", File.ReadAllText(Path.Combine(to, "settings.ini")), "and what was there is back");
    }

    /// <summary>A path whose folder exists.</summary>
    static string Dir(string a, string b) { Directory.CreateDirectory(a); return Path.Combine(a, b); }
}
