using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using TimeTracker;

/// <summary>Picture comparison: renders every view shots.cs knows (main window states, menus, glance, Progress, badge
/// grid, confetti, every dialog) in light at 90% and dark at 200%, on fake data and a fixed day, and compares each
/// one with the reference picture from last time, pixel for pixel.
/// Usage: look.exe outDir              compare (test.bat runs this); exit 1 if any picture changed
///        look.exe outDir accept [names]  make the current pictures the reference (all, or names by prefix: main,dlg-app)
///        look.exe outDir all [accept [names]]   the same for all four: light and dark, each at 90% and 200%
/// outDir\base\   the reference pictures, plus screen.txt (the DPI they were made at). Local only, never in git: about
///                10 MB, rewritten by every UI change, and only valid for this screen's DPI. pixels.txt next to the
///                pictures holds a hash of each one's pixels, so an unchanged picture is never read or written.
/// outDir\now\    this run's pictures that aren't the same as their reference (changed or new), and same.txt: the names
///                of the others.   outDir\diff\  for each change: before | after | the changed pixels in magenta.
/// No reference yet, or one made at another DPI: this run's pictures become the reference and nothing fails.
/// Compiled together with shots.cs (/main:Look).</summary>
static class Look
{
    // test.bat: each theme and each size once. All four take twice as long and seldom show anything these two don't.
    static readonly string[] Usual = { "light-90", "dark-200" }, All = { "light-90", "dark-200", "light-200", "dark-90" };
    static readonly DateTime Day = new DateTime(2026, 11, 18);   // a Wednesday: fixed, so dates and "vs before" never move

    [STAThread]
    static int Main(string[] args)
    {
        UsageStore.FlushToDisk = false;   // throwaway files
        if (args.Length == 5 && args[1] == "--one")   // a child process: one theme and size (the theme and fonts are static)
        {
            var reference = new Reference(args[4]);
            Shots.Unchanged = reference.Same;
            int code = Shots.Render(args[0], args[2], int.Parse(args[3]), "", Day, true);
            if (code == 0) reference.Save(Path.Combine(args[0], SameFile));
            return code;
        }
        string outDir = Path.GetFullPath(args[0]);
        int at = 1;
        string[] combos = Usual;
        if (args.Length > at && args[at] == "all") { combos = All; at++; }
        bool accept = args.Length > at && args[at] == "accept";
        string[] only = accept && args.Length > at + 1 ? args[at + 1].Split(',') : new string[0];
        string baseDir = Path.Combine(outDir, "base"), nowDir = Path.Combine(outDir, "now"), diffDir = Path.Combine(outDir, "diff");
        foreach (string d in new[] { nowDir, diffDir }) { if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); }

