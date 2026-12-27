using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using TimeTracker;

/// <summary>The setup: Installer, its window, and the first-run welcome that looks like it. Always in temp folders with Real off: no
/// shortcuts on the desktop, no running copy asked to quit, and the registry only through a stand-in (OtherRegistry).</summary>
static partial class UiTests
{
    static SetupPaths TempSetup()
    {
        string d = NewDir();
        Directory.CreateDirectory(Path.Combine(d, "desktop"));
        return new SetupPaths
        {
            Source = Application.ExecutablePath, AppDir = Path.Combine(d, "app"), Desktop = Path.Combine(d, "desktop"),
            StartMenu = Path.Combine(d, "start"), DataDir = Path.Combine(d, "data"), Real = false, Version = "2026.12.20.7"
        };
    }

    /// <summary>Tracked time on two days.</summary>
    static void Track(string dir)
    {
        var st = new UsageStore(dir);
        st.AddUsage("2026-12-01", 9, "a.exe", "", 600);
        st.AddUsage("2026-12-02", 9, "a.exe", "", 600);
        st.Save();
    }

    static string Refused(Action a) { try { a(); return null; } catch (UserException ex) { return ex.Message; } }

    static void TestSetup()
    {
        // the installed exe deletes itself after the window closes: a hidden cmd tries once a second until the file is
        // free. It starts first and is looked at again at the end, so its waits cost nothing here.
        SetupPaths gone = TempSetup();
        Directory.CreateDirectory(gone.AppDir);
        File.WriteAllText(gone.Exe, "x");
        var inUse = new FileStream(gone.Exe, FileMode.Open, FileAccess.Read, FileShare.None);
        Installer.DeleteAfterExit(gone);
        var since = System.Diagnostics.Stopwatch.StartNew();

        // a fake dwmapi.dll or xinput1_4.dll next to a downloaded setup file must never be loaded
        object[] dll = typeof(Installer).Assembly.GetCustomAttributes(typeof(DefaultDllImportSearchPathsAttribute), false);
        Check(dll.Length == 1 && ((DefaultDllImportSearchPathsAttribute)dll[0]).Paths == DllImportSearchPath.System32, "Windows libraries load from System32 only");

        Eq(null, Installer.Mode(@"C:\x\TimeTracker.exe", new string[0]), "the program itself starts as usual");
        Eq(null, Installer.Mode(@"C:\x\TimeTracker.exe", new[] { "--minimized" }), "start with Windows starts as usual");
        Eq("install", Installer.Mode(@"C:\x\TimeTrackerSetup.exe", new string[0]), "a file named Setup shows the setup");
        Eq("install", Installer.Mode(@"C:\Downloads\timetrackersetup (1).exe", new string[0]), "a renamed download is still the setup");
        Eq("install", Installer.Mode(@"C:\Temp\TimeTrackerSetup-2026.12.22.exe", new[] { "--setup" }), "an earlier version's Update now asks first");
        Eq("update", Installer.Mode(@"C:\Temp\TimeTrackerSetup-2026.12.22.exe", Installer.UpdateArgs.Split(' ')), "Update now goes straight on");
        Eq("uninstall", Installer.Mode(@"C:\x\TimeTracker.exe", new[] { "--uninstall" }), "--uninstall removes");

        // the update download is checked against this fingerprint ("abc" is the standard test input)
        string temp = NewDir(), abc = Path.Combine(temp, "abc.txt");
        File.WriteAllText(abc, "abc");
        Eq("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", Updater.Sha256(abc), "SHA-256 of a file");
        File.WriteAllText(Path.Combine(temp, "TimeTrackerSetup-2026.12.5.exe"), "x");
        File.WriteAllText(Path.Combine(temp, "TimeTrackerSetup.exe"), "x");
        string open = Path.Combine(temp, "TimeTrackerSetup-2026.12.6.exe");
        using (new FileStream(open, FileMode.Create, FileAccess.Write, FileShare.None)) Updater.CleanUp(temp);
        Eq(3, Directory.GetFiles(temp).Length, "the setup files of earlier updates go; one in use and anyone else's file stay");
        Updater.CleanUp(temp);
        Check(!File.Exists(open), "and that one goes next time");

        CheckInstaller();
        CheckAppsList();
        CheckOnlineCopy();
        CheckSetupWindow();
        CheckSetupMotion();

        while (since.ElapsedMilliseconds < 500) System.Threading.Thread.Sleep(20);   // time for its first try
        Check(File.Exists(gone.Exe), "a file still in use is not deleted yet");
        inUse.Dispose();
        for (int i = 0; i < 400 && Directory.Exists(gone.AppDir); i++) System.Threading.Thread.Sleep(25);
        Check(!File.Exists(gone.Exe) && !Directory.Exists(gone.AppDir), "once it is free, the exe and its empty folder go");
    }

