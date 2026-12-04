using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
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

        public string Exe { get { return Path.Combine(AppDir, Installer.ExeName); } }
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
    }

    /// <summary>Installs the running exe for this Windows user (no administrator rights): a copy under
    /// %LOCALAPPDATA%\Programs, shortcuts, an entry in Windows' Apps list, and the reverse. The setup file is the
    /// program itself under a name with "Setup" in it, so there is one build and nothing to unpack.</summary>
    public static class Installer
    {
        public const string ExeName = "TimeTracker.exe", LinkName = "Time Tracker.lnk";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TimeTracker";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunValue = "TimeTracker";

        /// <summary>"install", "uninstall", or null to start the program as usual.</summary>
        public static string Mode(string exePath, string[] args)
        {
            if (Array.IndexOf(args, "--uninstall") >= 0) return "uninstall";
            if (Array.IndexOf(args, "--setup") >= 0) return "install";
            string name = Path.GetFileNameWithoutExtension(exePath ?? "") ?? "";
            return name.IndexOf("setup", StringComparison.OrdinalIgnoreCase) >= 0 ? "install" : null;
        }

        /// <summary>The version already installed ("" when it has none), or null when nothing is installed.</summary>
        public static string InstalledVersion(SetupPaths p)
        {
            try
            {
                if (!File.Exists(p.Exe)) return null;
                return (FileVersionInfo.GetVersionInfo(p.Exe).ProductVersion ?? "").Trim();
            }
            catch { return null; }
        }

        public static bool SamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        public static void Install(SetupPaths p, bool desktopShortcut, bool autostart)
        {
            if (SamePath(p.Source, p.Exe))
                throw new UserException("This is the installed copy. To update, open the setup file you downloaded.");
            CloseRunning(p);
            try
            {
                Directory.CreateDirectory(p.AppDir);
                CopyExe(p);
                Directory.CreateDirectory(p.StartMenu);
                Shortcut(p.StartLink, p.Exe, p.AppDir);
                if (desktopShortcut) Shortcut(p.DesktopLink, p.Exe, p.AppDir);
                else File.Delete(p.DesktopLink);
                if (p.Real)
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
                    {
                        k.SetValue("DisplayName", "Time Tracker");
                        k.SetValue("DisplayVersion", Release.Version);
                        k.SetValue("DisplayIcon", p.Exe);
                        k.SetValue("InstallLocation", p.AppDir);
                        k.SetValue("UninstallString", "\"" + p.Exe + "\" --uninstall");
                        k.SetValue("EstimatedSize", (int)(new FileInfo(p.Exe).Length / 1024), RegistryValueKind.DWord);
                        k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                        k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    }
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (autostart) k.SetValue(RunValue, "\"" + p.Exe + "\" --minimized", RegistryValueKind.String);
                        else k.DeleteValue(RunValue, false);
                    }
                }
            }
            catch (UserException) { throw; }
            catch (Exception ex) { throw new UserException("Setup could not finish: " + ex.Message); }
        }

        public static void Uninstall(SetupPaths p, bool deleteData)
        {
            CloseRunning(p);
            try
            {
                File.Delete(p.DesktopLink);
                File.Delete(p.StartLink);
                if (p.Real)
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    {
                        string cur = k == null ? null : k.GetValue(RunValue) as string;
                        if (cur != null && cur.IndexOf(p.Exe, StringComparison.OrdinalIgnoreCase) >= 0) k.DeleteValue(RunValue, false);
                    }
                    Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
                }
                if (deleteData && Directory.Exists(p.DataDir)) Directory.Delete(p.DataDir, true);
                if (SamePath(p.Source, p.Exe)) DeleteAfterExit(p);   // Windows won't delete a running exe
                else
                {
                    File.Delete(p.Exe);
                    try { Directory.Delete(p.AppDir); } catch { }    // only when empty: never anything that isn't ours
                }
            }
            catch (Exception ex) { throw new UserException("Could not remove everything: " + ex.Message); }
        }

        static void DeleteAfterExit(SetupPaths p)
        {
            string cmd = "ping -n 4 127.0.0.1 >nul & del /q \"" + p.Exe + "\" & rmdir \"" + p.AppDir + "\"";
            Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + cmd + "\"")
            {
                CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath()
            });
        }

        static void CopyExe(SetupPaths p)
        {
            for (int i = 0; ; i++)
            {
                try { File.Copy(p.Source, p.Exe, true); return; }
                catch (IOException)
                {
                    if (i >= 20) throw new UserException("Time Tracker is still running. Quit it from its tray icon (right-click > Quit) and try again.");
                    Thread.Sleep(250);
                }
            }
        }

        /// <summary>Stops a running Time Tracker so its exe can be replaced: asks it to quit (it saves first), and ends the
        /// installed copy if it doesn't answer. With Real off only a copy running from AppDir is touched.</summary>
        static void CloseRunning(SetupPaths p)
        {
            if (p.Real)
            {
                bool asked = false;
                try { using (EventWaitHandle ev = EventWaitHandle.OpenExisting(WinPlatform.QuitEventName)) { ev.Set(); asked = true; } }
                catch { }
                for (int i = 0; asked && i < 40 && WinPlatform.AnotherInstanceRuns(); i++) Thread.Sleep(200);
            }
            int me = Process.GetCurrentProcess().Id;
            foreach (Process pr in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName)))
            {
                try
                {
                    if (pr.Id == me || !SamePath(pr.MainModule.FileName, p.Exe)) continue;
                    if (!pr.WaitForExit(2000)) { pr.Kill(); pr.WaitForExit(3000); }
                }
                catch { }
                finally { pr.Dispose(); }
            }
        }

        /// <summary>Writes a .lnk through the Windows Script Host object every Windows has.</summary>
        static void Shortcut(string link, string target, string workDir)
        {
            object shell = null, lnk = null;
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) throw new UserException("Windows would not create the shortcut (Windows Script Host is turned off).");
                shell = Activator.CreateInstance(t);
                lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
                Type lt = lnk.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { target });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { workDir });
                lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "See how long you use each program" });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
            }
            finally
            {
                if (lnk != null) Marshal.FinalReleaseComObject(lnk);
                if (shell != null) Marshal.FinalReleaseComObject(shell);
            }
        }
    }

    /// <summary>The setup window: one page of choices, then "ready"; or, from Windows' Apps list, remove and "removed".</summary>
    public sealed class SetupWizard : Form
    {
        readonly SetupPaths _p;
        readonly FlowLayoutPanel _body, _buttons;
        Label _error;

        public string Page { get; private set; }
        public Toggle Desktop, Autostart, Launch, DeleteData;
        public Button Primary;
        /// <summary>Starts the installed program at the end; the tests replace it.</summary>
        public Action<string> Start = delegate(string exe) { Process.Start(exe); };

        public SetupWizard(SetupPaths paths, bool uninstall)
        {
            _p = paths;
            AutoScaleMode = AutoScaleMode.None;
            Text = uninstall ? "Remove Time Tracker" : "Time Tracker Setup";
            Font = Theme.Base;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            try { Icon = AppIcon.Make(32); } catch { }
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.Px(500), Theme.Px(350));

            _buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, WrapContents = false,
                Padding = new Padding(Theme.Px(22), Theme.Px(12), Theme.Px(22), Theme.Px(18)), BackColor = Theme.Bg
            };
            _body = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                Padding = new Padding(Theme.Px(28), Theme.Px(24), Theme.Px(28), 0), BackColor = Theme.Bg
            };
            Controls.Add(_body);
            Controls.Add(_buttons);
            HandleCreated += delegate { Theme.DarkTitleBar(Handle); };
            if (uninstall) ShowRemove(); else ShowInstall();
        }

        int TextWidth { get { return ClientSize.Width - Theme.Px(56); } }

        void Begin(string page, string title, string sub)
        {
            Page = page;
            _body.SuspendLayout();
            _body.Controls.Clear();
            _buttons.Controls.Clear();
            _error = null;
            var head = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, Theme.Px(14)) };
            var pic = new PictureBox { Size = new Size(Theme.Px(44), Theme.Px(44)), Margin = new Padding(0, 0, Theme.Px(14), 0), SizeMode = PictureBoxSizeMode.Zoom };
            try { using (Icon ic = AppIcon.Make(Theme.Px(44))) pic.Image = ic.ToBitmap(); } catch { }
            var names = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
            names.Controls.Add(UI.MakeLabel(title, Theme.Title, Theme.Fg));
            names.Controls.Add(UI.MakeLabel(sub, Theme.Small, Theme.Muted));
            head.Controls.Add(pic);
            head.Controls.Add(names);
            _body.Controls.Add(head);
        }

        void Text_(string text, Color color, Font font)
        {
            Label l = UI.MakeLabel(text, font, color);
            l.MaximumSize = new Size(TextWidth, 0);
            l.Margin = new Padding(0, 0, 0, Theme.Px(12));
            _body.Controls.Add(l);
        }

        Toggle Choice(string text, bool on)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, Theme.Px(8)) };
            var t = new Toggle { Checked = on, BackColor = Theme.Bg, Margin = new Padding(0, 0, Theme.Px(10), 0) };
            Label l = UI.MakeLabel(text, Theme.Base, Theme.Fg);
            l.Margin = new Padding(0, Theme.Px(2), 0, 0);
            l.Cursor = Cursors.Hand;
            l.Click += delegate { t.Checked = !t.Checked; };
            row.Controls.Add(t);
            row.Controls.Add(l);
            _body.Controls.Add(row);
            return t;
        }

        void Buttons(string primary, Action go, string other)
        {
            if (other != null)
            {
                Button c = UI.MakeButton(other, delegate { Close(); }, false);
                c.Margin = new Padding(Theme.Px(8), 0, 0, 0);
                c.MinimumSize = new Size(Theme.Px(84), Theme.Px(30));
                _buttons.Controls.Add(c);
            }
            Primary = UI.MakeButton(primary, delegate { go(); }, true);
            Primary.Margin = new Padding(0);
            Primary.MinimumSize = new Size(Theme.Px(96), Theme.Px(30));
            _buttons.Controls.Add(Primary);
            AcceptButton = Primary;
            _body.ResumeLayout();
            Primary.Select();
        }

        void Fail(string message)
        {
            if (_error == null)
            {
                _error = UI.MakeLabel("", Theme.Base, Theme.Bad);
                _error.MaximumSize = new Size(TextWidth, 0);
                _body.Controls.Add(_error);
            }
            _error.Text = message;
        }

        /// <summary>Runs a step with the wait cursor; a problem is shown on the page instead of ending the setup.</summary>
        bool Try(Action work)
        {
            Cursor = Cursors.WaitCursor;
            Primary.Enabled = false;
            try { work(); return true; }
            catch (Exception ex) { Fail(ex is UserException ? ex.Message : "Something went wrong: " + ex.Message); return false; }
            finally { Cursor = Cursors.Default; if (!Primary.IsDisposed) Primary.Enabled = true; }
        }

        // ------------------------------------------------------------ install
        void ShowInstall()
        {
            string old = Installer.InstalledVersion(_p), now = Release.Version;
            bool update = old != null;
            Begin("install", update ? "Update Time Tracker" : "Set up Time Tracker", "Version " + now);
            if (!update)
                Text_("Time Tracker shows how long you use each program. It runs quietly in the tray, next to the clock, " +
                      "and everything it records stays on this PC.", Theme.Fg, Theme.Base);
            else if (old == now || old == "")
                Text_("This version is already installed. Setting it up again keeps your tracked time and settings.", Theme.Fg, Theme.Base);
            else
                Text_("Version " + old + " is installed. Your tracked time and settings are kept.", Theme.Fg, Theme.Base);

            bool auto = !update;
            if (_p.Real) { try { auto = auto || WinPlatform.AutostartEnabled(); } catch { } }
            Desktop = Choice("Put a shortcut on the desktop", !update || File.Exists(_p.DesktopLink));
            Autostart = Choice("Start with Windows", auto);
            Text_("Installs for you only, without administrator rights, in\n" + _p.AppDir, Theme.Muted, Theme.Small);
            Buttons(update ? "Update" : "Install", DoInstall, "Cancel");
        }

        void DoInstall()
        {
            bool desktop = Desktop.Checked;
            if (Try(delegate { Installer.Install(_p, desktop, Autostart.Checked); })) ShowReady(desktop);
        }

        void ShowReady(bool desktop)
        {
            Begin("ready", "Time Tracker is ready", "Version " + Release.Version);
            Text_("You can open it from " + (desktop ? "the desktop or the Start menu." : "the Start menu.") +
                  " While it runs, its icon sits in the tray next to the clock: click it for today's numbers, right-click it to pause or quit.",
                  Theme.Fg, Theme.Base);
            Text_("To remove it later, go to Windows Settings > Apps > Installed apps.", Theme.Muted, Theme.Small);
            Launch = Choice("Open Time Tracker now", true);
            Buttons("Finish", delegate
            {
                if (Launch.Checked) { try { Start(_p.Exe); } catch { } }
                Close();
            }, null);
        }

        // ------------------------------------------------------------ remove
        void ShowRemove()
        {
            Begin("remove", "Remove Time Tracker", "Version " + (Installer.InstalledVersion(_p) ?? Release.Version));
            Text_("This removes the program, its shortcuts and its start with Windows entry.", Theme.Fg, Theme.Base);
            DeleteData = Choice("Also delete my tracked time and settings", false);
            Text_("Left off, your tracked time stays on this PC and is picked up again if you install Time Tracker later. " +
                  "Deleting it cannot be undone.", Theme.Muted, Theme.Small);
            Buttons("Remove", DoRemove, "Cancel");
        }

        void DoRemove()
        {
            bool data = DeleteData.Checked;
            if (!Try(delegate { Installer.Uninstall(_p, data); })) return;
            Begin("removed", "Time Tracker was removed", "Thanks for trying it");
            Text_(data ? "The program and everything it recorded are gone from this PC."
                       : "The program is gone. Your tracked time is still in\n" + _p.DataDir, Theme.Fg, Theme.Base);
            Buttons("Close", Close, null);
        }
    }
}