        // render: one process per theme and size, in parallel
        string self = Process.GetCurrentProcess().MainModule.FileName;
        var procs = new List<KeyValuePair<string, Process>>();
        foreach (string combo in combos)
        {
            var psi = new ProcessStartInfo(self, "\"" + Path.Combine(nowDir, combo) + "\" --one " + combo.Replace('-', ' ') + " \"" + Path.Combine(baseDir, combo) + "\"")
            { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            procs.Add(new KeyValuePair<string, Process>(combo, Process.Start(psi)));
        }
        bool renderFailed = false;
        foreach (var kv in procs)
        {
            string output = kv.Value.StandardOutput.ReadToEnd();
            kv.Value.WaitForExit();
            if (kv.Value.ExitCode != 0) { Console.WriteLine("LOOK FAILED: " + kv.Key + ": " + output.Trim()); renderFailed = true; }
            kv.Value.Dispose();
        }
        if (renderFailed) return 1;

        string screen = ScreenText();
        string screenFile = Path.Combine(baseDir, "screen.txt");
        string oldScreen = File.Exists(screenFile) ? File.ReadAllText(screenFile).Trim() : null;
        if (accept || oldScreen == null || oldScreen != screen)
        {
            int n = Copy(nowDir, baseDir, only);
            File.WriteAllText(screenFile, screen);
            if (accept) Console.WriteLine("Accepted " + n + " pictures as the reference (" + screen + ").");
            else Console.WriteLine("SKIP: pictures not compared: " + (oldScreen == null ? "no reference pictures yet" : "the reference was made at " + oldScreen + ", this screen is " + screen) +
                                   ". This run's " + n + " pictures are the reference now.");
            return 0;
        }

        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // pictures the child processes found unchanged
        foreach (string f in Directory.GetFiles(nowDir, SameFile, SearchOption.AllDirectories))
            foreach (string name in File.ReadAllLines(f)) known.Add(Path.Combine(Path.GetFileName(Path.GetDirectoryName(f)), name + ".png"));
        int same = known.Count;
        var problems = new List<string>();
        foreach (string nowPng in Directory.GetFiles(nowDir, "*.png", SearchOption.AllDirectories))
        {
            string rel = nowPng.Substring(nowDir.Length + 1), basePng = Path.Combine(baseDir, rel);
            if (!File.Exists(basePng)) { problems.Add("NEW: " + rel); continue; }
            string what = Compare(basePng, nowPng, Path.Combine(diffDir, rel.Replace('\\', '-')));
            if (what == null) same++; else problems.Add("CHANGED: " + rel + ": " + what);
        }
        foreach (string combo in combos)
        {
            string dir = Path.Combine(baseDir, combo);
            if (!Directory.Exists(dir)) continue;
            foreach (string basePng in Directory.GetFiles(dir, "*.png"))
            {
                string rel = basePng.Substring(baseDir.Length + 1);
                if (!known.Contains(rel) && !File.Exists(Path.Combine(nowDir, rel))) problems.Add("GONE: " + rel);
            }
        }
        if (problems.Count == 0) { Console.WriteLine("ALL " + same + " PICTURES MATCH"); return 0; }
        problems.Sort(StringComparer.Ordinal);
        foreach (string p in problems) Console.WriteLine(p);
        Console.WriteLine(problems.Count + " PICTURES DIFFER, " + same + " match. Before | after | changed pixels: " + diffDir);
        Console.WriteLine("If every change is intended: tools\\tools.bat look accept   (or accept only some: look accept main,dlg-app)");
        return 1;
    }

    const string SameFile = "same.txt";

    /// <summary>The reference pictures of one theme and size, by a hash of their pixels. pixels.txt keeps each hash with
    /// its PNG's size and time, so a picture accepted or edited since is read again.</summary>
    sealed class Reference
    {
        readonly string _dir, _file;
        readonly Dictionary<string, string[]> _kept = new Dictionary<string, string[]>(), _now = new Dictionary<string, string[]>();
        readonly List<string> _same = new List<string>();

        public Reference(string dir)
        {
            _dir = dir;
            _file = Path.Combine(dir, "pixels.txt");
            if (!File.Exists(_file)) return;
            foreach (string line in File.ReadAllLines(_file))
            {
                string[] f = line.Split('\t');   // name, size and time of the PNG, hash
                if (f.Length == 3) _kept[f[0]] = f;
            }
        }

        public bool Same(string name, Bitmap b)
        {
            var png = new FileInfo(Path.Combine(_dir, name + ".png"));
            if (!png.Exists) return false;
            string stamp = png.Length + " " + png.LastWriteTimeUtc.Ticks;
            string[] f;
            if (!_kept.TryGetValue(name, out f) || f[1] != stamp)
                using (var was = new Bitmap(png.FullName)) f = new[] { name, stamp, Hash(was) };
            _now[name] = f;
            if (Hash(b) != f[2]) return false;
            _same.Add(name);
            return true;
        }

        public void Save(string sameFile)
        {
            File.WriteAllLines(sameFile, _same.ToArray());
            if (_now.Count == 0) return;
            var lines = new List<string>();
            foreach (string[] f in _now.Values) lines.Add(string.Join("\t", f));
            File.WriteAllLines(_file, lines.ToArray());
        }

        /// <summary>FNV-1a over the pixels, with the size in front.</summary>
        static string Hash(Bitmap b)
        {
            ulong h = 14695981039346656037;
            foreach (int v in new[] { b.Width, b.Height }) h = (h ^ (uint)v) * 1099511628211;
            foreach (int v in Pixels(b)) h = (h ^ (uint)v) * 1099511628211;
            return h.ToString("x16");
        }
    }

