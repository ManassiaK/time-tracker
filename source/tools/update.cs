using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;
using TimeTracker;

/// <summary>Installs, updates and removes Time Tracker for real, with real programs and real clicks, but with stand-ins: the same
/// source built under other names (mutex, registry keys, folders, product name), its own signing key and a downloads page on this
/// PC. The user's copy, data, registry entries and shortcuts are never touched, and everything runs on the hidden desktop.
/// Usage: update.exe outDir          this source updating to itself: from the installed copy, then a copy run from a folder
///        update.exe outDir ref      what a version already out there does (a tag or commit) with this source as the update
/// Before a release, run both, the second with the last published tag.</summary>
static class UpdateTest
{
    const string Old = "2026.1.1", New = "2026.1.2", Newest = "2026.1.3", Key = @"Software\TimeTrackerTry";
    static string _dir, _pub;
    static int _failed;

    static int Main(string[] args)
    {
        _dir = Path.GetFullPath(args[0]); _pub = Path.Combine(_dir, "published");
        string from = args.Length > 1 ? args[1] : null;
        StopAll();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        foreach (string d in new[] { "published", "temp", "DesktopDirectory", "Programs", "LocalApplicationData", "ApplicationData" }) Directory.CreateDirectory(Path.Combine(_dir, d));
        Environment.SetEnvironmentVariable("TT_TRY", _dir);   // the stand-ins' folders are in here
        Environment.SetEnvironmentVariable("TMP", Path.Combine(_dir, "temp")); Environment.SetEnvironmentVariable("TEMP", Path.Combine(_dir, "temp"));
        try
        {
            using (var key = new RSACryptoServiceProvider(2048))
            using (var web = new HttpListener())
            {
                key.PersistKeyInCsp = false;
                string page = "http://localhost:" + FreePort() + "/";
                web.Prefixes.Add(page); web.Start();
                new Thread(() => Serve(web)) { IsBackground = true }.Start();

                string open = key.ToXmlString(false);
                var builds = new List<Thread>();
                foreach (string v in from == null ? new[] { Old, New, Newest } : new[] { Old, New })
                {
                    string version = v;
                    var t = new Thread(() => { try { Build(version, version == Old ? from : null, page, open); } catch (Exception ex) { Fail("building " + version + ": " + ex.Message); } });
                    t.Start(); builds.Add(t);
                }
                foreach (Thread t in builds) t.Join();
                if (_failed > 0) return 1;

                Installed(key, from != null);
                if (from == null) Loose(key);
                if (_failed == 0) Remove();
            }
        }
        catch (Exception ex) { Fail(ex.Message); Console.WriteLine(OnScreen()); PrintLogs(); }
        finally { StopAll(); Registry.CurrentUser.DeleteSubKeyTree(Key, false); }
        Console.WriteLine(_failed == 0 ? "The update works." : _failed + " FAILED");
        return _failed == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------ the three rounds
    static string AppExe { get { return Path.Combine(_dir, "LocalApplicationData", "Programs", "Time Tracker", "TimeTracker.exe"); } }
    static string Data { get { return Path.Combine(_dir, "ApplicationData", "TimeTracker"); } }

    /// <summary>Installed by its setup, opened, updated with "Update now".</summary>
    static void Installed(RSACryptoServiceProvider key, bool asks)
    {
        var st = new UsageStore(Data);
        for (int d = 1; d <= 20; d++) st.AddUsage("2026-11-" + d.ToString("00"), 9, "code.exe", "", 600);
        st.Save();
        Publish(New, key);
        string setup = Path.Combine(_dir, "temp", "TimeTrackerSetup.exe");
        File.Copy(Built(Old), setup);
        Run(setup, "");
        Click("Install", 20);
        Click("Open Time Tracker|Finish", 30);   // what the setup and the window of older versions call it comes second
        Wait(() => Runs(AppExe), "the installed program runs", 20);
        Ok(Version(AppExe) == Old && Value("Uninstall\\TimeTracker", "DisplayVersion") == Old, "installed: " + Version(AppExe));
        Click("Update|Update available", 30);
        Click("Update now", 10);
        int clicks = 0;
        Wait(() =>
        {
            if (asks) foreach (string b in new[] { "Update", "Open Time Tracker" }) if (TryClick(b, true)) clicks++;   // versions up to 2026.12.22 leave the setup's own page to answer
            return Version(AppExe) == New && Runs(AppExe) && Copies().Count == 1;
        }, "the new version replaces the old one and runs" + (asks ? "" : ", without another click"), 40);
        if (asks) Console.WriteLine("     (its setup asked: " + clicks + " clicks)");
        Wait(() => Shown("Progress"), "its window is open again", 20);
        Ok(Value("Uninstall\\TimeTracker", "DisplayVersion") == New, "Windows' Apps list says " + Value("Uninstall\\TimeTracker", "DisplayVersion"));
        Ok(string.Equals(Value("Run", "TimeTracker"), "\"" + AppExe + "\" --minimized", StringComparison.OrdinalIgnoreCase), "it still starts with Windows");
        DataFolder kept = DataFolder.Look(Data);
        Ok(kept != null && kept.Days >= 20 && kept.First == "2026-11-01", "the tracked time is all there: " + (kept == null ? "gone" : kept.Days + " days"));
        Wait(() => Directory.GetFiles(Path.Combine(_dir, "temp"), "TimeTrackerSetup-*.exe").Length == 0, "the downloaded setup is cleared away", 20);
        Ok(!Shown("Update"), "and nothing newer is offered");
        Quit();
    }

    /// <summary>A copy someone runs from a folder, and a version published while its "Update now" already shows an older one.</summary>
    static void Loose(RSACryptoServiceProvider key)
    {
        string own = Path.Combine(_dir, "my folder", "My tracker (2).exe");
        Directory.CreateDirectory(Path.GetDirectoryName(own));
        File.Copy(Built(Old), own);
        foreach (string f in Directory.GetFiles(Path.Combine(_dir, "DesktopDirectory"))) File.Delete(f);
        Run(own, "");
        Click("Update", 30);
        Publish(Newest, key);
        Click("Update now", 10);
        Wait(() => Version(own) == Newest && Runs(own) && Copies().Count == 1, "a copy run from a folder is updated where it is, to a version that came out a moment ago", 40);
        Wait(() => Shown("Progress"), "and opens again", 20);
        Ok(Version(AppExe) == New && Directory.GetFiles(Path.Combine(_dir, "DesktopDirectory")).Length == 0 && Directory.GetFiles(Path.GetDirectoryName(own)).Length == 1, "nothing else is changed or added");
        Quit();
    }

    static void Remove()
    {
        Run(AppExe, "--uninstall");
        Click("Remove", 20);
        Wait(() => Shown("Close") && !Shown("Remove"), "it can be removed", 20);
        Click("Close", 10);
        Wait(() => !File.Exists(AppExe) && !Directory.Exists(Path.GetDirectoryName(AppExe)), "the program is gone", 30);
        string starts = Value("Run", "TimeTracker") ?? "";   // the copy in a folder took it over when it ran: that one stays
        Ok(Value("Uninstall\\TimeTracker", "DisplayVersion") == null && starts.IndexOf(AppExe, StringComparison.OrdinalIgnoreCase) < 0, "and so are its entries in Windows " + starts);
        Ok(DataFolder.Look(Data) != null, "the tracked time stays");
    }

    // ------------------------------------------------------------ the stand-ins
    static string Built(string version) { return Path.Combine(_dir, version, "dist", "TimeTrackerSetup.exe"); }

    /// <summary>Copies the source (or takes it from git), gives it its other names, and builds it with its own build.bat.</summary>
    static void Build(string version, string gitRef, string page, string publicKey)
    {
        string to = Path.Combine(_dir, version);
        Directory.CreateDirectory(to);
        if (gitRef == null) Cmd("robocopy src \"" + to + "\\src\" /e /njh /njs /nfl /ndl >nul & robocopy assets \"" + to + "\\assets\" /e /njh /njs /nfl /ndl >nul & copy /y build.bat \"" + to + "\" >nul", ".");
        else Cmd("git archive -o \"" + to + ".tar\" " + gitRef + " src assets build.bat && tar -xf \"" + to + ".tar\" -C \"" + to + "\" && del \"" + to + ".tar\"", ".");
        var text = new Dictionary<string, string>();
        foreach (string f in Directory.GetFiles(Path.Combine(to, "src"), "*.cs")) text[f] = File.ReadAllText(f);
        Swap(text, @"TimeTrackerNative\.", "TimeTrackerTry.", 3);
        Swap(text, @"Environment\.GetFolderPath\(Environment\.SpecialFolder\.(\w+)\)", "Path.Combine(Environment.GetEnvironmentVariable(\"TT_TRY\"), \"$1\")", 5);
        Swap(text, @"(const string (?:Run|Approved)Key = @"")Software\\Microsoft\\Windows\\CurrentVersion\\(?:Explorer\\StartupApproved\\)?", "$1" + Key + "\\", 1);
        Swap(text, @"Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\TimeTracker""", Key + "\\Uninstall\\TimeTracker\"", 1);
        Swap(text, @"(const string Latest = "")[^""]+", "$1" + page, 1);
        Swap(text, @"(static string PublicKey =)[^;]+;", "$1 \"" + publicKey + "\";", 1);
        Swap(text, @"(Assembly(?:Informational|File)?Version\("")[^""]+", "${1}" + version, 3);
        Swap(text, @"(AssemblyProduct\(""|ProductName == "")Time Tracker""", "$1Time Tracker Try\"", 1);
        Swap(text, @"(string Relay = "")[^""]*", "$1", 0);   // the phone view's relay: never from here (0: an older tag has none)
        Swap(text, @"Interval = 15000", "Interval = 300", 1);   // the first look for an update comes 15 s after the start
        foreach (var kv in text)
        {
            if (Regex.IsMatch(kv.Value, @"TimeTrackerNative|SpecialFolder\.|CurrentVersion\\(Run|Uninstall\\TimeTracker|Explorer\\StartupApproved)""|releases/latest|string Relay = ""[^""]|workers\.dev"))
                throw new InvalidOperationException(Path.GetFileName(kv.Key) + " still has a real name in it: nothing was started");
            File.WriteAllText(kv.Key, kv.Value, new UTF8Encoding(true));
        }
        string said = Cmd(".\\build.bat 2>&1", to);
        if (!File.Exists(Built(version))) throw new InvalidOperationException(said);
    }

    static void Swap(Dictionary<string, string> text, string pattern, string with, int atLeast)
    {
        int n = 0;
        foreach (string f in new List<string>(text.Keys)) { n += Regex.Matches(text[f], pattern).Count; text[f] = Regex.Replace(text[f], pattern, with); }
        if (n < atLeast) throw new InvalidOperationException("the source changed: " + n + " x " + pattern + " (update tools\\update.cs)");
    }

    static string Cmd(string line, string dir)
    {
        var psi = new ProcessStartInfo("cmd.exe", "/d /s /c \"" + line + "\"") { WorkingDirectory = Path.GetFullPath(dir), UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using (Process p = Process.Start(psi)) { string s = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return s; }
    }

    /// <summary>What a release puts on the downloads page: the setup, version.txt (as build.bat wrote it) and its signature.</summary>
    static void Publish(string version, RSACryptoServiceProvider key)
    {
        string manifest = File.ReadAllText(Path.Combine(_dir, version, "dist", "version.txt"));
        lock (_pub)
        {
            File.Copy(Built(version), Path.Combine(_pub, "TimeTrackerSetup.exe"), true);
            File.WriteAllText(Path.Combine(_pub, "version.txt"), manifest);
            File.WriteAllText(Path.Combine(_pub, "version.sig"), Convert.ToBase64String(key.SignHash(Updates.SignedHash(Updates.Parse(manifest)), CryptoConfig.MapNameToOID("SHA256"))));
        }
    }

    static void Serve(HttpListener web)
    {
        while (true)
        {
            HttpListenerContext c;
            try { c = web.GetContext(); } catch { return; }
            try
            {
                string f = Path.Combine(_pub, Path.GetFileName(c.Request.Url.AbsolutePath));
                byte[] b = null;
                lock (_pub) if (File.Exists(f)) b = File.ReadAllBytes(f);
                if (b == null) c.Response.StatusCode = 404; else { c.Response.ContentLength64 = b.Length; c.Response.OutputStream.Write(b, 0, b.Length); }
                c.Response.Close();
            }
            catch (Exception ex) { Console.WriteLine("     (the page: " + ex.Message + ")"); }
        }
    }

    static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        try { return ((IPEndPoint)l.LocalEndpoint).Port; } finally { l.Stop(); }
    }

    // ------------------------------------------------------------ processes
    static void Run(string exe, string args) { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false }).Dispose(); }

    static string PathOf(Process p) { try { return p.MainModule.FileName; } catch { return ""; } }

    /// <summary>The running stand-ins: id and file. Only what was started from this tool's own folder.</summary>
    static Dictionary<int, string> Copies()
    {
        var d = new Dictionary<int, string>();
        foreach (Process p in Process.GetProcesses())
            using (p)
            {
                string f = PathOf(p);
                if (f.StartsWith(_dir + "\\", StringComparison.OrdinalIgnoreCase)) d[p.Id] = f;
            }
        return d;
    }

    static bool Runs(string exe) { foreach (string f in Copies().Values) if (SameFile(f, exe)) return true; return false; }
    static bool SameFile(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

    static void StopAll()
    {
        foreach (int id in Copies().Keys) try { using (Process p = Process.GetProcessById(id)) { p.Kill(); p.WaitForExit(5000); } } catch { }
    }

    static void Quit()
    {
        using (EventWaitHandle ev = EventWaitHandle.OpenExisting(@"Local\TimeTrackerTry.Quit")) ev.Set();
        Wait(() => Copies().Count == 0, "it quits when asked", 15);
    }

    static string Version(string exe) { try { return FileVersionInfo.GetVersionInfo(exe).ProductVersion.Trim(); } catch { return null; } }
    static string Value(string key, string name) { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key + "\\" + key)) return k == null ? null : k.GetValue(name) as string; }

    // ------------------------------------------------------------ windows: what a person sees and clicks
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int id);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeoutW(IntPtr h, int m, IntPtr w, StringBuilder l, int flags, int ms, out IntPtr result);

    /// <summary>Everything visible with a text in the stand-ins' windows.</summary>
    static List<KeyValuePair<IntPtr, string>> Texts(bool setupOnly)
    {
        var list = new List<KeyValuePair<IntPtr, string>>();
        Dictionary<int, string> copies = Copies();
        EnumProc add = (h, l) =>
        {
            var sb = new StringBuilder(500); IntPtr r;
            if (IsWindowVisible(h) && SendMessageTimeoutW(h, 0x000D, new IntPtr(sb.Capacity), sb, 2, 1000, out r) != IntPtr.Zero && sb.Length > 0) list.Add(new KeyValuePair<IntPtr, string>(h, sb.ToString()));
            return true;
        };
        EnumWindows((h, l) =>
        {
            int id; string f;
            GetWindowThreadProcessId(h, out id);
            if (!copies.TryGetValue(id, out f) || !IsWindowVisible(h) || (setupOnly && Path.GetFileName(f).IndexOf("Setup", StringComparison.OrdinalIgnoreCase) < 0)) return true;
            add(h, l); EnumChildWindows(h, add, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    static bool Shown(string text) { return Texts(false).Exists(t => t.Value == text); }
    static string OnScreen() { return "     on screen: " + string.Join(" | ", Texts(false).ConvertAll(t => t.Value.Replace("\r", "").Replace("\n", " ")).ToArray()); }

    static bool TryClick(string text, bool setupOnly)
    {
        foreach (var t in Texts(setupOnly))
            if (Array.IndexOf(text.Split('|'), t.Value) >= 0 && IsWindowEnabled(t.Key)) return PostMessageW(t.Key, 0x00F5, IntPtr.Zero, IntPtr.Zero);   // BM_CLICK
        return false;
    }

    static void Click(string text, int seconds) { Wait(() => TryClick(text, false), "click \"" + text + "\"", seconds); }

    // ------------------------------------------------------------ results
    static void Wait(Func<bool> done, string what, int seconds)
    {
        for (var w = Stopwatch.StartNew(); w.Elapsed.TotalSeconds < seconds; Thread.Sleep(150)) if (done()) { Ok(true, what); return; }
        throw new TimeoutException("not within " + seconds + " s: " + what);
    }

    static void Ok(bool ok, string what) { if (ok) Console.WriteLine("  ok " + what); else Fail(what); }
    static void Fail(string what) { lock (_dir) _failed++; Console.WriteLine("FAIL " + what); }

    static void PrintLogs()
    {
        string log = Path.Combine(Data, "tracker.log");
        try { if (File.Exists(log)) Console.WriteLine("     its log:\r\n" + File.ReadAllText(log)); } catch (IOException) { }
    }
}
