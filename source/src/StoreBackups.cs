using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TimeTracker
{
    /// <summary>Backups: the automatic ones, the extra copy (Settings.BackupCopy) and restoring.</summary>
    public sealed partial class UsageStore
    {
        // ---------------------------------------------------------------- backups
        /// <summary>The dated backups kept: the newest KeepBackups (one a day), and further back the last one of each of the
        /// KeepWeeks newest weeks and of the KeepMonths newest months, so damage noticed late still has a good copy behind it.</summary>
        public const int KeepBackups = 14, KeepWeeks = 8, KeepMonths = 12;
        public const string KeptText = "the last 14 days are kept, then one a week for 8 weeks and one a month for a year";

        /// <summary>The copies made just before deleting data (all of it, or an app's) and before a restore. Not dated, so
        /// never pruned; each is replaced by the next one of its kind. Backups lists them above the dated ones.</summary>
        public const string BeforeDelete = "before-delete", BeforeRestore = "before-restore";
        /// <summary>What a restore's copy of the data from just before is called until the restore is done. One that is there
        /// at start: the restore was cut off (a power cut), and the data folder may hold only part of the data.</summary>
        public const string RestoreUnfinished = BeforeRestore + ".new";
        /// <summary>The name such a copy is kept under once you were asked about it ("restore-cut-off", "restore-cut-off-2"...).</summary>
        public const string CutRestore = "restore-cut-off";
        public static bool IsCutRestore(string name) { return name == RestoreUnfinished || name.StartsWith(CutRestore, StringComparison.Ordinal); }

        public string BackupRoot { get { return Path.Combine(_dir, "backups"); } }

        /// <summary>Bytes the data files take, and apart from them the backups folder (never throws: 0 when unreadable).</summary>
        public long DataBytes(out long backupBytes)
        {
            long total = 0; backupBytes = 0;
            try
            {
                foreach (string f in Directory.GetFiles(_dir)) total += new FileInfo(f).Length;
                if (Directory.Exists(BackupRoot))
                    foreach (string f in Directory.GetFiles(BackupRoot, "*", SearchOption.AllDirectories)) backupBytes += new FileInfo(f).Length;
            }
            catch (Exception ex) { Log.Error("data size", ex); }
            return total;
        }

        internal static bool IsDataFile(string name)
        {
            name = name.ToLowerInvariant();
            return (name.EndsWith(".tsv") || name.EndsWith(".ini")) && !name.EndsWith(".tmp");
        }

        /// <summary>Copy all data files into backups/name (replacing an older copy with that name). whole: a safety copy, made
        /// because the data is about to go: when something isn't on the disk yet and can't be put there, it would be missing
        /// from the copy too, so there is none and the caller must stop.</summary>
        public void CreateBackup(string name, bool whole = false)
        {
            lock (_lock) { if (_readOnly) throw new UserException(ReadOnlyText); }
            if (!Save() && whole)
                throw new UserException("Nothing was changed: a data file is in use by another program, so a safety copy couldn't be made. Try again in a moment.");
            lock (_saveLock)
            {
                string dest = Path.Combine(BackupRoot, name);
                string tmp = dest + ".partial";
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                try
                {
                    Directory.CreateDirectory(tmp);
                    foreach (string f in Directory.GetFiles(_dir))
                        if (IsDataFile(Path.GetFileName(f))) CopyFile(f, Path.Combine(tmp, Path.GetFileName(f)), whole);
                    if (Directory.Exists(dest)) Directory.Delete(dest, true);
                    Directory.Move(tmp, dest);
                }
                catch { DropPartial(tmp); throw; }
            }
        }

        /// <summary>Half a copy is no backup, and on a full disk it holds the room the data itself needs to be saved.</summary>
        static void DropPartial(string tmp)
        {
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch (Exception ex) { Log.Error("deleting half a backup failed", ex); }
        }

        /// <summary>Copies a file. flush: and has Windows put it on the disk before going on, for a copy that must outlive a
        /// power cut in the next moment (without it the file can come back full of zero bytes, as in WriteAtomic).</summary>
        static void CopyFile(string from, string to, bool flush)
        {
            File.Copy(from, to, true);
            if (!flush || !FlushToDisk) return;
            using (var fs = new FileStream(to, FileMode.Open, FileAccess.Write, FileShare.Read)) fs.Flush(true);
        }

        /// <summary>Daily automatic backup; prunes the older ones (<see cref="BackupsToKeep"/>). True if one was made.</summary>
        public bool AutoBackup(DateTime today)
        {
            string day = Fmt.Iso(today);
            lock (_lock) { if (_settings.LastBackup == day || _readOnly) return false; }
            CreateBackup(day);
            lock (_lock) { _settings.LastBackup = day; _dirtySettings = true; }
            Save();
            Prune(BackupRoot, ListBackups(), "prune backup failed");
            CopyBackupOut(day);
            return true;
        }

        /// <summary>Of the dated backups (newest first), the ones to keep: the newest KeepBackups, the last one of each of
        /// the newest KeepWeeks weeks (Monday to Sunday) and the last one of each of the newest KeepMonths months. Counted
        /// in backups, not in days from today, so a PC left off for a while still keeps as many.</summary>
        public static HashSet<string> BackupsToKeep(List<string> newestFirst)
        {
            var keep = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < newestFirst.Count && i < KeepBackups; i++) keep.Add(newestFirst[i]);
            KeepLastOf(newestFirst, keep, KeepWeeks, d => { DateTime t = Fmt.ParseDay(d); return Fmt.Iso(t.AddDays(-(((int)t.DayOfWeek + 6) % 7))); });
            KeepLastOf(newestFirst, keep, KeepMonths, d => d.Substring(0, 7));
            return keep;
        }

        /// <summary>The newest backup of each of the newest <paramref name="count"/> periods.</summary>
        static void KeepLastOf(List<string> newestFirst, HashSet<string> keep, int count, Func<string, string> period)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string d in newestFirst)
            {
                if (!seen.Add(period(d))) continue;   // newest first: the first one met in a period is its last
                keep.Add(d);
                if (seen.Count == count) return;
            }
        }

        /// <summary>Deletes the dated folders in root that <see cref="BackupsToKeep"/> leaves out (never throws).</summary>
        static void Prune(string root, List<string> newestFirst, string what)
        {
            HashSet<string> keep = BackupsToKeep(newestFirst);
            foreach (string n in newestFirst)
            {
                if (keep.Contains(n)) continue;
                try { Directory.Delete(Path.Combine(root, n), true); } catch (Exception ex) { Log.Error(what, ex); }
            }
        }

        // ---------------------------------------------------------------- the extra copy (Settings.BackupCopy)
        /// <summary>The subfolder made inside the folder you pick. Only this subfolder is ever written to or pruned.</summary>
        public const string CopyFolderName = "Time Tracker backups";
        string _copyError;

        /// <summary>Where the extra copies go, or null when the extra copy is off.</summary>
        public string CopyRoot
        {
            get
            {
                string folder;
                lock (_lock) folder = _settings.BackupCopy;
                return string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, CopyFolderName);
            }
        }

        /// <summary>Why the last extra copy failed (e.g. the drive was unplugged), or null.</summary>
        public string CopyError { get { lock (_lock) return _copyError; } }

        /// <summary>Copy backups/name into the extra folder, pruned as the backups are. Never throws: returns the
        /// error message, or null when it worked or the extra copy is off.</summary>
        public string CopyBackupOut(string name)
        {
            string root = CopyRoot;
            if (root == null) return null;
            string err = null;
            try
            {
                string src = Path.Combine(BackupRoot, name);
                if (!Directory.Exists(src)) return null;
                // the folder you picked must still be there (an unplugged USB drive): never make it up
                if (!Directory.Exists(Path.GetDirectoryName(root))) throw new DirectoryNotFoundException("The folder " + Path.GetDirectoryName(root) + " isn't there.");
                Directory.CreateDirectory(root);
                string dest = Path.Combine(root, name), tmp = dest + ".partial";
                foreach (string half in Directory.GetDirectories(root, "*.partial")) DropPartial(half);   // of days that failed
                try
                {
                    Directory.CreateDirectory(tmp);
                    foreach (string f in Directory.GetFiles(src))
                        if (IsDataFile(Path.GetFileName(f))) File.Copy(f, Path.Combine(tmp, Path.GetFileName(f)), true);
                    if (Directory.Exists(dest)) Directory.Delete(dest, true);
                    Directory.Move(tmp, dest);
                }
                catch { DropPartial(tmp); throw; }
                Prune(root, ListCopies(), "prune backup copy failed");
            }
            catch (Exception ex)
            {
                Log.Error("backup copy failed", ex);
                err = ex.Message;
            }
            lock (_lock) _copyError = err;
            return err;
        }

        /// <summary>The dated copies in the extra folder, newest first (empty when it's off or missing).</summary>
        public List<string> ListCopies()
        {
            var list = new List<string>();
            string root = CopyRoot;
            try
            {
                if (root == null || !Directory.Exists(root)) return list;
                foreach (string d in Directory.GetDirectories(root))
                {
                    string n = Path.GetFileName(d);
                    DateTime ignored;
                    if (n.Length == 10 && Fmt.TryParseDay(n, out ignored)) list.Add(n);
                }
            }
            catch (Exception ex) { Log.Error("list backup copies failed", ex); }
            list.Sort(string.CompareOrdinal);
            list.Reverse();
            return list;
        }

        /// <summary>Dated backups, newest first.</summary>
        public List<string> ListBackups()
        {
            var list = new List<string>();
            if (!Directory.Exists(BackupRoot)) return list;
            foreach (string d in Directory.GetDirectories(BackupRoot))
            {
                string n = Path.GetFileName(d);
                DateTime ignored;
                if (n.Length == 10 && Fmt.TryParseDay(n, out ignored)) list.Add(n);
            }
            list.Sort(string.CompareOrdinal);
            list.Reverse();
            return list;
        }

        /// <summary>The safety copies there are (<see cref="BeforeDelete"/>, <see cref="BeforeRestore"/> and those of restores
        /// that were cut off, <see cref="IsCutRestore"/>), newest first.</summary>
        public List<string> SafetyCopies()
        {
            var list = new List<string>();
            if (!Directory.Exists(BackupRoot)) return list;
            foreach (string d in Directory.GetDirectories(BackupRoot))
            {
                string n = Path.GetFileName(d);
                if (n.EndsWith(".partial", StringComparison.Ordinal)) continue;   // a copy that wasn't finished
                if (n == BeforeDelete || n == BeforeRestore || IsCutRestore(n)) list.Add(n);
            }
            list.Sort((a, b) => SafetyCopyTime(b).CompareTo(SafetyCopyTime(a)));
            return list;
        }

        /// <summary>When a backup folder was made (its last write), or DateTime.MinValue when that can't be read.</summary>
        public DateTime SafetyCopyTime(string name)
        {
            try { return Directory.GetLastWriteTime(Path.Combine(BackupRoot, name)); }
            catch { return DateTime.MinValue; }
        }

        /// <summary>The copy of the data from just before a restore that was cut off, to offer at start; null when there is none
        /// (the usual case), or when nothing had been replaced yet: then the copy says nothing new and goes.</summary>
        public string UnfinishedRestore()
        {
            lock (_lock) { if (_readOnly) return null; }
            string copy = Path.Combine(BackupRoot, RestoreUnfinished);
            if (!Directory.Exists(copy)) return null;
            if (File.Exists(Path.Combine(copy, RestoredMark))) { NameRestoreCopy(RestoreUnfinished); return null; }
            if (!SameAsData(copy)) return RestoreUnfinished;
            try { Directory.Delete(copy, true); } catch (Exception ex) { Log.Error("deleting the restore's copy failed", ex); }
            return null;
        }

        /// <summary>A file put into the copy of a restore that is done but whose folder couldn't get its final name, so the
        /// next start doesn't take it for one that was cut off.</summary>
        const string RestoredMark = "restored.txt";

        /// <summary>The copy made for a restore that is done becomes "before-restore". The data is already back, so a folder
        /// that is held (open in Explorer, a virus scan) is no failure: it is marked, and the next start names it.</summary>
        void NameRestoreCopy(string from)
        {
            string src = Path.Combine(BackupRoot, from), dest = Path.Combine(BackupRoot, BeforeRestore);
            try
            {
                if (Directory.Exists(dest)) Directory.Delete(dest, true);
                Directory.Move(src, dest);
                src = dest;
                string mark = Path.Combine(dest, RestoredMark);
                if (File.Exists(mark)) File.Delete(mark);
            }
            catch (Exception ex)
            {
                Log.Error("naming the restore's copy failed", ex);
                try { File.WriteAllText(Path.Combine(src, RestoredMark), "The restore this copy was made for is done."); }
                catch (Exception ex2) { Log.Error("marking the restore's copy failed", ex2); }
            }
        }

        /// <summary>Whether a copy holds exactly the data files that are in the data folder (no, when one can't be read).</summary>
        bool SameAsData(string copy)
        {
            try { return SameFiles(copy); }
            catch (Exception ex) { Log.Error("comparing a copy with the data failed", ex); return false; }
        }

        bool SameFiles(string copy)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in Directory.GetFiles(_dir)) if (IsDataFile(Path.GetFileName(f))) names.Add(Path.GetFileName(f));
            string[] copied = Directory.GetFiles(copy);
            if (copied.Length != names.Count) return false;
            foreach (string f in copied)
            {
                string here = Path.Combine(_dir, Path.GetFileName(f));
                if (!names.Contains(Path.GetFileName(f)) || new FileInfo(f).Length != new FileInfo(here).Length) return false;
                byte[] a = File.ReadAllBytes(f), b = File.ReadAllBytes(here);
                for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            }
            return true;
        }

        /// <summary>Gives the copy of a cut-off restore a name of its own, so the next restore's copy doesn't take its place:
        /// it may be the only one that has everything. Returns the new name, or null when there is none.</summary>
        public string KeepUnfinishedRestore()
        {
            string from = UnfinishedRestore();
            if (from == null) return null;
            string name = CutRestore;
            for (int i = 2; Directory.Exists(Path.Combine(BackupRoot, name)); i++) name = CutRestore + "-" + i.ToString(Fmt.Inv);
            Directory.Move(Path.Combine(BackupRoot, from), Path.Combine(BackupRoot, name));
            return name;
        }

        /// <summary>Replace all current data with a backup. The current data is first saved to backups/before-restore, so
        /// restoring that copy itself swaps the two: it is written under a passing name and takes its place at the end.
        /// All or nothing: when a file can't be read or replaced (in use, a full disk), the files go back as they were.</summary>
        public void RestoreBackup(string name)
        {
            string src = Path.Combine(BackupRoot, name ?? "");
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || name.Contains("..") || !Directory.Exists(src))
                throw new UserException("That backup no longer exists.");
            lock (_lock) { if (_readOnly) throw new UserException(ReadOnlyText); }
            // Finishing a restore that was cut off: its copy keeps its name until all of it is back, so being cut off again
            // offers that copy again, not the damaged data. Any other restore first puts such a copy out of its own way.
            bool again = name == RestoreUnfinished;
            if (!again) KeepUnfinishedRestore();
            string fresh = again ? BeforeRestore + ".cut" : RestoreUnfinished;
            CreateBackup(fresh, true);
            lock (_saveLock)
            {
                lock (_lock)
                {
                    string keepBackupDay = _settings.LastBackup;
                    bool reading = false;
                    try { ReplaceFiles(src); reading = true; Load(); }
                    catch (Exception ex)
                    {
                        Log.Error("restore failed", ex);
                        string saved = Path.Combine(BackupRoot, fresh);
                        bool back = PutFilesBack(saved);
                        // reading the backup had already emptied the memory: it must not be saved over the files like that
                        if (reading) try { Load(); } catch (Exception ex2) { Log.Error("reading the data back failed", ex2); _readOnly = true; back = false; }
                        if (!back) throw new UserException("The backup couldn't be restored: " + ex.Message + "\n\nYour data from just before is in " + saved);
                        try { Directory.Delete(saved, true); } catch (Exception ex2) { Log.Error("deleting the restore's copy failed", ex2); }
                        throw new UserException("The backup couldn't be restored, so your data is as it was: " + ex.Message);
                    }
                    _settings.LastBackup = keepBackupDay ?? _settings.LastBackup;
                    _dirtySettings = true;
                }
                NameRestoreCopy(fresh);
            }
            Save();
            // a cut-off restore's copy has done its work: what it held is the data again
            if (IsCutRestore(name)) try { Directory.Delete(src, true); } catch (Exception ex) { Log.Error("deleting the cut-off restore's copy failed", ex); }
        }

        /// <summary>The data files in the data folder replaced by the ones in src.</summary>
        void ReplaceFiles(string src)
        {
            foreach (string f in Directory.GetFiles(_dir))
                if (IsDataFile(Path.GetFileName(f))) File.Delete(f);
            foreach (string f in Directory.GetFiles(src))
                if (IsDataFile(Path.GetFileName(f))) CopyFile(f, Path.Combine(_dir, Path.GetFileName(f)), true);
        }

        /// <summary>After a restore that failed: the data folder as it was, from the copy made just before. File by file, so
        /// one that is stuck doesn't keep the others away. False when a file couldn't be put back.</summary>
        bool PutFilesBack(string saved)
        {
            bool all = true;
            foreach (string f in Directory.GetFiles(_dir))
            {
                if (!IsDataFile(Path.GetFileName(f)) || File.Exists(Path.Combine(saved, Path.GetFileName(f)))) continue;
                try { File.Delete(f); } catch (Exception ex) { all = false; Log.Error("restore: " + f, ex); }
            }
            foreach (string f in Directory.GetFiles(saved))
            {
                try { File.Copy(f, Path.Combine(_dir, Path.GetFileName(f)), true); }
                catch (Exception ex) { all = false; Log.Error("restore: " + f, ex); }
            }
            return all;
        }
    }
}
