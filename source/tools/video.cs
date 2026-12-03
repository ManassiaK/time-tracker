using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using TimeTracker;

/// <summary>A ~20-second demo video of the app on made-up data (never your real data): the real window, drawn
/// offscreen frame by frame with a pointer clicking through it, in a Windows 11 style frame.
/// Usage: video.exe outDir [ffmpeg.exe] [light|dark]
/// With ffmpeg it writes outDir\TimeTracker-demo.mp4; without, numbered PNG frames (30 per second) in outDir\frames.</summary>
static class Video
{
    const int Fps = 30;
    static MainForm _f;
    static Service _svc;
    static Bitmap _base;              // the main window as it looks now (client area)
    static Bitmap _dialog;            // a dialog on top, or null
    static string _dialogTitle;
    static ConfettiForm _confetti;
    static PointF _cursor;
    static double _clickAt = -1;      // when the last click happened (seconds into the video)
    static double _t;                 // the current frame's time
    static int _frames;
    static Process _ffmpeg;
    static Stream _pipe;
    static string _framesDir;
    static int _w, _h, _margin, _titleH;

    [STAThread]
    static int Main(string[] args)
    {
        string outDir = args[0];
        string ffmpeg = args.Length > 1 && args[1].EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? args[1] : null;
        bool dark = !(args.Length > 2 ? args[2] : args.Length > 1 && ffmpeg == null ? args[1] : "dark").Equals("light", StringComparison.OrdinalIgnoreCase);
        Directory.CreateDirectory(outDir);
        Theme.MakeDpiAware();
        Application.EnableVisualStyles();
        string data = Path.Combine(Path.GetTempPath(), "tt-video-" + Guid.NewGuid().ToString("N"));
        try
        {
            DateTime now = DateTime.Now, today = Tracker.LogicalDay(now, 4);
            var store = new UsageStore(data);
            DemoData(store, today, now);
            var tracker = new Tracker(store, () => new Sample("code.exe", null, "Program.cs - TimeTracker - Visual Studio Code", 0), p => "Visual Studio Code", 1.0);
            _svc = new Service(store, tracker, () => today);
            tracker.Tick(0, now, new Sample("code.exe", null, "Program.cs - TimeTracker - Visual Studio Code", 0));
            tracker.Tick(1, now.AddSeconds(1), new Sample("code.exe", null, "Program.cs - TimeTracker - Visual Studio Code", 0));
            store.EditSettings(s => s.GameLevel = 999);   // nothing "new" to announce on its own
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Init(dark, (int)Math.Round(115 * 96 / g.DpiX));   // about 115% whatever this screen's DPI

            using (_f = new MainForm(_svc, tracker))
            {
                _f.ShowInTaskbar = false; _f.Location = new Point(-30000, -30000); _f.Show();
                _f.ClientSize = new Size(Theme.Px(860), Theme.Px(900));
                Application.DoEvents(); _f.RefreshAll(true, false); Application.DoEvents();
                Grab();
                _margin = Theme.Px(28); _titleH = Theme.Px(34);
                _w = Even(_base.Width + 2 * _margin); _h = Even(_base.Height + _titleH + 2 * _margin);
                Open(outDir, ffmpeg);
                Script();
                Close();
                _f.AllowClose = true;
            }
            Console.WriteLine(_frames + " frames (" + (_frames / (double)Fps).ToString("0.0") + " s), " + _w + "x" + _h + ": "
                              + (ffmpeg != null ? Path.Combine(outDir, "TimeTracker-demo.mp4") : _framesDir));
            return 0;
        }
        catch (Exception ex) { Console.WriteLine("video failed: " + ex); return 1; }
        finally { try { Directory.Delete(data, true); } catch { } }
    }

    static int Even(int v) { return v + (v & 1); }

