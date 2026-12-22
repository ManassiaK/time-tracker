using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using TimeTracker;

// Old window titles stay on disk (src\StoreTitles.cs): a store that loaded the old months without their titles must
// answer every question, and leave every file, exactly as one that holds everything in memory.
static partial class T
{
    /// <summary>Three years of made-up use, a day in three, saved to a new folder: titles on most rows, some rule
    /// categories, and a timeline and stats in the months the edits below touch (every file is copied over and over: that is
    /// what takes the time). The newest month is 2026-12, so 2024-01 to 2025-11 go to disk: 23 months.</summary>
    static string OldTitlesData()
    {
        string dir = NewDir();
        var w = new UsageStore(dir, int.MaxValue);
        var rnd = new Random(7);
        string sep = UsageStore.Sep.ToString();
        string[] exes = { "code.exe", "chrome.exe", "slack.exe", "eldenring.exe" };
        for (DateTime d = new DateTime(2024, 1, 1); d <= new DateTime(2026, 12, 10); d = d.AddDays(3))
        {
            string day = Fmt.Iso(d);
            double at = 9 * 3600;
            bool all = Array.IndexOf(new[] { "2024-05", "2024-08", "2024-09", "2025-02", "2025-04", "2026-12" }, day.Substring(0, 7)) >= 0;
            for (int i = 0; i < 14; i++)
            {
                string exe = exes[rnd.Next(exes.Length)];
                w.AddUsage(day, 9 + rnd.Next(10), exe, rnd.Next(6) == 0 ? "" : "window " + rnd.Next(25), rnd.Next(5) == 0 ? "Work" : "", 10 + rnd.Next(900) + rnd.Next(1000) / 1000.0);
                double len = 30 + rnd.Next(600);
                if (all) w.AddSegment(day, exe, at, at + len);
                at += len + 5 + rnd.Next(60);
                string site = "site" + sep + exe + sep + "site" + rnd.Next(9);
                double secs = 1 + rnd.Next(600);
                if (all) w.AddStat(day, site, secs);
            }
            double on = 30000 + rnd.Next(20000);
            if (all) w.AddStat(day, "on", on);
        }
        for (int i = 1; i <= 5; i++) w.AddUsage("2023-11-0" + i, 10, "code.exe", "", 600);   // a month from before titles were on
        w.Save();
        return dir;
    }

    static string CopyData(string from)
    {
        string to = NewDir();
        System.Threading.Tasks.Parallel.ForEach(Directory.GetFiles(from), f => File.Copy(f, Path.Combine(to, Path.GetFileName(f))));
        return to;
    }

    static string RowText(UsageStore st, string a, string b, bool keep = true)
    {
        var sb = new StringBuilder();
        foreach (UsageRow r in st.Rows(a, b, keep))
            sb.Append(r.Day).Append('|').Append(r.Hour).Append('|').Append(r.Exe).Append('|').Append(r.Cat).Append('|').Append(r.Seconds.ToString("R", Fmt.Inv)).Append('\n');
        return sb.ToString();
    }

    static string TitleText(UsageStore st, string exe, string a, string b, int limit)
    {
        var sb = new StringBuilder();
        foreach (TitleTotal t in st.Titles(exe, a, b, limit)) sb.Append(t.Title).Append('|').Append(t.Seconds.ToString("R", Fmt.Inv)).Append('\n');
        return sb.ToString();
    }

    static string SearchText(UsageStore st, string text, int limit)
    {
        var sb = new StringBuilder();
        foreach (SearchHit h in st.SearchTitles(text, limit))
            sb.Append(h.Day).Append('|').Append(h.AppName).Append('|').Append(h.Text).Append('|').Append(h.Seconds.ToString("R", Fmt.Inv)).Append('\n');
        return sb.ToString();
    }

    static void SameText(string expected, string actual, string what)
    {
        SameLines(new List<string>(expected.Split('\n')), new List<string>(actual.Split('\n')), what);
    }

    /// <summary>The first data file that two folders don't share byte for byte, or null.</summary>
    static string FirstFileDifference(string a, string b)
    {
        var names = new SortedDictionary<string, bool>(StringComparer.Ordinal);
        foreach (string dir in new[] { a, b })
            foreach (string f in Directory.GetFiles(dir, "*.tsv")) names[Path.GetFileName(f)] = true;
        foreach (string n in names.Keys)
        {
            string fa = Path.Combine(a, n), fb = Path.Combine(b, n);
            if (!File.Exists(fa)) return n + " is only in the second";
            if (!File.Exists(fb)) return n + " is only in the first";
            if (File.ReadAllText(fa) != File.ReadAllText(fb)) return n + " differs";
        }
        return null;
    }

