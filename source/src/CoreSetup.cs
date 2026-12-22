using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TimeTracker
{
    /// <summary>A folder with tracked time in it, looked at from outside: what the setup says about it, and bringing it over
    /// from another PC. It opens no store, so nothing in the folder is made, locked or changed by looking.</summary>
    public sealed class DataFolder
    {
        public string Dir;
        /// <summary>The first and the last day with tracked time (yyyy-MM-dd), and how many there are.</summary>
        public string First, Last;
        public int Days;
        /// <summary>Saved by a newer Time Tracker than this one, which could only read it.</summary>
        public bool Newer;

        /// <summary>What is in the folder, or null when it has no tracked time (or isn't there, or can't be read).</summary>
        public static DataFolder Look(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
                var days = new HashSet<string>(StringComparer.Ordinal);
                string before = null, first = null, last = null;
                foreach (string f in Directory.GetFiles(dir, "usage-*.tsv"))
                    foreach (string line in Lines(f))
                    {
                        if (line.Length < 11 || line[10] != '\t' || (before != null && string.CompareOrdinal(line, 0, before, 0, 10) == 0)) continue;
                        string day = line.Substring(0, 10);
                        DateTime ignored;
                        if (!Fmt.TryParseDay(day, out ignored)) continue;
                        before = day;
                        days.Add(day);
                        if (first == null || string.CompareOrdinal(day, first) < 0) first = day;
                        if (last == null || string.CompareOrdinal(day, last) > 0) last = day;
                    }
                if (days.Count == 0) return null;
                int version;
                return new DataFolder
                {
                    Dir = dir, Days = days.Count, First = first, Last = last,
                    Newer = int.TryParse(Setting(dir, "data_version") ?? "", out version) && version > UsageStore.DataVersion
                };
            }
            catch (Exception ex) { Log.Error("looking at a data folder failed", ex); return null; }
        }

        /// <summary>The newest tracked time in a folder someone picked: the data itself, one backup, or a folder of backups (the
        /// program's own, or the extra copy, whichever level was picked). Null when there is none.</summary>
        public static DataFolder Find(string picked)
        {
            DataFolder d = Look(picked);
            if (d != null || string.IsNullOrEmpty(picked)) return d;
            d = Look(Path.Combine(picked, "TimeTracker"));   // the folder around the data folder
            if (d != null) return d;
            foreach (string root in new[] { picked, Path.Combine(picked, UsageStore.CopyFolderName), Path.Combine(picked, "backups"), Path.Combine(picked, "TimeTracker", "backups") })
                foreach (string name in Dated(root))
                {
                    d = Look(Path.Combine(root, name));
                    if (d != null) return d;
                }
            return null;
        }

        /// <summary>The dated backups in a folder, newest first.</summary>
        static List<string> Dated(string root)
        {
            var list = new List<string>();
            try
            {
                if (Directory.Exists(root))
                    foreach (string d in Directory.GetDirectories(root))
                    {
                        string n = Path.GetFileName(d);
                        DateTime ignored;
                        if (n.Length == 10 && Fmt.TryParseDay(n, out ignored)) list.Add(n);
                    }
            }
            catch (Exception ex) { Log.Error("looking for backups failed", ex); }
            list.Sort(string.CompareOrdinal);
            list.Reverse();
            return list;
        }

        /// <summary>"132 days, May 3 to Dec 20": the days counted, and from when to when.</summary>
        public string Say(DateTime today)
        {
            string a = Fmt.ShortDay(Fmt.ParseDay(First), today), b = Fmt.ShortDay(Fmt.ParseDay(Last), today);
            return Days == 1 ? "1 day, " + a : Days.ToString("N0", Fmt.Inv) + " days, " + a + " to " + b;
        }

        /// <summary>One setting from the folder's settings.ini as it is written there, or null.</summary>
        public static string Setting(string dir, string key)
        {
            try
            {
                string f = Path.Combine(dir ?? "", "settings.ini");
                if (!File.Exists(f)) return null;
                foreach (string line in Lines(f))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0 && line.Substring(0, eq).Trim() == key) return line.Substring(eq + 1).Trim();
                }
            }
            catch (Exception ex) { Log.Error("reading a setting failed", ex); }
            return null;
        }

        /// <summary>The window size the program is set to in this folder, in percent (the usual one when nothing is set).</summary>
        public static int UiScale(string dir)
        {
            int n;
            return int.TryParse(Setting(dir, "ui_scale") ?? "", out n) && n >= 50 && n <= 300 ? n : new Settings().UiScale;
        }

        /// <summary>A running copy may save the file meanwhile: it must be able to.</summary>
        static IEnumerable<string> Lines(string file)
        {
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536))
            using (var rd = new StreamReader(fs, Encoding.UTF8))
                for (string line = rd.ReadLine(); line != null; line = rd.ReadLine()) yield return line;
        }

        /// <summary>Copies this folder's data files into the program's own data folder, for a PC that has nothing tracked yet: it
        /// never mixes with or replaces tracked time. Everything is copied before anything takes its place, so a copy that is cut off
        /// or fails leaves the folder as it was. Files that were there (settings without time) go to the "before-restore" backup.</summary>
        public void CopyTo(string to)
        {
            if (Look(to) != null) throw new UserException("There is tracked time on this PC already, so nothing was brought over.");
            if (Newer) throw new UserException("This data was saved by a newer Time Tracker. Get the newest setup file first.");
            var fresh = new List<string>();
            var gone = new List<string>();   // what was there and has only its copy left
            int placed = 0;
            string aside = Path.Combine(to, "backups", UsageStore.BeforeRestore);
            try
            {
                Directory.CreateDirectory(to);
                foreach (string f in Directory.GetFiles(Dir))
                {
                    string name = Path.GetFileName(f);
                    if (!UsageStore.IsDataFile(name)) continue;
                    string tmp = Path.Combine(to, name + ".tmp");   // what the program clears away at start, should this be cut off
                    fresh.Add(tmp);
                    File.Copy(f, tmp, true);
                }
                if (fresh.Count == 0) throw new UserException("The tracked time in " + Dir + " is no longer there.");
                foreach (string f in Directory.GetFiles(to))
                {
                    if (!UsageStore.IsDataFile(Path.GetFileName(f))) continue;
                    Directory.CreateDirectory(aside);
                    string kept = Path.Combine(aside, Path.GetFileName(f));
                    File.Copy(f, kept, true);
                    File.Delete(f);
                    gone.Add(f);
                }
                for (; placed < fresh.Count; placed++) File.Move(fresh[placed], Place(fresh[placed]));
            }
            catch (Exception ex)
            {
                for (int i = 0; i < fresh.Count; i++) try { File.Delete(i < placed ? Place(fresh[i]) : fresh[i]); } catch { }
                foreach (string f in gone) try { File.Copy(Path.Combine(aside, Path.GetFileName(f)), f, true); } catch (Exception ex2) { Log.Error("putting " + Path.GetFileName(f) + " back failed", ex2); }
                if (ex is UserException) throw;
                throw new UserException("Your tracked time couldn't be brought over: " + ex.Message);
            }
        }

        static string Place(string tmp) { return tmp.Substring(0, tmp.Length - 4); }
    }
}
