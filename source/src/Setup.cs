using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TimeTracker
{
    /// <summary>Where an install goes. The tests point every folder at a temp dir and leave Real off, so nothing
    /// outside those folders (registry, a running copy) is touched.</summary>
    public sealed class SetupPaths
    {
        /// <summary>The exe that is running the setup: it is copied to AppDir as the installed program.</summary>
        public string Source;
        public string AppDir, Desktop, StartMenu, DataDir;
        /// <summary>Write the registry (Apps list, start with Windows) and ask a running copy to quit.</summary>
        public bool Real;
        /// <summary>A copy run from a folder of someone's own, updated where it is: only its exe changes, whatever its name.</summary>
        public bool Loose;
        public string FileName = Installer.ExeName;
        /// <summary>The version this setup installs.</summary>
        public string Version = Release.Version;
        /// <summary>For tests and pictures: the version that is installed, when it isn't the file's own; and what day it is.</summary>
        public string Installed;
        public DateTime Today = DateTime.Today;

        public string Exe { get { return Path.Combine(AppDir, FileName); } }
        public string DesktopLink { get { return Path.Combine(Desktop, Installer.LinkName); } }
        public string StartLink { get { return Path.Combine(StartMenu, Installer.LinkName); } }

        public static SetupPaths ForThisPc()
        {
            return new SetupPaths
            {
                Source = Application.ExecutablePath,
                AppDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Time Tracker"),
                Desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                StartMenu = Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TimeTracker"),
                Real = true
            };
        }

        /// <summary>The same, but for the exe behind --copy when Settings sent one (<see cref="Installer.UpdateCall"/>).</summary>
        public static SetupPaths ForThisPc(string[] args)
        {
            SetupPaths p = ForThisPc();
            int i = Array.IndexOf(args, "--copy") + 1;
            if (i == 0 || i >= args.Length || !Installer.IsTimeTracker(args[i])) return p;   // never anyone else's file
            string exe = Path.GetFullPath(args[i]);
            p.AppDir = Path.GetDirectoryName(exe); p.FileName = Path.GetFileName(exe); p.Loose = true;
            return p;
        }
    }

    /// <summary>One install or removal while it runs: it tells how far it is, and what came of it.</summary>
    public sealed class SetupRun
    {
        /// <summary>Called on the working thread as each step begins: what it does, and how much is done (0 to 1).</summary>
        public Action<string, double> At;
        /// <summary>The Time Tracker that was running and was asked to close (its exe), or null.</summary>
        public string Ran;
        /// <summary>Something that didn't work without spoiling the rest, for the last page; or null.</summary>
        public string Warning;
        /// <summary>After a removal: the exe is the one running, so it goes on the way out (<see cref="Installer.DeleteAfterExit"/>).</summary>
        public bool ExeAfter;
        /// <summary>After a removal: the tracked time is in the Recycle Bin.</summary>
        public bool DataGone;
        /// <summary>After a removal with the tracked time: whether the phone view's online copy is deleted. Null: there was none.</summary>
        public bool? OnlineGone;

        public void Say(string step, double done) { if (At != null) At(step, done); }
    }

    /// <summary>Installs the running exe for this Windows user (no administrator rights): a copy under
    /// %LOCALAPPDATA%\Programs, shortcuts, an entry in Windows' Apps list, and the reverse. The setup file is the
    /// program itself under a name with "Setup" in it, so there is one build and nothing to unpack. Its window is
    /// <see cref="SetupWizard"/>.</summary>
    public static class Installer
    {
        public const string ExeName = "TimeTracker.exe", LinkName = "Time Tracker.lnk";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TimeTracker";
        /// <summary>Where the program comes from, for Windows' Apps list and the last page.</summary>
        public const string Publisher = "ManassiaK", WebPage = "https://manassiak.github.io/time-tracker/";
        /// <summary>What Settings' "Update now" starts the new setup with: install at once, nothing left to choose.</summary>
        public const string UpdateArgs = "--setup --update";

        /// <summary>The same for the copy that is running: one that isn't installed is updated where it is, not installed beside itself.</summary>
        public static string UpdateCall(string exe, SetupPaths installed)
        {
            return IsInstalledCopy(exe, installed) ? UpdateArgs : UpdateArgs + " --copy \"" + exe + "\"";
        }

        /// <summary>Puts a folder in the Recycle Bin, true when it is gone (the tests have a bin of their own).</summary>
        public static Func<string, bool> Recycle = WinShell.Recycle;

        /// <summary>"install", "update" (straight on, from Settings), "uninstall", or null to start the program as usual.</summary>
        public static string Mode(string exePath, string[] args)
        {
            if (Array.IndexOf(args, "--uninstall") >= 0) return "uninstall";
            if (Array.IndexOf(args, "--setup") >= 0) return Array.IndexOf(args, "--update") >= 0 ? "update" : "install";
            string name = Path.GetFileNameWithoutExtension(exePath ?? "") ?? "";
            return name.IndexOf("setup", StringComparison.OrdinalIgnoreCase) >= 0 ? "install" : null;
        }

        /// <summary>The version already installed ("" when it has none), or null when nothing is installed.</summary>
        public static string InstalledVersion(SetupPaths p)
        {
            try
            {
                if (!File.Exists(p.Exe)) return null;
                return p.Installed ?? (FileVersionInfo.GetVersionInfo(p.Exe).ProductVersion ?? "").Trim();
            }
            catch { return null; }
        }

        /// <summary>True when <paramref name="exePath"/> is the copy the setup installed (not one run from a folder).</summary>
        public static bool IsInstalledCopy(string exePath, SetupPaths p) { return SamePath(exePath, p.Exe) && File.Exists(p.Exe); }

        /// <summary>Opens the remove window of the installed copy (the same one Windows' Apps list opens).</summary>
        public static void OpenUninstall(SetupPaths p) { Process.Start(p.Exe, "--uninstall").Dispose(); }

        public static bool SamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        /// <summary>Installs, or updates what is there. <paramref name="bring"/>: tracked time from another PC to start with. What
        /// Windows refuses on the side (a shortcut) is a warning in <paramref name="run"/>, not a failure.</summary>
        public static void Install(SetupPaths p, bool desktopShortcut, bool autostart, DataFolder bring = null, SetupRun run = null)
        {
            run = run ?? new SetupRun();
            if (SamePath(p.Source, p.Exe))
                throw new UserException("This is the installed copy. To update, open the setup file you downloaded.");
            run.Say("Getting ready", 0.1);
            CloseRunning(p, run);
            try
            {
                if (bring != null) MustBeClosed(p);
                run.Say("Copying the program", 0.35);
                Directory.CreateDirectory(p.AppDir);
                CopyExe(p);
                if (bring != null) { run.Say("Bringing your tracked time over", 0.6); bring.CopyTo(p.DataDir); }
                if (p.Loose) return;
                run.Say("Adding it to Windows", 0.8);
                if (p.Real) Register(p, autostart);
            }
            catch (UserException) { throw; }
            catch (Exception ex) { Log.Error("the install failed", ex); throw new UserException(ex.Message); }
            Shortcuts(p, desktopShortcut, run);
        }

        /// <summary>Takes the entry out of Windows' Apps list again.</summary>
        public static void Unregister() { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); }

        /// <summary>The entry in Windows' Apps list, and the start with Windows.</summary>
        public static void Register(SetupPaths p, bool autostart)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "Time Tracker");
                k.SetValue("DisplayVersion", p.Version);
                k.SetValue("DisplayIcon", p.Exe);
                k.SetValue("Publisher", Publisher);
                k.SetValue("URLInfoAbout", WebPage);
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", Fmt.Inv));
                k.SetValue("InstallLocation", p.AppDir);
                k.SetValue("UninstallString", "\"" + p.Exe + "\" --uninstall");
                k.SetValue("EstimatedSize", (int)(new FileInfo(p.Exe).Length / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            WinPlatform.SetAutostart(autostart, p.Exe);
        }

        /// <summary>Last, and each by itself: if Windows refuses one (it can guard the desktop), the program is installed all the same.</summary>
        static void Shortcuts(SetupPaths p, bool desktop, SetupRun run)
        {
            bool start = true, desk = true;
            try { Directory.CreateDirectory(p.StartMenu); WinShell.MakeShortcut(p.StartLink, p.Exe, p.AppDir, "See how long you use each program"); }
            catch (Exception ex) { start = false; Log.Error("the Start menu shortcut failed", ex); }
            try
            {
                if (desktop) WinShell.MakeShortcut(p.DesktopLink, p.Exe, p.AppDir, "See how long you use each program");
                else if (File.Exists(p.DesktopLink)) File.Delete(p.DesktopLink);
            }
            catch (Exception ex) { desk = false; Log.Error("the desktop shortcut failed", ex); }
            if (start && desk) return;
            run.Warning = start ? (desktop ? "Windows refused the desktop shortcut. Time Tracker is in the Start menu."
                                           : "The desktop shortcut couldn't be removed. You can delete it yourself.")
                        : desk && desktop ? "Windows refused the Start menu shortcut. Use the one on the desktop."
                        : "Windows refused the shortcuts. The program is in " + p.AppDir;
        }

        /// <summary>Removes the program. The tracked time goes to the Recycle Bin when asked, else it stays. The entry in the Apps list
        /// goes last, so a removal that fails halfway can be tried again from there.</summary>
        public static void Uninstall(SetupPaths p, bool deleteData, SetupRun run = null)
        {
            run = run ?? new SetupRun();
            run.Say("Getting ready", 0.1);
            CloseRunning(p, run);
            if (deleteData) MustBeClosed(p);
            try
            {
                run.Say("Removing its shortcuts", 0.35);
                if (File.Exists(p.DesktopLink)) File.Delete(p.DesktopLink);
                if (File.Exists(p.StartLink)) File.Delete(p.StartLink);
                if (p.Real) WinPlatform.RemoveAutostart(p.Exe);
                if (deleteData && Directory.Exists(p.DataDir))
                {
                    DeleteOnline(p, run);   // first: the key to it goes with the folder
                    run.Say("Moving your tracked time to the Recycle Bin", 0.6);
                    run.DataGone = Recycle(p.DataDir);
                    if (!run.DataGone) run.Warning = "Your tracked time couldn't be moved to the Recycle Bin, so it is still on this PC.";
                }
                run.Say("Removing the program", 0.8);
                if (File.Exists(Fresh(p))) File.Delete(Fresh(p));
                if (SamePath(p.Source, p.Exe)) run.ExeAfter = true;   // Windows won't delete a running exe
                else
                {
                    if (File.Exists(p.Exe)) File.Delete(p.Exe);
                    try { Directory.Delete(p.AppDir); } catch { }    // only when empty: never anything that isn't ours
                }
                if (p.Real) Unregister();
            }
            catch (Exception ex) { Log.Error("the removal failed", ex); throw new UserException(ex.Message); }
        }

        /// <summary>How long a removal waits for the relay, in milliseconds.</summary>
        public static int OnlineWait = 3000;

        /// <summary>The phone view's copy on the relay (docs/phone/PROTOCOL.md) goes with the tracked time. Nothing of it stops or holds up a
        /// removal: a copy that can't be reached now runs out by itself. Nothing is logged: what fails here can have the link in it.</summary>
        static void DeleteOnline(SetupPaths p, SetupRun run)
        {
            if (PhoneLink.Relay.Length == 0 || (!p.Real && PhoneLink.Send == PhoneLink.Http)) return;
            try
            {
                byte[] k, w;
                if (!Service.ReadPhoneKey(p.DataDir, WinPlatform.Unprotect, out k, out w)) return;
                run.OnlineGone = false;
                run.Say("Deleting the online copy for your phone", 0.45);
                var ask = new PhoneRequest { Method = "DELETE", Path = "/v1/f/" + PhoneCrypto.Hex(PhoneCrypto.Derive(k).Id), Token = PhoneCrypto.B64Url(w) };
                PhoneReply reply = null;
                // a background thread: one that still waits for its answer must not keep the uninstaller, and so its exe, alive
                var t = new Thread(() => { try { reply = PhoneLink.Send(PhoneLink.Relay, ask); } catch (Exception) { } }) { IsBackground = true, Name = "phone" };
                t.Start();
                if (t.Join(OnlineWait) && reply != null && reply.FromRelay) run.OnlineGone = reply.Status == 204 || reply.Status == 404;
            }
            catch (Exception) { }
        }

        /// <summary>Deletes the exe once nothing holds it any more (it retries for about a minute), then its folder if
        /// that is empty. A hidden cmd does it, because the program can't delete itself while it runs.</summary>
        public static void DeleteAfterExit(SetupPaths p)
        {
            string cmd = "for /l %i in (1,1,60) do @(del /q \"" + p.Exe + "\" >nul 2>&1 & if not exist \"" + p.Exe + "\" (rmdir \"" + p.AppDir +
                         "\" >nul 2>&1 & exit) else (ping -n 2 127.0.0.1 >nul))";
            try
            {
                Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + cmd + "\"")
                {
                    CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath()
                }).Dispose();
            }
            catch { }
        }

        /// <summary>After an install: a Time Tracker that could not be asked to quit (an older version, or one started as
        /// administrator) is still running, so opening the new one would only bring that one forward.</summary>
        public static bool OlderCopyRuns(SetupPaths p)
        {
            return p.Real && WinPlatform.AnotherInstanceRuns();
        }

        const string StillRuns = "Time Tracker is still running. Quit it from its tray icon (right-click > Quit) and try again.";

        /// <summary>A copy that can't be asked to quit would save its own numbers over the tracked time that comes or goes.</summary>
        static void MustBeClosed(SetupPaths p) { if (OlderCopyRuns(p)) throw new UserException(StillRuns); }

        static string Fresh(SetupPaths p) { return p.Exe + ".new"; }

        /// <summary>How often, four times a second, it tries to replace an exe that is still in use.</summary>
        public static int Tries = 20;

        /// <summary>The new exe is copied beside the old one first and takes its place when it is whole: a full disk or a power cut
        /// halfway leaves the old one working.</summary>
        static void CopyExe(SetupPaths p)
        {
            string fresh = Fresh(p);
            try
            {
                File.Copy(p.Source, fresh, true);
                WinPlatform.Unblock(fresh);   // a downloaded setup file is marked "from the internet"; the installed copy shouldn't be
                for (int i = 0; ; i++)
                {
                    try
                    {
                        if (File.Exists(p.Exe)) File.Delete(p.Exe);
                        File.Move(fresh, p.Exe);
                        return;
                    }
                    catch (Exception ex)
                    {
                        if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;   // a running exe gives the second one
                        if (i >= Tries) throw new UserException(StillRuns);
                        Thread.Sleep(250);
                    }
                }
            }
            catch
            {
                try { if (File.Exists(p.Exe)) File.Delete(fresh); } catch { }
                throw;
            }
        }

        /// <summary>Stops a running Time Tracker so its exe can be replaced: asks it to quit (it saves first), and ends the
        /// installed copy if it doesn't answer. With Real off only a copy running from AppDir is touched.</summary>
        static void CloseRunning(SetupPaths p, SetupRun run)
        {
            var copies = new List<KeyValuePair<Process, string>>();   // with their files, which Windows no longer says once they close
            foreach (Process pr in Copies()) copies.Add(new KeyValuePair<Process, string>(pr, ExeOf(pr)));
            try
            {
                if (p.Real)
                {
                    bool asked = false;
                    try { using (EventWaitHandle ev = EventWaitHandle.OpenExisting(WinPlatform.QuitEventName)) { ev.Set(); asked = true; } }
                    catch { }
                    if (asked)
                    {
                        run.Say("Closing the running copy", 0.2);
                        foreach (var c in copies) if (c.Value != null && (run.Ran == null || SamePath(c.Value, p.Exe))) run.Ran = c.Value;
                    }
                    for (int i = 0; asked && i < 40 && WinPlatform.AnotherInstanceRuns(); i++) Thread.Sleep(200);
                }
                foreach (var c in copies)
                    try
                    {
                        if (c.Value == null || !SamePath(c.Value, p.Exe)) continue;
                        run.Ran = p.Exe;
                        if (!c.Key.WaitForExit(2000)) { c.Key.Kill(); c.Key.WaitForExit(3000); }
                    }
                    catch { }
            }
            finally { foreach (var c in copies) c.Key.Dispose(); }
        }

        /// <summary>The running programs that carry Time Tracker's name, without this one and other setups.</summary>
        static List<Process> Copies()
        {
            var list = new List<Process>();
            int me;
            using (Process self = Process.GetCurrentProcess()) me = self.Id;
            foreach (Process pr in Process.GetProcesses())
            {
                bool ours = false;
                try { ours = pr.Id != me && pr.ProcessName.StartsWith("TimeTracker", StringComparison.OrdinalIgnoreCase) && pr.ProcessName.IndexOf("setup", StringComparison.OrdinalIgnoreCase) < 0; }
                catch { }
                if (ours) list.Add(pr); else pr.Dispose();
            }
            return list;
        }

        /// <summary>The file of a running Time Tracker, or null when it isn't one (or Windows won't say).</summary>
        static string ExeOf(Process pr)
        {
            try
            {
                string f = pr.MainModule.FileName;
                return IsTimeTracker(f) ? f : null;
            }
            catch { return null; }
        }

        /// <summary>True when the file is a Time Tracker, by what it says about itself.</summary>
        public static bool IsTimeTracker(string file)
        {
            try { return FileVersionInfo.GetVersionInfo(file).ProductName == "Time Tracker"; }
            catch { return false; }
        }
    }
}
