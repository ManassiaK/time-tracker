using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TimeTracker
{
    /// <summary>Everything that talks to Windows. Kept in one place so the rest is plain, testable C#.</summary>
    public static class WinPlatform
    {
        // ------------------------------------------------------------ P/Invoke
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int action, int param, out int value, int flags);
        /// <summary>Windows Settings > Accessibility > Visual effects > Animation effects.</summary>
        public static bool AnimationsOn()
        {
            int on;
            try { return SystemParametersInfo(0x1042, 0, out on, 0) && on != 0; }   // SPI_GETCLIENTAREAANIMATION
            catch { return false; }
        }

        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);
        /// <summary>Give memory the app no longer uses back to Windows, after the closed window was freed: a full
        /// collection that compacts the large objects too, then the working set trimmed (Task Manager's "Memory"). The
        /// pages the tracker still uses come back by themselves within seconds; the rest stays free for other programs.</summary>
        public static void GiveMemoryBack()
        {
            try
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect();
                SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1));
            }
            catch (Exception ex) { Log.Error("giving memory back failed", ex); }
        }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);

        /// <summary>Bring a window of ours to the front (e.g. the tray pop-up, so clicking elsewhere closes it).</summary>
        public static void BringToForeground(IntPtr hwnd) { try { SetForegroundWindow(hwnd); } catch { } }
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLengthW(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr hWnd, StringBuilder text, int max);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
        [DllImport("kernel32.dll")] static extern uint GetTickCount();
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder name, ref uint size);

        // ------------------------------------------------------------ foreground window
        static uint PidOf(IntPtr hwnd)
        {
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            return pid;
        }

        static string ExePath(uint pid)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(32768);
                uint size = (uint)sb.Capacity;
                return QueryFullProcessImageNameW(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        static readonly Dictionary<uint, string> NameCache = new Dictionary<uint, string>();
        static int _namesSince;
        const int NamesForMs = 60000;   // Windows gives a closed program's id to another one: ask again each minute

        /// <summary>
        /// Exe name for a process we aren't allowed to open (protected / anti-cheat games). Never returns a
        /// per-launch name like "pid-1234", so these apps still add up under one entry.
        /// </summary>
        static string ExeNameByPid(uint pid)
        {
            string name;
            if (unchecked(Environment.TickCount - _namesSince) > NamesForMs) { NameCache.Clear(); _namesSince = Environment.TickCount; }
            if (NameCache.TryGetValue(pid, out name)) return name;
            name = "unknown.exe";
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    string n = p.ProcessName;
                    if (!string.IsNullOrEmpty(n)) name = n.ToLowerInvariant() + ".exe";
                }
            }
            catch { }
            if (NameCache.Count > 64) NameCache.Clear();
            NameCache[pid] = name;
            return name;
        }

        static string WindowTitle(IntPtr hwnd)
        {
            int n = GetWindowTextLengthW(hwnd);
            if (n <= 0) return "";
            var sb = new StringBuilder(n + 1);
            GetWindowTextW(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }

        /// <summary>Store apps run inside ApplicationFrameHost.exe; the real app is a child window.</summary>
        static uint UwpRealPid(IntPtr hwnd, uint hostPid)
        {
            uint found = 0;
            EnumChildWindows(hwnd, delegate (IntPtr child, IntPtr lp)
            {
                uint pid = PidOf(child);
                if (pid != 0 && pid != hostPid) { found = pid; return false; }
                return true;
            }, IntPtr.Zero);
            return found != 0 ? found : hostPid;
        }

        /// <summary>Set by the app: whether the "media keeps me active" setting is on.</summary>
        public static Func<bool> MediaKeepsActive;

        /// <summary>The lower-case exe name of a window's program (the real app for a Store app), or null.</summary>
        static string ExeOf(IntPtr hwnd, out string path)
        {
            path = null;
            uint pid = PidOf(hwnd);
            if (pid == 0) return null;
            path = ExePath(pid);
            if (path != null && string.Equals(Path.GetFileName(path), "applicationframehost.exe", StringComparison.OrdinalIgnoreCase))
            {
                uint real = UwpRealPid(hwnd, pid);
                path = ExePath(real) ?? path;
            }
            // a generic file name (game.exe) gets its folder in front, so two such games are two apps
            return path != null ? AppNames.KeyFor(Path.GetFileName(path).ToLowerInvariant(), path) : ExeNameByPid(pid);
        }

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr hwnd, StringBuilder name, int max);
        static bool _screensFailed;

        /// <summary>Apps whose windows show on the screens the foreground window is not on, for Insights > Other screens.
        /// Looks at three points along each screen's long side (a portrait screen often has two windows stacked);
        /// the desktop and taskbars don't count. Null with one screen.</summary>
        static string[] OtherScreens(IntPtr fg)
        {
            Screen[] all = Screen.AllScreens;
            if (all.Length < 2) return null;
            string mine = Screen.FromHandle(fg).DeviceName;
            var found = new List<string>();
            var cls = new StringBuilder(64);
            foreach (Screen s in all)
            {
                if (s.DeviceName == mine) continue;
                Rectangle r = s.WorkingArea;
                bool tall = r.Height > r.Width;
                for (int i = 1; i <= 3; i++)
                {
                    var p = new POINT { X = tall ? r.Left + r.Width / 2 : r.Left + r.Width * i / 4, Y = tall ? r.Top + r.Height * i / 4 : r.Top + r.Height / 2 };
                    IntPtr w = GetAncestor(WindowFromPoint(p), 2);   // GA_ROOT
                    if (w == IntPtr.Zero || w == fg) continue;
                    cls.Length = 0;
                    GetClassNameW(w, cls, cls.Capacity);
                    string c = cls.ToString();
                    if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") continue;
                    string path, exe = ExeOf(w, out path);
                    if (exe != null && !found.Contains(exe)) found.Add(exe);
                }
            }
            return found.Count > 0 ? found.ToArray() : null;
        }

        // ------------------------------------------------------------ calls (Insights > Calls & sound)
        const string ConsentStore = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";
        static string[] _callApps = new string[0];
        static long _callAt = long.MinValue;
        static readonly object CallLock = new object();
        static readonly Stopwatch CallClock = Stopwatch.StartNew();

        /// <summary>Apps using the microphone or the camera right now, from the record Windows keeps for its privacy
        /// settings (only read: while an app uses one, its LastUsedTimeStop is 0). Desktop apps give their exe; Store apps
        /// give their package name ("MSTeams" -> "msteams.exe"). Read at most every 5 s.</summary>
        public static string[] CallApps()
        {
            lock (CallLock)
            {
                long now = CallClock.ElapsedMilliseconds;
                if (_callAt != long.MinValue && now - _callAt < 5000) return _callApps;
                var result = new List<string>();
                try
                {
                    foreach (string cap in new[] { "microphone", "webcam" })
                        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ConsentStore + "\\" + cap))
                        {
                            if (k == null) continue;
                            foreach (string sub in k.GetSubKeyNames())
                            {
                                if (sub == "NonPackaged")
                                {
                                    using (RegistryKey np = k.OpenSubKey(sub))
                                        if (np != null)
                                            foreach (string app in np.GetSubKeyNames())
                                                if (InUse(np, app)) AddCallApp(result, app.Substring(app.LastIndexOf('#') + 1));
                                }
                                else if (InUse(k, sub))
                                {
                                    string pkg = sub.Split('_')[0];
                                    AddCallApp(result, pkg.Substring(pkg.LastIndexOf('.') + 1) + ".exe");
                                }
                            }
                        }
                }
                catch (Exception ex) { Log.Error("call check failed", ex); }
                _callApps = result.ToArray();
                _callAt = now;
                return _callApps;
            }
        }

        static bool InUse(RegistryKey parent, string name)
        {
            using (RegistryKey k = parent.OpenSubKey(name))
            {
                if (k == null) return false;
                object start = k.GetValue("LastUsedTimeStart"), stop = k.GetValue("LastUsedTimeStop");
                return start is long && (long)start > 0 && stop is long && (long)stop == 0;
            }
        }

        static void AddCallApp(List<string> list, string exe)
        {
            exe = (exe ?? "").ToLowerInvariant();
            if (exe.Length > 4 && exe.EndsWith(".exe", StringComparison.Ordinal) && !list.Contains(exe)) list.Add(exe);
        }

        public static Sample SampleForeground()
        {
            return SampleWindow(GetForegroundWindow());
        }

        /// <summary>What one window says (SampleForeground's work): the tests sample a window of their own with it, since
        /// nothing is in front on the hidden desktop they run on (tests\run.cs).</summary>
        public static Sample SampleWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;
            string path, exe = ExeOf(hwnd, out path);
            if (exe == null) return null;
            string[] others = null;
            try { others = OtherScreens(hwnd); }
            catch (Exception ex) { if (!_screensFailed) { _screensFailed = true; Log.Error("other screens failed", ex); } }
            double idle = IdleSeconds();
            // Watching a video or playing full-screen without touching anything still counts as being here.
            if (idle >= 30)
            {
                Func<bool> media = MediaKeepsActive;
                try
                {
                    if (media != null && media() && (MediaDetect.IsFullScreen(hwnd) || MediaDetect.AppIsPlaying(AppNames.FileOf((path ?? exe).ToLowerInvariant())))) idle = 0;
                }
                catch (Exception ex) { Log.Error("media check failed", ex); }
            }
            string title = WindowTitle(hwnd);
            WinBrowser.Look look = AskBrowser(hwnd, exe, title);
            return new Sample(exe, path, title, idle, others, look.Private, look.Host);
        }

        /// <summary>Set by the app: whether websites are tracked (no address bar is read when they aren't).</summary>
        public static Func<bool> ReadAddresses;

        /// <summary>Asks the browser itself, for Chrome and the browsers made from it: is the window private (Chrome's title doesn't
        /// say), and which website is it on.</summary>
        static WinBrowser.Look AskBrowser(IntPtr hwnd, string exe, string title)
        {
            if (!Extract.IsBrowser(exe) || Extract.IsPrivateWindow(exe, title)) return new WinBrowser.Look();   // Sample.Hidden reads the title itself
            var cls = new StringBuilder(64);
            GetClassNameW(hwnd, cls, cls.Capacity);
            if (!cls.ToString().StartsWith("Chrome_WidgetWin", StringComparison.Ordinal)) return new WinBrowser.Look();
            Func<bool> address = ReadAddresses;
            return WinBrowser.Read(hwnd, title, address != null && address());
        }

        // ------------------------------------------------------------ idle detection
        public static double InputIdleSeconds()
        {
            var info = new LASTINPUTINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref info)) return 0.0;
            uint ms = unchecked(GetTickCount() - info.dwTime);   // unsigned subtraction handles the 32-bit wrap
            return ms / 1000.0;
        }

        const double PadCheckAfter = 10.0;   // only look at controllers once keyboard/mouse have been quiet this long
        static readonly Stopwatch PadClock = Stopwatch.StartNew();
        static readonly PadMonitor Pads = new PadMonitor(XInput.Read);

        /// <summary>Seconds since any input: keyboard, mouse or game controller.</summary>
        public static double IdleSeconds()
        {
            double idle = InputIdleSeconds();
            if (idle >= PadCheckAfter) idle = Math.Min(idle, Pads.IdleSeconds(PadClock.Elapsed.TotalSeconds));
            return idle;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct XINPUT_GAMEPAD
        {
            public ushort wButtons; public byte bLeftTrigger, bRightTrigger;
            public short sThumbLX, sThumbLY, sThumbRX, sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct XINPUT_STATE { public uint dwPacketNumber; public XINPUT_GAMEPAD Gamepad; }

        static class X14 { [DllImport("xinput1_4.dll")] public static extern uint XInputGetState(uint i, out XINPUT_STATE s); }
        static class X13 { [DllImport("xinput1_3.dll")] public static extern uint XInputGetState(uint i, out XINPUT_STATE s); }
        static class X910 { [DllImport("xinput9_1_0.dll")] public static extern uint XInputGetState(uint i, out XINPUT_STATE s); }

        static class XInput
        {
            delegate uint GetState(uint i, out XINPUT_STATE s);
            static GetState _fn;
            static bool _tried;

            static GetState Load()
            {
                if (_tried) return _fn;
                _tried = true;
                GetState[] candidates = { X14.XInputGetState, X13.XInputGetState, X910.XInputGetState };
                foreach (GetState c in candidates)
                {
                    try { XINPUT_STATE probe; c(0, out probe); _fn = c; break; }
                    catch (DllNotFoundException) { }
                    catch (EntryPointNotFoundException) { }
                    catch (BadImageFormatException) { }
                }
                return _fn;
            }

            public static PadState[] Read()
            {
                GetState fn = Load();
                if (fn == null) return new PadState[0];
                var result = new PadState[4];
                for (uint i = 0; i < 4; i++)
                {
                    XINPUT_STATE st;
                    if (fn(i, out st) == 0)
                    {
                        XINPUT_GAMEPAD g = st.Gamepad;
                        result[i] = new PadState
                        {
                            Buttons = g.wButtons, LeftTrigger = g.bLeftTrigger, RightTrigger = g.bRightTrigger,
                            LX = g.sThumbLX, LY = g.sThumbLY, RX = g.sThumbRX, RY = g.sThumbRY
                        };
                    }
                }
                return result;
            }
        }

        // ------------------------------------------------------------ friendly names and icons
        /// <summary>Friendly app name from the exe's version resource, e.g. "Google Chrome"; for a generic one
        /// ("game.exe" with no version info) Steam's manifest, the Apps list, the title in its Game.ini, else the folder it
        /// is installed in (<see cref="AppNames"/>). The tracker tries the window title when this is still generic.</summary>
        public static string Describe(string path)
        {
            string known = AppNames.KnownName(path);
            if (known != null) return known;
            try
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(path);
                if (!AppNames.IsGeneric(v.FileDescription)) return v.FileDescription.Trim();
                if (!AppNames.IsGeneric(v.ProductName)) return v.ProductName.Trim();
            }
            catch (Exception ex) { Log.Error("describe failed for " + path, ex); }
            string name = AppNames.FromSteam(path) ?? FromAppsList(path) ?? AppNames.FromGameIni(path);
            if (!AppNames.IsGeneric(name)) return name;
            return AppNames.Better(Fmt.TitleCase(Fmt.Stem(path)), path);
        }

        const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        /// <summary>The name Windows' Apps list gives the program the exe belongs to, or null: the entry whose icon is
        /// the exe, else the one with the longest install location holding it (<see cref="AppNames.InstalledAt"/>).
        /// A few hundred registry keys, read once per new app.</summary>
        public static string FromAppsList(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string best = null;
            int bestLen = -1;
            try
            {
                var roots = new[]
                {
                    RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64),
                    RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32),
                    RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default)
                };
                foreach (RegistryKey root in roots)
                {
                    using (root)
                    using (RegistryKey list = root.OpenSubKey(UninstallKey))
                    {
                        if (list == null) continue;
                        foreach (string sub in list.GetSubKeyNames())
                        {
                            using (RegistryKey k = list.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                string name = k.GetValue("DisplayName") as string;
                                if (AppNames.IsGeneric(name)) continue;
                                string loc = k.GetValue("InstallLocation") as string, icon = k.GetValue("DisplayIcon") as string;
                                if (AppNames.InstalledAt(path, null, icon)) return name.Trim();
                                if (!string.IsNullOrEmpty(loc) && loc.Length > bestLen && AppNames.InstalledAt(path, loc, null)) { best = name.Trim(); bestLen = loc.Length; }
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Error("apps list for " + path, ex); }
            return best;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHDefExtractIconW(string file, int index, uint flags, out IntPtr large, IntPtr small, uint size);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

        /// <summary>The size app icons are taken at: sharp up to a 64 px tile (a big screen at a big window size).</summary>
        public const int IconSize = 64;

        /// <summary>An exe's own icon at <see cref="IconSize"/> (Windows picks the nearest of its sizes), or the icon Windows
        /// shows for it when it has none; null when the file is gone. The caller owns the bitmap.</summary>
        public static Bitmap LoadIcon(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                IntPtr h;
                if (SHDefExtractIconW(path, 0, 0, out h, IntPtr.Zero, IconSize) == 0 && h != IntPtr.Zero)
                {
                    try { using (Icon ico = Icon.FromHandle(h)) return Draw(ico); }
                    finally { DestroyIcon(h); }
                }
                using (Icon ico = Icon.ExtractAssociatedIcon(path)) return ico == null ? null : Draw(ico);
            }
            catch { return null; }
        }

        static Bitmap Draw(Icon ico)
        {
            var bmp = new Bitmap(IconSize, IconSize, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawIcon(ico, new Rectangle(0, 0, IconSize, IconSize));
            }
            return bmp;
        }

        // ------------------------------------------------------------ start with Windows
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "TimeTracker";

        static string AutostartCommand() { return AutostartCommand(Application.ExecutablePath); }
        static string AutostartCommand(string exe) { return "\"" + exe + "\" --minimized"; }

        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

        /// <summary>Puts a window right under another one, without moving or activating it.</summary>
        public static void PlaceUnder(IntPtr hwnd, IntPtr other) { SetWindowPos(hwnd, other, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }   // SWP_NOSIZE | NOMOVE | NOACTIVATE

        // Task Manager > Startup apps (and Windows' own Settings) leave the entry alone and note here that it is off
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

        /// <summary>What Windows notes about a startup entry: an odd first byte means it was switched off there.</summary>
        public static bool StartupSwitchedOff(byte[] note) { return note != null && note.Length > 0 && (note[0] & 1) == 1; }

        public static bool AutostartEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    if (k == null || k.GetValue(RunValue) == null) return false;
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ApprovedKey))
                    return k == null || !StartupSwitchedOff(k.GetValue(RunValue) as byte[]);
            }
            catch { return false; }
        }

        /// <summary>Forgets that the entry was switched off in Task Manager: you just switched it on here.</summary>
        public static void AllowAutostart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
                    if (k != null && StartupSwitchedOff(k.GetValue(RunValue) as byte[])) k.DeleteValue(RunValue, false);
            }
            catch (Exception ex) { Log.Error("allowing the startup entry failed", ex); }
        }

        public static void SetAutostart(bool enabled) { SetAutostart(enabled, Application.ExecutablePath); }

        /// <summary>The same for another exe: the setup does it for the copy it installs.</summary>
        public static void SetAutostart(bool enabled, string exe)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (k == null) throw new UserException("Windows would not let the app change its startup setting.");
                if (enabled) { k.SetValue(RunValue, AutostartCommand(exe), RegistryValueKind.String); AllowAutostart(); }
                else if (k.GetValue(RunValue) != null) k.DeleteValue(RunValue, false);
            }
        }

        /// <summary>For the removal: the startup entry goes, with what Windows noted about it, when it starts this exe.</summary>
        public static void RemoveAutostart(string exe)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                string cur = k == null ? null : k.GetValue(RunValue) as string;
                if (cur == null || cur.IndexOf(exe, StringComparison.OrdinalIgnoreCase) < 0) return;
                k.DeleteValue(RunValue, false);
            }
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
                if (k != null) k.DeleteValue(RunValue, false);
        }

        /// <summary>If the exe was moved or updated, keep the startup entry pointing at it.</summary>
        public static void RefreshAutostart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    object cur = k.GetValue(RunValue);
                    if (cur != null && !string.Equals(cur as string, AutostartCommand(), StringComparison.OrdinalIgnoreCase))
                        k.SetValue(RunValue, AutostartCommand(), RegistryValueKind.String);
                }
            }
            catch (Exception ex) { Log.Error("refresh autostart failed", ex); }
        }

        // ------------------------------------------------------------ single instance
