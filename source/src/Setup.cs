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

        /// <summary>True when <paramref name="exePath"/> is the copy the setup installed (not one run from a folder).</summary>
        public static bool IsInstalledCopy(string exePath, SetupPaths p) { return SamePath(exePath, p.Exe) && File.Exists(p.Exe); }

        /// <summary>Opens the remove window of the installed copy (the same one Windows' Apps list opens).</summary>
        public static void OpenUninstall(SetupPaths p) { Process.Start(p.Exe, "--uninstall").Dispose(); }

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
                WinPlatform.Unblock(p.Exe);   // a downloaded setup file is marked "from the internet"; the installed copy shouldn't be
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
                        if (autostart) { k.SetValue(RunValue, "\"" + p.Exe + "\" --minimized", RegistryValueKind.String); WinPlatform.AllowAutostart(); }
                        else k.DeleteValue(RunValue, false);
                    }
                }
                // shortcuts last: if Windows refuses one, the install is complete enough to open and to remove
                Directory.CreateDirectory(p.StartMenu);
                Shortcut(p.StartLink, p.Exe, p.AppDir);
                if (desktopShortcut) Shortcut(p.DesktopLink, p.Exe, p.AppDir);
                else if (File.Exists(p.DesktopLink)) File.Delete(p.DesktopLink);
            }
            catch (UserException) { throw; }
            catch (Exception ex) { throw new UserException("Setup could not finish: " + ex.Message); }
        }

        /// <summary>True when the exe is the one running and so is still there: call <see cref="DeleteAfterExit"/> on the way out.</summary>
        public static bool Uninstall(SetupPaths p, bool deleteData)
        {
            CloseRunning(p);
            try
            {
                if (File.Exists(p.DesktopLink)) File.Delete(p.DesktopLink);
                if (File.Exists(p.StartLink)) File.Delete(p.StartLink);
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
                if (SamePath(p.Source, p.Exe)) return true;   // Windows won't delete a running exe
                if (File.Exists(p.Exe)) File.Delete(p.Exe);
                try { Directory.Delete(p.AppDir); } catch { }    // only when empty: never anything that isn't ours
                return false;
            }
            catch (Exception ex) { throw new UserException("Could not remove everything: " + ex.Message); }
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

        /// <summary>After an install: a Time Tracker that could not be asked to quit (an older version started from
        /// another folder) is still running, so opening the new one would only bring that one forward.</summary>
        public static bool OlderCopyRuns(SetupPaths p)
        {
            return p.Real && WinPlatform.AnotherInstanceRuns();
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

    /// <summary>The setup window, laid out like the app: the "Time Tracker" header with the category bar, choices as
    /// Settings rows (title, grey note, switch on the right), buttons under a line. Install then "ready"; or, from
    /// Windows' Apps list, remove then "removed".</summary>
    public sealed class SetupWizard : Form
    {
        readonly SetupPaths _p;
        readonly FlowLayoutPanel _body, _buttons;
        Label _error;
        bool _deleteOnClose;

        public string Page { get; private set; }
        public Toggle Desktop, Autostart, Launch, DeleteData;
        public Button Primary;
        /// <summary>Starts the installed program at the end; the tests replace it.</summary>
        public Action<string> Start = delegate(string exe) { Process.Start(exe); };

        const int Side = 24, WidthPx = 520;

        public SetupWizard(SetupPaths paths, bool uninstall)
        {
            _p = paths;
            AutoScaleMode = AutoScaleMode.None;
            Text = uninstall ? "Remove Time Tracker" : "Time Tracker Setup";
            Font = Theme.Base;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            try { Icon = AppIcon.Make(32); } catch { }
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.Px(WidthPx), Theme.Px(360));

            // header: the app's title line, then its category bar
            var header = new Panel { Dock = DockStyle.Top, Height = Theme.Px(76), BackColor = Theme.Bg };
            Label name = UI.MakeLabel("Time Tracker", Theme.Title, Theme.Fg);
            name.Location = new Point(Theme.Px(Side) - Theme.Px(3), Theme.Px(16));
            Label what = UI.MakeLabel("\u25CF   " + (uninstall ? "Remove" : "Setup"), Theme.Base, Theme.Muted);
            Label ver = UI.MakeLabel(Release.Version, Theme.Base, Theme.Muted);
            header.Controls.Add(name);
            header.Controls.Add(what);
            header.Controls.Add(ver);
            what.Location = new Point(name.Left + name.PreferredWidth + Theme.Px(18), name.Top + (name.PreferredHeight - what.PreferredHeight) / 2 + Theme.Px(1));
            ver.Location = new Point(ClientSize.Width - Theme.Px(Side) - ver.PreferredWidth, what.Top);
            header.Paint += PaintBar;

            var footer = new Panel { Dock = DockStyle.Bottom, Height = Theme.Px(66), BackColor = Theme.Bg };
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Grid)) e.Graphics.DrawLine(pen, Theme.Px(Side), 0, footer.Width - Theme.Px(Side), 0);
            };
            _buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
                Padding = new Padding(Theme.Px(Side), Theme.Px(15), 0, 0) /* right-to-left flow: this side padding lands on the right */, BackColor = Color.Transparent
            };
            footer.Controls.Add(_buttons);
            _body = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                Padding = new Padding(Theme.Px(Side), Theme.Px(14), Theme.Px(Side), 0), BackColor = Theme.Bg
            };
            Controls.Add(_body);
            Controls.Add(footer);
            Controls.Add(header);
            HandleCreated += delegate { Theme.DarkTitleBar(Handle); };
            FormClosed += delegate { if (_deleteOnClose) Installer.DeleteAfterExit(_p); };
            if (uninstall) ShowRemove(); else ShowInstall();
        }

        /// <summary>The main window's category bar, as decoration: the fixed category colours in a rounded strip.</summary>
        void PaintBar(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int[] slots = { 0, 1, 4, 2, 3, Theme.Slots };          // Work, Games, Social, Browsing, Entertainment, Other
            double[] share = { 0.40, 0.25, 0.11, 0.10, 0.06, 0.08 };
            int left = Theme.Px(Side), width = ((Control)sender).Width - 2 * left, h = Theme.Px(8), top = Theme.Px(60), gap = Math.Max(1, Theme.Px(2));
            using (var clip = new System.Drawing.Drawing2D.GraphicsPath())
            {
                clip.AddArc(left, top, h, h, 90, 180);
                clip.AddArc(left + width - h, top, h, h, 270, 180);
                clip.CloseFigure();
                g.SetClip(clip);
                double x = left;
                for (int i = 0; i < slots.Length; i++)
                {
                    double w = width * share[i];
                    using (var br = new SolidBrush(Theme.SlotColor(slots[i])))
                        g.FillRectangle(br, (float)x, top, (float)(i == slots.Length - 1 ? w : w - gap), h);
                    x += w;
                }
                g.ResetClip();
            }
        }

        int TextWidth { get { return ClientSize.Width - Theme.Px(2 * Side); } }

        void Begin(string page, string heading)
        {
            Page = page;
            _body.SuspendLayout();
            while (_body.Controls.Count > 0) _body.Controls[0].Dispose();
            while (_buttons.Controls.Count > 0) _buttons.Controls[0].Dispose();
            _error = null;
            Label h = UI.MakeLabel(heading, Theme.Big, Theme.Fg);
            h.Margin = new Padding(0, 0, 0, Theme.Px(8));
            _body.Controls.Add(h);
        }

        Label Note(string text, Color color)
        {
            Label l = UI.MakeLabel(text, Theme.Base, color);
            l.MaximumSize = new Size(TextWidth, 0);
            l.Margin = new Padding(0, 0, 0, Theme.Px(14));
            _body.Controls.Add(l);
            return l;
        }

        /// <summary>A row like the ones in Settings: title and grey note on the left, the switch on the right.</summary>
        Toggle Choice(string title, string note, bool on)
        {
            var row = new TableLayoutPanel
            {
                ColumnCount = 2, RowCount = 1, AutoSize = true, Margin = new Padding(0, 0, 0, Theme.Px(14)),
                MinimumSize = new Size(TextWidth, 0), MaximumSize = new Size(TextWidth, 0), BackColor = Theme.Bg
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var t = new Toggle { Checked = on, BackColor = Theme.Bg, Anchor = AnchorStyles.Right, Margin = new Padding(Theme.Px(16), 0, 0, 0) };
            var text = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
            Label a = UI.MakeLabel(title, Theme.Base, Theme.Fg);
            Label b = UI.MakeLabel(note, Theme.Small, Theme.Muted);
            b.MaximumSize = new Size(TextWidth - Theme.Px(80), 0);
            b.Margin = new Padding(0, Theme.Px(3), 0, 0);
            EventHandler flip = delegate { t.Checked = !t.Checked; };
            a.Click += flip;
            b.Click += flip;
            text.Controls.Add(a);
            text.Controls.Add(b);
            row.Controls.Add(text, 0, 0);
            row.Controls.Add(t, 1, 0);
            _body.Controls.Add(row);
            return t;
        }

        void Buttons(string primary, Action go, string other)
        {
            if (other != null)
            {
                Button c = UI.MakeButton(other, delegate { Close(); }, false);
                c.Margin = new Padding(Theme.Px(8), 0, 0, 0);
                c.MinimumSize = new Size(Theme.Px(88), Theme.Px(34));
                _buttons.Controls.Add(c);
            }
            Primary = UI.MakeButton(primary, delegate { go(); }, true);
            Primary.Margin = new Padding(0);
            Primary.MinimumSize = new Size(Theme.Px(104), Theme.Px(34));
            _buttons.Controls.Add(Primary);
            AcceptButton = Primary;
            _body.ResumeLayout();
            // as tall as the page needs
            int need = 0;
            foreach (Control c in _body.Controls) need = Math.Max(need, c.Bottom + c.Margin.Bottom);
            ClientSize = new Size(ClientSize.Width, Theme.Px(76 + 66) + Math.Max(Theme.Px(150), need + Theme.Px(6)));
            Primary.Select();
        }

        void Fail(string message)
        {
            if (_error == null) _error = Note("", Theme.Bad);
            _error.Text = message;
            int need = _error.Bottom + Theme.Px(20);
            if (need > _body.Height) ClientSize = new Size(ClientSize.Width, ClientSize.Height + need - _body.Height);
        }

        /// <summary>Runs a step with the wait cursor; a problem is shown on the page instead of ending the setup.</summary>
        bool Try(string busy, Action work)
        {
            Button b = Primary;
            string text = b.Text;
            Cursor = Cursors.WaitCursor;
            b.Text = busy;
            b.Enabled = false;
            Refresh();   // closing a running copy can take a few seconds: say so first
            try { work(); return true; }
            catch (Exception ex)
            {
                Fail(ex is UserException ? ex.Message : "Something went wrong: " + ex.Message);
                b.Text = text;
                b.Enabled = true;
                return false;
            }
            finally { Cursor = Cursors.Default; }
        }

        // ------------------------------------------------------------ install
        void ShowInstall()
        {
            string old = Installer.InstalledVersion(_p), now = Release.Version;
            bool update = old != null;
            Begin("install", update ? "Update on this PC" : "Install on this PC");
            if (!update)
                Note("Time Tracker shows how long you use each program. It runs quietly in the tray, next to the clock, " +
                     "and everything it records stays on this PC.", Theme.Fg);
            else if (old == now || old == "")
                Note("This version is already installed. Installing it again keeps your tracked time and settings.", Theme.Fg);
            else
                Note("Version " + old + " is installed. Updating keeps your tracked time and settings.", Theme.Fg);

            bool auto = !update;
            if (_p.Real) { try { auto = auto || WinPlatform.AutostartEnabled(); } catch { } }
            Desktop = Choice("Desktop shortcut", "An icon on the desktop. Time Tracker is always in the Start menu too.", !update || File.Exists(_p.DesktopLink));
            Autostart = Choice("Start with Windows", "Launch quietly in the tray when you sign in, so no time is missed.", auto);
            Label where = Note("No administrator rights needed. Installs for you only, in " + _p.AppDir, Theme.Muted);
            where.Font = Theme.Small;
            Buttons(update ? "Update" : "Install", DoInstall, "Cancel");
        }

        void DoInstall()
        {
            bool desktop = Desktop.Checked, auto = Autostart.Checked;
            if (Try("Installing...", delegate { Installer.Install(_p, desktop, auto); })) ShowReady(desktop);
        }

        void ShowReady(bool desktop)
        {
            bool older = Installer.OlderCopyRuns(_p);
            Begin("ready", "Ready");
            Note("Open Time Tracker from " + (desktop ? "the desktop or the Start menu." : "the Start menu.") +
                 " While it runs, its icon sits in the tray next to the clock: click it for today's numbers, right-click it to pause or quit.",
                 Theme.Fg);
            if (older)
                Note("An older Time Tracker is still running. Quit it from its tray icon (right-click > Quit), then open the new one.", Theme.Warn);
            Launch = Choice("Open Time Tracker now", "To remove it later: Windows Settings > Apps > Installed apps.", !older);
            Buttons("Finish", delegate
            {
                if (Launch.Checked) { try { Start(_p.Exe); } catch { } }
                Close();
            }, null);
        }

        // ------------------------------------------------------------ remove
        void ShowRemove()
        {
            if (Installer.InstalledVersion(_p) == null)
            {
                Begin("missing", "Not installed");
                Note("Time Tracker is not installed on this PC, so there is nothing to remove.", Theme.Fg);
                Buttons("Close", Close, null);
                return;
            }
            Begin("remove", "Remove from this PC");
            Note("This removes the program, its shortcuts and its start with Windows entry.", Theme.Fg);
            DeleteData = Choice("Also delete my tracked time and settings",
                                "Left off, they stay on this PC and are picked up if you install Time Tracker again. Deleting cannot be undone.", false);
            Buttons("Remove", DoRemove, "Cancel");
        }

        void DoRemove()
        {
            bool data = DeleteData.Checked;
            if (!Try("Removing...", delegate { _deleteOnClose = Installer.Uninstall(_p, data); })) return;
            Begin("removed", "Removed");
            Note(data ? "The program and everything it recorded are gone from this PC."
                      : "The program is gone. Your tracked time is still in " + _p.DataDir, Theme.Fg);
            Buttons("Close", Close, null);
        }
    }
}