    static string ScreenText()
    {
        Theme.MakeDpiAware();
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return "dpi=" + (int)Math.Round(g.DpiX);
    }

    static int Copy(string from, string to, string[] only)
    {
        int n = 0;
        foreach (string f in Directory.GetFiles(from, "*.png", SearchOption.AllDirectories))
        {
            string name = Path.GetFileNameWithoutExtension(f);
            bool want = only.Length == 0;
            foreach (string o in only) if (name.StartsWith(o, StringComparison.OrdinalIgnoreCase)) want = true;
            if (!want) continue;
            string dest = Path.Combine(to, f.Substring(from.Length + 1));
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.Copy(f, dest, true);
            n++;
        }
        return n;
    }

    static int[] Pixels(Bitmap b)
    {
        var px = new int[b.Width * b.Height];
        BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < b.Height; y++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), px, y * b.Width, b.Width);
        }
        finally { b.UnlockBits(d); }
        return px;
    }

    /// <summary>null when the pictures are the same; else what changed, with a diff picture written to diffPng.</summary>
    static string Compare(string basePng, string nowPng, string diffPng)
    {
        using (var a = new Bitmap(basePng))
        using (var b = new Bitmap(nowPng))
        {
            if (a.Size != b.Size)
            {
                SideBySide(diffPng, a, b, null, new Rectangle(0, 0, Math.Max(a.Width, b.Width), Math.Max(a.Height, b.Height)));
                return "size " + a.Width + "x" + a.Height + " -> " + b.Width + "x" + b.Height;
            }
            int[] pa = Pixels(a), pb = Pixels(b);
            int count = 0, x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            var changed = new bool[pa.Length];
            for (int i = 0; i < pa.Length; i++)
            {
                if (pa[i] == pb[i]) continue;
                changed[i] = true; count++;
                int x = i % a.Width, y = i / a.Width;
                if (x < x0) x0 = x; if (y < y0) y0 = y; if (x > x1) x1 = x; if (y > y1) y1 = y;
            }
            if (count == 0) return null;
            int pad = 40;   // some of the unchanged picture around the change, so it can be placed
            var box = Rectangle.FromLTRB(Math.Max(0, x0 - pad), Math.Max(0, y0 - pad), Math.Min(a.Width, x1 + 1 + pad), Math.Min(a.Height, y1 + 1 + pad));
            SideBySide(diffPng, a, b, changed, box);
            return count.ToString("N0") + " pixels in " + x0 + "," + y0 + " - " + x1 + "," + y1;
        }
    }

    /// <summary>The box of before | after | after faded with the changed pixels in magenta, 8 px apart.</summary>
    static void SideBySide(string path, Bitmap a, Bitmap b, bool[] changed, Rectangle box)
    {
        int gap = 8, panels = changed == null ? 2 : 3;
        using (var o = new Bitmap(box.Width * panels + gap * (panels - 1), box.Height))
        {
            using (Graphics g = Graphics.FromImage(o))
            {
                g.Clear(Color.FromArgb(255, 0, 255));
                g.DrawImage(a, new Rectangle(0, 0, box.Width, box.Height), box, GraphicsUnit.Pixel);
                g.DrawImage(b, new Rectangle(box.Width + gap, 0, box.Width, box.Height), box, GraphicsUnit.Pixel);
            }
            if (changed != null)
            {
                int left = 2 * (box.Width + gap);
                for (int y = box.Top; y < box.Bottom && y < b.Height; y++)
                    for (int x = box.Left; x < box.Right && x < b.Width; x++)
                    {
                        Color c;
                        if (changed[y * b.Width + x]) c = Color.FromArgb(255, 0, 255);
                        else { Color p = b.GetPixel(x, y); int v = (p.R + p.G + p.B) / 3; v = 128 + (v - 128) / 4; c = Color.FromArgb(v, v, v); }
                        o.SetPixel(left + x - box.Left, y - box.Top, c);
                    }
            }
            o.Save(path, ImageFormat.Png);
        }
    }
}
