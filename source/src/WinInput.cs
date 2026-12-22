using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>
    /// System-wide keyboard and mouse hooks for the input stats. Only counts are kept (see InputAggregator):
    /// never the text you type or the order of keys. The hooks run on their own thread with a message loop.
    /// </summary>
    public static class InputHooks
    {
        const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
        const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
        const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_RBUTTONDOWN = 0x204, WM_MBUTTONDOWN = 0x207;
        const int WM_MOUSEWHEEL = 0x20A, WM_MOUSEHWHEEL = 0x20E, WM_QUIT = 0x12;
        const int LLKHF_INJECTED = 0x10, LLMHF_INJECTED = 0x01;

        delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, LowLevelProc fn, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc, int index);

        static LowLevelProc _kbProc, _msProc;     // kept in fields so the GC never collects them while hooked
        static IntPtr _kb, _ms;
        static uint _threadId;
        static Thread _thread;
        static InputAggregator _agg;
        static Rectangle _screen;

        public static bool Running { get { return _thread != null; } }

        public static void Start(InputAggregator agg)
        {
            if (_thread != null) return;
            _agg = agg;
            RefreshScreen();
            _kbProc = KeyboardProc;
            _msProc = MouseProc;
            var ready = new ManualResetEvent(false);
            _thread = new Thread(() =>
            {
                _threadId = GetCurrentThreadId();
                IntPtr mod = GetModuleHandle("user32.dll");
                _kb = SetWindowsHookEx(WH_KEYBOARD_LL, _kbProc, mod, 0);
                _ms = SetWindowsHookEx(WH_MOUSE_LL, _msProc, mod, 0);
                if (_kb == IntPtr.Zero || _ms == IntPtr.Zero) Log.Error("input hook failed, error " + Marshal.GetLastWin32Error(), null);
                ready.Set();
                MSG m;
                while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0) { }
                if (_kb != IntPtr.Zero) UnhookWindowsHookEx(_kb);
                if (_ms != IntPtr.Zero) UnhookWindowsHookEx(_ms);
                _kb = _ms = IntPtr.Zero;
            }) { IsBackground = true, Name = "input-hooks" };
            _thread.Start();
            ready.WaitOne(3000);
        }

        public static void Stop()
        {
            Thread t = _thread;
            if (t == null) return;
            try { PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero); } catch { }
            t.Join(2000);
            _thread = null;
        }

        /// <summary>The area covered by all monitors (for the click heatmap). Call again if monitors change.</summary>
        public static void RefreshScreen()
        {
            try { _screen = SystemInformation.VirtualScreen; } catch { _screen = new Rectangle(0, 0, 1920, 1080); }
        }

        /// <summary>Physical size of one screen pixel in millimetres (from the primary monitor), for mouse distance.</summary>
        public static double MmPerPixel()
        {
            try
            {
                IntPtr dc = GetDC(IntPtr.Zero);
                try
                {
                    int mm = GetDeviceCaps(dc, 4), px = GetDeviceCaps(dc, 8);   // HORZSIZE, HORZRES
                    if (mm > 50 && px > 0) return (double)mm / px;
                }
                finally { ReleaseDC(IntPtr.Zero, dc); }
            }
            catch { }
            return 25.4 / 96;
        }

        static IntPtr KeyboardProc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                if (code >= 0 && _agg != null)
                {
                    int msg = w.ToInt32(), vk = Marshal.ReadInt32(l), flags = Marshal.ReadInt32(l, 8);
                    if ((flags & LLKHF_INJECTED) == 0)
                    {
                        if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN) _agg.KeyDown(vk);
                        else if (msg == WM_KEYUP || msg == WM_SYSKEYUP) _agg.KeyUp(vk);
                    }
                }
            }
            catch { }
            return CallNextHookEx(_kb, code, w, l);
        }

        static IntPtr MouseProc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                if (code >= 0 && _agg != null)
                {
                    int msg = w.ToInt32(), x = Marshal.ReadInt32(l), y = Marshal.ReadInt32(l, 4);
                    int flags = Marshal.ReadInt32(l, 12);
                    if ((flags & LLMHF_INJECTED) == 0)
                    {
                        switch (msg)
                        {
                            case WM_MOUSEMOVE: _agg.Move(x, y); break;
                            case WM_LBUTTONDOWN: case WM_RBUTTONDOWN: case WM_MBUTTONDOWN:
                                Rectangle s = _screen;
                                _agg.Click(msg == WM_LBUTTONDOWN ? 0 : msg == WM_RBUTTONDOWN ? 1 : 2,
                                           s.Width > 0 ? (x - s.Left) / (double)s.Width : 0.5, s.Height > 0 ? (y - s.Top) / (double)s.Height : 0.5);
                                break;
                            case WM_MOUSEWHEEL: case WM_MOUSEHWHEEL:
                                short delta = (short)((Marshal.ReadInt32(l, 8) >> 16) & 0xffff);
                                _agg.Scroll(delta / 120.0);
                                break;
                        }
                    }
                }
            }
            catch { }
            return CallNextHookEx(_ms, code, w, l);
        }
    }

    /// <summary>
    /// "Media keeps you active": is the app in front playing sound, or is its window full-screen?
    /// Uses Windows' audio session API (per-app volume meters), so music playing in the background doesn't count.
    /// </summary>
    public static class MediaDetect
    {
        // ---------------- Core Audio COM interfaces (only the methods we call need real signatures; the rest hold vtable slots)
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int mask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionManager2
        {
            int GetAudioSessionControl(IntPtr guid, int flags, out IntPtr control);   // IAudioSessionManager
            int GetSimpleAudioVolume(IntPtr guid, int flags, out IntPtr volume);
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetSession(int index, out IAudioSessionControl2 session);
        }

        [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int state);                   // IAudioSessionControl (9 methods)
            int GetDisplayName(out IntPtr name);
            int SetDisplayName(IntPtr name, IntPtr ctx);
            int GetIconPath(out IntPtr path);
            int SetIconPath(IntPtr path, IntPtr ctx);
            int GetGroupingParam(out Guid g);
            int SetGroupingParam(IntPtr g, IntPtr ctx);
            int RegisterAudioSessionNotification(IntPtr n);
            int UnregisterAudioSessionNotification(IntPtr n);
            int GetSessionIdentifier(out IntPtr id);                     // IAudioSessionControl2
            int GetSessionInstanceIdentifier(out IntPtr id);
            [PreserveSig] int GetProcessId(out uint pid);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioMeterInformation
        {
            [PreserveSig] int GetPeakValue(out float peak);
        }

        static readonly Dictionary<uint, string> PidNames = new Dictionary<uint, string>();
        static int _namesSince;
        const int NamesForMs = 60000;   // Windows gives a closed program's id to another one: ask again each minute
        static readonly Stopwatch Clock = Stopwatch.StartNew();

        static string NameOf(uint pid)
        {
            string n;
            if (unchecked(Environment.TickCount - _namesSince) > NamesForMs) { PidNames.Clear(); _namesSince = Environment.TickCount; }
            if (PidNames.TryGetValue(pid, out n)) return n;
            n = "";
            try { using (Process p = Process.GetProcessById((int)pid)) n = p.ProcessName.ToLowerInvariant() + ".exe"; } catch { }
            if (PidNames.Count > 200) PidNames.Clear();
            PidNames[pid] = n;
            return n;
        }

        /// <summary>True if any audio session belonging to this exe is producing sound right now. Checked at most every 5 s.</summary>
        public static bool AppIsPlaying(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return false;
            foreach (string p in PlayingApps()) if (string.Equals(p, exe, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>The meter only knows the last few milliseconds: between two words, or in a silent scene, a video that is
        /// still running measures nothing. An app whose sound is still open counts as playing for a minute after it was heard.</summary>
        public sealed class SoundMemory
        {
            public const long KeepMs = 60000;
            readonly Dictionary<string, long> _at = new Dictionary<string, long>(StringComparer.Ordinal);

            /// <summary>Whether the app counts as playing at <paramref name="now"/> (ms); loud: it is heard right now.</summary>
            public bool Playing(string app, bool loud, long now)
            {
                if (loud) { _at[app] = now; return true; }
                long at;
                return _at.TryGetValue(app, out at) && now - at <= KeepMs;
            }
        }
        static readonly SoundMemory Heard = new SoundMemory();

        static string[] _playing = new string[0];
        static long _playingAt = long.MinValue, _playingWait = 5000;
        static readonly object PlayingLock = new object();

        /// <summary>Every app producing sound right now (exe names, lower case): "Media keeps me active" and the listening
        /// collector (Insights > Calls &amp; sound). Asked at most every 5 s; if Windows' audio service is slow to answer,
        /// it waits a minute before asking again, so the tracker never stalls on it.</summary>
        public static string[] PlayingApps()
        {
            lock (PlayingLock)
            {
                long now = Clock.ElapsedMilliseconds;
                if (_playingAt != long.MinValue && now - _playingAt < _playingWait) return _playing;
                var result = new List<string>();
                object enumObj = null, mgrObj = null;
                IMMDevice dev = null;
                IAudioSessionEnumerator sessions = null;
                try
                {
                    enumObj = new MMDeviceEnumeratorCom();
                    var en = (IMMDeviceEnumerator)enumObj;
                    if (en.GetDefaultAudioEndpoint(0, 1, out dev) == 0 && dev != null)   // eRender, eMultimedia
                    {
                        Guid iid = typeof(IAudioSessionManager2).GUID;
                        if (dev.Activate(ref iid, 23, IntPtr.Zero, out mgrObj) == 0)       // CLSCTX_ALL
                        {
                            var mgr = (IAudioSessionManager2)mgrObj;
                            int count;
                            if (mgr.GetSessionEnumerator(out sessions) == 0 && sessions.GetCount(out count) == 0)
                            {
                                for (int i = 0; i < count; i++)
                                {
                                    IAudioSessionControl2 s = null;
                                    try
                                    {
                                        if (sessions.GetSession(i, out s) != 0 || s == null) continue;
                                        int state; uint pid; float peak;
                                        if (s.GetState(out state) != 0 || state != 1) continue;          // AudioSessionStateActive
                                        if (s.GetProcessId(out pid) != 0 || pid == 0) continue;           // 0: system sounds
                                        var meter = s as IAudioMeterInformation;
                                        if (meter == null || meter.GetPeakValue(out peak) != 0) continue;
                                        string name = NameOf(pid);
                                        if (name.Length > 0 && Heard.Playing(name, peak > 0.0005f, now) && !result.Contains(name)) result.Add(name);
                                    }
                                    finally { if (s != null) Marshal.ReleaseComObject(s); }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex) { Log.Error("audio check failed", ex); }
                finally
                {
                    if (sessions != null) Marshal.ReleaseComObject(sessions);
                    if (mgrObj != null) Marshal.ReleaseComObject(mgrObj);
                    if (dev != null) Marshal.ReleaseComObject(dev);
                    if (enumObj != null) Marshal.ReleaseComObject(enumObj);
                }
                long took = Clock.ElapsedMilliseconds - now;
                _playingWait = took > 500 ? 60000 : 5000;
                _playing = result.ToArray();
                _playingAt = Clock.ElapsedMilliseconds;
                return _playing;
            }
        }

        // ---------------- full screen
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
        const int GWL_STYLE = -16, WS_CAPTION = 0x00C00000;

        /// <summary>A maximized window with a title bar is no full-screen app, though it covers the whole of a screen that has
        /// no taskbar (or one that hides itself): walking away from an editor there must pause. Full screen drops the title bar.</summary>
        public static bool IsOrdinaryWindow(bool maximized, int style) { return maximized && (style & WS_CAPTION) == WS_CAPTION; }

        public static bool IsFullScreen(IntPtr hwnd)
        {
            try
            {
                if (hwnd == IntPtr.Zero) return false;
                var cls = new System.Text.StringBuilder(64);
                GetClassName(hwnd, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd") return false;   // the desktop isn't a full-screen app
                if (IsOrdinaryWindow(IsZoomed(hwnd), GetWindowLong(hwnd, GWL_STYLE))) return false;
                RECT r;
                if (!GetWindowRect(hwnd, out r)) return false;
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref mi)) return false;           // MONITOR_DEFAULTTONEAREST
                return r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom;
            }
            catch { return false; }
        }
    }
}
