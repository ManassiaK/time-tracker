using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using TimeTracker;

/// <summary>
/// Smoke tests for the Windows-only parts: Win32 calls, hand-drawn controls, the main window and every dialog.
/// Windows only (needs a desktop session, but never shows a window). Compiled against the whole app; see CLAUDE.md.
/// </summary>
static partial class UiTests
{
    static int passed, failed, skipped;

    /// <summary>A check this machine can't run (a screen too small for the window it needs): counted and named, not failed.</summary>
    static void Skip(string what, string why)
    {
        skipped++;
        Console.WriteLine("SKIP: " + what + " (" + why + ")");
    }

    static void Check(bool ok, string what)
    {
        if (ok) { passed++; return; }
        failed++;
        Console.WriteLine("FAIL: " + what);
    }

    static void Eq<V>(V expected, V actual, string what)
    {
        Check(EqualityComparer<V>.Default.Equals(expected, actual), what + " (expected " + expected + ", got " + actual + ")");
    }

    static void NoThrow(Action a, string what)
    {
        try { a(); passed++; }
        catch (Exception ex) { failed++; Console.WriteLine("FAIL: " + what + " threw " + ex); }
    }

    /// <summary>This run's temp folders, all in here: Main deletes it at the end.</summary>
    static readonly string TempRoot = Path.Combine(Path.GetTempPath(), "tt-uitest-" + Guid.NewGuid().ToString("N"));
    static int dirs;

    static string NewDir()
    {
        string d = Path.Combine(TempRoot, (++dirs).ToString());
        Directory.CreateDirectory(d);
        return d;
    }

    /// <summary>Distinct colours in a bitmap (sampled), to tell "something was drawn" from a blank fill.</summary>
    static int Colours(Bitmap b)
    {
        int[] px = Pixels(b);
        var seen = new HashSet<int>();
        for (int y = 0; y < b.Height; y += 2)
            for (int x = 0; x < b.Width; x += 2) seen.Add(px[y * b.Width + x]);
        return seen.Count;
    }

    static bool HasColour(Bitmap b, Color c) { return Array.IndexOf(Pixels(b), c.ToArgb()) >= 0; }

    /// <summary>Whether the pepper (PepperIcon.cs) is drawn somewhere in b at size s: all its solid pixels, in place.</summary>
    static bool HasPepper(Bitmap b, int s)
    {
        var dots = new List<int[]>();   // x, y, colour
        using (var icon = new Bitmap(s, s, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(icon)) PepperIcon.Draw(g, new RectangleF(0, 0, s, s));
            int[] ip = Pixels(icon);
            for (int i = 0; i < ip.Length; i++) if (((ip[i] >> 24) & 255) == 255) dots.Add(new[] { i % s, i / s, ip[i] });
        }
        if (dots.Count < 10) return false;
        int[] px = Pixels(b), first = dots[0];
        int w = b.Width;
        for (int y = 0; y + s <= b.Height; y++)
            for (int x = 0; x + s <= w; x++)
            {
                if (px[(y + first[1]) * w + x + first[0]] != first[2]) continue;
                bool all = true;
                foreach (int[] d in dots) if (px[(y + d[1]) * w + x + d[0]] != d[2]) { all = false; break; }
                if (all) return true;
            }
        return false;
    }


    /// <summary>How many pixel columns from x0 up to x1 have the colour somewhere in them: how wide its bars are.</summary>
    static int ColumnsWith(Bitmap b, Color c, int x0, int x1)
    {
        int[] px = Pixels(b);
        int n = 0, argb = c.ToArgb();
        for (int x = x0; x < x1; x++)
            for (int y = 0; y < b.Height; y++)
                if (px[y * b.Width + x] == argb) { n++; break; }
        return n;
    }

    /// <summary>Every pixel as ARGB, row by row, read in one go: GetPixel takes a third of a second on a whole window.</summary>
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

    static Bitmap Render(Control c, int w, int h)
    {
        c.Size = new Size(w, h);
        var bmp = new Bitmap(w, h);
        c.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
        return bmp;
    }

    static readonly HashSet<string> ran = new HashSet<string>();

    /// <summary>"pages" = only TestPages, "actions" = what buttons, switches and the mouse do (UiTestsActions.cs), "start" =
    /// only the start of the app itself (UiTestsStart.cs), "setup" = the setup (UiTestsSetup.cs) and the phone view's requests (UiTestsPhone.cs: Windows takes 4 s to say that nobody is there), "rest" = all the others: test.bat runs them side by side, each
    /// about as long as the others. "" = everything.</summary>
    static string part = "";
    static readonly string[] Actions = { "TestListActions", "TestSettingsPage", "TestPageActions", "TestMouse", "TestPagesFit" };
    static string PartOf(string test) { return test == "TestPages" ? "pages" : test == "TestSetup" || test == "TestPhoneHttp" || test == "TestPhonePictures" ? "setup" : Array.IndexOf(Actions, test) >= 0 ? "actions" : "rest"; }

    static void Run(Action test)
    {
        ran.Add(test.Method.Name);
        if (part != "" && part != PartOf(test.Method.Name)) return;
        try { test(); }
        catch (Exception ex) { failed++; Console.WriteLine("FAIL: " + test.Method.Name + " threw " + ex); }
    }

