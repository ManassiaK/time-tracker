using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

/// <summary>Runs programs side by side (test.bat: the core tests, the two halves of the window tests and the pictures),
/// so the tests take as long as the slowest one. Prints each one's output in one piece when it ends, with its time.
/// Usage: run.exe "program args" "program args"...   Exit 1 when any of them failed.
///        run.exe --one program args...   (tools.bat: one program, the rest of the line as it was typed)
/// Every program runs on a desktop of its own that is never shown, at below-normal priority: the window tests and the
/// pictures open real windows, and on the user's desktop even one placed off-screen takes the focus (out of a
/// full-screen game) and a menu is pulled back onto the screen. No hidden desktop, no run: set
/// TIMETRACKER_VISIBLE_TESTS=1 to run on the visible desktop anyway.</summary>
static class RunAll
{
    static readonly object _print = new object();
    static int _failed;
    static string _desktop;   // the hidden desktop's name, null to run on the visible one

    static int Main(string[] commands)
    {
        string line = Environment.CommandLine;
        int one = line.IndexOf(" --one ", StringComparison.Ordinal);
        if (one >= 0) commands = new[] { line.Substring(one + 7).Trim() };
        IntPtr desk = IntPtr.Zero;
        if (Environment.GetEnvironmentVariable("TIMETRACKER_VISIBLE_TESTS") != "1")
        {
            _desktop = "TimeTrackerTests";
            desk = CreateDesktop(_desktop, IntPtr.Zero, IntPtr.Zero, 0, GENERIC_ALL, IntPtr.Zero);
            if (desk == IntPtr.Zero)
            {
                Console.WriteLine("FAILED: no hidden desktop to run the tests on (error " + Marshal.GetLastWin32Error()
                                  + "). Nothing was run: their windows would show. TIMETRACKER_VISIBLE_TESTS=1 runs them anyway.");
                return 1;
            }
        }
        try
        {
            var threads = new List<Thread>();
            foreach (string c in commands)
            {
                string command = c;
                var t = new Thread(() => Run(command));
                t.Start();
                threads.Add(t);
            }
            foreach (Thread t in threads) t.Join();
        }
        finally { if (desk != IntPtr.Zero) CloseDesktop(desk); }
        return _failed == 0 ? 0 : 1;
    }

    static void Run(string command)
    {
        var output = new StringBuilder();
        var sw = Stopwatch.StartNew();
        int code = 1;
        string log = Path.Combine(Path.GetTempPath(), "tt-run-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            // through cmd, for the redirection: the program's output goes to a file, read when it ends
            var cmd = new StringBuilder("cmd.exe /d /s /c \"" + command + " > \"" + log + "\" 2>&1\"");
            var si = new STARTUPINFO { cb = Marshal.SizeOf(typeof(STARTUPINFO)), lpDesktop = _desktop };
            PROCESS_INFORMATION pi;
            if (!CreateProcess(null, cmd, IntPtr.Zero, IntPtr.Zero, false, CREATE_NO_WINDOW | BELOW_NORMAL_PRIORITY_CLASS,
                               IntPtr.Zero, null, ref si, out pi))
                throw new InvalidOperationException("could not start " + command + " (error " + Marshal.GetLastWin32Error() + ")");
            try
            {
                WaitForSingleObject(pi.hProcess, INFINITE);
                uint exit;
                if (GetExitCodeProcess(pi.hProcess, out exit)) code = (int)exit;
            }
            finally { CloseHandle(pi.hThread); CloseHandle(pi.hProcess); }
            if (File.Exists(log)) output.Append(File.ReadAllText(log));
        }
        catch (Exception ex) { output.AppendLine(ex.Message); }
        finally { try { File.Delete(log); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        if (code != 0) Interlocked.Increment(ref _failed);
        lock (_print)
        {
            Console.WriteLine("[" + command + ": " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s" + (code != 0 ? ", FAILED" : "") + "]");
            Console.Write(output.ToString());
        }
    }

    const uint GENERIC_ALL = 0x10000000, CREATE_NO_WINDOW = 0x08000000, BELOW_NORMAL_PRIORITY_CLASS = 0x00004000, INFINITE = 0xFFFFFFFF;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO
    {
        public int cb;
        public string lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr devmode, int flags, uint access, IntPtr attributes);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcess(string app, StringBuilder commandLine, IntPtr pa, IntPtr ta, bool inherit, uint flags,
                                     IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process, out uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
}