    static void CheckInstaller()
    {
        SetupPaths p = TempSetup();
        Eq(null, Installer.InstalledVersion(p), "nothing installed yet");
        var steps = new List<double>();
        var run = new SetupRun { At = (text, part) => { Check(text.Length > 0, "a step has a name"); steps.Add(part); } };
        Installer.Install(p, true, true, null, run);
        Check(steps.Count >= 3 && steps[0] < steps[steps.Count - 1] && steps[steps.Count - 1] < 1 && steps.TrueForAll(s => steps.IndexOf(s) == 0 || s > steps[steps.IndexOf(s) - 1]), "it says how far it is, always forward");
        Eq(null, run.Warning, "and has nothing to warn about");
        Eq(new FileInfo(p.Source).Length, new FileInfo(p.Exe).Length, "install copies the program, all of it");
        Check(string.Equals(p.Exe, WinShell.ShortcutTarget(p.DesktopLink), StringComparison.OrdinalIgnoreCase), "the desktop shortcut opens it: " + WinShell.ShortcutTarget(p.DesktopLink));
        Check(string.Equals(p.Exe, WinShell.ShortcutTarget(p.StartLink), StringComparison.OrdinalIgnoreCase), "and so does the one in the Start menu");
        Check(Installer.InstalledVersion(p) != null, "the install is found afterwards");
        Check(Installer.IsInstalledCopy(p.Exe, p), "the installed exe knows it is the installed copy");
        Check(!Installer.IsInstalledCopy(p.Source, p), "a copy run from another folder is not");
        Installer.Install(p, false, false);
        Check(File.Exists(p.Exe) && !File.Exists(p.DesktopLink), "installing again without the desktop shortcut removes it");
        Check(Refused(() => Installer.Install(new SetupPaths { Source = p.Exe, AppDir = p.AppDir, Desktop = p.Desktop, StartMenu = p.StartMenu, DataDir = p.DataDir }, true, true)) != null, "the installed copy can't install over itself");

        // an exe that can't be replaced stays whole
        File.WriteAllText(p.Exe, "the old one");
        int tries = Installer.Tries;
        Installer.Tries = 1;
        try
        {
            using (new FileStream(p.Exe, FileMode.Open, FileAccess.Read, FileShare.Read))
                Check((Refused(() => Installer.Install(p, true, true)) ?? "").Contains("still running"), "a program that won't close is said to run still");
        }
        finally { Installer.Tries = tries; }
        Eq("the old one", File.ReadAllText(p.Exe), "and is left as it was");
        Eq(1, Directory.GetFiles(p.AppDir).Length, "with nothing beside it");

        // letters outside the PC's own code page, as in a user's folder
        SetupPaths far = TempSetup();
        far.AppDir = Path.Combine(far.AppDir, "\u0412\u0440\u0435\u043c\u044f \u6642\u9593 \u05d6\u05de\u05df");
        far.StartMenu = Path.Combine(far.StartMenu, "\u6642\u9593");
        run = new SetupRun();
        Installer.Install(far, true, false, null, run);
        Check(run.Warning == null && string.Equals(far.Exe, WinShell.ShortcutTarget(far.StartLink), StringComparison.OrdinalIgnoreCase), "shortcuts work in any script: " + WinShell.ShortcutTarget(far.StartLink));

        // a desktop Windows guards (here: one that isn't there) takes nothing away from the install
        SetupPaths guarded = TempSetup();
        guarded.Desktop = Path.Combine(guarded.Desktop, "not there");
        run = new SetupRun();
        Installer.Install(guarded, true, false, null, run);
        Check(File.Exists(guarded.Exe) && File.Exists(guarded.StartLink) && (run.Warning ?? "").Contains("Start menu"), "a refused desktop shortcut is only a warning: " + run.Warning);

        // tracked time from another PC
        SetupPaths moved = TempSetup();
        string backup = NewDir();
        Track(backup);
        Installer.Install(moved, false, false, DataFolder.Look(backup), null);
        Eq(2, DataFolder.Look(moved.DataDir).Days, "an install can start with the tracked time from another PC");

        // removing: files that aren't its own and the tracked time stay
        Track(p.DataDir);
        string other = Path.Combine(p.AppDir, "keep.txt");
        File.WriteAllText(other, "not ours");
        File.WriteAllText(p.Exe + ".new", "half a copy");
        run = new SetupRun();
        Installer.Uninstall(p, false, run);
        Check(!File.Exists(p.Exe) && !File.Exists(p.Exe + ".new") && !File.Exists(p.StartLink) && !run.ExeAfter, "uninstall removes the program and shortcuts");
        Check(File.Exists(other), "uninstall never deletes a file that isn't its own");
        Check(DataFolder.Look(p.DataDir) != null && !run.DataGone, "uninstall keeps the tracked time unless asked");

        Func<string, bool> real = Installer.Recycle;
        try
        {
            string binned = null;
            Installer.Recycle = d => { binned = d; return false; };
            run = new SetupRun();
            Installer.Uninstall(p, true, run);
            Check(binned == p.DataDir && !run.DataGone && run.Warning != null && DataFolder.Look(p.DataDir) != null, "a Recycle Bin that refuses: the tracked time stays, and it is said");
            Installer.Recycle = d => { Directory.Move(d, d + "-bin"); return true; };
            run = new SetupRun();
            Installer.Uninstall(p, true, run);
            Check(run.DataGone && run.Warning == null && !Directory.Exists(p.DataDir) && DataFolder.Look(p.DataDir + "-bin") != null, "when asked it goes to the Recycle Bin, whole");
        }
        finally { Installer.Recycle = real; }

        // run by the installed exe itself: Windows won't delete a running one
        SetupPaths self = TempSetup();
        Installer.Install(self, false, false);
        self.Source = self.Exe;
        run = new SetupRun();
        Installer.Uninstall(self, false, run);
        Check(run.ExeAfter && File.Exists(self.Exe), "its own exe is left for after the window closes");
    }

    /// <summary>Sets the phone view up in a data folder, as Tools > Phone does. Returns what a relay is asked to delete it.</summary>
    static string PairIn(string dir)
    {
        var st = new UsageStore(dir);
        var svc = new Service(st, new Tracker(st, () => new Sample("a.exe", null, "x", 0), null, 1.0), () => new DateTime(2026, 12, 3, 12, 0, 0));
        svc.PhoneProtect = WinPlatform.Protect; svc.PhoneUnprotect = WinPlatform.Unprotect; svc.PhoneMaySend = true;
        svc.PhonePair();
        byte[] k, w;
        Check(Service.ReadPhoneKey(dir, WinPlatform.Unprotect, out k, out w), "a data folder with the phone view on");
        return "DELETE /v1/f/" + PhoneCrypto.Hex(PhoneCrypto.Derive(k).Id) + " " + PhoneCrypto.B64Url(w);
    }