    // ------------------------------------------------------------------ the script (seconds)
    static void Script()
    {
        Segmented range = (Segmented)Field(_f, "_range"), group = (Segmented)Field(_f, "_group");
        _cursor = new PointF(_base.Width * 0.62f, _base.Height * 0.55f);

        Hold(1.2);
        MoveTo(Seg(range, 1), 0.8); Click(() => _f.PickRange("7"));                 // 7 days
        Hold(1.0);
        MoveTo(Seg(range, 3), 0.6); Click(() => _f.PickRange("all"));               // All time
        Hold(1.5);
        MoveTo(Seg(group, 1), 0.8); Click(() => _f.SetGrouping(true));             // Categories
        Hold(1.5);
        MoveTo(Seg(group, 0), 0.4); Click(() => _f.SetGrouping(false));            // back to Apps
        MoveTo(Seg(range, 0), 0.7); Click(() => _f.PickRange("today"));             // Today
        Hold(0.4);
        MoveTo(Row("chrome.exe"), 0.7); Click(() => _f.ToggleExpand("chrome.exe")); // a browser's websites
        Hold(1.8);
        MoveTo(Level(), 0.8);
        ProgressDialog pd = null;
        Click(() =>
        {
            _f.ToggleExpand("chrome.exe");
            pd = new ProgressDialog(_f) { ShowInTaskbar = false, Location = new Point(-30000, -30000) };
            pd.Show(_f); pd.ClientSize = new Size(Theme.Px(640), Theme.Px(760)); Application.DoEvents(); pd.Fill(); Application.DoEvents();
            _dialog = GrabClient(pd); _dialogTitle = "Progress";
        });
        MoveTo(new PointF(_base.Width * 0.5f, _base.Height * 0.72f), 0.9);
        BadgeGrid grid = pd.BadgeControl;
        int target = Math.Min(grid.MaxScroll, Theme.Px(520));
        double t0 = _t, dur = 1.6;
        while (_t - t0 < dur)                                                         // scroll through the badges
        {
            grid.ScrollOffset = (int)(target * Ease((_t - t0) / dur)); Application.DoEvents();
            if (_dialog != null) _dialog.Dispose();
            _dialog = GrabClient(pd);
            Frame();
        }
        Hold(0.7);
        _dialog.Dispose(); _dialog = null; pd.Close(); pd.Dispose();
        Grab();
        _confetti = new ConfettiForm(new Rectangle(-30000, -30000, _base.Width, _base.Height), 11, "classic", GamePaint.Xp);
        // announce what this data really is: the level the header shows, and the locked badge closest to unlocking,
        // worded the way the game words them (CoreGame.cs)
        GameState gs = _svc.GetGame();
        Badge next = null;
        foreach (Badge b in gs.Badges)
            if (!b.Earned && !b.Secret && !b.NoDate && !b.Input && (next == null || b.Fraction > next.Fraction)) next = b;
        List<GameEvent> news = new List<GameEvent> { new GameEvent { Kind = "level", Level = gs.Level, Title = "Level up! You're level " + gs.Level } };
        if (next != null)
            news.Add(new GameEvent { Kind = "badge", Tier = next.Tier, Title = "Badge unlocked: " + next.Name + " (" + next.TierName + ")", Text = next.Text + ". +" + Game.Num(next.Xp) + " XP" });
        _confetti.SetNews(news);
        IntPtr h = _confetti.Handle;
        _cursor = new PointF(_base.Width * 0.86f, _base.Height * 0.9f);
        double c0 = _t;
        while (_t - c0 < 3.2) { _confetti.Step(); _confetti.Step(); Frame(); }       // two 16 ms steps per 33 ms frame
        _confetti.Dispose(); _confetti = null;
        Hold(0.5);
    }

    static object Field(object o, string name)
    {
        return o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(o);
    }

    static PointF Seg(Segmented s, int i)
    {
        var rects = (List<Rectangle>)Field(s, "_rects");
        Rectangle r = rects[i];
        return ToClient(s, new Point(r.Left + r.Width / 2, r.Top + r.Height / 2));
    }