    /// <summary>Fails for every parameterless static Test* method that nothing ran through Run: a new test can't
    /// silently not run.</summary>
    static void CheckAllRan(Type type)
    {
        foreach (var m in type.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            if (m.Name.StartsWith("Test", StringComparison.Ordinal) && m.GetParameters().Length == 0 && m.ReturnType == typeof(void) && !ran.Contains(m.Name))
            { failed++; Console.WriteLine("FAIL: " + m.Name + " is never run (call it with Run from Main)"); }
    }

    static string exeRelay;   // the relay's address in this source: "" until go-live

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length > 0) part = args[0];
        if (Array.IndexOf(new[] { "", "pages", "actions", "setup", "rest", "start" }, part) < 0) { Console.WriteLine("uitests.exe [pages | actions | setup | rest | start]"); Environment.Exit(1); }
        UsageStore.FlushToDisk = false;   // throwaway files
        Msg.Answer = AnswerBox;
        exeRelay = PhoneLink.Relay; PhoneLink.Relay = "";   // no test ever knows the real one
        if (part == "start") { StartApp(); Finish(); }   // before any window: the app's Main sets this process up itself
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);   // as Program.Main: labels are drawn another way without it
        Theme.Init(false, 120);   // the size the app starts with
        Run(TestWin32);
        Run(TestListTail);
        Run(TestControls);
        Run(TestShapes);
        Run(TestHoverCard);
        Run(TestMotion);
        Run(TestPress);
        Run(TestMainWindow);
        Run(TestGameWindow);
        Run(TestPages);
        Run(TestListActions);
        Run(TestSettingsPage);
        Run(TestPageActions);
        Run(TestMouse);
        Run(TestPagesFit);
        Run(TestReadOnlyWindow);
        Run(TestAllTimeFirstDay);
        Run(TestUpdateButton);
        Run(TestPhoneHttp);
        Run(TestPhonePictures);
        Run(TestRemoveTimeWindow);
        Run(TestWindowBeforeTheGame);
        Run(TestSetup);
        Run(TestCutRestoreQuestion);
        Run(TestMessageCard);
        Run(TestStart);
        Theme.Init(true, Service.UiScales[0]);
        Run(TestControls);      // the dark theme draws with different colours, and the smallest size with the least room
        Run(TestShapes);
        Run(TestHoverCard);
        Run(TestMotion);
        Run(TestPress);
        Run(TestSmallWindow);
        Run(TestScale);
        CheckAllRan(typeof(UiTests));
        Finish();
    }

    /// <summary>Prints how many checks passed and ends the program.</summary>
    static void Finish()
    {
        Console.WriteLine((failed == 0 ? "ALL " + passed + " UI CHECKS PASSED" : failed + " FAILED, " + passed + " passed") + (skipped > 0 ? " (" + skipped + " skipped: screen too small)" : ""));
        try { Directory.Delete(TempRoot, true); } catch { }
        Environment.Exit(failed == 0 ? 0 : 1);
    }

    // ------------------------------------------------------------------ list tails, slot colours
    static void TestListTail()
    {
        using (var l = new SimpleList("A", "B") { EmptyText = "None yet" })
        {
            using (Bitmap b = Render(l, 300, 200)) { }
            Rectangle empty = ListTail.Area(l, l.HeaderHeight);
            Check(l.HeaderHeight > 0 && empty.Top == l.HeaderHeight && empty.Bottom == l.ClientSize.Height, "an empty list: everything under the header is ours to paint (" + empty + ")");
            l.SetRows(new List<string[]> { new[] { "x", "1" }, new[] { "y", "2" } }, null);
            Rectangle tail = ListTail.Area(l, l.HeaderHeight);
            Check(tail.Top > empty.Top && tail.Bottom == l.ClientSize.Height, "with rows: only the part under the last row (" + tail + ")");
            using (Bitmap b = Render(l, 300, 200))
                Check(b.GetPixel(250, 190).ToArgb() == Theme.Bg.ToArgb() && b.GetPixel(l.Columns[0].Width, 190).ToArgb() == Theme.Bg.ToArgb(), "no column line under the last row");
        }
        // an empty list: no headings over its text, which starts where the rows' would; an icon in the middle where there is room
        using (var l = new SimpleList("HHH", "HHH") { EmptyText = "HHH" })
        {
            int guess = l.HeightFor(3);
            Func<int, Color, Rectangle> found = (high, c) => { using (Bitmap b = Render(l, Theme.Px(300), Theme.Px(high))) return Around(b, new Rectangle(Point.Empty, b.Size), p => p == c.ToArgb()); };
            Rectangle text = found(150, Theme.Muted);
            Check(text.Top >= l.HeaderHeight && Math.Abs(text.X - Theme.Px(12)) <= Theme.Px(2), "an empty list says why, without headings: " + text);
            l.EmptyIcon = "timer";
            Check(found(150, Theme.Surface1).IsEmpty, "a low list has no room for the icon");
            Rectangle disc = found(300, Theme.Surface1);
            text = found(300, Theme.Muted);
            Check(Math.Abs(disc.Width - Theme.Px(56)) <= 2 && Math.Abs(disc.X + disc.Right - l.Width) <= 3 && Math.Abs(text.X + text.Right - l.Width) <= Theme.Px(4) && text.Bottom > disc.Bottom && disc.Top > Theme.Px(40) && text.Bottom < l.Height / 2 + Theme.Px(30),
                  "a high one: a disc in the middle, a third of the way down, its text under it: " + disc + ", " + text);
            var three = new List<string[]> { new[] { "a", "1" }, new[] { "b", "2" }, new[] { "c", "3" } };
            l.SetRows(three, null);
            Rectangle heads = found(150, Theme.Muted);
            Check(!heads.IsEmpty && heads.Bottom <= l.HeaderHeight, "with rows it has its headings: " + heads);
            Check(guess >= l.HeightFor(3) && guess <= l.HeightFor(3) + 2, "its height is known before it has a window: " + guess + " for " + l.HeightFor(3));
            l.Height = l.HeightFor(3); Application.DoEvents();
            Check(!SlimScroll.Attach(l).Shown && l.Items[2].Bounds.Bottom <= l.ClientSize.Height && l.Items[2].Bounds.Bottom > l.ClientSize.Height - Theme.Px(6), "as high as three rows need: " + l.Items[2].Bounds + " in " + l.ClientSize);

            // rows that open something light up under the mouse, one at a time
            Action<int> over = i => Raise(l, "MouseMove", new MouseEventArgs(MouseButtons.None, 0, Theme.Px(20), l.Items[i].Bounds.Top + Theme.Px(10), 0));
            over(1);
            Eq(-1, l.HotRow, "rows that open nothing don't react to the mouse");
            l.Clickable = true;
            over(0); over(1);
            Check(l.HotRow == 1 && l.Cursor == Cursors.Hand, "the row under the mouse, and the hand");
            Rectangle lit = found(150, Theme.Over(Theme.Surface1));
            Check(lit.Top >= l.Items[1].Bounds.Top && lit.Bottom <= l.Items[1].Bounds.Bottom && lit.Width >= l.Items[1].Bounds.Width - 1, "only that row is lighter: " + lit);
            Raise(l, "MouseLeave", EventArgs.Empty);
            Check(l.HotRow == -1 && l.Cursor == Cursors.Default, "gone with the mouse");
            over(2); l.SetRows(three.GetRange(0, 1), null);
            Eq(-1, l.HotRow, "a row that is gone isn't under the mouse");
        }
        // a panel's padding scrolls with what is in it: 10 px too much is enough for a scrollbar, and the last line can be reached
        using (var host = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000) })
        {
            var page = new Panel { AutoScroll = true, Padding = new Padding(Theme.Px(18)), Size = new Size(Theme.Px(300), Theme.Px(200)) };
            var inside = new Panel { Dock = DockStyle.Top, Height = page.Height - page.Padding.Top + Theme.Px(10) };
            page.Controls.Add(inside); host.Controls.Add(page);
            SlimScroll bar = SlimScroll.Attach(page);
            host.Show(); Application.DoEvents();
            Check(bar.Shown && Math.Abs(bar.MaxPosition - Theme.Px(10)) <= 2, "10 px too much: a scrollbar with 10 px to go: " + bar.Shown + ", " + bar.MaxPosition);
            Eq(0, bar.Position, "it starts at the top");
            bar.ScrollTo(int.MaxValue); Application.DoEvents();
            Check(bar.Position == bar.MaxPosition && inside.Bottom <= page.ClientSize.Height, "at its end the last line shows: " + inside.Bottom + " of " + page.ClientSize.Height);
        }
        Eq(Theme.Series[1].ToArgb(), Theme.SlotColor(1).ToArgb(), "a plain slot is its series colour");
        Eq(Theme.Other.ToArgb(), Theme.SlotColor(Theme.Slots).ToArgb(), "past the series: grey");
        Check(Theme.SlotColor(Theme.CategorySlot("System", new Dictionary<string, int>())).ToArgb() != Theme.Other.ToArgb(), "System doesn't look like Other");
        Check(Theme.SlotColor(1 + Theme.ShadeStep).ToArgb() != Theme.Series[1].ToArgb() && Theme.SlotColor(1 + 2 * Theme.ShadeStep).ToArgb() != Theme.SlotColor(1 + Theme.ShadeStep).ToArgb(), "shades of one colour differ");
        var order = new List<int> { 101, 2, 1, 201, 0 };
        order.Sort(Theme.SlotOrder);
        Eq("0,1,101,201,2", string.Join(",", order.ConvertAll(x => x.ToString()).ToArray()), "a colour's shades sort together");
    }

    // ------------------------------------------------------------------ Win32
    static void TestWin32()
    {
        double idle = WinPlatform.InputIdleSeconds();
        Check(idle >= 0 && !double.IsInfinity(idle) && !double.IsNaN(idle), "keyboard/mouse idle time is a real number");
        double all = WinPlatform.IdleSeconds();
        Check(all >= 0 && all <= idle + 1, "idle with controllers is never more than keyboard/mouse idle");

        Sample s = null;
        NoThrow(() => { s = WinPlatform.SampleForeground(); }, "sample the foreground window");
        // a window that can't say whether it is private counts as private, until it turns out not to be a browser's
        using (var plain = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000) })
        {
            IntPtr h = plain.Handle;
            Check(WinBrowser.Read(h, "", true).Private, "browser window: private until known");
            bool secret = true;
            for (var wait = System.Diagnostics.Stopwatch.StartNew(); secret && wait.ElapsedMilliseconds < 8000; ) { Application.DoEvents(); secret = WinBrowser.Read(h, "", true).Private; }
            Check(!secret, "browser window: one without a browser's frame is left to its title");
            // nothing is in front on the hidden desktop the tests run on (tests\run.cs): this window stands in
            if (s == null) s = WinPlatform.SampleWindow(h);
        }
        NoThrow(() => WinBrowser.Read(IntPtr.Zero, null, true), "browser window: no window");
        Check(s != null, "the window in front, or one of the tests' own, can be sampled");
        if (s != null)
        {
            Check(s.Exe.Length > 0 && s.Exe == s.Exe.ToLowerInvariant(), "foreground exe is lower-case: " + s.Exe);
            // a generic game.exe carries its folder in the key (AppNames.KeyFor): the file name is what must match
            Check(s.Path == null || Path.GetFileName(s.Path).ToLowerInvariant() == AppNames.FileOf(s.Exe), "exe matches its path: " + s.Exe);
            Check(s.Title != null, "title is never null");
        }

        string notepad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
        if (File.Exists(notepad))
        {
            string name = WinPlatform.Describe(notepad);
            Check(name.IndexOf("notepad", StringComparison.OrdinalIgnoreCase) >= 0, "friendly name from version info: " + name);
            using (Bitmap icon = WinPlatform.LoadIcon(notepad))
            {
                Check(icon != null && icon.Width == 64 && icon.Height == 64, "exe icon loads at 64x64, sharp on a big screen");
                if (icon != null) Check(Colours(icon) > 2, "exe icon is not blank");
                // an app's icon is kept in the data folder, for when its exe is gone
                string dir = Path.Combine(TempRoot, "kept-icons");
                Check(MainForm.KeptIcon(dir, "notepad.exe", icon) == icon, "kept icon: the exe's own, while there is one");
                Check(File.Exists(Path.Combine(dir, @"icons\notepad.exe.png")), "kept icon: written to the data folder");
                using (Bitmap kept = MainForm.KeptIcon(dir, "notepad.exe", null))
                    Check(kept != null && kept.Width == 64 && Colours(kept) > 2, "kept icon: read back once the exe gives none");
                Check(MainForm.KeptIcon(dir, "gone.exe", null) == null, "kept icon: none for an app never seen");
            }
        }
        Eq("code.exe.png", MainForm.IconFileName("Code.exe"), "kept icon: an exe's file name");
        string game = MainForm.IconFileName(@"Elden Ring\game.exe");
        Check(game.StartsWith("elden_ring_game.exe-") && game.EndsWith(".png") && game != MainForm.IconFileName(@"Elden_Ring\game.exe"),
            "kept icon: a game's folder in the name, two keys never one file: " + game);
        Check(MediaDetect.IsOrdinaryWindow(true, 0x00C00000) && !MediaDetect.IsOrdinaryWindow(false, 0x00C00000) && !MediaDetect.IsOrdinaryWindow(true, 0), "a maximized window with a title bar is not full screen");
        var sound = new MediaDetect.SoundMemory();
        Check(!sound.Playing("vlc.exe", false, 0) && sound.Playing("vlc.exe", true, 1000) && sound.Playing("vlc.exe", false, 50000) && !sound.Playing("vlc.exe", false, 62000), "a quiet moment is still the video playing, a minute of silence isn't");
        Check(!WinPlatform.StartupSwitchedOff(null) && !WinPlatform.StartupSwitchedOff(new byte[] { 2, 0 }) && WinPlatform.StartupSwitchedOff(new byte[] { 3, 0 }), "Task Manager's note about a startup app");
        Eq("My Tool", WinPlatform.Describe(@"C:\does-not-exist\my_tool.exe"), "missing exe falls back to its file name");
        string quest = Path.Combine(TempRoot, "Quest-v1 folder");
        Directory.CreateDirectory(quest);
        File.WriteAllText(Path.Combine(quest, "Game.ini"), "[Game]\nTitle=Some Quest v1.10\n");
        Eq("Some Quest", WinPlatform.Describe(Path.Combine(quest, "Game.exe")), "an RPG Maker game goes by the title in its Game.ini");
        Check(WinPlatform.LoadIcon(null) == null, "no path, no icon");
        Check(WinPlatform.LoadIcon(@"C:\does-not-exist\x.exe") == null, "missing exe, no icon");

        using (Icon app = AppIcon.Make(48)) Eq(48, app.Width, "app icon drawn at the size asked for");

        double mm = InputHooks.MmPerPixel();
        Check(mm > 0.05 && mm < 2, "pixel size in mm is plausible: " + mm);
        Check(!MediaDetect.AppIsPlaying("tt-no-such-app.exe"), "an app that isn't running plays no sound");
        Check(!MediaDetect.AppIsPlaying(null), "no exe, no sound");
        NoThrow(() => WinPlatform.AutostartEnabled(), "read the start-with-Windows setting");

        // what only this Windows account can read
        byte[] key = PhoneCrypto.Random(32), locked = WinPlatform.Protect(key), twice = WinPlatform.Protect(key);
        Check(locked != null && locked.Length > 32 && PhoneCrypto.Hex(locked).IndexOf(PhoneCrypto.Hex(key), StringComparison.Ordinal) < 0, "a protected key isn't readable");
        Check(PhoneCrypto.Hex(locked) != PhoneCrypto.Hex(twice) && PhoneCrypto.Hex(WinPlatform.Unprotect(locked)) == PhoneCrypto.Hex(key) && PhoneCrypto.Hex(WinPlatform.Unprotect(twice)) == PhoneCrypto.Hex(key), "and comes back as it was");
        locked[locked.Length - 1] ^= 1;
        Check(WinPlatform.Unprotect(locked) == null && WinPlatform.Unprotect(key) == null && WinPlatform.Unprotect(new byte[0]) == null && WinPlatform.Unprotect(null) == null, "a changed one, other bytes, none: null");
    }

    // ------------------------------------------------------------------ controls
    static void TestControls()
    {
        Eq(Color.FromArgb(255, 0, 0).ToArgb(), Theme.Blend(Color.Red, Color.Blue, 1).ToArgb(), "blend t=1 is the first colour");
        Eq(Color.FromArgb(0, 0, 255).ToArgb(), Theme.Blend(Color.Red, Color.Blue, 0).ToArgb(), "blend t=0 is the second colour");
        Check(Theme.Px(100) >= (int)Math.Round(100 * Theme.Zoom), "Windows' DPI scale never shrinks below the size setting");

        Eq("1p", ChartControl.BucketLabel("hour", "13", true), "short hour label");
        Eq("Mon", ChartControl.Weekday(new DateTime(2026, 11, 30), new DateTime(2026, 12, 6)), "a week's bars have weekdays");
        Eq("Today", ChartControl.Weekday(new DateTime(2026, 12, 6), new DateTime(2026, 12, 6)), "but today's");
        Eq("Mon, Nov 30", ChartControl.BucketLabel("day", "2026-11-30", false), "and the card says both");
        Eq("12 AM", ChartControl.BucketLabel("hour", "0", false), "long hour label");
        Check(ChartControl.BucketLabel("week", "2026-11-30", false).StartsWith("Week of "), "week label");

        // toggle: setting Checked raises the event once, SetSilently doesn't
        var t = new Toggle();
        int raised = 0;
        t.CheckedChanged += delegate { raised++; };
        t.Checked = true; t.Checked = true;
        Eq(1, raised, "toggle raises CheckedChanged once per change");
        t.SetSilently(false);
        Check(!t.Checked && raised == 1, "SetSilently changes without the event");
        using (Bitmap b = Render(t, Theme.Px(42), Theme.Px(22))) Check(Colours(b) > 1, "toggle draws");

        // chart: a stacked bar in the first series colour
        var sum = new Summary { Kind = "hour", Start = "2026-12-02", End = "2026-12-02" };
        for (int h = 0; h < 24; h++) sum.Buckets.Add(new Bucket { Key = h.ToString() });
        sum.Buckets[10].Apps["code.exe"] = 3000; sum.Buckets[10].Total = 3000;
        sum.Buckets[14].Apps["chrome.exe"] = 1800; sum.Buckets[14].Total = 1800;
        sum.Total = 4800;
        var chart = new ChartControl();
        chart.SetData(sum, new Dictionary<string, int> { { "code.exe", 0 }, { "chrome.exe", 1 } });
        using (Bitmap b = Render(chart, 700, 220))
        {
            Check(HasColour(b, Theme.Series[0]), "chart draws the first app in series colour 1");
            Check(HasColour(b, Theme.Series[1]), "chart draws the second app in series colour 2");
        }
        // night hours: shaded, and the night bars are drawn narrower than the day bars
        sum.Buckets[2].Apps["code.exe"] = 1200; sum.Buckets[2].Total = 1200;   // 2 AM
        chart.Axis = new HourAxis(0, 0, 8);
        chart.SetData(sum, new Dictionary<string, int> { { "code.exe", 0 }, { "chrome.exe", 1 } });
        using (Bitmap b = Render(chart, 700, 220))
        {
            Check(HasColour(b, ChartControl.NarrowShade), "night hours are shaded");
            // columns that contain the code.exe colour: the 2 AM bar sits in the left (night) part, the 10 AM bar further right
            int quarter = (int)Math.Ceiling(b.Width * 0.25);
            int nightBar = ColumnsWith(b, Theme.Series[0], 0, quarter), dayBar = ColumnsWith(b, Theme.Series[0], quarter, b.Width);
            Check(nightBar > 0 && dayBar > nightBar * 2, "night bar is narrower than a day bar (" + nightBar + " vs " + dayBar + " px)");
        }
        // a chosen hour keeps its colours, the others are faded (once)
        chart.Selected = 14;
        using (Bitmap b = Render(chart, 700, 220))
            Check(HasColour(b, Theme.Series[1]) && !HasColour(b, Theme.Series[0]) && HasColour(b, Theme.Blend(Theme.Series[0], Theme.Bg, 0.40)), "with an hour chosen the others are faded");
        chart.Selected = -1;
        sum.Buckets[2].Apps.Remove("code.exe"); sum.Buckets[2].Total = 0;
        chart.Axis = null;

        // a day with quarter hours: 96 narrower bars in the hours' places; a quarter's label and its hour on a click
        Eq("1:15p", ChartControl.BucketLabel("quarter", "13:15", true), "short quarter label");
        Eq("1:15\u20131:30 PM", ChartControl.BucketLabel("quarter", "13:15", false), "long quarter label");
        Eq("11:45 AM\u201312:00 PM", ChartControl.BucketLabel("quarter", "11:45", false), "a quarter across noon");
        Eq("12:00\u201312:15 AM", ChartControl.BucketLabel("quarter", "0:00", false), "midnight");
        sum.Quarters = new List<Bucket>();
        for (int h = 0; h < 24; h++) for (int k = 0; k < 4; k++) sum.Quarters.Add(new Bucket { Key = h + ":" + (k * 15).ToString("00") });
        sum.Quarters[10 * 4 + 1].Apps["code.exe"] = 3000; sum.Quarters[10 * 4 + 1].Total = 3000;   // all of 10 AM in 10:15
        sum.Quarters[14 * 4].Apps["chrome.exe"] = 900; sum.Quarters[14 * 4].Total = 900;
        sum.Quarters[14 * 4 + 2].Apps["chrome.exe"] = 900; sum.Quarters[14 * 4 + 2].Total = 900;
        Check(ChartControl.Bars(sum) == sum.Quarters && ChartControl.BarKind(sum) == "quarter", "a summary with quarters draws them");
        chart.Axis = new HourAxis(0, 0, 8);
        chart.SetData(sum, new Dictionary<string, int> { { "code.exe", 0 }, { "chrome.exe", 1 } });
        using (Bitmap b = Render(chart, 700, 220))
        {
            int quarterBar = ColumnsWith(b, Theme.Series[0], 0, b.Width);
            Check(quarterBar > 0 && quarterBar < 12, "a quarter bar is a quarter of an hour wide (" + quarterBar + " px)");
            Check(HasColour(b, Theme.Series[1]), "chrome's two quarters draw");
        }
        // fitted to the two hours used: they fill the chart, with their quarters' times under the bars
        var secs = new double[24]; secs[10] = 3000; secs[14] = 1800;
        chart.Axis = HourAxis.Fit(0, secs, -1);
        chart.SetData(sum, new Dictionary<string, int> { { "code.exe", 0 }, { "chrome.exe", 1 } });
        using (Bitmap b = Render(chart, 700, 220))
        {
            int wide = ColumnsWith(b, Theme.Series[0], 0, b.Width);
            Check(wide > 24, "a day of two hours has wide bars (" + wide + " px)");
            Check(HasColour(b, ChartControl.NarrowShade), "and the unused hours are a shaded strip");
        }
        sum.Quarters = null;
        chart.Axis = null;

        // a week: each label stands under the middle of its bar, and the last bar ends inside the chart
        var week = new Summary { Kind = "day", Start = "2026-12-01", End = "2026-12-07", Total = 7 * 3600 };
        for (int i = 1; i <= 7; i++) { var one = new Bucket { Key = "2026-12-0" + i, Total = 3600 }; one.Apps["code.exe"] = 3600; week.Buckets.Add(one); }
        chart.SetData(week, new Dictionary<string, int> { { "code.exe", 0 } });
        using (Bitmap b = Render(chart, Theme.Px(700), Theme.Px(220)))
        {
            float left = ChartControl.PlotLeft, day = (b.Width - left) / 7;
            var middle = new Rectangle((int)(left + 3 * day), b.Height - Theme.Px(16), (int)day, Theme.Px(14));
            Rectangle word = Around(b, middle, p => p != Theme.Bg.ToArgb());
            Rectangle bar = Around(b, new Rectangle(middle.X, b.Height / 2, middle.Width, 4), p => p == Theme.Series[0].ToArgb());
            Check(Math.Abs(word.Left + word.Right - bar.Left - bar.Right) <= 2 * Theme.Px(2), "a label is centred under its bar: " + word + " under " + bar);
        }

        var empty = new ChartControl();
        NoThrow(() => { using (Render(empty, 700, 220)) { } }, "chart with no data draws");

        // timeline: segments drawn in the colour the owner picks
        var tl = new TimelineControl { ColorFor = g => Color.FromArgb(200, 10, 10) };
        tl.SetSegments(new List<Segment> { new Segment { Exe = "code.exe", Start = 9 * 3600, End = 12 * 3600 } });
        using (Bitmap b = Render(tl, 700, 30)) Check(HasColour(b, Color.FromArgb(200, 10, 10)), "timeline draws a segment");

        var list = new AppList { ColorFor = exe => Theme.Series[0], IconFor = (exe, name) => null };
        NoThrow(() =>
        {
            list.SetRows(new List<AppRow>
            {
                new AppRow { Exe = "code.exe", Name = "VS Code", Seconds = 3000, Share = 0.6, Limit = 2000 },
                new AppRow { Exe = "chrome.exe", Name = "Chrome", Seconds = 1800, Share = 0.4 }
            });
            using (Render(list, 500, 200)) { }
        }, "app list fills and draws");
        Eq(2, list.Items.Count, "app list has one item per row");
        // daily limits on the row: the Time column keeps the plain time; a marker at the right of the name says "20m / 1h"
        Eq("50m", list.Items[0].SubItems[1].Text, "the Time column shows the time alone; the limit has its own marker");
        {
            var room = new AppRow { Exe = "a.exe", Name = "A", Seconds = 1200, Limit = 3600 };
            var near = new AppRow { Exe = "b.exe", Name = "B", Seconds = 3000, Limit = 3600 };
            var over = new AppRow { Exe = "c.exe", Name = "C", Seconds = 3700, Limit = 3600 };
            Check(room.HasLimit && !room.LimitNear && !room.Over && near.LimitNear && !near.Over && over.Over && !over.LimitNear, "a limit is near from 80% and reached at 100%");
            Eq("20m / 1h", room.LimitText, "limit text");
            Check(!new AppRow { Parent = "x", Seconds = 100, Limit = 60 }.HasLimit, "detail rows show no limit");
            var lim = new AppList { ColorFor = exe => Theme.Series[0], IconFor = (exe, name) => null };
            lim.SetRows(new List<AppRow> { room, near, over });
            lim.Columns[0].Width = Theme.Px(300);
            using (Bitmap b = Render(lim, Theme.Px(900), Theme.Px(200)))   // wide enough for the marker: the three fixed columns take about 300 px
                Check(HasColour(b, Theme.Warn) && HasColour(b, Theme.Bad), "near draws amber, reached draws red");
        }

        // an expandable app (chevron + "N sites") and its website rows, tinted under it
        var tree = new AppList { ColorFor = exe => Theme.Series[0], IconFor = (exe, name) => null };
        NoThrow(() =>
        {
            tree.SetRows(new List<AppRow>
            {
                new AppRow { Exe = "chrome.exe", Name = "Chrome", Seconds = 1800, Share = 1, Expandable = true, Expanded = true, DetailHint = "2 sites" },
                new AppRow { Exe = "chrome.exe|YouTube", Parent = "chrome.exe", Name = "YouTube", Seconds = 1200, Share = 0.67 },
                new AppRow { Exe = "chrome.exe|+more", Parent = "chrome.exe", Name = "+3 more", MoreRow = true }
            });
            tree.Columns[0].Width = Theme.Px(300);
            using (Bitmap b = Render(tree, Theme.Px(500), Theme.Px(220)))
            {
                Check(HasColour(b, AppList.DetailBack), "detail rows get their tint");
                Check(HasColour(b, Theme.Accent), "the +N more row is drawn in the accent colour");
            }
        }, "app list draws expandable and detail rows");
        Eq("", tree.Items[2].SubItems[1].Text, "the +N more row has no time");

        // all-time milestones at the right of the name line: a ring in the last medal's colour and "46h of 50h"
        var msList = new AppList { ColorFor = exe => Theme.Series[0], IconFor = (exe, name) => null };
        NoThrow(() =>
        {
            var ms = new AppRow { Exe = "code.exe", Name = "Code", Seconds = 3600, Share = 1, Lifetime = 46 * 3600, MsNext = 50 };
            var small = new AppRow { Exe = "a.exe", Name = "A", Seconds = 60, Share = 0.1, Lifetime = 0.9 * 3600, MsNext = 10 };
            var done = new AppRow { Exe = "b.exe", Name = "B", Seconds = 60, Share = 0.1, Lifetime = 5200 * 3600 };
            Check(ms.HasMilestone && !small.HasMilestone && done.HasMilestone, "milestones show from 1 hour");
            Eq("46h of 50h", ms.MsText, "milestone text");
            Check(ms.MilestoneClose && !new AppRow { Lifetime = 42 * 3600, MsNext = 50 }.MilestoneClose && !done.MilestoneClose, "the row shows a milestone only when the next one is close");
            Eq("5,200h", done.MsText, "every milestone passed: just the total");
            Check(!new AppRow { Parent = "x", Lifetime = 99 * 3600 }.HasMilestone, "detail rows have no milestone");
            msList.SetRows(new List<AppRow> { ms, small, done });
            msList.Columns[0].Width = Theme.Px(320);
            using (Bitmap b = Render(msList, Theme.Px(560), Theme.Px(160)))
            {
                Check(HasColour(b, GamePaint.TierColor(2)), "46h of 50: the ring shows, silver (20h+)");
                Check(!HasColour(b, GamePaint.TierColor(5)), "every milestone passed: nothing in the row");
            }
        }, "app list draws milestones");
        Eq("67%", tree.Items[1].SubItems[2].Text, "detail share = share of its app");
        Eq("", tree.Columns[3].Text, "no Change heading over rows without one");
        tree.SetRows(new List<AppRow> { new AppRow { Exe = "a.exe", Name = "A", Seconds = 3600, Share = 0.996, HasChange = true, Change = 600 }, new AppRow { Exe = "b.exe", Name = "B", Seconds = 15, Share = 0.004 }, new AppRow { Exe = "c.exe", Name = "C" } });
        Eq("Change", tree.Columns[3].Text, "one with a change is enough for it");
        Eq("100% | <1% | 0%", tree.Items[0].SubItems[2].Text + " | " + tree.Items[1].SubItems[2].Text + " | " + tree.Items[2].SubItems[2].Text, "a little is not nothing");

        // change column text and colour
        Eq("\u25B2 30m", AppList.Text3(new AppRow { HasChange = true, Change = 1800 }), "change up");
        Eq("\u25BC 1h 00m", AppList.Text3(new AppRow { HasChange = true, Change = -3600 }), "change down");
        Eq("", AppList.Text3(new AppRow { HasChange = true, IsNew = true, Change = 600 }), "new app");
        Eq("", AppList.Text3(new AppRow { HasChange = false, Change = 600 }), "no comparison (All time)");
        Check(AppList.ChangeColor(new AppRow { HasChange = true, Change = 1800, Tone = -1 }) == Theme.Bad, "more distracting time is red");
        Check(AppList.ChangeColor(new AppRow { HasChange = true, Change = -1800, Tone = -1 }) == Theme.Good, "less distracting time is green");
        Check(AppList.ChangeColor(new AppRow { HasChange = true, Change = 1800, Tone = 0 }) == Theme.Muted, "neutral stays grey");

        // pill switch: Pick raises Picked, setting Selected doesn't
        var seg = new Segmented("A", "B", "C");
        int picked = -1;
        seg.Picked += i => picked = i;
        seg.Selected = 2;
        Eq(-1, picked, "Selected set in code raises nothing");
        seg.Pick(1);
        Check(picked == 1 && seg.Selected == 1, "Pick selects and raises Picked");
        Check(seg.Width > 0 && seg.Height > 0, "switch sizes itself");

        // hero: big total, chip, split bar
        var hero = new HeroPanel { Total = "5h 01m", Chip = "\u25B2 1h more", ChipTone = 1 };
        hero.Parts.Add(new SplitPart { Name = "Work", Seconds = 3600, Color = Color.FromArgb(10, 120, 200) });
        hero.Parts.Add(new SplitPart { Name = "Games", Seconds = 1800, Color = Color.FromArgb(220, 90, 20) });
        hero.Facts.Add(new KeyValuePair<string, string>("Most used", "Code"));
        using (Bitmap b = Render(hero, Theme.Px(700), HeroPanel.PreferredHeightNow()))
        {
            Check(HasColour(b, Color.FromArgb(10, 120, 200)) && HasColour(b, Color.FromArgb(220, 90, 20)), "hero draws the split bar");
            Check(HasColour(b, Theme.GoodSoft), "hero draws a green chip (Material's green container)");
            Check(HasColour(b, Theme.Surface1), "the facts sit on tiles");
            // a plain card on the window's colour, with round corners
            Color card = b.GetPixel(Theme.Px(30), Theme.Px(6)), end = b.GetPixel(b.Width - Theme.Px(30), b.Height - Theme.Px(6));
            Check(card.ToArgb() == Theme.Bg.ToArgb() && end.ToArgb() == Theme.Bg.ToArgb(), "the card is one plain colour: " + card + ", " + end);
            Check(b.GetPixel(0, 0).ToArgb() == Theme.Window.ToArgb(), "the card's corners are round");
        }
        using (Bitmap b = Render(new HeroPanel { Total = "0m" }, Theme.Px(700), HeroPanel.PreferredHeightNow()))
            Check(Colours(b) > 3, "a day with no time yet still has its card");

        // the category bar: by time, but nothing too short to be round; whole pixels, to the very edge
        {
            Func<double[], List<RectangleF>> lay = times => SplitPart.Lay(new List<double>(times).ConvertAll(s => new SplitPart { Seconds = s }), new RectangleF(10, 0, 400, 12), 4);
            List<RectangleF> two = lay(new double[] { 300, 100 }), few = lay(new double[] { 90000, 30000, 300, 60, 1 }), tiny = lay(Array.ConvertAll(new double[60], z => 5.0)), one = lay(new double[] { 1 });
            Check(two[0].Left == 10 && two[0].Width == 297 && two[1].Left == 311 && two[1].Right == 410, "two parts are as long as their times: " + two[0] + two[1]);
            Check(few.TrueForAll(r => r.Width >= 12) && few[2].Width == 12 && few[4].Width == 12 && few[4].Right == 410 && few[3].Left - few[2].Right == 4, "a few minutes beside whole days are dots: " + few[2] + few[4]);
            Check(Math.Abs(few[0].Width / few[1].Width - 3) < 0.05, "and the others share the rest by time");
            Check(one[0] == new RectangleF(10, 0, 400, 12), "one part is the whole bar");
            Check(tiny.Count == 60 && tiny[59].Right == 410 && tiny.TrueForAll(r => r.Width >= 0 && r.Width <= 12), "more than fit as dots get smaller, inside the bar");
        }

        // a legend shows whole entries only, and its card has the ones that "+2 more" stands for
        {
            Func<string, int> ten = text => 10;
            Eq(3, LegendControl.Fitting(new[] { 30, 30, 30 }, 5, 100, ten), "all that fit");
            Eq(2, LegendControl.Fitting(new[] { 30, 30, 30 }, 5, 99, ten), "else room is kept for how many are left");
            Eq(1, LegendControl.Fitting(new[] { 30, 30, 30 }, 5, 79, ten), "however few that leaves");
            Eq(0, LegendControl.Fitting(new[] { 30, 30, 30 }, 5, 20, ten), "or none");
            var key = new LegendControl();
            var full = new HeroPanel();
            var entries = new List<KeyValuePair<Color, string>>();
            for (int i = 1; i <= 9; i++)
            {
                entries.Add(new KeyValuePair<Color, string>(Theme.Series[0], "Entry " + i));
                full.Parts.Add(new SplitPart { Name = "Part " + i, Seconds = 3600 * (10 - i), Color = Theme.Series[0] });
            }
            key.SetEntries(entries);
            foreach (Control c in new Control[] { key, full })
                using (Render(c, Theme.Px(500), c == key ? Theme.Px(22) : HeroPanel.PreferredHeightNow()))
                {
                    int y = c == key ? c.Height / 2 : c.Height - Theme.Px(30);
                    string says = "";
                    for (int x = c.Width - 1; x > 0 && says == ""; x -= 5) { Mouse(c, "Move", x, y); says = c == key ? HoverTip.TextOn(key) : full.Card != null ? full.Card.ToString() : ""; }
                    int left = says.Split('\n').Length - 1;
                    Check(left > 0 && left < 9 && says.StartsWith("+" + left + " more") && says.Contains(c == key ? "Entry 9" : "Part 9 1h"), "a legend too long for its line ends in what is left out: " + says.Replace('\n', ','));
                    Leave(c);
                }
        }

        // in the narrowest window the tiles take the room a day's first and last time need, whatever they are, and leave the chip its
        {
            Func<string, int> tiles = times =>
            {
                var h = new HeroPanel { Total = "7h", Chip = "\u25B2 5h 07m more than yesterday at this time", ChipTone = 1 };
                h.Facts.Add(new KeyValuePair<string, string>("First \u2013 last", times));
                h.Facts.Add(new KeyValuePair<string, string>("Apps", "15"));
                using (Bitmap b = Render(h, Theme.Px(585), HeroPanel.PreferredHeightNow()))
                {
                    int right = Around(b, new Rectangle(Point.Empty, b.Size), p => p == Theme.GoodSoft.ToArgb()).Right, left = Around(b, new Rectangle(Point.Empty, b.Size), p => p == Theme.Surface1.ToArgb()).Left;
                    Check(left - right >= Theme.Px(15), "the chip ends before the tiles: " + right + ", " + left);
                    return left;
                }
            };
            int plain = tiles("6h"), early = tiles("6:10 AM \u2013 1:39 AM"), late = tiles("10:10 AM \u2013 11:39 PM");
            Check(early < plain && Math.Abs(early - late) <= 2, "the times get more room, as much for short ones as for long ones: " + plain + ", " + early + ", " + late);
        }

        // a chart bar: one flat colour (Material has no gradients), a round top only when asked for
        using (var b = new Bitmap(60, 80))
        using (Graphics g = Graphics.FromImage(b))
        {
            Color c = Color.FromArgb(10, 120, 200);
            g.Clear(Theme.Bg);
            UI.FillBar(g, 5, 10, 20, 60, c, 10, 60);
            UI.FillBar(g, 35, 30, 20, 40, c, 10, 60);   // the lower part of a stacked bar
            UI.FillBar(g, 35, 75, 20, 0, c, 75, 0);     // nothing to draw
            Check(b.GetPixel(15, 60).ToArgb() == c.ToArgb() && b.GetPixel(5, 60).ToArgb() == c.ToArgb(), "a bar's lower half is the plain colour, to its edge");
            Check(b.GetPixel(15, 13).ToArgb() == c.ToArgb(), "a bar is the plain colour at its top too");
            Check(b.GetPixel(5, 10).ToArgb() == Theme.Bg.ToArgb() && b.GetPixel(35, 30).ToArgb() != Theme.Bg.ToArgb(), "only the bar's own top is round");
        }

        var simple = new SimpleList("Day", "Time");
        simple.SetRows(new List<string[]> { new[] { "Tue, Dec 1", "1h 00m" }, new[] { "Wed, Dec 2" } }, new List<string> { "a", "b" });
        Eq(2, simple.Items.Count, "simple list rows");
        Eq("", simple.Items[1].SubItems[1].Text, "missing cells are blank");
        Eq("b", (string)simple.Items[1].Tag, "row keys kept as tags");

        // the header's empty end (past the last column, over the scrollbar) is painted in the theme, not left system-white
        var many = new List<string[]>();
        for (int i = 0; i < 40; i++) many.Add(new[] { "Day " + i, "1h" });
        simple.SetRows(many, null);
        using (var host = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ClientSize = new Size(Theme.Px(320), Theme.Px(200)) })
        {
            simple.Dock = DockStyle.Fill;
            host.Controls.Add(simple);
            host.Show(); Application.DoEvents();
            Rectangle strip = simple.HeaderStrip;
            Check(strip.Width > 0 && strip.Height > 0, "the list header has an empty end to fill: " + strip);
            Point outer = host.PointToScreen(simple.Location), inner = simple.PointToScreen(Point.Empty);
            Rectangle client = new Rectangle(inner.X - outer.X, inner.Y - outer.Y, 0, 0);
            using (var b = new Bitmap(simple.Width, simple.Height))
            {
                simple.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                Point at = new Point(client.Left + strip.Left + strip.Width / 2, client.Top + strip.Top + strip.Height / 3);
                Color c = b.GetPixel(at.X, at.Y);
                Check(c.ToArgb() == Theme.Bg.ToArgb(), "the header's empty end uses the background colour: " + c);
            }
            host.Controls.Remove(simple);
        }
    }

    // ------------------------------------------------------------------ Google's shapes: button groups, fields, blocks, icons
    /// <summary>The box around every pixel in this part of b that is one of <paramref name="mine"/>.</summary>
    static Rectangle Around(Bitmap b, Rectangle part, Func<int, bool> mine)
    {
        int[] px = Pixels(b);
        int l = b.Width, t = b.Height, r = -1, u = -1;
        for (int y = Math.Max(0, part.Top); y < Math.Min(b.Height, part.Bottom); y++)
            for (int x = Math.Max(0, part.Left); x < Math.Min(b.Width, part.Right); x++)
                if (mine(px[y * b.Width + x])) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); u = Math.Max(u, y); }
        return r < 0 ? Rectangle.Empty : Rectangle.FromLTRB(l, t, r + 1, u + 1);
    }

    /// <summary>What lies in <paramref name="r"/> is a pill (or a circle): it touches each side only around the middle, so its ends
    /// are half circles and not cut off, and each side has as much on it as the one across, so it isn't half a pixel off.</summary>
    static void IsPill(Bitmap b, Rectangle r, Color ground, string what)
    {
        int back = ground.ToArgb(), w = r.Width, h = r.Height, q = h / 4, edge = Math.Max(1, h / 10);
        if (w < h || h < 8) { Check(false, what + " is there: " + r); return; }
        int[] px = Pixels(b);
        Func<int, int, int> at = (x, y) => px[(r.Y + y) * b.Width + r.X + x];
        Check(at(0, h / 2) != back && at(w - 1, h / 2) != back && at(w / 2, 0) != back && at(w / 2, h - 1) != back, what + " reaches its box's sides: " + r);
        Check(at(q, 0) == back && at(w - 1 - q, 0) == back && at(q, h - 1) == back && at(w - 1 - q, h - 1) == back, what + ": round to the middle of its ends, not only at the corners");
        Check(at(0, q) == back && at(w - 1, q) == back && at(0, h - 1 - q) == back && at(w - 1, h - 1 - q) == back, what + ": its ends aren't cut off flat");
        // how far a pixel is from the ground's colour, summed along each side of the left and right end (not deep enough to meet a switch's knob)
        double left = 0, right = 0, top = 0, bottom = 0;
        Func<int, int, double> ink = (x, y) => { Color c = Color.FromArgb(at(x, y)); return Math.Abs(c.R - ground.R) + Math.Abs(c.G - ground.G) + Math.Abs(c.B - ground.B); };
        for (int i = 0; i < edge; i++)
            for (int k = 0; k < h; k++)
            {
                left += ink(i, k); right += ink(w - 1 - i, k);
                int x = k < h / 2 ? k : w - h + k;   // the two ends, without the letters between them
                top += ink(x, i); bottom += ink(x, h - 1 - i);
            }
        Func<double, double, bool> alike = (one, two) => Math.Abs(one - two) < 0.2 * Math.Max(one, two);   // GDI+'s own smoothing leans to the lower right, by up to 0.16
        Check(alike(left, right) && alike(top, bottom), what + ": as much on the left as on the right (" + left + ", " + right + "), on top as at the bottom (" + top + ", " + bottom + ")");
    }

    static void TestShapes()
    {
        // the button group: a pill for each choice, chosen or not, as far apart as two buttons; only the colour tells which is chosen
        var seg = new Segmented("One", "Two", "Three") { Selected = 1 };
        Eq(Theme.FieldHeight, seg.Height, "a button group is as tall as a text box");
        using (Bitmap b = Render(seg, seg.Width, seg.Height))
        {
            int[] px = Pixels(b);
            int row = b.Height / 2 * b.Width, from = -1, empty = 0;
            var pieces = new List<Rectangle>();
            for (int x = 0; x <= b.Width; x++)   // along the middle; a letter can have the ground's colour, but not for so long
            {
                empty = x == b.Width || px[row + x] == Theme.Bg.ToArgb() ? empty + 1 : 0;
                if (empty == 0 && from < 0) from = x;
                if (from >= 0 && (empty == Theme.Px(5) || x == b.Width)) { pieces.Add(new Rectangle(from, 0, x + 1 - empty - from, b.Height)); from = -1; }
            }
            Eq(3, pieces.Count, "three choices, three pieces");
            int apart = UI.MakeButton("", null, false).Margin.Right;
            for (int i = 0; i < pieces.Count; i++)
            {
                IsPill(b, pieces[i], Theme.Bg, "piece " + (i + 1) + " of the button group");
                if (i > 0) Eq(apart, pieces[i].Left - pieces[i - 1].Right, "as far from the one before as two buttons are");
                Eq((i == 1 ? Theme.Accent : Theme.Surface2).ToArgb(), px[row + pieces[i].Left + Theme.Px(6)], "the chosen one in the primary colour, the others tinted: " + (i + 1));
            }
        }

        // whatever else is a pill or a circle
        Color ground = Theme.Bg;
        var drop = new ThemedCombo { DropDownStyle = ComboBoxStyle.DropDownList, Tonal = true, Width = Theme.Px(120) };
        drop.Items.Add("4 AM"); drop.SelectedIndex = 0;
        var day = new PillRow { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Padding = new Padding(Theme.Px(1)), BackColor = Theme.Surface2 };
        day.Controls.AddRange(new Control[] { UI.MakeNavButton(false, null), new Label { AutoSize = false, Size = new Size(Theme.Px(60), Theme.Px(32)), BackColor = Color.Transparent }, UI.MakeNavButton(true, null) });
        Button soft = UI.MakeButton("Save", null, false), round = UI.MakeIconButton("home", "Home", null);
        UI.Tonal(soft);
        int rim = Math.Max(1, Theme.Px(1));   // around a switch
        using (var host = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ClientSize = new Size(Theme.Px(560), Theme.Px(300)), BackColor = ground })
        {
            var all = new List<KeyValuePair<string, Control>>();
            Action<string, Control> add = (what, c) => { c.Location = new Point(Theme.Px(180 * (all.Count % 3)), Theme.Px(50 * (all.Count / 3))); all.Add(new KeyValuePair<string, Control>(what, c)); host.Controls.Add(c); };
            add("a filled button", UI.MakeButton("Save", null, true)); add("an outlined button", UI.MakeButton("Close", null, false)); add("a tonal button", soft);
            add("a button with an arrow", UI.MakeButton("Pause", Arrow.Down, null)); add("a filled drop-down", drop); add("the day stepper", day);
            add("a switch that is off", new Toggle()); add("a switch that is on", new Toggle { Checked = true });
            add("an icon button under the mouse", round);
            host.Show(); Application.DoEvents();
            Raise(round, "MouseEnter", EventArgs.Empty);
            foreach (KeyValuePair<string, Control> one in all)
                using (Bitmap b = Shot(one.Value))
                    IsPill(b, one.Value is Toggle ? new Rectangle(rim, rim, b.Width - 2 * rim, b.Height - 2 * rim) : new Rectangle(Point.Empty, b.Size), ground, one.Key);
            Eq(Theme.FieldHeight, day.Height, "the day stepper is as tall as the button group beside it");
        }
        // a filled button that is turned off: no longer in the strong colour, its text still there to read, better while it is at work
        {
            var off = (RoundButton)UI.MakeButton("HHH", null, true);
            Color grey = Theme.Blend(Theme.Fg, ground, 0.12);
            off.Enabled = false;
            using (Bitmap b = Render(off, off.Width, off.Height)) Check(b.GetPixel(b.Width / 2, Theme.Px(4)).ToArgb() == grey.ToArgb() && HasColour(b, Theme.Blend(Theme.Fg, grey, 0.38)), "a filled button that is off is grey");
            off.Busy = true;
            using (Bitmap b = Render(off, off.Width, off.Height)) Check(!off.Enabled && HasColour(b, Theme.Muted), "one at work is off too, and says so in the quiet text's colour");
            off.Busy = false;
            Check(off.Enabled, "and is back when it is done");
        }
        foreach (string text in new[] { "\u25B2 1h more", "as much as before" })   // the hero's chip, with an arrow and without
            using (Bitmap b = Render(new HeroPanel { Total = "5h 01m", Chip = text, ChipTone = 1 }, Theme.Px(700), HeroPanel.PreferredHeightNow()))
            {
                Rectangle full = Around(b, new Rectangle(Point.Empty, b.Size), p => p == Theme.GoodSoft.ToArgb());
                IsPill(b, Around(b, Rectangle.Inflate(full, 3, 3), p => p != ground.ToArgb()), ground, "the chip \"" + text + "\"");   // with its edge's softer pixels
            }

        // a menu's words are in the middle of their item, however tall: Windows hands them over at its top
        using (var item = new ToolStripMenuItem("HHH") { AutoSize = false, Size = new Size(Theme.Px(100), Theme.Px(36)) })
        using (var b = new Bitmap(item.Width, item.Height))
        using (Graphics g = Graphics.FromImage(b))
        {
            g.Clear(ground);
            new ThemedMenuRenderer().DrawItemText(new ToolStripItemTextRenderEventArgs(g, item, item.Text, new Rectangle(Theme.Px(8), 0, Theme.Px(80), Theme.Px(20)), Theme.Fg, Theme.Base, TextFormatFlags.Left));
            Rectangle word = Around(b, new Rectangle(Point.Empty, b.Size), p => p != ground.ToArgb());
            Check(word.Height > 0 && word.Left >= Theme.Px(8) && Math.Abs(word.Top + word.Bottom - b.Height) <= Theme.Px(5), "a menu's words in the middle of their item: " + word + " in " + b.Size);
        }

        // a menu: the highlight a little inside its edges, a tick with room of its own, headings that can be read, and nothing of
        // Windows' own white when it is too long for the screen
        using (ContextMenuStrip m = UI.MakeMenu())
        {
            ToolStripMenuItem ticked = UI.MenuItem("HHH", null, true), more = UI.MenuItem("HHH", null);
            m.Items.AddRange(new ToolStripItem[] { UI.MenuHead("HHH"), UI.MenuLine(), ticked, more });
            UI.Submenu(more).Add(UI.MenuItem("HHH", null));
            for (int i = 0; i < 40; i++) m.Items.Add(UI.MenuItem("HHH", null));
            m.MaximumSize = new Size(0, Theme.Px(400));
            m.Show(new Point(-30000, -30000)); Application.DoEvents();
            Func<ToolStripItem, Func<int, bool>, Rectangle> where = (it, mine) => { using (var b = new Bitmap(m.Width, m.Height)) { m.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); return Around(b, new Rectangle(0, it.Bounds.Y, b.Width, it.Bounds.Height), mine); } };
            Func<ToolStripItem, Color, Rectangle> found = (it, c) => where(it, p => p == c.ToArgb());
            Check(!found(m.Items[0], Theme.Muted).IsEmpty, "a menu's heading is in the quiet colour");
            int end = m.Width - where(more, p => p != ThemedMenuRenderer.Back.ToArgb()).Right;
            Check(end >= Theme.Px(12) && end <= Theme.Px(20), "the app's own arrow at the right end of an item with a menu: " + end);
            ticked.Select(); Application.DoEvents();
            Rectangle glow = found(ticked, ThemedMenuRenderer.Pick);
            Check(Math.Abs(glow.X - Theme.Px(4)) <= 1 && Math.Abs(m.Width - glow.Right - Theme.Px(4)) <= 1 && glow.Height == ticked.Height, "the highlight lies inside the menu: " + glow + " of " + m.Width);
            Rectangle without = found(ticked, Theme.Fg);
            ticked.Checked = true; Application.DoEvents();
            Rectangle with = found(ticked, Theme.Fg);
            Check(with.Right > without.Right + Theme.Px(10) && with.Right < glow.Right, "the tick beside the words, inside the highlight: " + without + ", " + with);
            Rectangle top = Rectangle.Empty;
            using (var b = new Bitmap(m.Width, m.Height)) { m.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); top = Around(b, new Rectangle(Theme.Px(4), 1, m.Width / 4, Theme.Px(8)), p => p != ThemedMenuRenderer.Back.ToArgb()); }
            Check(m.Items[43].Bounds.Top > m.Height && top.IsEmpty, "a menu too long for the screen scrolls, its strip in the menu's colour: " + top);
            Check(more.DropDown.Font == Theme.Base && ((ContextMenuStrip)more.DropDown).ShowImageMargin == false, "an item's own menu looks like the rest");
            m.Close();
        }

        // text boxes, drop-downs and buttons: one height, a tone of their own, the text in the middle
        TextBox box = UI.MakeTextBox(Theme.Px(120)); box.Text = "HHH";
        var pick = new ThemedCombo { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Font = Theme.Base, BackColor = Theme.Input, ForeColor = Theme.Fg, Width = Theme.Px(120) };
        pick.Items.Add("HHH"); pick.SelectedIndex = 0;
        var typed = new ThemedCombo { DropDownStyle = ComboBoxStyle.DropDown, FlatStyle = FlatStyle.Flat, Font = Theme.Base, BackColor = Theme.Input, ForeColor = Theme.Fg, Width = Theme.Px(120), Text = "HHH" };
        Button save = UI.MakeButton("Save", null, true);
        var list = new SimpleList("Day", "Time") { Bounds = new Rectangle(0, Theme.Px(60), Theme.Px(300), Theme.Px(200)) };
        using (var host = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ClientSize = new Size(Theme.Px(560), Theme.Px(280)), BackColor = Theme.Bg })
        {
            box.Location = new Point(0, 0); pick.Location = new Point(Theme.Px(130), 0); typed.Location = new Point(Theme.Px(260), 0); save.Location = new Point(Theme.Px(390), 0);
            host.Controls.AddRange(new Control[] { box, pick, typed, save, list });
            host.Show(); Application.DoEvents();
            foreach (Control c in new Control[] { box, pick, typed, save })
                Check(Math.Abs(c.Height - Theme.FieldHeight) <= 1, c.GetType().Name + " is as tall as the rest of its row: " + c.Height + " for " + Theme.FieldHeight);
            foreach (Control c in new Control[] { box, pick, typed })
                using (Bitmap b = Render(c, c.Width, c.Height))
                {
                    string what = c.GetType().Name + (c == typed ? " (editable)" : "");
                    Check(b.GetPixel(b.Width / 2, Theme.Px(4)).ToArgb() == Theme.Input.ToArgb() && b.GetPixel(b.Width / 2, b.Height - Theme.Px(4)).ToArgb() == Theme.Input.ToArgb(), what + ": its own tone, over and under the text too");
                    int top = b.Height, bottom = 0;
                    for (int y = Theme.Px(4); y < b.Height - Theme.Px(4); y++)
                        for (int x = Theme.FieldPad; x < Theme.Px(40); x++)
                            if (b.GetPixel(x, y).ToArgb() != Theme.Input.ToArgb()) { top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
                    Check(bottom > top && Math.Abs((top + bottom) - (b.Height - 1)) <= Theme.Px(5), what + ": the text in the middle (" + top + "-" + bottom + " of " + b.Height + ")");
                }

            // the open list: the row under the mouse is only lighter, the chosen one keeps its colour and has a tick
            pick.Items.Add("HHH too");
            Check(pick.Cursor == Cursors.Hand && typed.Cursor != Cursors.Hand, "a closed drop-down is clicked like a button, one to type in isn't");
            Func<int, bool, Color, bool> rowHas = (i, over, c) =>
            {
                using (var b = new Bitmap(Theme.Px(120), pick.ItemHeight))
                {
                    using (Graphics g = Graphics.FromImage(b)) pick.PaintRow(g, new Rectangle(Point.Empty, b.Size), i, over);
                    return b.GetPixel(b.Width / 2 + Theme.Px(10), Theme.Px(4)).ToArgb() == c.ToArgb();
                }
            };
            Color open = Theme.Dark ? Theme.Surface1 : Color.White;
            Check(rowHas(0, false, Theme.AccentSoft) && rowHas(1, false, open) && rowHas(1, true, Theme.Over(open)), "an open list: the chosen row, another, and that one under the mouse");
            pick.DroppedDown = true; pick.SelectedIndex = 1;   // as Windows has it while the mouse is on the second row
            Check(rowHas(0, false, Theme.AccentSoft) && rowHas(1, true, Theme.Over(open)), "with the mouse on another row the chosen one is still the chosen one");
            pick.DroppedDown = false; pick.SelectedIndex = 0; pick.Items.RemoveAt(1);

            // a hint stands where the text will, in the quiet colour, only while the box is empty, and never becomes its text
            var hinted = (RoundTextBox)UI.MakeTextBox(Theme.Px(120), "HHH");
            hinted.Location = new Point(0, Theme.Px(270));
            host.Controls.Add(hinted); Application.DoEvents();
            Func<Color, Rectangle> ink = c => { using (Bitmap b = Render(hinted, hinted.Width, hinted.Height)) return Around(b, new Rectangle(Point.Empty, b.Size), p => p == c.ToArgb()); };
            Rectangle quiet = ink(Theme.Muted);
            Check(!quiet.IsEmpty && ink(Theme.Fg).IsEmpty && hinted.Text == "" && hinted.AccessibleName == "HHH", "an empty box shows its hint: " + quiet);
            hinted.Text = "HHH"; Application.DoEvents();
            Rectangle typedInk = ink(Theme.Fg);
            Check(ink(Theme.Muted).IsEmpty && Math.Abs(typedInk.X - quiet.X) <= 1 && Math.Abs(typedInk.Y - quiet.Y) <= 1 && Math.Abs(typedInk.Bottom - quiet.Bottom) <= 1, "what is typed takes its place: " + typedInk + " for " + quiet);
            hinted.Text = ""; Application.DoEvents();
            Eq(quiet, ink(Theme.Muted), "and an emptied box shows it again");
            hinted.AccessibleName = "Limit"; hinted.Hint = "2h";
            Check(hinted.AccessibleName == "Limit" && hinted.AccessibleDescription == "2h", "a box with a name keeps it, the hint describes it");

            // the room around a text box's text is a border to Windows: a click there must still be one in the box
            Point edge = host.PointToScreen(new Point(Theme.Px(3), Theme.Px(4)));
            Eq(1, SendTo(box.Handle, 0x84, IntPtr.Zero, new IntPtr((edge.Y << 16) | (edge.X & 0xffff))).ToInt32(), "a click beside the text is in the text box");
            box.Width = Theme.Px(80); Application.DoEvents();
            Check(box.ClientSize.Width == box.Width - 2 * Theme.FieldPad && box.ClientSize.Height < box.Height, "its text keeps its room at any width: " + box.ClientSize + " in " + box.Size);

            // a list's rows are blocks 2 px apart, round only at the ends of the list; without a scrollbar they reach the edge
            list.SetRows(new List<string[]> { new[] { "a", "1" }, new[] { "b", "2" }, new[] { "c", "3" } }, null);
            using (Bitmap b = Render(list, list.Width, list.Height))
            {
                Rectangle one = list.Items[0].Bounds, two = list.Items[1].Bounds;
                int mid = list.Columns[0].Width - Theme.Px(12);
                Check(b.GetPixel(mid, two.Top + two.Height / 2).ToArgb() == Theme.Surface1.ToArgb() && b.GetPixel(mid, two.Top).ToArgb() == Theme.Bg.ToArgb(), "each row on its own block, a gap between two");
                Check(b.GetPixel(Theme.Px(3), one.Top + Theme.Px(3)).ToArgb() == Theme.Bg.ToArgb() && b.GetPixel(Theme.Px(3), two.Top + Theme.Px(3)).ToArgb() == Theme.Surface1.ToArgb(), "the first one round at the top, the next one not");
                Check(b.GetPixel(b.Width - 3, two.Top + two.Height / 2).ToArgb() == Theme.Surface1.ToArgb(), "the blocks reach the list's edge");
            }
            var rows = new List<string[]>();
            for (int i = 0; i < 60; i++) rows.Add(new[] { "row", "1" });
            list.SetRows(rows, null);
            Check(list.Columns[0].Width + list.Columns[1].Width < list.Width, "and leave room for a scrollbar when there are more than fit");
        }

        // a setting's block: its line wraps before the control, whatever the width
        var block = new BlockRow("A setting", "One line that is long enough to need two of them in a narrow window, and one in a wide one.", new Toggle(), true, true);
        Check(block.GetPreferredSize(new Size(Theme.Px(900), 0)).Height < block.GetPreferredSize(new Size(Theme.Px(320), 0)).Height, "a block grows when its line wraps");
        block.AutoSize = false; block.Size = new Size(Theme.Px(320), Theme.Px(90)); block.PerformLayout();
        Check(block.Controls[1].Right <= block.Controls[2].Left && block.Controls[2].Right <= block.Width, "the line ends where its control begins");

        // what a screen reader is told
        var named = new Toggle();
        AccessibleStates off0 = named.AccessibilityObject.State;
        named.AccessibilityObject.DoDefaultAction();
        Check(named.Checked && named.AccessibilityObject.Role == AccessibleRole.CheckButton && (off0 & AccessibleStates.Checked) == 0 && (named.AccessibilityObject.State & AccessibleStates.Checked) != 0, "a switch says that it is one, and whether it is on");
        Check(UI.MakeNavButton(true, null).AccessibleName == "Next" && UI.MakeNavButton(false, null).AccessibleName == "Previous", "arrows have names");

        // clicked as a whole: once per click, lit from its first pixel to its last, and neither while its switch is turned off
        Color rest = Theme.Surface1, lit = Theme.Over(Theme.Surface1);
        var knob = (Toggle)block.Widget;
        int flips = 0;
        knob.CheckedChanged += delegate { flips++; };
        Raise(block, "MouseEnter", EventArgs.Empty);
        Eq(rest, block.BackColor, "a block that does nothing doesn't light up");
        Raise(block, "MouseLeave", EventArgs.Empty);
        block.FlipAnywhere();
        Raise(block, "MouseEnter", EventArgs.Empty);
        Check(block.BackColor == lit && knob.BackColor == lit && block.Controls[0].Cursor == Cursors.Hand, "a block to click lights up, its switch's ground too");
        Raise(block, "MouseLeave", EventArgs.Empty); Raise(block.Controls[0], "MouseEnter", EventArgs.Empty);
        Eq(lit, block.BackColor, "on its title it is still lit");
        Raise(knob, "MouseEnter", EventArgs.Empty); Raise(block.Controls[0], "MouseLeave", EventArgs.Empty);
        Eq(lit, block.BackColor, "and on its switch, though leaving the title is told last");
        foreach (Control c in new Control[] { block, block.Controls[0], block.Controls[1], knob }) { flips = 0; Raise(c, "Click", EventArgs.Empty); Eq(1, flips, "a click on it turns the switch once: " + c.GetType().Name); }
        flips = 0;
        foreach (Control c in new Control[] { block, block.Controls[0], block.Controls[1], knob }) Raise(c, "Click", new MouseEventArgs(MouseButtons.Right, 1, 5, 5, 0));
        Eq(0, flips, "a right-click turns nothing");
        knob.Enabled = false; flips = 0;
        Raise(block, "Click", EventArgs.Empty); Raise(block.Controls[0], "Click", EventArgs.Empty);
        Check(flips == 0 && block.BackColor == rest && block.Cursor == Cursors.Default, "a switch that is turned off stays as it is, without light and hand");
        knob.Enabled = true;
        Raise(knob, "MouseLeave", EventArgs.Empty);
        Eq(rest, block.BackColor, "dark again without the mouse");

        // a fact that opens something: its whole block does
        using (var facts = new BlockGrid { ColumnCount = 2, Size = new Size(Theme.Px(400), Theme.Px(120)), BackColor = Theme.Bg })
        {
            int opened = 0;
            for (int i = 0; i < 2; i++) { facts.Controls.Add(UI.MakeLabel("Fact", Theme.Base, Theme.Muted), 0, i); facts.Controls.Add(UI.MakeLabel("1h", Theme.Base, Theme.Fg), 1, i); facts.Blocks.Add(i); }
            facts.Opens(1, () => opened++);
            facts.CreateControl(); facts.PerformLayout();
            Control two = facts.GetControlFromPosition(0, 1), one = facts.GetControlFromPosition(0, 0);
            var beside = new MouseEventArgs(MouseButtons.Left, 1, Theme.Px(380), two.Top + two.Height / 2, 0);
            var above = new MouseEventArgs(MouseButtons.Left, 1, Theme.Px(380), one.Top + one.Height / 2, 0);
            Raise(facts, "MouseMove", beside);
            Check(facts.HotRow == 1 && facts.Cursor == Cursors.Hand, "a fact that opens something lights up beside its words too");
            using (Bitmap b = Render(facts, facts.Width, facts.Height))
                Check(b.GetPixel(beside.X, beside.Y).ToArgb() == lit.ToArgb() && b.GetPixel(above.X, above.Y).ToArgb() == rest.ToArgb(), "only that one");
            Raise(facts, "MouseClick", beside); Raise(two, "Click", EventArgs.Empty);
            Eq(2, opened, "a click beside its words and one on them");
            Raise(facts, "MouseMove", above); Raise(facts, "MouseClick", above); Raise(one, "Click", EventArgs.Empty);
            Check(facts.HotRow == -1 && opened == 2 && facts.Cursor == Cursors.Default, "a fact that opens nothing does nothing");
            facts.Opens(0, () => { });
            Raise(one, "MouseEnter", EventArgs.Empty); Raise(two, "MouseEnter", EventArgs.Empty); Raise(one, "MouseLeave", EventArgs.Empty);
            Eq(1, facts.HotRow, "from one row straight to the next: that one is lit, whichever Windows tells first");
            Raise(two, "MouseLeave", EventArgs.Empty);
            Raise(two, "Click", new MouseEventArgs(MouseButtons.Right, 1, 5, 5, 0));
            Eq(2, opened, "a right-click opens nothing");
            facts.Controls.Clear(); facts.Blocks.Clear();
            Raise(facts, "MouseClick", beside);
            Eq(2, opened, "an emptied grid opens nothing");
        }

        // the rail's icons: an outlined twin for each that has one, lighter than the filled icon and open inside
        foreach (string icon in new[] { "home", "build", "trophy", "settings" })
        {
            Check(Icons.Has(icon) && Icons.Has(icon + "_outline"), icon + " has an outlined twin");
            int full = Ink(icon), line = Ink(icon + "_outline");
            Check(line > 0 && line < full * 0.95, icon + ": the outline is lighter than the filled icon (" + line + " of " + full + ")");
        }
    }

    // ------------------------------------------------------------------ the hover card: one look, everywhere
    static void TestHoverCard()
    {
        var windows = new List<string>();
        foreach (Type type in typeof(HoverTip).Assembly.GetTypes())
            foreach (System.Reflection.FieldInfo f in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                if (f.FieldType == typeof(ToolTip)) windows.Add(type.Name + "." + f.Name);
        Eq("", string.Join(", ", windows.ToArray()), "Windows' tooltip has another look: use HoverTip");

        // the text: a heading, then lines with a value at the right edge
        HoverText t = HoverText.Of("Badge\n\u2713 Bronze\t+10 XP\nA line");
        Check(t.Head.Text == "Badge" && t.Head.Value == null && t.Rows.Count == 2 && t.Rows[0].Value == "+10 XP" && t.Rows[0].Mark == "\u2713" && t.Rows[0].Text == "Bronze" && t.Rows[1].Value == null && !t.Rows[1].Led, "a plain text becomes a card");
        Eq("Badge\n\u2713 Bronze +10 XP\nA line", t.ToString(), "and is a text again");
        Eq("Code \u00b7 47m\n1 PM 5m", new HoverText("Code", "47m").Add("1 PM", "5m", Color.Red).ToString(), "a card in words");
        string longer = new System.Text.StringBuilder().Insert(0, "word ", 40).ToString().Trim();
        Size one = HoverTip.SizeOf(new HoverText("word")), wrapped = HoverTip.SizeOf(new HoverText(longer));
        Check(wrapped.Width <= Theme.Px(380) && wrapped.Height > one.Height * 3, "a long line wraps: " + wrapped);
        var card = new HoverText("3 PM", "19m").Add("Code", "14m", Theme.Accent);
        Size size = HoverTip.SizeOf(card);
        using (var b = new Bitmap(size.Width, size.Height))
        {
            using (Graphics g = Graphics.FromImage(b)) { g.Clear(HoverTip.Back); HoverTip.Paint(g, card, Point.Empty); }
            Check(HasColour(b, Theme.Accent), "a line's dot is painted in its colour");
            int first = b.Width, last = 0;
            for (int x = 0; x < b.Width; x++)
                for (int y = 0; y < b.Height; y++)
                    if (b.GetPixel(x, y).ToArgb() != HoverTip.Back.ToArgb()) { first = Math.Min(first, x); last = x; }
            Check(Math.Abs(first - (b.Width - 1 - last)) <= Theme.Px(3), "as much room right as left: " + first + " and " + (b.Width - 1 - last));
            for (int y = 0; y < b.Height; y++)
                if (b.GetPixel(b.Width - 1, y).ToArgb() != HoverTip.Back.ToArgb() || b.GetPixel(0, y).ToArgb() != HoverTip.Back.ToArgb()) { Check(false, "nothing touches the card's edge"); break; }
        }

        // never off the screen, never under the pointer
        var screen = new Rectangle(0, 0, 1000, 800);
        foreach (Point p in new[] { new Point(5, 5), new Point(995, 5), new Point(5, 795), new Point(995, 795), new Point(500, 400) })
        {
            Rectangle r = HoverTip.Place(size, p, screen);
            Check(screen.Contains(r) && !r.Contains(p), "the card at " + p + ": " + r);
        }

        // on screen: after a moment, following the mouse, gone with it
        Func<Control, bool> over = HoverTip.Over;
        bool there = true;
        Action<int> wait = ms => { DateTime until = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < until) { Application.DoEvents(); System.Threading.Thread.Sleep(5); } };
        Action<bool> shows = yes => { DateTime until = DateTime.Now.AddSeconds(5); while ((HoverTip.Window != null) != yes && DateTime.Now < until) { Application.DoEvents(); System.Threading.Thread.Sleep(5); } };
        using (var a = new Label()) using (var c = new Label())
        try
        {
            HoverTip.Live = true; HoverTip.Over = x => there;
            HoverTip.Set(a, "One");
            Check(HoverTip.Window == null, "not at once");
            shows(true);
            Check(HoverTip.Window != null && HoverTip.Window.Visible && HoverTip.Window.Size == HoverTip.SizeOf(new HoverText("One")), "the card comes, as big as its text");
            Form first = HoverTip.Window;
            using (var b = new Bitmap(first.Width, first.Height))
            {
                first.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                Check(b.GetPixel(b.Width / 2, Theme.Px(3)).ToArgb() == HoverTip.Back.ToArgb() && Colours(b) > 3, "in the app's colours, with its text");
            }
            HoverTip.Set(a, "Another, longer one\nwith a line");
            Check(HoverTip.Window == first && first.Size == HoverTip.SizeOf(HoverText.Of("Another, longer one\nwith a line")), "another text: the same card, in its size");
            Mouse(a, "Down", 1, 1, MouseButtons.Left);
            Check(HoverTip.Window == null && first.IsDisposed, "a click takes it away");
            HoverTip.Set(a, "Another, longer one\nwith a line"); wait(150);
            Check(HoverTip.Window == null, "and that text doesn't come back under the same mouse");
            HoverTip.Set(a, "One"); shows(true);
            Check(HoverTip.Window != null, "another one does");
            HoverTip.Set(c, "Two");
            Check(HoverTip.CardOn(a) == null && HoverTip.TextOn(c) == "Two", "one card at a time");
            shows(true);
            Leave(c);
            Check(HoverTip.Window == null && HoverTip.CardOn(c) == null, "it goes with the mouse");
            HoverTip.Set(c, "Two"); shows(true);
            there = false; shows(false);
            Check(HoverTip.Window == null, "and when another window comes over it");
            there = true;
            var gone = new Label();
            HoverTip.Set(gone, "Three"); gone.Dispose();
            Check(HoverTip.CardOn(gone) == null, "nothing is kept of a control that is closed");
            HoverTip.Now(a, new HoverText("Dragged"));
            Check(HoverTip.Window != null, "a drag shows its card at once");
            HoverTip.Off(a);
        }
        finally { HoverTip.Live = false; HoverTip.Over = over; }

        // a text that is cut off says the rest
        var clip = new ClipLabel { AutoSize = false, Text = longer, Font = Theme.Base, Size = new Size(Theme.Px(80), Theme.Px(20)) };
        Mouse(clip, "Move", 2, 2);
        Eq(longer, HoverTip.TextOn(clip), "a label with too little room");
        clip.Text = "word"; Mouse(clip, "Move", 2, 2);
        Eq("", HoverTip.TextOn(clip), "one with enough says nothing");
        using (var host = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ClientSize = new Size(Theme.Px(300), Theme.Px(200)) })
        {
            var list = new SimpleList("Name", "Time") { Dock = DockStyle.Fill };
            host.Controls.Add(list); host.Show();
            list.SetRows(new List<string[]> { new[] { longer, "1h" }, new[] { "short", "2h" } }, null);
            Application.DoEvents();
            Rectangle r0 = list.Items[0].Bounds, r1 = list.Items[1].Bounds;
            Eq(longer, list.TipAt(new Point(r0.Left + 10, r0.Top + r0.Height / 2)), "a name cut off in a list");
            Eq(null, list.TipAt(new Point(r0.Right - 10, r0.Top + r0.Height / 2)), "not over the time beside it");
            Eq(null, list.TipAt(new Point(r1.Left + 10, r1.Top + r1.Height / 2)), "nor for one that fits");
        }
    }

    // ------------------------------------------------------------------ motion: Google's springs
    static double _t;   // the clock of a test that steps motion itself

    /// <summary>Let things move, on a clock that only goes on when the test says so.</summary>
    static void Moving(Action a)
    {
        _t = 0;
        Motion.Clock = () => _t; Theme.Animate = true;
        Func<Color, Func<Form, Rectangle, Bitmap>> plain = c => (f, r) => { var b = new Bitmap(r.Width, r.Height); using (Graphics g = Graphics.FromImage(b)) g.Clear(c); return b; };
        PageFade.Picture = plain(Color.Fuchsia); PageFade.Under = plain(Color.Lime);   // the old page, and the new one where it slides in
        try { a(); }
        finally { Steps(2); Theme.Animate = false; Motion.Tick(); Motion.Clock = Motion.Real; PageFade.Picture = PageFade.FromScreen; PageFade.Under = PageFade.FromWindow; }
    }

    /// <summary>That many seconds of motion, in steps of a screen's picture.</summary>
    static void Steps(double seconds)
    {
        Application.DoEvents();   // a new page comes once everything posted before it is done
        Motion.Tick();   // the first step of a new one only starts it
        for (double end = _t + seconds; _t < end - 1e-9 && Motion.Count > 0; ) { _t = Math.Min(end, _t + 1 / 60.0); Motion.Tick(); }
    }

    static Bitmap Shot(Control c) { var b = new Bitmap(c.Width, c.Height); c.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); return b; }
    static bool Same(Bitmap a, Bitmap b) { int[] x = Pixels(a), y = Pixels(b); for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false; return x.Length == y.Length; }

    static void TestMotion()
    {
        // the springs: against a simulation in tiny steps, and the same however the time is cut up
        foreach (Spring s in new[] { Spring.FastSpatial, Spring.DefaultSpatial, Spring.SlowSpatial, Spring.FastEffects, Spring.DefaultEffects, Spring.SlowEffects })
        {
            string name = "spring " + s.Damping + "/" + s.Stiffness;
            double x = -1, v = 3, x1 = -1, v1 = 3, x2 = -1, v2 = 3, most = -1;
            const double dt = 1e-6;
            for (int i = 0; i < 50000; i++) { v += (-s.Stiffness * x - 2 * s.Damping * Math.Sqrt(s.Stiffness) * v) * dt; x += v * dt; }
            s.After(0.05, ref x1, ref v1);
            for (int i = 0; i < 10; i++) s.After(0.005, ref x2, ref v2);
            Check(Math.Abs(x - x1) < 1e-3 && Math.Abs(v - v1) < 0.05, name + " moves as a spring does: " + x + " and " + x1);
            Check(Math.Abs(x1 - x2) < 1e-9 && Math.Abs(v1 - v2) < 1e-6, name + " doesn't depend on the steps");
            x1 = -1; v1 = 0;
            for (int i = 0; i < 100; i++) { s.After(0.01, ref x1, ref v1); most = Math.Max(most, x1); }
            Check(Math.Abs(x1) < 1e-4 && most < (s.Damping < 1 ? 0.002 : 1e-9), name + " settles within a second, and is calm: " + most + " too far");
        }

        // Google's own numbers
        Check(Spring.FastSpatial.Damping == 0.9 && Spring.FastSpatial.Stiffness == 1400 && Spring.DefaultSpatial.Stiffness == 700 && Spring.SlowSpatial.Stiffness == 300
              && Spring.DefaultEffects.Damping == 1 && Spring.FastEffects.Stiffness == 3800 && Spring.DefaultEffects.Stiffness == 1600 && Spring.SlowEffects.Stiffness == 800
              && Spring.Progress.Damping == 1 && Spring.Progress.Stiffness == 50, "Material's standard springs");
        // a progress bar's is slower and never goes past
        {
            double x = -1, v = 0, y = -1, w = 0;
            Spring.Progress.After(0.25, ref x, ref v); Spring.DefaultSpatial.After(0.25, ref y, ref w);
            Check(x < -0.3 && Math.Abs(y) < 0.05, "a progress bar takes its time: " + x + " and " + y);
            Spring.Progress.After(1, ref x, ref v);
            Check(x <= 0 && x > -0.01, "and gets there: " + x);
        }

        // Google's curves
        Check(Easing.Standard(0) == 0 && Easing.Standard(1) == 1 && Easing.Emphasized(0) == 0 && Easing.Emphasized(1) == 1, "a curve starts and ends where it should");
        double last = 0;
        for (int i = 1; i <= 100; i++) { double e = Easing.Emphasized(i / 100.0); if (e < last) Check(false, "the emphasized curve only goes up: " + i); last = e; }
        Near(0.4, Easing.Emphasized(0.166666), "the emphasized curve bends where Google's does");
        Check(Easing.Emphasized(0.08) < 0.08 && Easing.Emphasized(0.3) > 0.8, "a soft start, then off fast: " + Easing.Emphasized(0.08) + ", " + Easing.Emphasized(0.3));

        using (var host = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ClientSize = new Size(Theme.Px(400), Theme.Px(300)), BackColor = Theme.Bg })
        {
            var sw = new Toggle { Location = new Point(10, 10) };
            var seg = new Segmented("One", "Two", "Three") { Location = new Point(10, 60) };
            var rail = new RailButton("home", "Home") { Location = new Point(10, 120) };
            var btn = (RoundButton)UI.MakeButton("Save", null, true); btn.Location = new Point(200, 10);
            host.Controls.AddRange(new Control[] { sw, seg, rail, btn });

            // each: what it looks like before, on the way and after; the end is exactly what it is without motion
            Action<Control, string, Action, Action> goes = (c, what, there, back) =>
            {
                there(); Check(Motion.Count == 0, what + ": at once when nothing may move");
                using (Bitmap still = Shot(c))
                {
                    back();
                    using (Bitmap start = Shot(c))
                    {
                        Check(!Same(start, still), what + ": it looks different after");
                        Moving(() =>
                        {
                            there();
                            Check(Motion.Count > 0, what + " moves");

                            Steps(0.034);
                            using (Bitmap b = Shot(c)) Check(!Same(b, start) && !Same(b, still), what + " is on its way");
                            Steps(0.6);
                            Check(Motion.Count == 0, what + " is there in half a second");
                            using (Bitmap b = Shot(c)) Check(Same(b, still), what + " ends as it is without motion");
                        });
                        back();
                    }
                }
            };
            sw.Checked = true;
            Check(Motion.Count == 0, "nothing moves before it can be seen");
            sw.Checked = false;
            host.Show(); Application.DoEvents();
            goes(sw, "a switch", () => sw.Checked = true, () => sw.Checked = false);
            goes(rail, "the side menu's pill", () => rail.Active = true, () => rail.Active = false);
            goes(btn, "a pressed button", () => Mouse(btn, "Down", 5, 5, MouseButtons.Left), () => Mouse(btn, "Up", 5, 5, MouseButtons.Left));

            Moving(() =>
            {
                // half way over and back again: it turns round without a jump
                var m = new Motion(host, Spring.FastSpatial);
                m.To(1); Steps(0.04);
                double at = m.Value; Check(at > 0.1 && at < 0.95, "on the way: " + at);
                m.To(0); Motion.Tick(); _t += 0.001; Motion.Tick();
                Check(m.Value > at, "a new target keeps the speed it had: " + at + " then " + m.Value);
                Steps(1); Check(m.Value == 0 && !m.Moving, "and it gets there");
                m.To(1); Motion.Tick(); _t += 5; Motion.Tick();
                Check(m.Moving && m.Value < 1, "after a long wait it still moves, it doesn't jump");
                m.Jump(0);
                m.Kick(10); Steps(0.03); Check(m.Value > 0.05, "a push swings it out");
                Steps(1); Check(m.Value == 0, "and it comes back");
                m.To(1); host.Hide(); Motion.Tick();
                Check(m.Value == 1 && Motion.Count == 0, "what can't be seen is there at once");
                host.Show();

                // the hover card grows out of the mouse while it fades in, and fades out
                HoverTip.Live = true;
                Func<Control, bool> over = HoverTip.Over; HoverTip.Over = c => true;
                try
                {
                    var text = new HoverText("3 PM", "19m").Add("Code", "14m", Theme.Accent);
                    Size full = HoverTip.SizeOf(text);
                    HoverTip.Now(sw, text);
                    Form w = HoverTip.Window;
                    Check(Motion.SolidOf(w) < 0.01 && w.Width < full.Width && w.Width > full.Width / 2, "the card starts small and unseen: " + w.Size + " of " + full);
                    Steps(0.03);
                    Check(Motion.SolidOf(w) > 0.1 && w.Width < full.Width, "then it comes");
                    Steps(0.5);
                    Check(Motion.SolidOf(w) == 1 && w.Size == full && Motion.Count == 0, "all of it: " + w.Size);
                    using (Bitmap b = Shot(w)) Check(HasColour(b, Theme.Accent), "with its text and dots");
                    HoverTip.Off(sw);
                    Check(HoverTip.Window == null && !w.IsDisposed, "it is no longer the card, but still there");
                    Steps(0.034); Check(Motion.SolidOf(w) < 1 && w.Width < full.Width, "fading and shrinking, the way it came: " + w.Size);
                    Steps(0.5); Check(w.IsDisposed, "and gone");
                }
                finally { HoverTip.Live = false; HoverTip.Over = over; }
            });
        }
        Check(Motion.Count == 0, "nothing is left moving");
    }

    /// <summary>Google's press: squarer corners and a wave from the mouse, on everything that is a button.</summary>
    static void TestPress()
    {
        for (int i = 0; i <= 10; i++) Check(Easing.Standard(i / 10.0) >= i / 10.0 && Easing.Standard(i / 10.0) <= 1, "the wave is off at once: " + Easing.Standard(i / 10.0));
        Check(Math.Abs(Easing.Standard(0.5) - 0.9) < 0.05, "and slows down: " + Easing.Standard(0.5));

        using (var host = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ClientSize = new Size(Theme.Px(500), Theme.Px(300)), BackColor = Theme.Bg })
        {
            var btn = (RoundButton)UI.MakeButton("A long enough button", null, true); btn.Location = new Point(10, 10);
            var icon = (RoundButton)UI.MakeNavButton(true, null); icon.Location = new Point(10, 60);
            var rail = new RailButton("home", "Home") { Location = new Point(10, 110) };
            var sw = new Toggle { Location = new Point(200, 60) };
            var seg = new Segmented("One", "Two", "Three") { Location = new Point(10, 200) };
            var combo = new ThemedCombo { DropDownStyle = ComboBoxStyle.DropDownList, Tonal = true, Location = new Point(200, 110), Width = Theme.Px(150) };
            combo.Items.AddRange(new object[] { "First", "Second" }); combo.SelectedIndex = 0;
            host.Controls.AddRange(new Control[] { btn, icon, rail, sw, seg, combo });
            host.Show(); Application.DoEvents();
            int clicks = 0; btn.Click += delegate { clicks++; };

            // the same whether it moves or not once it is held, and as before once it is let go
            Action<Control, int, int, string> press = (c, x, y, what) =>
            {
                using (Bitmap rest = Shot(c))
                {
                    Mouse(c, "Down", x, y, MouseButtons.Left);
                    Check(Motion.Count == 0, what + ": nothing moves when nothing may");
                    using (Bitmap held = Shot(c))
                    {
                        Check(!Same(rest, held), what + ": pressed, it looks it at once");
                        Mouse(c, "Up", x, y, MouseButtons.Left);
                        using (Bitmap b = Shot(c)) Check(Same(b, rest), what + ": let go, it is as before");
                        Moving(() =>
                        {
                            Mouse(c, "Down", x, y, MouseButtons.Left);
                            using (Bitmap b = Shot(c)) Check(Same(b, rest), what + ": the wave comes, it isn't there at once");
                            Steps(0.08);
                            using (Bitmap b = Shot(c)) Check(!Same(b, rest) && !Same(b, held), what + ": it is on its way");
                            Steps(1);
                            using (Bitmap b = Shot(c)) Check(Same(b, held) && Motion.Count == 0, what + ": held, it stays, and nothing runs");
                            Mouse(c, "Up", x, y, MouseButtons.Left); Steps(0.1);
                            using (Bitmap b = Shot(c)) Check(!Same(b, rest) && !Same(b, held), what + ": let go, it fades");
                            Steps(1);
                            using (Bitmap b = Shot(c)) Check(Same(b, rest) && Motion.Count == 0, what + ": and is gone");
                        });
                    }
                }
            };
            press(btn, 5, btn.Height / 2, "a button");
            press(icon, icon.Width / 2, 5, "an icon button");
            press(rail, rail.Width / 2, 5, "an item of the side menu");
            press(sw, 5, 5, "a switch");
            press(seg, 5, 5, "a piece of the button group");

            int mid = btn.Height / 2;
            Func<Bitmap, int, int> at = (b, x) => b.GetPixel(x, Theme.Px(4)).ToArgb();
            Color edge = Theme.BackOf(btn);
            using (Bitmap rest = Shot(btn))
            {
                Check(rest.GetPixel(Theme.Px(3), Theme.Px(3)).ToArgb() != Theme.Accent.ToArgb(), "at rest a button's end is round");
                Mouse(btn, "Down", 5, mid, MouseButtons.Left);
                using (Bitmap b = Shot(btn)) Check(b.GetPixel(Theme.Px(3), Theme.Px(3)).ToArgb() != rest.GetPixel(Theme.Px(3), Theme.Px(3)).ToArgb() && b.GetPixel(0, 0).ToArgb() == edge.ToArgb(), "pressed it is squarer, not square");
                Mouse(btn, "Up", 5, mid, MouseButtons.Left);
                Moving(() =>
                {
                    int near = Theme.Px(24), far = btn.Width - Theme.Px(24);
                    Mouse(btn, "Down", near, mid, MouseButtons.Left); Steps(0.05);
                    using (Bitmap b = Shot(btn)) Check(at(b, near) != at(rest, near) && at(b, far) == at(rest, far), "the wave starts under the mouse");
                    Steps(0.3);
                    using (Bitmap b = Shot(btn)) Check(at(b, far) != at(rest, far), "and gets to the other end");
                    Mouse(btn, "Up", near, mid, MouseButtons.Left); Steps(1);

                    // a click too short to see still shows: the corners go most of the way, the wave stays its 0.2 seconds
                    Mouse(btn, "Down", near, mid, MouseButtons.Left); Mouse(btn, "Up", near, mid, MouseButtons.Left);
                    int corner = Theme.Px(3); bool square = false;
                    for (int i = 0; i < 8; i++) { Steps(1 / 60.0); using (Bitmap b = Shot(btn)) square |= b.GetPixel(corner, corner).ToArgb() != rest.GetPixel(corner, corner).ToArgb(); }
                    Check(square, "a short click squares the corners too");
                    Steps(0.09);
                    using (Bitmap b = Shot(btn)) Check(at(b, far) != at(rest, far), "and its wave gets across");
                    Steps(1);

                    // the keyboard: from the middle, once
                    int was = clicks;
                    Leave(btn);   // the mouse is gone: a test window of another part lying over this one can keep Windows from ending its click
                    btn.PerformClick(); Steps(0.06);
                    using (Bitmap b = Shot(btn)) Check(clicks == was + 1 && at(b, btn.Width / 2) != at(rest, btn.Width / 2) && at(b, near) == at(rest, near), "a click of the keyboard waves from the middle");
                    btn.Enabled = false; Steps(1); btn.Enabled = true;
                    using (Bitmap b = Shot(btn)) Check(Same(b, rest) && Motion.Count == 0, "turned off on the way, nothing is left of it");

                    // the piece you choose is squarer while it is held, and a pill again after
                    int x = seg.Width / 2;
                    seg.Selected = 0; Steps(1);
                    Mouse(seg, "Down", x, 5, MouseButtons.Left); Steps(1);
                    Eq(0, seg.Selected, "a press alone picks nothing");
                    Mouse(seg, "Up", 5, 5, MouseButtons.Left); Steps(1);
                    Eq(0, seg.Selected, "nor does letting go somewhere else");
                    Mouse(seg, "Down", x, 5, MouseButtons.Left); Steps(1);
                    using (Bitmap held = Shot(seg))
                    {
                        Mouse(seg, "Up", x, 5, MouseButtons.Left); Steps(1);
                        Eq(1, seg.Selected, "letting go on it does");
                        using (Bitmap b = Shot(seg))
                        {
                            int left = x; while (left > 0 && held.GetPixel(left - 1, seg.Height / 2).ToArgb() != Theme.Bg.ToArgb()) left--;   // where that piece begins
                            Check(held.GetPixel(left + Theme.Px(3), Theme.Px(3)).ToArgb() != Theme.Bg.ToArgb() && b.GetPixel(left + Theme.Px(3), Theme.Px(3)).ToArgb() == Theme.Bg.ToArgb(), "square while it is held, a pill after");
                        }
                    }

                    // a drop-down in the button's colour: the open list keeps the mouse, so its wave ends by itself
                    using (Bitmap closed = Shot(combo))
                    {
                        Mouse(combo, "Down", 20, 5, MouseButtons.Left); Steps(0.12);
                        using (Bitmap b = Shot(combo)) Check(!Same(b, closed), "a filled drop-down waves");
                        Steps(1);
                        using (Bitmap b = Shot(combo)) Check(Same(b, closed) && Motion.Count == 0, "and calms down by itself");
                    }
                });
            }

            // the switch is as wide on as off
            Func<Bitmap, int> width = b => { int l = -1, r = 0, y = b.Height / 2; for (int x = 0; x < b.Width; x++) if (b.GetPixel(x, y).ToArgb() != Theme.Bg.ToArgb()) { if (l < 0) l = x; r = x; } return r - l; };
            using (Bitmap off = Shot(sw)) { sw.Checked = true; using (Bitmap on = Shot(sw)) Eq(width(off), width(on), "a switch is as wide on as off"); sw.Checked = false; }
        }
        Check(Motion.Count == 0, "nothing is left waving");
    }

    static int Ink(string icon)
    {
        using (var b = new Bitmap(96, 96))
        {
            using (Graphics g = Graphics.FromImage(b)) { g.Clear(Color.White); Icons.DrawCentred(g, icon, 48, 48, 96, Color.Black); }
            int n = 0;
            foreach (int p in Pixels(b)) if ((p & 0xff) < 128) n++;
            return n;
        }
    }

    // ------------------------------------------------------------------ window size setting
    static void TestScale()
    {
        Theme.Init(false, 100);
        float s100 = Theme.S, f100 = Theme.Base.SizeInPoints;
        Eq(1f, Theme.Zoom, "100% means no extra zoom");
        Theme.Init(false, 150);
        Check(Math.Abs(Theme.S - 1.5f * s100) < 1e-4 && Theme.Px(840) == (int)Math.Round(840.0 * Theme.S), "pixel sizes follow the size setting");
        Check(Math.Abs(Theme.Base.SizeInPoints - 1.5f * f100) < 0.01 && Math.Abs(Theme.Pt(13f) - 19.5f) < 1e-4, "and font sizes");
        Theme.Init(false, 1000);
        Eq(300, Theme.ScalePercent, "too big a size typed into settings.ini is cut");
        Theme.Init(false, 1);
        Eq(50, Theme.ScalePercent, "and too small a one");
    }
}