    static int editReads;   // usage files the last SameAfter edit read back

    /// <summary>Two copies of the data: a store with everything in memory and one with its old titles on disk.</summary>
    static UsageStore[] Pair(string data) { return new[] { new UsageStore(CopyData(data), int.MaxValue), new UsageStore(CopyData(data)) }; }

    /// <summary>One edit, made to both stores of a pair: the rows, the answers about titles and the saved files must come out
    /// the same. Copying and loading the data is the slow part, so edits that can follow each other share a pair.</summary>
    static UsageStore SameAfter(UsageStore[] pair, string what, Action<UsageStore> edit)
    {
        UsageStore whole = pair[0], lean = pair[1];
        string a = whole.Dir, b = lean.Dir;
        Check(lean.MonthsOnDisk > 0, what + ": starts with months on disk");
        int read = lean.TitleFilesRead;
        edit(whole); edit(lean);
        editReads = lean.TitleFilesRead - read;
        SameText(RowText(whole, null, null), RowText(lean, null, null), what + ": the same rows");
        SameText(TitleText(whole, "code.exe", null, null, 500), TitleText(lean, "code.exe", null, null, 500), what + ": the same titles");
        whole.Save(); lean.Save();
        string diff = FirstFileDifference(a, b);
        Check(diff == null, what + ": the files are the same as with everything in memory (" + diff + ")");
        return lean;
    }

