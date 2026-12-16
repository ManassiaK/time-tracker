using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;

/// <summary>Runs programs side by side (test.bat: the core tests, the two halves of the window tests and the pictures),
/// so the tests take as long as the slowest one. Prints each one's output in one piece when it ends, with its time.
/// Usage: run.exe "program args" "program args"...   Exit 1 when any of them failed.</summary>
static class RunAll
{
    static readonly object _print = new object();
    static int _failed;

    static int Main(string[] commands)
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
        return _failed == 0 ? 0 : 1;
    }

    static void Run(string command)
    {
        int space = command.IndexOf(' ');
        string exe = space < 0 ? command : command.Substring(0, space), args = space < 0 ? "" : command.Substring(space + 1);
        var output = new StringBuilder();
        var sw = Stopwatch.StartNew();
        int code = 1;
        try
        {
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            using (Process p = Process.Start(psi))
            {
                DataReceivedEventHandler line = (o, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
                p.OutputDataReceived += line; p.ErrorDataReceived += line;
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                p.WaitForExit();
                code = p.ExitCode;
            }
        }
        catch (Exception ex) { output.AppendLine(ex.Message); }
        if (code != 0) Interlocked.Increment(ref _failed);
        lock (_print)
        {
            Console.WriteLine("[" + command + ": " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s" + (code != 0 ? ", FAILED" : "") + "]");
            Console.Write(output.ToString());
        }
    }
}