    /// <summary>Removing the tracked time takes the phone view's online copy along, and nothing about that can stop or hold up the removal.</summary>
    static void CheckOnlineCopy()
    {
        var asked = new List<string>();
        Func<string, bool> real = Installer.Recycle;
        SetupPaths p = null;
        int wait = Installer.OnlineWait;
        Eq(3000, wait, "a removal waits three seconds for the relay");
        Action there = () =>   // any file will do for the program: a real install takes a third of a second
        {
            p = TempSetup();
            p.Installed = p.Version;
            Directory.CreateDirectory(p.AppDir);
            File.WriteAllText(p.Exe, "the program");
            Track(p.DataDir);
        };
        Func<bool, bool, SetupRun> remove = (paired, data) =>
        {
            there();
            string want = paired ? PairIn(p.DataDir) : null;
            asked.Clear();
            var run = new SetupRun();
            Installer.Uninstall(p, data, run);
            Check(!File.Exists(p.Exe) && Directory.Exists(p.DataDir) != data && run.DataGone == data && run.Warning == null, "the removal itself is as ever");
            foreach (string a in asked) Check(a == "https://relay.invalid " + want + " with its folder", "the right copy, with its own token, before the folder went");   // never the token in a message
            return run;
        };
        Func<int, bool, Func<string, PhoneRequest, PhoneReply>> answers = (status, own) => (relay, q) =>
        {
            asked.Add(relay + " " + q.Method + " " + q.Path + " " + q.Token + (File.Exists(Path.Combine(p.DataDir, Service.PhoneKeyFile)) ? " with its folder" : ""));
            return new PhoneReply { Status = status, FromRelay = own };
        };
        try
        {
            Installer.Recycle = d => { Directory.Move(d, d + "-bin"); return true; };
            PhoneLink.Send = answers(204, true);
            Check(remove(true, true).OnlineGone == null && asked.Count == 0, "an exe that knows no relay asks nobody");
            PhoneLink.Relay = "https://relay.invalid";
            Check(remove(true, true).OnlineGone == true && asked.Count == 1, "the online copy goes with the tracked time");
            Check(remove(true, false).OnlineGone == null && asked.Count == 0 && File.Exists(Path.Combine(p.DataDir, Service.PhoneKeyFile)), "and stays with it: installing again goes on");
            Check(remove(false, true).OnlineGone == null && asked.Count == 0, "without the phone view there is nothing to delete");
            PhoneLink.Send = answers(404, true);
            Check(remove(true, true).OnlineGone == true && asked.Count == 1, "one that is gone already is gone");
            PhoneLink.Send = answers(204, false);
            Check(remove(true, true).OnlineGone == false && asked.Count == 1, "a login page's answer isn't the relay's");
            PhoneLink.Send = (relay, q) => { throw new InvalidOperationException("broken"); };
            Check(remove(true, true).OnlineGone == false, "a request that breaks changes nothing else");

            Thread held = null;
            using (var never = new ManualResetEvent(false))
            {
                Installer.OnlineWait = 300;
                PhoneLink.Send = (relay, q) => { held = Thread.CurrentThread; never.WaitOne(); return new PhoneReply { Status = 204, FromRelay = true }; };
                var time = System.Diagnostics.Stopwatch.StartNew();
                Check(remove(true, true).OnlineGone == false && time.ElapsedMilliseconds >= 300, "one that hangs is waited for that long and no longer");
                Check(held != null && held.IsBackground, "on a thread that doesn't keep the program alive");
                Installer.OnlineWait = wait;
                never.Set();
                held.Join(2000);
            }

            // a key of another Windows account, or half a file: nobody can delete that copy any more, and nothing is shown
            PhoneLink.Send = answers(204, true);
            there();
            File.WriteAllText(Path.Combine(p.DataDir, Service.PhoneKeyFile), "v=1\nmade=1\nkey=AAAA\ntoken=AAAA\n");
            asked.Clear();
            var other = new SetupRun();
            Installer.Uninstall(p, true, other);
            Check(other.OnlineGone == null && asked.Count == 0 && other.DataGone, "a key that doesn't open is no key");

            // the last page says which it was
            foreach (bool gone in new[] { true, false })
            {
                PhoneLink.Send = answers(gone ? 204 : 0, true);
                there();
                PairIn(p.DataDir);
                string copies = NewDir();
                Directory.CreateDirectory(Path.Combine(copies, UsageStore.CopyFolderName));
                File.AppendAllText(Path.Combine(p.DataDir, "settings.ini"), "backup_copy=" + copies + "\n");
                using (SetupWizard w = OpenSetup(p, "uninstall", new List<string>()))
                {
                    w.DeleteData.Flip();
                    Press(w, w.Primary, "removed", "with an online copy");
                    BlockRow row = RowOf(w, "online copy");
                    Check(row != null && row.Title.EndsWith(gone ? "is deleted" : "is still there") && w.Rows.Count == 4, "the last page has a row for it: " + (row == null ? null : row.Title + " / " + row.Says));
                    CheckSetupPage(w);
                }
            }
        }
        finally { Installer.Recycle = real; Installer.OnlineWait = wait; PhoneLink.Relay = ""; PhoneLink.Send = PhoneLink.Http; }
        // the real sender is never used from a test's folder
        p = TempSetup();
        PairIn(p.DataDir);
        PhoneLink.Relay = "https://relay.invalid";
        try { var run = new SetupRun(); Installer.Recycle = d => true; Installer.Uninstall(p, true, run); Check(run.OnlineGone == null, "a removal in a temp folder goes nowhere by itself"); }
        finally { Installer.Recycle = real; PhoneLink.Relay = ""; }
    }

