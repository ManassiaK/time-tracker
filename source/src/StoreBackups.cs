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
        public const int KeepBackups = 14;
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

        static bool IsDataFile(string name)
        {
            name = name.ToLowerInvariant();
            return (name.EndsWith(".tsv") || name.EndsWith(".ini")) && !name.EndsWith(".tmp");
        }

        /// <summary>Copy all data files into backups/name (replacing an older copy with that name).</summary>
        public void CreateBackup(string name)
        {
            lock (_lock) { if (_readOnly) throw new UserException(ReadOnlyText); }
            Save();
            lock (_saveLock)
            {
                string dest = Path.Combine(BackupRoot, name);
                string tmp = dest + ".partial";
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                Directory.CreateDirectory(tmp);
                foreach (string f in Directory.GetFiles(_dir))
                    if (IsDataFile(Path.GetFileName(f))) File.Copy(f, Path.Combine(tmp, Path.GetFileName(f)), true);
                if (Directory.Exists(dest)) Directory.Delete(dest, true);
                Directory.Move(tmp, dest);
            }
        }

        /// <summary>Daily automatic backup; keeps the newest KeepBackups. True if one was made.</summary>
        public bool AutoBackup(DateTime today)
        {
            string day = Fmt.Iso(today);
            lock (_lock) { if (_settings.LastBackup == day || _readOnly) return false; }
            CreateBackup(day);
            lock (_lock) { _settings.LastBackup = day; _dirtySettings = true; }
            Save();
            var dated = ListBackups();
            for (int i = KeepBackups; i < dated.Count; i++)
            {
                try { Directory.Delete(Path.Combine(BackupRoot, dated[i]), true); } catch (Exception ex) { Log.Error("prune backup failed", ex); }
            }
            CopyBackupOut(day);
            return true;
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

        /// <summary>Copy backups/name into the extra folder and keep its newest KeepBackups. Never throws: returns the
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
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                Directory.CreateDirectory(tmp);
                foreach (string f in Directory.GetFiles(src))
                    if (IsDataFile(Path.GetFileName(f))) File.Copy(f, Path.Combine(tmp, Path.GetFileName(f)), true);
                if (Directory.Exists(dest)) Directory.Delete(dest, true);
                Directory.Move(tmp, dest);
                List<string> copies = ListCopies();
                for (int i = KeepBackups; i < copies.Count; i++)
                {
                    try { Directory.Delete(Path.Combine(root, copies[i]), true); } catch (Exception ex) { Log.Error("prune backup copy failed", ex); }
                }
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

        /// <summary>Replace all current data with a backup. The current data is first saved to backups/before-restore.</summary>
        public void RestoreBackup(string name)
        {
            string src = Path.Combine(BackupRoot, name ?? "");
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || name.Contains("..") || !Directory.Exists(src))
                throw new UserException("That backup no longer exists.");
            lock (_lock) { if (_readOnly) throw new UserException(ReadOnlyText); }
            CreateBackup("before-restore");
            lock (_saveLock)
            {
                lock (_lock)
                {
                    foreach (string f in Directory.GetFiles(_dir))
                        if (IsDataFile(Path.GetFileName(f))) File.Delete(f);
                    foreach (string f in Directory.GetFiles(src))
                        if (IsDataFile(Path.GetFileName(f))) File.Copy(f, Path.Combine(_dir, Path.GetFileName(f)), true);
                    string keepBackupDay = _settings.LastBackup;
                    Load();
                    _settings.LastBackup = keepBackupDay ?? _settings.LastBackup;
                    _dirtySettings = true;
                }
            }
            Save();
        }
    }
}