#pragma warning disable 414   // the mutex is held only to keep it alive for the life of the process
        static Mutex _mutex;
#pragma warning restore 414
        static EventWaitHandle _showEvent, _quitEvent;
        public const string QuitEventName = @"Local\TimeTrackerNative.Quit";
        const string SingletonName = @"Local\TimeTrackerNative.Singleton";

        /// <summary>True for the first copy. A later copy asks the running one to show its window, unless
        /// showRunning is off (a start with Windows: a second startup entry must not pop the window up).</summary>
        public static bool AcquireSingleInstance(bool showRunning)
        {
            bool created;
            try
            {
                _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\TimeTrackerNative.Show");
                _mutex = new Mutex(true, SingletonName, out created);
            }
            catch (UnauthorizedAccessException)   // the running copy was started as administrator: Windows lets nothing of ours reach it
            {
                if (showRunning)
                    Msg.Show(null, "Time Tracker is already running, started as administrator, so it can't be opened from here.\n\n" +
                                   "Double-click its icon next to the clock to open it.", "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            if (created) { _quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName); return true; }
            if (showRunning) { try { _showEvent.Set(); } catch { } }
            return false;
        }

        // ------------------------------------------------------------ shortcut key for the quick glance
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll", SetLastError = true)] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_NOREPEAT = 0x4000;
        const int WM_HOTKEY = 0x0312, GlanceHotkeyId = 1;

        /// <summary>The key that opens the quick glance when the setting is on, as Settings and the README name it.</summary>
        public const string GlanceHotkeyText = "Ctrl+Alt+T";

        /// <summary>A message-only window: Windows posts WM_HOTKEY to it on the UI thread.</summary>
        sealed class HotkeyWindow : NativeWindow
        {
            readonly Action _onPress;
            public HotkeyWindow(Action onPress)
            {
                _onPress = onPress;
                CreateHandle(new CreateParams { Parent = new IntPtr(-3) });   // HWND_MESSAGE
            }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == GlanceHotkeyId)
                {
                    try { _onPress(); } catch (Exception ex) { Log.Error("shortcut key failed", ex); }
                }
                base.WndProc(ref m);
            }
        }
        static HotkeyWindow _hotkey;

        /// <summary>Registers Ctrl+Alt+T for this process and calls <paramref name="onPress"/> (on the UI thread) each time it
        /// is pressed, wherever the focus is. False when another program holds that key. UI thread only; never from tests.</summary>
        public static bool RegisterGlanceHotkey(Action onPress)
        {
            UnregisterGlanceHotkey();
            var w = new HotkeyWindow(onPress);
            if (!RegisterHotKey(w.Handle, GlanceHotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.T)) { w.DestroyHandle(); return false; }
            _hotkey = w;
            return true;
        }

        public static void UnregisterGlanceHotkey()
        {
            if (_hotkey == null) return;
            try { UnregisterHotKey(_hotkey.Handle, GlanceHotkeyId); _hotkey.DestroyHandle(); } catch { }
            _hotkey = null;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DeleteFileW(string path);

        /// <summary>Removes Windows' "this file came from the internet" mark from a file, if it has one.</summary>
        public static void Unblock(string path)
        {
            try { DeleteFileW(path + ":Zone.Identifier"); } catch { }
        }

        // ------------------------------------------------------------ secrets on the disk (the phone view's keys)
        [StructLayout(LayoutKind.Sequential)]
        struct DATA_BLOB { public int cbData; public IntPtr pbData; }
        const int CRYPTPROTECT_UI_FORBIDDEN = 1;
        [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CryptProtectData(ref DATA_BLOB data, string name, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out DATA_BLOB made);
        [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CryptUnprotectData(ref DATA_BLOB data, IntPtr name, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out DATA_BLOB made);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);

        /// <summary>These bytes so that only this Windows account can read them back (DPAPI). Null when Windows refuses.</summary>
        public static byte[] Protect(byte[] secret) { return Dpapi(secret, true); }
        /// <summary>What Protect was given. Null when it isn't Protect's, or another account's or PC's.</summary>
        public static byte[] Unprotect(byte[] kept) { return Dpapi(kept, false); }

        static byte[] Dpapi(byte[] bytes, bool protect)
        {
            if (bytes == null || bytes.Length == 0) return null;
            GCHandle pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            var made = new DATA_BLOB();
            try
            {
                var given = new DATA_BLOB { cbData = bytes.Length, pbData = pin.AddrOfPinnedObject() };
                bool done = protect ? CryptProtectData(ref given, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out made)
                    : CryptUnprotectData(ref given, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out made);
                if (!done || made.pbData == IntPtr.Zero) return null;
                var b = new byte[made.cbData];
                Marshal.Copy(made.pbData, b, 0, b.Length);
                Marshal.Copy(new byte[b.Length], 0, made.pbData, b.Length);   // the secret doesn't stay behind in freed memory
                return b;
            }
            finally { if (made.pbData != IntPtr.Zero) LocalFree(made.pbData); pin.Free(); }
        }

        /// <summary>True while a Time Tracker (not this process, which must not hold the mutex) is running.</summary>
        public static bool AnotherInstanceRuns()
        {
            try { using (Mutex.OpenExisting(SingletonName)) return true; }
            catch (UnauthorizedAccessException) { return true; }   // it is there, but runs as administrator
            catch { return false; }
        }

        /// <summary>Calls onQuit (on a background thread) when the setup asks this copy to close so it can be replaced.</summary>
        public static void ListenForQuitRequests(Action onQuit)
        {
            var t = new Thread(() =>
            {
                try { _quitEvent.WaitOne(); onQuit(); } catch { }
            }) { IsBackground = true, Name = "quit-listener" };
            t.Start();
        }

        /// <summary>Calls onShow (on a background thread) whenever a second launch asks us to come forward.</summary>
        public static void ListenForShowRequests(Action onShow)
        {
            var t = new Thread(() =>
            {
                while (true)
                {
                    try { _showEvent.WaitOne(); onShow(); }
                    catch { Thread.Sleep(1000); }
                }
            }) { IsBackground = true, Name = "show-listener" };
            t.Start();
        }
    }

    /// <summary>Paints the empty end of a ListView's column header (past the last column) in the theme colours.
    /// Windows draws that strip itself and leaves it light, which shows as a white block in dark mode.</summary>
    public sealed class HeaderFiller : NativeWindow
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hWnd, out RECT r);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        const int LVM_GETHEADER = 0x101F, WM_PAINT = 0x000F, WM_PRINT = 0x0317, WM_PRINTCLIENT = 0x0318, WM_SETFONT = 0x0030;
        static readonly Dictionary<float, IntPtr> SystemFonts = new Dictionary<float, IntPtr>();
        readonly ListView _list;

        HeaderFiller(ListView list, IntPtr header) { _list = list; AssignHandle(header); }

        /// <summary>Hook a list's header (call from OnHandleCreated). Returns null if it has none.</summary>
        public static HeaderFiller Attach(ListView list)
        {
            try
            {
                IntPtr h = SendMessage(list.Handle, LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero);
                if (h == IntPtr.Zero) return null;
                // .NET paints an owner-drawn header only after turning the header's font back into a Font
                // (Font.FromHfont), which GDI+ refuses for a font loaded from memory (AppFonts), and then lets Windows
                // draw it (white in dark mode). The header gets a system font of the same size instead: our painting
                // draws the column names in the app's font anyway.
                if (AppFonts.Bundled) SendMessage(h, WM_SETFONT, SystemFontLike(list.Font), IntPtr.Zero);
                return new HeaderFiller(list, h);
            }
            catch (Exception ex) { Log.Error("header filler failed", ex); return null; }
        }

        /// <summary>A GDI handle to Segoe UI at the size of f, one per size, kept for the life of the process (a header
        /// uses it for as long as it lives).</summary>
        static IntPtr SystemFontLike(Font f)
        {
            lock (SystemFonts)
            {
                IntPtr h;
                if (!SystemFonts.TryGetValue(f.SizeInPoints, out h))
                    using (var sys = new Font("Segoe UI", f.SizeInPoints)) { h = sys.ToHfont(); SystemFonts[f.SizeInPoints] = h; }
                return h;
            }
        }

        /// <summary>The header row's height in pixels (0 if unknown).</summary>
        public int Height { get { RECT r; return Handle != IntPtr.Zero && GetClientRect(Handle, out r) ? r.Bottom : 0; } }

        /// <summary>The header's empty strip right of the last column, in header coordinates (empty when the columns fill it).</summary>
        public Rectangle EmptyStrip
        {
            get
            {
                RECT r;
                if (Handle == IntPtr.Zero || !GetClientRect(Handle, out r)) return Rectangle.Empty;
                int used = 0;
                foreach (ColumnHeader c in _list.Columns) used += c.Width;
                return used >= r.Right ? Rectangle.Empty : new Rectangle(used, 0, r.Right - used, r.Bottom);
            }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            bool print = m.Msg == WM_PRINT || m.Msg == WM_PRINTCLIENT;   // DrawToBitmap (screenshots, tests) prints instead of painting
            if (m.Msg != WM_PAINT && !(print && m.WParam != IntPtr.Zero)) return;
            try
            {
                Rectangle s = EmptyStrip;
                if (s.Width <= 0 || s.Height <= 0) return;
                using (Graphics g = print ? Graphics.FromHdc(m.WParam) : Graphics.FromHwnd(Handle))
                using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, s);   // no rule under it: Google's tables have none
            }
            catch (Exception ex) { Log.Error("header filler paint failed", ex); }
        }
    }
}