    [DllImport("advapi32.dll")] static extern int RegOverridePredefKey(IntPtr key, IntPtr other);
    static readonly IntPtr CurrentUser = new IntPtr(unchecked((int)0x80000001));

    /// <summary>What a does with the user's registry goes into an empty key of the test's own, which is deleted after.</summary>
    static void OtherRegistry(Action a)
    {
        string name = @"Software\TimeTrackerTest-" + Guid.NewGuid().ToString("N");
        using (RegistryKey mine = Registry.CurrentUser.CreateSubKey(name))
        {
            int code = RegOverridePredefKey(CurrentUser, mine.Handle.DangerousGetHandle());
            try
            {
                bool away = code == 0;
                if (away) using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft")) away = k == null;
                Check(away, "the registry is the test's own");
                if (away) a();   // never on the real one
            }
            finally { RegOverridePredefKey(CurrentUser, IntPtr.Zero); }
        }
        Registry.CurrentUser.DeleteSubKeyTree(name, false);
    }

    static void CheckAppsList()
    {
        OtherRegistry(() =>
        {
            const string apps = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TimeTracker", runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
            const string approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
            SetupPaths p = TempSetup();
            Installer.Install(p, false, false);
            Installer.Register(p, true);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(apps))
            {
                Eq("Time Tracker", (string)k.GetValue("DisplayName"), "Windows' Apps list has it");
                Eq(p.Version, (string)k.GetValue("DisplayVersion"), "with the version");
                Eq("\"" + p.Exe + "\" --uninstall", (string)k.GetValue("UninstallString"), "how to remove it");
                Eq(Installer.Publisher, (string)k.GetValue("Publisher"), "who made it");
                Eq(DateTime.Now.ToString("yyyyMMdd"), (string)k.GetValue("InstallDate"), "since when");
                Check((int)k.GetValue("EstimatedSize") == (int)(new FileInfo(p.Exe).Length / 1024), "and how big it is");
            }
            Func<object> starts = () => { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(runKey)) return k == null ? null : k.GetValue("TimeTracker"); };
            Eq("\"" + p.Exe + "\" --minimized", (string)starts(), "it starts with Windows, in the tray");
            Check(WinPlatform.AutostartEnabled(), "which the next setup finds");
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(approved)) k.SetValue("TimeTracker", new byte[] { 3, 0, 0, 0 }, RegistryValueKind.Binary);
            Check(!WinPlatform.AutostartEnabled(), "switched off in Task Manager counts as off");
            WinPlatform.RemoveAutostart(@"C:\somewhere\else\TimeTracker.exe");
            Check(starts() != null, "a startup entry for another copy is left alone");
            WinPlatform.RemoveAutostart(p.Exe);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(approved)) Check(starts() == null && k.GetValue("TimeTracker") == null, "its own goes, with Task Manager's note about it");
            NoThrow(() => WinPlatform.RemoveAutostart(p.Exe), "nothing left to remove");
            Installer.Register(p, false);
            Check(starts() == null, "without Start with Windows there is no entry");
            Installer.Unregister();
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(apps)) Check(k == null, "and the Apps list forgets it");
            NoThrow(Installer.Unregister, "twice is no error");
        });
    }

    static string NotOurs() { string f = Path.Combine(NewDir(), "TimeTracker.exe"); File.WriteAllText(f, "not a program"); return f; }

    // ---- the window
    static SetupWizard OpenSetup(SetupPaths p, string mode, List<string> started)
    {
        var w = new SetupWizard(p, mode) { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ShowInTaskbar = false };
        w.Start = (exe, args) => started.Add(Path.GetFileName(exe) + (args.Length > 0 ? " " + args : ""));
        w.Open = what => started.Add(what);
        w.Show(); Application.DoEvents();
        return w;
    }

    /// <summary>Presses a button and waits for the page it leads to: the work in between is on another thread.</summary>
    static void Press(SetupWizard w, Button b, string page, string what)
    {
        b.PerformClick();
        WaitFor(w, page, what);
    }

    static void WaitFor(SetupWizard w, string page, string what)
    {
        for (var wait = System.Diagnostics.Stopwatch.StartNew(); w.Page != page && wait.ElapsedMilliseconds < 10000; ) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
        Eq(page, w.Page, what);
        CheckSetupPage(w);
    }

    /// <summary>Every page: the blocks one under the other, nothing over anything else or outside the card.</summary>
    static void CheckSetupPage(SetupWizard w)
    {
        int bottom = -1;
        foreach (BlockRow r in w.Rows)
        {
            Check(r.Top > bottom && r.Left > 0 && r.Right <= r.Parent.Width, w.Page + ": \"" + r.Title + "\" is in its place " + r.Bounds);
            bottom = r.Bottom;
            foreach (Button b in new[] { w.Primary, w.Other }) if (b != null) Check(!b.Bounds.IntersectsWith(r.Bounds) && b.Top >= r.Bottom + Theme.Px(12), w.Page + ": the buttons are clear of \"" + r.Title + "\" (" + (b.Top - r.Bottom) + " px)");
        }
        foreach (Button b in new[] { w.Primary, w.Other }) if (b != null) Check(b.Parent.ClientRectangle.Contains(b.Bounds), w.Page + ": " + b.Text + " is inside");
        if (w.Primary != null && w.Other != null) Check(w.Other.Right < w.Primary.Left, w.Page + ": the filled button is the last one");
    }

    static void WelcomeIsClear(Button ok)
    {
        foreach (Control c in ok.Parent.Controls)
            if (c is BlockRow) Check(c.Bottom + Theme.Px(12) <= ok.Top, "welcome at " + Theme.ScalePercent + "%: the button is clear of \"" + ((BlockRow)c).Title + "\" (" + (ok.Top - c.Bottom) + " px)");
    }

    static bool Esc(SetupWizard w)
    {
        var m = new Message();
        return (bool)typeof(SetupWizard).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(w, new object[] { m, Keys.Escape });
    }

    /// <summary>The page's big text: the first label under the tile.</summary>
    static string HeadingOf(SetupWizard w)
    {
        foreach (Control c in w.Primary.Parent.Controls) if (c is Label && c.Font.Size == Theme.Hero.Size) return c.Text;
        return null;
    }

    static BlockRow RowOf(SetupWizard w, string title) { return w.Rows.Find(r => r.Title.Contains(title)); }

    static void CheckSetupWindow()
    {
        // as big as the app is set to, when the screen has the room
        Eq(120, SetupWizard.Fit(120, 1.0, new Size(1366, 728)), "a laptop has room for the usual size");
        Check(SetupWizard.Fit(200, 1.5, new Size(1920, 1040)) < 200, "a big size is made to fit");
        foreach (Size room in new[] { new Size(1024, 720), new Size(1280, 752), new Size(1366, 728) })
        {
            int fit = SetupWizard.Fit(200, 1.25, room);
            Check(1.25 * (StepPage.WidthPx * fit / 100.0 + 16) <= room.Width && 1.25 * (StepPage.HeightPx * fit / 100.0 + 39) <= room.Height, "it is all on a screen of " + room + " (" + fit + "%)");
        }

        SetupPaths p = TempSetup();
        var started = new List<string>();
        SetupWizard w;
        using (w = OpenSetup(p, "uninstall", started))
        {
            Eq("missing", w.Page, "removing when nothing is installed only says so");
            CheckSetupPage(w);
            ((Button)w.Rows[0].Widget).PerformClick();
            Eq(Installer.WebPage, string.Join("|", started.ToArray()), "with the way to its page");
        }

        // a first install
        started.Clear();
        using (w = OpenSetup(p, "install", started))
        {
            Eq("install", w.Page, "setup opens on the choices");
            Eq("Install", w.Primary.Text, "a first install says Install");
            Check(w.Desktop.Checked && w.Autostart.Checked && w.Remove == null, "shortcut and start with Windows are on for a first install");
            Check(w.AcceptButton == w.Primary && w.Bring != null, "Enter installs, and tracked time can be brought along");
            CheckSetupPage(w);
            using (Bitmap b = Shot(w)) Check(HasColour(b, Theme.Accent) && HasColour(b, Theme.Window) && HasColour(b, Theme.Surface1), "it is painted as the app is: a card on the ground, blocks, one filled button");
            Raise(RowOf(w, "Start with"), "Click", EventArgs.Empty);
            Check(!w.Autostart.Checked, "a click anywhere on a block turns its switch");
            w.Primary.PerformClick();
            Eq("working", w.Page, "Install shows what it is doing");
            w.Close();
            Check(!w.IsDisposed && w.Page == "working" && !Esc(w), "and can't be closed halfway");
            WaitFor(w, "ready", "then it is ready");
            Check(File.Exists(p.Exe) && File.Exists(p.DesktopLink), "the window's Install installs");
            Eq(0, started.Count, "nothing opens by itself after a first install");
            w.Primary.PerformClick();
            Eq("TimeTracker.exe", string.Join("|", started.ToArray()), "Open starts the installed program");
            Check(w.IsDisposed, "and the setup closes");
        }

        // tracked time from another PC
        SetupPaths fresh = TempSetup();
        string bad = NewDir(), good = NewDir();
        Track(Path.Combine(good, UsageStore.CopyFolderName, "2026-12-02"));
        using (w = OpenSetup(fresh, "install", started))
        {
            BlockRow r = RowOf(w, "another PC");
            string first = r.Says;
            w.PickFolder = o => null; w.Bring.PerformClick(); Eq(first, r.Says, "no folder picked changes nothing");
            w.PickFolder = o => bad; w.Bring.PerformClick(); Check(r.Says.StartsWith("No Time Tracker data"), "a folder without any says so: " + r.Says);
            w.PickFolder = o => good; w.Bring.PerformClick(); Check(r.Says.StartsWith("2 days") && w.Bring.Text == "Change\u2026", "one with backups says what is in it: " + r.Says);
            CheckSetupPage(w);
            Press(w, w.Primary, "ready", "and is installed with it");
            Eq(2, DataFolder.Look(fresh.DataDir).Days, "the tracked time came along");
        }
        using (w = OpenSetup(new SetupPaths { Source = p.Source, AppDir = Path.Combine(fresh.AppDir, "x"), Desktop = fresh.Desktop, StartMenu = fresh.StartMenu, DataDir = fresh.DataDir }, "install", started))
            Check(w.Bring == null && RowOf(w, "still here") != null && RowOf(w, "still here").Says.StartsWith("2 days"), "tracked time from before is found, and nothing is offered over it");

        // over an older version
        started.Clear();
        p.Installed = "2026.12.20.4";
        using (w = OpenSetup(p, "install", started))
        {
            Eq("Update", w.Primary.Text, "setup over an older version says Update");
            Check(!w.Autostart.Checked && w.Desktop.Checked && w.Bring == null, "with what is set now: an update doesn't turn start with Windows on by itself");
            CheckSetupPage(w);
            w.Remove.PerformClick();
            Eq("remove", w.Page, "it can remove it too");
            CheckSetupPage(w);
            Check(Esc(w), "Esc goes");
            Eq("install", w.Page, "back");
            Press(w, w.Primary, "ready", "Update updates");
            Eq(3, w.Rows.Count, "and says what is new since then");
            Check(w.Rows[0].Says == WhatsNew.Since(p.Installed, p.Version)[0].Summary, "newest first");
            Check(Esc(w) && w.IsDisposed, "Esc closes the last page");
            Eq(0, started.Count, "without opening anything");
        }

        // from Settings' Update now: nothing to click
        using (w = OpenSetup(p, "update", started))
        {
            Eq("working", w.Page, "Update now goes straight on");
            for (int i = 0; i < 1000 && !w.IsDisposed; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
            Check(w.IsDisposed, "and ends by itself");
            Eq("TimeTracker.exe", string.Join("|", started.ToArray()), "back in the program");
        }
        SetupPaths none = TempSetup();
        using (w = OpenSetup(none, "update", started)) Eq("install", w.Page, "with nothing there to update there are choices to make");

        // a copy run from someone's own folder, whatever they named it, is updated where it is
        string own = Path.Combine(NewDir(), "My tracker (2).exe");
        File.Copy(typeof(Installer).Assembly.Location, own);   // says it is a Time Tracker, which the test program does not
        Eq(Installer.UpdateArgs, Installer.UpdateCall(p.Exe, p), "the installed copy is updated as installed");
        string call = Installer.UpdateCall(own, p);
        Eq(Installer.UpdateArgs + " --copy \"" + own + "\"", call, "another one is named to the setup");
        Eq("update", Installer.Mode(@"C:\Temp\TimeTrackerSetup-2026.12.22.exe", call.Split(' ')), "which goes straight on as well");
        SetupPaths loose = SetupPaths.ForThisPc(new[] { "--setup", "--update", "--copy", own });
        Check(loose.Loose && loose.Exe == own, "and finds it: " + loose.Exe);
        foreach (string[] odd in new[] { new[] { "--copy" }, new[] { "--copy", NotOurs() }, new[] { "--copy", own + "x" }, new[] { "--setup" } })
            Check(!SetupPaths.ForThisPc(odd).Loose, "nothing that isn't a Time Tracker is ever replaced: " + string.Join(" ", odd));
        SetupPaths rest = TempSetup();   // everywhere else: nothing may appear there
        loose.Desktop = rest.Desktop; loose.StartMenu = rest.StartMenu; loose.DataDir = rest.DataDir; loose.Real = false; loose.Version = p.Version;
        File.AppendAllText(own, "an older one");
        started.Clear();
        using (w = OpenSetup(loose, "update", started))
        {
            for (int i = 0; i < 1000 && !w.IsDisposed; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
            Check(w.IsDisposed && string.Join("|", started.ToArray()) == "My tracker (2).exe", "it opens again: " + string.Join("|", started.ToArray()));
        }
        Eq(new FileInfo(p.Source).Length, new FileInfo(own).Length, "as the new version");
        Check(Directory.GetFiles(Path.GetDirectoryName(own)).Length == 1 && Directory.GetFiles(rest.Desktop).Length == 0 && !Directory.Exists(rest.StartMenu), "and nothing else is made");

        // the same version, and a newer one
        started.Clear();
        p.Installed = p.Version;
        using (w = OpenSetup(p, "update", started))
        {
            Eq("installed", w.Page, "this version is there already");
            CheckSetupPage(w);
            File.Delete(p.StartLink);
            Press(w, w.Again, "ready", "installing again puts it right");
            Check(File.Exists(p.StartLink), "with what was missing");
        }
        p.Installed = "2999.1.1";
        using (w = OpenSetup(p, "install", started))
        {
            Eq("installed", w.Page, "an older setup file doesn't call itself an update");
            Check(w.Again.Text == "Go back" && w.Rows[0].Title.Contains(p.Version), "it can go back, by name");
            Press(w, w.Again, "ready", "and does");
            Check(HeadingOf(w) == "Ready", "which is not called up to date: " + HeadingOf(w));
        }
        using (w = OpenSetup(p, "install", started))
        {
            w.Primary.PerformClick();
            Eq("TimeTracker.exe", string.Join("|", started.ToArray()), "the filled button opens what is there");
        }

        // something in the way
        started.Clear();
        p.Installed = "2026.12.20.4";
        int tries = Installer.Tries;
        Installer.Tries = 0;
        try
        {
            using (w = OpenSetup(p, "install", started))
            {
                using (new FileStream(p.Exe, FileMode.Open, FileAccess.Read, FileShare.Read)) Press(w, w.Primary, "failed", "a problem has a page");
                Check(w.Rows[0].Says.Contains("still running"), "which says what it was: " + w.Rows[0].Says);
                Press(w, w.Primary, "ready", "and Try again tries again");
            }
            using (w = OpenSetup(p, "install", started))
            {
                w.Start = delegate { throw new System.ComponentModel.Win32Exception(5); };
                Press(w, w.Primary, "ready", "updated");
                w.Primary.PerformClick();
                Check(w.Page == "failed" && !w.IsDisposed, "a program Windows won't open is said, too");
                w.Broke(new Exception("something else"));
                Check(w.Page == "failed" && w.Rows[0].Says == "something else", "and so is what nobody thought of");
            }
        }
        finally { Installer.Tries = tries; }

        // removing
        Track(p.DataDir);
        File.AppendAllText(Path.Combine(p.DataDir, "settings.ini"), "backup_copy=" + good + "\n");
        Func<string, bool> real = Installer.Recycle;
        try
        {
            Installer.Recycle = d => { Directory.Move(d, d + "-bin"); return true; };
            started.Clear();
            using (w = OpenSetup(p, "uninstall", started))
            {
                Eq("remove", w.Page, "removal opens on its question");
                Check(!w.DeleteData.Checked && w.Rows[0].Says.StartsWith("2 days"), "deleting the tracked time is off by default, and it says how much there is");
                Press(w, w.Primary, "removed", "Remove leads to the last page");
                Check(!File.Exists(p.Exe) && !File.Exists(p.DesktopLink) && DataFolder.Look(p.DataDir) != null, "the window's Remove removes, and the tracked time stays");
                ((Button)w.Rows[0].Widget).PerformClick(); ((Button)w.Rows[1].Widget).PerformClick();
                Eq(p.DataDir + "|" + Path.Combine(good, UsageStore.CopyFolderName), string.Join("|", started.ToArray()), "it shows where that and the extra backups are");
            }
            Installer.Install(p, false, false);
            using (w = OpenSetup(p, "uninstall", started))
            {
                w.DeleteData.Flip();
                Press(w, w.Primary, "removed", "with the tracked time");
                Check(!Directory.Exists(p.DataDir) && w.Rows[0].Says.Contains("Restore"), "that is in the Recycle Bin, and it says how to get it back");
                Check(Esc(w) && w.IsDisposed, "Esc closes a page with one button");
            }
        }
        finally { Installer.Recycle = real; }
    }

    /// <summary>With motion the pages slide and the bar fills up before it goes on.</summary>
    static void CheckSetupMotion()
    {
        SetupPaths p = TempSetup();
        using (SetupWizard w = OpenSetup(p, "install", new List<string>()))
            Moving(() =>
            {
                w.Primary.PerformClick(); Application.DoEvents();
                PageFade f = PageFade.Current;
                Check(w.Page == "working" && f != null && f.Slides, "the next page slides in");
                Steps(0.6); Application.DoEvents(); Steps(0.6);
                Check(PageFade.Current == null, "and is there");
                for (int i = 0; i < 400 && !(File.Exists(p.DesktopLink) && Motion.Count > 0); i++) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
                Steps(0.1); Application.DoEvents();
                Eq("working", w.Page, "installed, but the bar isn't full yet");
                for (int i = 0; i < 400 && w.Page == "working"; i++) { Steps(0.1); Application.DoEvents(); System.Threading.Thread.Sleep(5); }
                Eq("ready", w.Page, "once it is, the last page comes");
            });
    }

    // ------------------------------------------------------------------ the message card (Msg.cs)
    /// <summary>Has a real card asked over this control, does something with it once it is up, and gives the answer.</summary>
    static DialogResult WithCard(Control owner, Func<Control, DialogResult> ask, Action<MsgCard> then)
    {
        bool seen = false;
        int late = 0;
        using (var t = new System.Windows.Forms.Timer { Interval = 15 })
        {
            t.Tick += delegate
            {
                MsgCard card = null;
                foreach (Form f in Application.OpenForms) if (f is MsgCard) card = (MsgCard)f;
                if (card == null || !card.Visible) return;
                if (!seen) { seen = true; NoThrow(() => then(card), "with the card up"); }
                else if (++late > 200) { Check(false, "the card is still there"); late = 0; card.Close(); }
            };
            t.Start();
            var answer = Msg.Answer;
            Msg.Answer = null;
            try
            {
                DialogResult r = ask(owner);
                Check(seen, "a card came");
                foreach (Form f in Application.OpenForms) Check(!(f is MsgCard), "and went");
                return r;
            }
            finally { Msg.Answer = answer; }
        }
    }

    /// <summary>A key as the focused button gets it.</summary>
    static void CardKey(MsgCard c, Keys k)
    {
        var m = new Message { HWnd = c.ActiveControl.Handle, Msg = 0x100, WParam = (IntPtr)(int)k };
        c.ActiveControl.PreProcessMessage(ref m);
    }

    static bool Rings(Control c) { return (bool)typeof(Control).GetProperty("ShowFocusCues", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(c, null); }

    static void CardIsWhole(MsgCard c, string what)
    {
        Check(c.ClientRectangle.Contains(c.Card), what + ": the card is inside the window " + c.Card + " in " + c.Size);
        Check(c.BodyAt.Height == c.BodyNeeds, what + ": its text has the room it needs (" + c.BodyAt.Height + " of " + c.BodyNeeds + " px)");
        Check(c.Card.Contains(c.BodyAt), what + ": and is on the card");
        foreach (Button b in new[] { c.Primary, c.Other })
            if (b != null) Check(c.Card.Contains(b.Bounds) && b.Top - c.BodyAt.Bottom == Theme.Px(24) && b.Width >= b.GetPreferredSize(Size.Empty).Width, what + ": " + b.Text + " is under it, whole");
    }

    static void TestMessageCard()
    {
        const string question = "Delete ALL recorded time for Code?\n\nA copy is saved first.";
        Func<Control, DialogResult> delete = o => Msg.Show(o, question, "Delete data", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2, "Delete", "Cancel");
        Func<Control, DialogResult> save = o => Msg.Show(o, "Save what you changed here?", "Time Tracker", MessageBoxButtons.YesNo, MessageBoxIcon.Question, yes: "Save", no: "Don't save");
        Func<Control, DialogResult> tell = o => Msg.Show(o, "Something went wrong:\nThe disk is full.", "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error);
        Func<Form> window = () => new Form { FormBorderStyle = FormBorderStyle.Sizable, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ShowInTaskbar = false, BackColor = Color.White, ClientSize = new Size(Theme.Px(700), Theme.Px(560)) };
        using (Form w = window())
        using (var page = new Form { TopLevel = false, FormBorderStyle = FormBorderStyle.None, Dock = DockStyle.Fill })   // as a dialog is a page of the main window
        {
            var box = new TextBox();
            page.Controls.Add(new Button { Top = 60 }); page.Controls.Add(box);
            w.Controls.Add(page); page.Show(); w.Show();
            w.ActiveControl = page; page.ActiveControl = box;
            Application.DoEvents();
            Check(MsgCard.Over(null, "a", "b", MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, null, null) == null, "without a window there is no card, but Windows' own box");

            Eq(DialogResult.No, WithCard(page, delete, c =>
            {
                Check(c.Bounds == w.RectangleToScreen(w.ClientRectangle) && c.Owner == w, "a page's question lies over all of its window");
                Eq("Delete data|" + question + "|Delete|Cancel", c.Heading + "|" + c.Body + "|" + c.Primary.Text + "|" + c.Other.Text, "with the title, the text and the verbs");
                Check(c.AccessibleName == "Delete data\n\n" + question && c.AccessibleRole == AccessibleRole.Alert, "a screen reader gets all of it");
                Check(c.Primary.BackColor == Theme.Accent && c.Other.BackColor.A == 0 && c.Primary.Left - c.Other.Right == Theme.Px(8) && c.Card.Right - c.Primary.Right == Theme.Px(24), "what it is about is the filled button, last");
                CardIsWhole(c, "a question");
                using (Bitmap b = Render(c, c.Width, c.Height)) Check(HasColour(b, Theme.Surface2) && HasColour(b, Theme.Accent) && b.GetPixel(2, c.Height / 2).R < 200, "it is painted: the card, on a darker window");
                Check(c.ActiveControl == c.Other, "a deletion begins on the safe answer");
                bool always = SystemInformation.MenuAccessKeysUnderlined;
                Check(always || !Rings(c.Other), "without a ring");
                CardKey(c, Keys.Tab);
                Check(c.ActiveControl == c.Primary && Rings(c.Primary), "Tab goes on, with one");
                CardKey(c, Keys.Tab);
                Check(c.ActiveControl == c.Other, "and round");
                CardKey(c, Keys.Enter);
            }), "Enter keeps the data");
            Check(w.ActiveControl == page && page.ActiveControl == box, "the keyboard is where it was");
            Eq(DialogResult.Yes, WithCard(page, delete, c => { CardKey(c, Keys.Tab); CardKey(c, Keys.Enter); }), "Tab, then Enter deletes");
            Eq(DialogResult.Yes, WithCard(page, delete, c => c.Primary.PerformClick()), "and so does a click");
            Eq(DialogResult.No, WithCard(page, delete, c => CardKey(c, Keys.Escape)), "Esc doesn't");
            Eq(DialogResult.No, WithCard(page, delete, c => c.Close()), "nor Alt+F4");
            Eq(DialogResult.Yes, WithCard(w, save, c =>
            {
                Check(c.Heading == "Save what you changed here?" && c.Body == "" && c.Text == c.Heading, "a short question under the app's name is the heading itself: " + c.Heading);
                CardIsWhole(c, "a short one");
                CardKey(c, Keys.Enter);
            }), "Enter saves");
            Eq(DialogResult.Yes, WithCard(w, save, c => CardKey(c, Keys.Escape)), "Esc never drops what was typed");
            Eq(DialogResult.Yes, WithCard(w, save, c => c.Close()), "nor does closing it");
            Eq(DialogResult.No, WithCard(w, save, c => c.Other.PerformClick()), "only Don't save does");
            Eq(DialogResult.OK, WithCard(w, tell, c =>
            {
                Check(c.Heading == "Something went wrong" && c.Body == "The disk is full." && c.Other == null, "a message with a first line of its own: " + c.Heading + " / " + c.Body);
                CardKey(c, Keys.Escape);
            }), "Esc takes note of a message");

            // whatever it has to say fits, a path without a space in it too
            string all = "Windows could not open it:\nC:\\" + new string('a', 160) + "\\TimeTracker\n\n" + string.Join(" ", new string[25]).Replace(" ", "Something the disk said. ");
            foreach (Size size in new[] { new Size(700, 560), new Size(StepPage.WidthPx, StepPage.HeightPx) })
            {
                w.ClientSize = new Size(Theme.Px(size.Width), Theme.Px(size.Height));
                Eq(DialogResult.OK, WithCard(w, o => Msg.Show(o, all, "Export failed", MessageBoxButtons.OK, MessageBoxIcon.Error), c =>
                {
                    CardIsWhole(c, "a long one, " + size);
                    if (size.Width != 700) { CardKey(c, Keys.Enter); return; }
                    w.Left += 40;
                    Check(c.Bounds == w.RectangleToScreen(w.ClientRectangle), "it goes along when the window moves");
                    w.ClientSize = new Size(Theme.Px(640), Theme.Px(600));
                    Check(c.Bounds == w.RectangleToScreen(w.ClientRectangle), "and when it gets another size");
                    CardIsWhole(c, "then");
                    CardKey(c, Keys.Enter);
                }), "a long one is answered");
            }
            Moving(() =>
            {
                using (MsgCard c = MsgCard.Over(w, question, "", MessageBoxButtons.YesNo, MessageBoxIcon.None, MessageBoxDefaultButton.Button2, null, null))
                {
                    c.Show(w); Application.DoEvents();
                    Check(Motion.SolidOf(c) < 0.2, "it fades in");
                    Steps(0.3);
                    Check(Motion.SolidOf(c) == 1, "and is there");
                    using (Bitmap b = Render(c, c.Width, c.Height)) Check(b.GetPixel(2, 2).G > 160 && b.GetPixel(2, 2).G < 185 && b.GetPixel(2, 2).R == 0, "over a picture of its window, a third darker: " + b.GetPixel(2, 2));
                }
            });
            Eq(DialogResult.No, WithCard(page, delete, c => w.Hide()), "a window that is hidden takes its question along, unanswered");
        }
        // the tray's Quit closes the window with the question on it
        Form gone = window();
        gone.Show();
        Eq(DialogResult.No, WithCard(gone, delete, c => { gone.Close(); gone.Dispose(); }), "and so does one that is closed");
        Eq(DialogResult.OK, WithoutAnswer(() => tell(gone)), "one that is gone isn't told anything any more");
    }

    static DialogResult WithoutAnswer(Func<DialogResult> ask)
    {
        var answer = Msg.Answer;
        Msg.Answer = null;
        try { return ask(); } finally { Msg.Answer = answer; }
    }
}