    static PointF Row(string exe)
    {
        foreach (ListViewItem it in _f.ListControl.Items)
        {
            var row = it.Tag as AppRow;
            if (row != null && row.Exe == exe) return ToClient(_f.ListControl, new Point(it.Bounds.Left + Theme.Px(150), it.Bounds.Top + it.Bounds.Height / 2));
        }
        return new PointF(_base.Width / 2f, _base.Height * 0.75f);
    }

    static PointF Level()
    {
        Rectangle z = _f.GameStrip.LevelZone;
        return ToClient(_f.GameStrip, new Point(z.Left + z.Width / 2, z.Top + z.Height / 2));
    }

    static PointF ToClient(Control c, Point p) { return _f.PointToClient(c.PointToScreen(p)); }

    static double Ease(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }

    static void Hold(double seconds) { double end = _t + seconds; while (_t < end - 1e-9) Frame(); }

    static void MoveTo(PointF to, double seconds)
    {
        PointF from = _cursor;
        double t0 = _t;
        while (_t - t0 < seconds - 1e-9)
        {
            double k = Ease((_t - t0 + 1.0 / Fps) / seconds);
            _cursor = new PointF((float)(from.X + (to.X - from.X) * k), (float)(from.Y + (to.Y - from.Y) * k));
            Frame();
        }
        _cursor = to;
    }

    static void Click(Action act)
    {
        _clickAt = _t;
        Frame(); Frame();                       // the press shows before the window changes
        act();
        Application.DoEvents();
        Grab();
    }

    // ------------------------------------------------------------------ drawing
    static void Grab()
    {
        if (_base != null) _base.Dispose();
        _base = GrabClient(_f);
    }

    /// <summary>The form's client area as drawn now (DrawToBitmap draws the whole window, frame included).</summary>
    static Bitmap GrabClient(Form f)
    {
        using (var whole = new Bitmap(f.Width, f.Height))
        {
            f.DrawToBitmap(whole, new Rectangle(0, 0, f.Width, f.Height));
            Point c = f.PointToScreen(Point.Empty);
            var r = new Rectangle(c.X - f.Left, c.Y - f.Top, f.ClientSize.Width, f.ClientSize.Height);
            return whole.Clone(r, PixelFormat.Format32bppArgb);
        }
    }