    static void TestTitlesOnDisk()
    {
        string data = OldTitlesData();
        var whole = new UsageStore(data, int.MaxValue);
        var lean = new UsageStore(data);

        // ---- loading
        Eq(0, whole.MonthsOnDisk, "on disk: asked for everything, everything is in memory");
        Eq(23, lean.MonthsOnDisk, "on disk: the months before the newest 13 that have titles");
        Eq(whole.DayCount, lean.DayCount, "on disk: the same days");
        Eq(whole.WriteDay, lean.WriteDay, "on disk: the same day last written");
        SameText(RowText(whole, null, null), RowText(lean, null, null), "on disk: every row's time is the same, to the last digit");
        // the milestone check's all-time totals, added up without copying the rows: what the rows add up to, from both
        var byRows = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (UsageRow r in whole.Rows(null, null)) { double c; byRows.TryGetValue(r.Exe, out c); byRows[r.Exe] = c + r.Seconds; }
        foreach (UsageStore st in new[] { whole, lean })
        {
            Dictionary<string, double> got = st.SecondsByApp();
            bool same = got.Count == byRows.Count && byRows.Count > 3;
            foreach (var kv in byRows) { double g; same &= got.TryGetValue(kv.Key, out g) && Math.Abs(g - kv.Value) < 1e-6; }
            Check(same, "on disk: every app's all-time seconds, added up where they are kept" + (st == lean ? " (titles on disk)" : ""));
        }
        // the background readers of the whole history (the game's replay, the share file) keep nothing in the cache
        var fresh = new UsageStore(data);
        SameText(RowText(whole, null, null), RowText(fresh, null, null, false), "on disk: the rows read without keeping them");
        var merged = (System.Collections.ICollection)typeof(UsageStore).GetField("_merged", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(fresh);
        Eq(0, merged.Count, "on disk: rows read in the background leave nothing in the cache");
        RowText(fresh, null, "2024-01-31");
        Check(merged.Count > 0, "on disk: the window's reads still keep their days");
        bool oldTitle = false, newSame = true;
        var wholeNew = new List<string>(); var leanNew = new List<string>();
        foreach (string l in whole.Lines()) if (!l.StartsWith("usage\t") || string.CompareOrdinal(l, 6, "2025-12", 0, 7) >= 0) wholeNew.Add(l);
        foreach (string l in lean.Lines())
        {
            if (!l.StartsWith("usage\t") || string.CompareOrdinal(l, 6, "2025-12", 0, 7) >= 0) leanNew.Add(l);
            else if (l.Contains("window ")) oldTitle = true;
        }
        Check(!oldTitle, "on disk: no old title is in memory");
        if (wholeNew.Count != leanNew.Count) newSame = false;
        for (int i = 0; newSame && i < wholeNew.Count; i++) newSame = wholeNew[i] == leanNew[i];
        Check(newSame && wholeNew.Count > 1000, "on disk: the newest 13 months, the timeline and the stats are whole (" + wholeNew.Count + " lines)");
        Eq(0, lean.TitleFilesRead, "on disk: nothing read after the start yet");

        // ---- the two readers of titles
        foreach (string exe in new[] { "code.exe", "eldenring.exe", "nothing.exe" })
        {
            SameText(TitleText(whole, exe, "2026-11-01", null, 200), TitleText(lean, exe, "2026-11-01", null, 200), "titles: " + exe + ", the last weeks");
            SameText(TitleText(whole, exe, "2025-12-01", "2026-12-31", 200), TitleText(lean, exe, "2025-12-01", "2026-12-31", 200), "titles: " + exe + ", the 13 months");
        }
        Eq(0, lean.TitleFilesRead, "titles: the newest 13 months are answered from memory");
        SameText(TitleText(whole, "code.exe", "2024-05-09", "2024-05-09", 200), TitleText(lean, "code.exe", "2024-05-09", "2024-05-09", 200), "titles: one old day");
        Eq(1, lean.TitleFilesRead, "titles: an old day reads its month's file, and only that");
        Check(TitleText(lean, "code.exe", "2024-05-09", "2024-05-09", 200).Contains("window "), "titles: and has titles to show");
        foreach (string exe in new[] { "code.exe", "chrome.exe", "nothing.exe" })
        {
            SameText(TitleText(whole, exe, null, null, 200), TitleText(lean, exe, null, null, 200), "titles: " + exe + ", all time");
            SameText(TitleText(whole, exe, null, null, 3), TitleText(lean, exe, null, null, 3), "titles: " + exe + ", all time, the top three");
            SameText(TitleText(whole, exe, "2024-02-10", "2024-04-15", 200), TitleText(lean, exe, "2024-02-10", "2024-04-15", 200), "titles: " + exe + ", parts of old months");
            SameText(TitleText(whole, exe, "2025-10-05", "2026-02-01", 200), TitleText(lean, exe, "2025-10-05", "2026-02-01", 200), "titles: " + exe + ", old and new months");
        }
        foreach (string q in new[] { "window 1", "WINDOW 2", "dow", "no such thing" })
        {
            SameText(SearchText(whole, q, 5000), SearchText(lean, q, 5000), "search: \"" + q + "\"");
            SameText(SearchText(whole, q, 40), SearchText(lean, q, 40), "search: \"" + q + "\", the first 40");
        }
        Check(SearchText(lean, "window 1", 5000).Contains("2024-0"), "search: finds titles in old months");
        Eq(23, lean.MonthsOnDisk, "reading titles brings nothing back into memory");
        SameText(RowText(whole, "2024-01-01", "2024-12-31"), RowText(lean, "2024-01-01", "2024-12-31"), "rows: an old year");
        Eq(whole.AppDays("code.exe", null, null).Count, lean.AppDays("code.exe", null, null).Count, "an app's days are all there");

        // a file that can't be read: the answer comes without that month's titles, and nothing throws
        using (new FileStream(Path.Combine(data, "usage-2024-05.tsv"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            string t = null;
            try { t = TitleText(lean, "code.exe", "2024-05-01", "2024-06-30", 200); } catch (Exception ex) { Check(false, "titles: a locked file threw " + ex.GetType().Name); }
            if (Path.DirectorySeparatorChar == '\\') SameText(TitleText(whole, "code.exe", "2024-06-01", "2024-06-30", 200), t, "titles: a locked file is left out, the rest answered");
        }

        // ---- every writer, against the same edit made with everything in memory
        Func<UsageStore, string, string, string> dayOf = (st, exe, month) => st.AppDays(exe, month + "-01", month + "-31")[0].Day;
        UsageStore s;
        // (in 2024-09 only the timeline and the stats change: its usage stays on disk, and its file isn't written)
        string keep = File.ReadAllText(Path.Combine(data, "usage-2024-09.tsv"));
        s = SameAfter(Pair(data), "set a day's total lower, and cut only the timeline of another", st =>
        {
            st.SetDayTotal("code.exe", dayOf(st, "code.exe", "2024-05"), 100);
            string day = dayOf(st, "code.exe", "2024-09"); st.CutTimeline(day, 0, 20 * 3600, null); st.ScaleStats(day, k => 0.5, null);
        });
        Eq(22, s.MonthsOnDisk, "an edit brings back its own month only");
        Eq(1, editReads, "an edit reads its month's file once");
        SameText(keep, File.ReadAllText(Path.Combine(s.Dir, "usage-2024-09.tsv")), "timeline only: the usage file is as it was");
        Action<UsageStore, string, bool> remove = (st, month, undo) =>
        {
            string day = dayOf(st, "code.exe", month);
            UsageRow r = st.Rows(day, day).Find(x => x.Exe == "code.exe");
            var rec = new UndoRecord();
            st.CutTimeline(day, 9 * 3600, 9.2 * 3600, rec);
            st.ShrinkUsage(day, r.Hour, r.Exe, r.Cat, 120, rec);
            st.ScaleStats(day, k => 0.5, rec);
            if (undo) st.Undo(rec);
        };
        // the other edits at once, each in a month of its own. A file that differs names its month, and so the edit.
        s = SameAfter(Pair(data), "the other edits", st =>
        {
            st.AddUsage("2024-03-04", 11, "code.exe", "a late line", 77); st.AddUsage("2024-03-05", 11, "new.exe", "", 5);   // time written to an old day
            st.SetDayTotal("code.exe", dayOf(st, "code.exe", "2024-04"), 50000);     // a day's total higher
            st.SetDayTotal("code.exe", dayOf(st, "code.exe", "2024-06"), 0);         // a day's total to nothing
            st.SetDayTotal("code.exe", "2024-07-03", 900);                           // a total for a day without use
            st.DeleteUsage("chrome.exe", dayOf(st, "chrome.exe", "2024-08"));        // an app's day deleted
            remove(st, "2025-02", false);                                            // a stretch of time removed
            remove(st, "2025-04", true);                                             // and one removed and undone
        });
        Eq(16, s.MonthsOnDisk, "seven edits bring back their seven months");
        s = SameAfter(Pair(data), "delete an app everywhere", st => st.DeleteUsage("slack.exe", null));
        Eq(0, s.MonthsOnDisk, "an app in every month: every month came back");

        UsageStore[] forget = Pair(data);
        s = SameAfter(forget, "forget titles before a month", st => Eq(142, st.ForgetTitles("2025-03-01"), "forget: the days changed"));
        Eq(0, editReads, "forget: whole months need no reading");
        Eq(9, s.MonthsOnDisk, "forget: the months after it are still on disk");
        Check(!File.ReadAllText(Path.Combine(s.Dir, "usage-2024-07.tsv")).Contains("window "), "forget: the file has no titles left");
        Check(File.ReadAllText(Path.Combine(s.Dir, "usage-2025-03.tsv")).Contains("window "), "forget: the next month's file keeps its titles");
        s = SameAfter(forget, "forget titles up to the middle of a month", st => st.ForgetTitles("2025-06-15"));
        Eq(1, editReads, "forget: a month that goes in part is read, the whole ones before it aren't");
        Eq(5, s.MonthsOnDisk, "forget: five months are left on disk");
        string june = File.ReadAllText(Path.Combine(s.Dir, "usage-2025-06.tsv")), firstKept = null;
        for (DateTime d = new DateTime(2025, 6, 15); firstKept == null; d = d.AddDays(1)) if (june.Contains(Fmt.Iso(d))) firstKept = Fmt.Iso(d);
        Check(june.Contains("window ") && !june.Substring(0, june.IndexOf(firstKept)).Contains("window "), "forget: its later days keep their titles");
        SameAfter(forget, "forget every title", st => st.ForgetTitles("2030-01-01"));
        s = SameAfter(Pair(data), "delete everything", st => st.ClearUsage());
        Eq(0, Directory.GetFiles(s.Dir, "usage-*.tsv").Length, "delete everything: no usage file is left");

        // ---- the guard: a month marked for saving while its titles are only on disk is not written
        string gd = CopyData(data);
        var guarded = new UsageStore(gd);
        var dirty = (HashSet<string>)typeof(UsageStore).GetField("_dirtyMonths", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(guarded);
        string logWas = Log.Path;
        Log.Path = null;
        dirty.Add("2024-10");
        guarded.Save();
        Log.Path = logWas;
        SameText(File.ReadAllText(Path.Combine(data, "usage-2024-10.tsv")), File.ReadAllText(Path.Combine(gd, "usage-2024-10.tsv")), "the guard: a month on disk is never written from memory");

        // ---- a file that can't be read back: the edit is refused, nothing changes
        string ld = CopyData(data);
        var locked = new UsageStore(ld);
        string lday = dayOf(locked, "code.exe", "2024-11"), rowsWas = RowText(locked, null, null);
        if (Path.DirectorySeparatorChar == '\\')
        {
            Log.Path = null;
            using (new FileStream(Path.Combine(ld, "usage-2024-11.tsv"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Throws(() => locked.SetDayTotal("code.exe", lday, 60), "a locked file: the edit says it couldn't");
                Throws(() => locked.DeleteUsage("code.exe", null), "a locked file: deleting an app says so too");
            }
            Log.Path = logWas;
            SameText(rowsWas, RowText(locked, null, null), "a locked file: nothing changed");
            locked.Save();
            Check(FirstFileDifference(data, ld) == null, "a locked file: and nothing was written");
            locked.SetDayTotal("code.exe", lday, 60);
            locked.Save();
            Check(File.ReadAllText(Path.Combine(ld, "usage-2024-11.tsv")).Contains("window "), "a locked file: the edit works once it can be read, titles kept");
        }

        // ---- data no build writes: everything stays in memory, as it always did
        string od = CopyData(data);
        File.AppendAllText(Path.Combine(od, "usage-2024-02.tsv"), "2024-07-01\t9\tcode.exe\ta line of another month\t60\n");
        string writeDay;
        var odd = new UsageStore(od);
        Eq(0, odd.MonthsOnDisk, "odd data: a file with another month's day keeps everything in memory");
        SameLines(ReferenceLines(od, out writeDay), odd.Lines(), "odd data: read as before");
        string nd = CopyData(data);
        File.Copy(Path.Combine(nd, "usage-2024-02.tsv"), Path.Combine(nd, "usage-2024-02-copy.tsv"));
        var named = new UsageStore(nd);
        Eq(0, named.MonthsOnDisk, "odd data: a usage file with another name keeps everything in memory");
        SameLines(ReferenceLines(nd, out writeDay), named.Lines(), "odd data: a second file of a month is read as before");

        // ---- an app stored under a generic name moves to its own key at load: its months come back first
        string rd = CopyData(data);
        File.WriteAllText(Path.Combine(rd, "apps.tsv"), "game.exe\tD:\\Games\\Hollow Sky\\game.exe\t\t\t0\t\n", Encoding.UTF8);
        File.AppendAllText(Path.Combine(rd, "usage-2024-02.tsv"), "2024-02-28\t20\tgame.exe\tLevel 1\t600\n");
        File.AppendAllText(Path.Combine(rd, "usage-2026-12.tsv"), "2026-12-09\t20\tgame.exe\tLevel 9\t300\n");
        string rd2 = CopyData(rd);
        var moved = new UsageStore(rd); var movedWhole = new UsageStore(rd2, int.MaxValue);
        Eq(22, moved.MonthsOnDisk, "rename at load: the month with the app came back, the others didn't");
        SameText(RowText(movedWhole, null, null), RowText(moved, null, null), "rename at load: the same rows");
        Check(RowText(moved, "2024-02-28", "2024-02-28").Contains("hollow sky\\game.exe"), "rename at load: the old day is under the new key");
        moved.Save(); movedWhole.Save();
        Check(FirstFileDifference(rd, rd2) == null, "rename at load: the files are the same (" + FirstFileDifference(rd, rd2) + ")");
        Check(File.ReadAllText(Path.Combine(rd, "usage-2024-02.tsv")).Contains("window "), "rename at load: the month's titles are still in its file");

        // ---- a backup restored: the data is loaded again, old months go to disk again
        string bd = CopyData(data);
        var back = new UsageStore(bd);
        back.CreateBackup("t");
        back.SetDayTotal("code.exe", dayOf(back, "code.exe", "2024-05"), 100);
        back.Save();
        Eq(22, back.MonthsOnDisk, "restore: before it, an edit had brought a month back");
        back.RestoreBackup("t");
        Eq(23, back.MonthsOnDisk, "restore: the months are on disk again");
        SameText(RowText(whole, null, null), RowText(back, null, null), "restore: the rows are the backup's");
        SameText(TitleText(whole, "code.exe", null, null, 200), TitleText(back, "code.exe", null, null, 200), "restore: and the titles");

        // ---- how many months stay whole
        Eq(0, new UsageStore(data, 40).MonthsOnDisk, "more months asked for than there are: nothing on disk");
        Eq(35, new UsageStore(data, 1).MonthsOnDisk, "one month asked for: all the others with titles are on disk");
    }
}