    static void Frame()
    {
        using (var bmp = new Bitmap(_w, _h, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                using (var bg = new LinearGradientBrush(new Rectangle(0, 0, _w, _h),
                           Theme.Dark ? Color.FromArgb(32, 44, 66) : Color.FromArgb(198, 214, 236),
                           Theme.Dark ? Color.FromArgb(12, 16, 26) : Color.FromArgb(150, 170, 205), 60f))
                    g.FillRectangle(bg, 0, 0, _w, _h);
                var win = new Rectangle(_margin, _margin, _base.Width, _base.Height + _titleH);
                Window(g, win, _base, "Time Tracker", true);
                Point client = new Point(win.Left, win.Top + _titleH);
                if (_confetti != null)
                    using (var cb = new Bitmap(_base.Width, _base.Height))
                    using (var ia = new ImageAttributes())
                    {
                        _confetti.DrawToBitmap(cb, new Rectangle(0, 0, cb.Width, cb.Height));
                        ia.SetColorKey(_confetti.TransparencyKey, _confetti.TransparencyKey);
                        g.DrawImage(cb, new Rectangle(client, cb.Size), 0, 0, cb.Width, cb.Height, GraphicsUnit.Pixel, ia);
                    }
                if (_dialog != null)
                {
                    using (var dim = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(dim, client.X, client.Y, _base.Width, _base.Height);
                    var d = new Rectangle(win.Left + (win.Width - _dialog.Width) / 2, win.Top + Theme.Px(70), _dialog.Width, _dialog.Height + _titleH);
                    Window(g, d, _dialog, _dialogTitle, false);
                }
                Pointer(g, new PointF(client.X + _cursor.X, client.Y + _cursor.Y));
            }
            Emit(bmp);
        }
        _t += 1.0 / Fps;
    }

    /// <summary>A window in the Windows 11 style: rounded corners, a soft shadow and a plain title bar.</summary>
    static void Window(Graphics g, Rectangle r, Bitmap content, string title, bool main)
    {
        float rad = Theme.Px(9);
        for (int i = 6; i >= 1; i--)
        {
            var sr = new RectangleF(r.X - i * 2, r.Y - i * 2 + Theme.Px(6), r.Width + i * 4, r.Height + i * 4);
            using (GraphicsPath sp = HeroPanel.Rounded(sr, rad + i * 2))
            using (var sb = new SolidBrush(Color.FromArgb(14, 0, 0, 0))) g.FillPath(sb, sp);
        }
        using (GraphicsPath p = HeroPanel.Rounded(new RectangleF(r.X, r.Y, r.Width, r.Height), rad))
        {
            GraphicsState st = g.Save();
            g.SetClip(p);
            Color bar = Theme.Dark ? Theme.Blend(Color.White, Theme.Bg, 0.05) : Theme.Blend(Color.Black, Theme.Bg, 0.03);
            using (var b = new SolidBrush(bar)) g.FillRectangle(b, r.X, r.Y, r.Width, _titleH);
            g.DrawImage(content, r.X, r.Y + _titleH, content.Width, content.Height);
            g.Restore(st);
            using (var pen = new Pen(Theme.Dark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(60, 0, 0, 0))) g.DrawPath(pen, p);
        }
        int ix = r.X + Theme.Px(12), isz = Theme.Px(16), mid = r.Y + _titleH / 2;
        if (main) using (Icon ic = AppIcon.Make(isz)) g.DrawIcon(ic, new Rectangle(ix, mid - isz / 2, isz, isz));
        TextRenderer.DrawText(g, title, Theme.Small, new Point(main ? ix + isz + Theme.Px(8) : ix, mid - Theme.Small.Height / 2), Theme.Fg);
        using (var glyph = new Font("Segoe MDL2 Assets", Theme.Px(10), GraphicsUnit.Pixel))
        {
            string[] buttons = main ? new[] { "", "", "" } : new[] { "" };
            int bw = Theme.Px(46);
            for (int i = 0; i < buttons.Length; i++)
            {
                var br = new Rectangle(r.Right - (buttons.Length - i) * bw, r.Y, bw, _titleH);
                TextRenderer.DrawText(g, buttons[i], glyph, br, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }

    /// <summary>The arrow pointer, with a ring that grows and fades for a moment after a click.</summary>
    static void Pointer(Graphics g, PointF p)
    {
        double since = _t - _clickAt;
        if (_clickAt >= 0 && since < 0.45)
        {
            float k = (float)(since / 0.45), rr = Theme.Px(8) + Theme.Px(22) * k;
            using (var pen = new Pen(Color.FromArgb((int)(200 * (1 - k)), 255, 255, 255), Theme.Px(3)))
                g.DrawEllipse(pen, p.X - rr, p.Y - rr, rr * 2, rr * 2);
            using (var b = new SolidBrush(Color.FromArgb((int)(90 * (1 - k)), 90, 160, 255)))
                g.FillEllipse(b, p.X - rr, p.Y - rr, rr * 2, rr * 2);
        }
        float s = Theme.S * 1.1f * (_clickAt >= 0 && since < 0.12 ? 0.88f : 1f);
        PointF[] arrow =
        {
            new PointF(0, 0), new PointF(0, 17), new PointF(4.2f, 13.2f), new PointF(7.1f, 19.6f), new PointF(9.8f, 18.4f),
            new PointF(7.0f, 12.2f), new PointF(12.4f, 12.2f)
        };
        for (int i = 0; i < arrow.Length; i++) arrow[i] = new PointF(p.X + arrow[i].X * s, p.Y + arrow[i].Y * s);
        using (var shadow = new SolidBrush(Color.FromArgb(60, 0, 0, 0)))
        {
            var sh = new PointF[arrow.Length];
            for (int i = 0; i < arrow.Length; i++) sh[i] = new PointF(arrow[i].X + s, arrow[i].Y + 1.5f * s);
            g.FillPolygon(shadow, sh);
        }
        g.FillPolygon(Brushes.White, arrow);
        using (var pen = new Pen(Color.Black, Math.Max(1f, s * 1.1f)) { LineJoin = LineJoin.Round }) g.DrawPolygon(pen, arrow);
    }

    // ------------------------------------------------------------------ output
    static void Open(string outDir, string ffmpeg)
    {
        if (ffmpeg == null)
        {
            _framesDir = Path.Combine(outDir, "frames");
            if (Directory.Exists(_framesDir)) Directory.Delete(_framesDir, true);
            Directory.CreateDirectory(_framesDir);
            return;
        }
        string mp4 = Path.Combine(outDir, "TimeTracker-demo.mp4");
        var psi = new ProcessStartInfo(ffmpeg,
            "-y -loglevel error -f rawvideo -pix_fmt bgra -s " + _w + "x" + _h + " -r " + Fps + " -i - " +
            "-c:v libx264 -preset slow -crf 20 -pix_fmt yuv420p -movflags +faststart \"" + mp4 + "\"")
        { UseShellExecute = false, RedirectStandardInput = true };
        // .NET Framework wraps a redirected stdin in a StreamWriter with the console's encoding and flushes it at once:
        // with UTF-8 that writes a 3-byte BOM first, which shifts every pixel of the raw frames
        try { Console.InputEncoding = new System.Text.UTF8Encoding(false); } catch { }
        _ffmpeg = Process.Start(psi);
        _pipe = _ffmpeg.StandardInput.BaseStream;
    }

    static void Emit(Bitmap bmp)
    {
        if (_pipe == null) { bmp.Save(Path.Combine(_framesDir, "f" + _frames.ToString("0000") + ".png"), ImageFormat.Png); _frames++; return; }
        BitmapData d = bmp.LockBits(new Rectangle(0, 0, _w, _h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[_w * 4];
            for (int y = 0; y < _h; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), row, 0, row.Length);
                _pipe.Write(row, 0, row.Length);
            }
        }
        finally { bmp.UnlockBits(d); }
        _frames++;
    }

    static void Close()
    {
        if (_pipe == null) return;
        _pipe.Close();
        _ffmpeg.WaitForExit();
        if (_ffmpeg.ExitCode != 0) throw new Exception("ffmpeg failed (exit " + _ffmpeg.ExitCode + ")");
    }

    // ------------------------------------------------------------------ made-up history
    /// <summary>About five months of a believable mix: workdays of coding, mail and meetings, evenings and weekends
    /// of games, music and chat, with websites, documents, focus sessions and typing, and a today up to now.</summary>
    static void DemoData(UsageStore st, DateTime today, DateTime now)
    {
        string sep = UsageStore.Sep.ToString();
        string[][] apps =
        {
            new[] { "code.exe", "Visual Studio Code", "Work" }, new[] { "excel.exe", "Excel", "Work" }, new[] { "outlook.exe", "Outlook", "Work" },
            new[] { "teams.exe", "Teams", "Work" }, new[] { "chrome.exe", "Google Chrome", "Browsing" }, new[] { "discord.exe", "Discord", "Social" },
            new[] { "spotify.exe", "Spotify", "Entertainment" }, new[] { "vlc.exe", "VLC", "Entertainment" }, new[] { "starfall.exe", "Starfall Odyssey", "Games" },
            new[] { "kartrush.exe", "Kart Rush", "Games" }, new[] { "explorer.exe", "File Explorer", "System" }, new[] { "notion.exe", "Notion", "Work" }
        };
        foreach (string[] a in apps) { st.UpsertApp(a[0], null, a[1]); st.SetCategory(a[0], a[2]); }
        string[] sites = { "GitHub", "Stack Overflow", "YouTube", "Reddit", "Gmail", "Wikipedia", "Google Docs", "Twitch", "MDN Web Docs", "Weather" };
        string[] docs = { "Program.cs", "MainForm.cs", "README.md", "Budget 2026.xlsx" };
        var rnd = new Random(42);
        for (int back = 150; back >= 0; back--)
        {
            DateTime day = today.AddDays(-back);
            string d = Fmt.Iso(day);
            bool weekend = day.DayOfWeek == DayOfWeek.Saturday || day.DayOfWeek == DayOfWeek.Sunday;
            if (rnd.Next(30) == 0 && back > 0) continue;                       // the odd day off the PC
            int lastHour = back == 0 ? Math.Max(9, now.Hour) : 24;
            var plan = new List<KeyValuePair<int, string>>();
            if (!weekend)
            {
                int start = 8 + rnd.Next(2);
                for (int h = start; h < start + 8; h++)
                    plan.Add(new KeyValuePair<int, string>(h, h == start ? "outlook.exe" : h == start + 4 ? "teams.exe" : h % 3 == 0 ? "excel.exe" : rnd.Next(5) == 0 ? "notion.exe" : "code.exe"));
                plan.Add(new KeyValuePair<int, string>(12, "chrome.exe"));
            }
            else for (int h = 11; h < 15; h++) plan.Add(new KeyValuePair<int, string>(h, rnd.Next(3) == 0 ? "chrome.exe" : "vlc.exe"));
            for (int h = 19; h < (weekend ? 24 : 22); h++) plan.Add(new KeyValuePair<int, string>(h, rnd.Next(3) == 0 ? "kartrush.exe" : "starfall.exe"));
            plan.Add(new KeyValuePair<int, string>(18, "discord.exe"));
            plan.Add(new KeyValuePair<int, string>(17, "spotify.exe"));
            if (rnd.Next(4) == 0) plan.Add(new KeyValuePair<int, string>(0, "starfall.exe"));   // a late night (still "yesterday" until 4 AM)
            foreach (var kv in plan)
            {
                int h = kv.Key;
                if (back == 0 && (h > lastHour || (h < 4 && now.Hour >= 4))) continue;
                double secs = kv.Value == "code.exe" ? 2400 + rnd.Next(1100) : 900 + rnd.Next(2400);
                if (back == 0 && h == lastHour) secs = Math.Min(secs, Math.Max(60, now.Minute * 60));
                st.AddUsage(d, h, kv.Value, "", secs);
                double s0 = (h < 4 ? h + 24 : h) * 3600 + rnd.Next(300);
                st.AddSegment(d, kv.Value, s0, s0 + secs);
                if (h >= 9 && h < 17 && kv.Value == "code.exe") st.AddUsage(d, h, "explorer.exe", "", 60 + rnd.Next(240));
            }
            for (int i = 0; i < sites.Length; i++) if (rnd.Next(3) > 0) st.AddStat(d, "site" + sep + "chrome.exe" + sep + sites[i], 120 + rnd.Next(900) * (sites.Length - i) / sites.Length);
            if (!weekend) for (int i = 0; i < 3; i++) st.AddStat(d, "doc" + sep + "code.exe" + sep + docs[i], 600 + rnd.Next(3000));
            st.AddStat(d, "in.keys", 6000 + rnd.Next(9000));
            st.AddStat(d, "in.clicks", 1500 + rnd.Next(2500));
            if (!weekend && rnd.Next(3) == 0 && back > 0)
                st.AddFocus(new FocusRecord { Start = day.AddHours(10), Minutes = 50, Focused = 2900, Distracted = 100, Completed = true });
        }
    }
}
