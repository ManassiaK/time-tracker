using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TimeTracker;

// The loader (src\StoreLoad.cs) against the plain loops it replaced.
static partial class T
{
    /// <summary>The usage, timeline and stats files of a folder, read the way every build before StoreLoad.cs read them:
    /// line by line, Split, TryParse. Returns what UsageStore.Lines() gives for the same data. Keep it as it is: it says
    /// which lines count.</summary>
    static List<string> ReferenceLines(string dir, out string writeDay)
    {
        var days = new SortedDictionary<string, Dictionary<RowKey, double>>(StringComparer.Ordinal);
        var segments = new SortedDictionary<string, List<Segment>>(StringComparer.Ordinal);
        var stats = new SortedDictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
        writeDay = null;

        foreach (string file in Directory.GetFiles(dir, "sessions-*.tsv"))
        {
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                DateTime d; double a, b;
                if (p.Length < 4 || p[0].Length != 10 || !Fmt.TryParseDay(p[0], out d)) continue;
                if (!double.TryParse(p[1], NumberStyles.Float, Fmt.Inv, out a) || !double.TryParse(p[2], NumberStyles.Float, Fmt.Inv, out b)) continue;
                if (a < 0 || b <= a || b > 31 * 3600 || p[3].Length == 0) continue;
                List<Segment> list;
                if (!segments.TryGetValue(p[0], out list)) { list = new List<Segment>(); segments[p[0]] = list; }
                list.Add(new Segment { Exe = p[3], Start = a, End = b, Cat = p.Length > 4 && p[4].Length > 0 ? p[4] : null });
            }
        }
        foreach (var l in segments.Values) l.Sort((x, y) => x.Start.CompareTo(y.Start));

        foreach (string file in Directory.GetFiles(dir, "usage-*.tsv"))
        {
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p.Length < 5) continue;
                DateTime d; int hour; double secs;
                if (!Fmt.TryParseDay(p[0], out d) || p[0].Length != 10) continue;
                if (!int.TryParse(p[1], NumberStyles.Integer, Fmt.Inv, out hour) || hour < 0 || hour > 23) continue;
                if (!double.TryParse(p[4], NumberStyles.Float, Fmt.Inv, out secs)
                    || double.IsNaN(secs) || double.IsInfinity(secs) || secs <= 0 || secs > 86400) continue;
                Dictionary<RowKey, double> rows;
                if (!days.TryGetValue(p[0], out rows)) { rows = new Dictionary<RowKey, double>(); days[p[0]] = rows; }
                var key = new RowKey(hour, p[2], p[3], p.Length > 5 ? p[5] : "");
                double cur;
                rows.TryGetValue(key, out cur);
                rows[key] = cur + secs;
                writeDay = p[0];
            }
        }

        foreach (string file in Directory.GetFiles(dir, "stats-*.tsv"))
        {
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                DateTime d; double v;
                if (p.Length < 3 || p[0].Length != 10 || !Fmt.TryParseDay(p[0], out d) || p[1].Length == 0) continue;
                if (!double.TryParse(p[2], NumberStyles.Float, Fmt.Inv, out v) || double.IsNaN(v) || double.IsInfinity(v) || v <= 0 || v > 1e9) continue;
                Dictionary<string, double> day;
                if (!stats.TryGetValue(p[0], out day)) { day = new Dictionary<string, double>(StringComparer.Ordinal); stats[p[0]] = day; }
                double cur;
                day.TryGetValue(p[1], out cur);
                day[p[1]] = cur + v;
                writeDay = p[0];
            }
        }

        var lines = new List<string>();
        foreach (var day in days)
            foreach (var kv in day.Value)
                lines.Add("usage\t" + day.Key + "\t" + kv.Key.Hour.ToString(Fmt.Inv) + "\t" + kv.Key.Exe + "\t" + kv.Key.Title + "\t" + kv.Key.Cat + "\t" + kv.Value.ToString("R", Fmt.Inv));
        foreach (var day in segments)
            foreach (Segment g in day.Value)
                lines.Add("timeline\t" + day.Key + "\t" + g.Start.ToString("R", Fmt.Inv) + "\t" + g.End.ToString("R", Fmt.Inv) + "\t" + g.Exe + "\t" + g.Cat);
        foreach (var day in stats)
            foreach (var kv in day.Value)
                lines.Add("stat\t" + day.Key + "\t" + kv.Key + "\t" + kv.Value.ToString("R", Fmt.Inv));
        return lines;
    }

    /// <summary>One check: the same lines in the same order. A failure names the first line that differs.</summary>
    static void SameLines(List<string> expected, List<string> actual, string what)
    {
        int n = Math.Min(expected.Count, actual.Count);
        for (int i = 0; i < n; i++)
            if (expected[i] != actual[i])
            {
                string e = expected[i], a = actual[i];
                Check(false, what + ": line " + i + " differs, expected [" + (e.Length > 200 ? e.Substring(0, 200) : e) + "] got [" + (a.Length > 200 ? a.Substring(0, 200) : a) + "]");
                return;
            }
        Check(expected.Count == actual.Count, what + " (expected " + expected.Count + " lines, got " + actual.Count + ")");
    }

    /// <summary>The store's loader and the plain loops read a folder into the same data.</summary>
    static int LoadsTheSame(string dir, string what)
    {
        string writeDay;
        List<string> expected = ReferenceLines(dir, out writeDay);
        var st = new UsageStore(dir, int.MaxValue);   // everything in memory: old titles left on disk are TestTitlesOnDisk's
        SameLines(expected, st.Lines(), "loader: " + what);
        Eq(writeDay, st.WriteDay, "loader: " + what + ", the day last written");
        return expected.Count;
    }

    static void TestLoader()
    {
        // 1. the pinned sample files (only the three kinds the loader reads, so nothing else touches the data)
        string source = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
        string samples = Path.Combine(Path.Combine(source, "tests"), "samples");
        if (Directory.Exists(samples))
        {
            string sd = NewDir();
            foreach (string f in Directory.GetFiles(samples))
            {
                string n = Path.GetFileName(f);
                if (n.StartsWith("usage-") || n.StartsWith("sessions-") || n.StartsWith("stats-")) File.Copy(f, Path.Combine(sd, n));
            }
            Check(LoadsTheSame(sd, "the sample files") >= 15, "loader: the sample files hold what they did");
        }
        else Console.WriteLine("(sample files not found next to the tests: skipped)");

        // 2. lines no build writes: every one must count, or not, exactly as before
        string od = NewDir();
        string sep = UsageStore.Sep.ToString();
        File.WriteAllText(Path.Combine(od, "usage-2026-11.tsv"),
            "2026-11-01\t10\tcode.exe\t\t60\n" +
            "garbage line\n\n\t\t\t\t\n" +
            "2026-11-01\t99\tcode.exe\t\t60\n" +
            "2026-11-01\t10\tcode.exe\t\tNaN\n" +
            "2026-11-01\t10\tcode.exe\t\tInfinity\n" +
            "2026-11-01\t10\tcode.exe\t\t-Infinity\n" +
            "2026-11-01\t10\tcode.exe\t\t-5\n" +
            "2026-13-45\t10\tcode.exe\t\t60\n" +
            "2026-11-02\t10\t\t\t60\n" +
            "2026-11-02\t10\tcode.exe\t\t1e308\n" +
            "2026-11-03\t5\tcode.exe\t" + new string('x', 100000) + "\t60\n" +
            "2026-11-04\t+9\tcode.exe\tplus hour\t60\n" +
            "2026-11-04\t 9 \tcode.exe\tspaced hour\t60\n" +
            "2026-11-04\t09\tcode.exe\ttwo digits\t60\n" +
            "2026-11-04\t009\tcode.exe\tthree digits\t60\n" +
            "2026-11-04\t24\tcode.exe\thour 24\t60\n" +
            "2026-11-04\t-1\tcode.exe\thour -1\t60\n" +
            "2026-11-04\t9.0\tcode.exe\thour 9.0\t60\n" +
            "2026-11-04\t\tcode.exe\tno hour\t60\n" +
            "2026-11-04\t9\tcode.exe\tscientific\t1e2\n" +
            "2026-11-04\t9\tcode.exe\tspaced\t 60 \n" +
            "2026-11-04\t9\tcode.exe\ta dot\t.\n" +
            "2026-11-04\t9\tcode.exe\tdot after\t5.\n" +
            "2026-11-04\t9\tcode.exe\tdot before\t.5\n" +
            "2026-11-04\t9\tcode.exe\ttwo dots\t1.2.3\n" +
            "2026-11-04\t9\tcode.exe\tfour decimals\t1.2345\n" +
            "2026-11-04\t9\tcode.exe\tmany digits\t12345.67890123456789\n" +
            "2026-11-04\t9\tcode.exe\tzeros in front\t000000000000000000060\n" +
            "2026-11-04\t9\tcode.exe\tplus\t+30\n" +
            "2026-11-04\t9\tcode.exe\tcomma\t1,5\n" +
            "2026-11-04\t9\tcode.exe\tno number\t\n" +
            "2026-11-04\t9\tcode.exe\tthe most\t86400\n" +
            "2026-11-04\t9\tcode.exe\tover the most\t86400.001\n" +
            "2026-11-04\t9\tcode.exe\tthree decimals\t0.125\n" +
            "2026-11-04\t9\tcode.exe\ttenths\t1234.1\n" +
            "2026-11-04\t9\tcode.exe\tseven fields\t60\tWork\textra\n" +
            "2026-11-04\t9\tcode.exe\tan empty category\t60\t\n" +
            "2026-11-04\t9\tcode.exe\ttwice\t0.1\n" +
            "2026-11-04\t9\tcode.exe\ttwice\t0.2\n" +
            "2026-11-04\t9\tcode.exe\tWindows line end\t60\r\n" +
            " 2026-11-5\t9\tcode.exe\ta day with a space\t60\n" +
            "2026-11-5\t9\tcode.exe\ta short day\t60\n" +
            "2026-11-050\t9\tcode.exe\ta long day\t60\n" +
            "2026-11-04\t9\tcode.exe\n" +
            "2026-11-04\t9\tcöde.exe\théllo ✓ " + sep + " 日本\t60\n" +
            "2026-11-01\t10\tcode.exe\tthe first day again\t30\n" +
            "2026-11-06\t7\tlast.exe\tno line end\t15");
        File.WriteAllText(Path.Combine(od, "usage-2026-11-more.tsv"),      // a second file with the same days, and another month's
            "2026-11-04\t9\tcode.exe\ttwice\t0.4\n" +
            "2026-11-01\t11\tother.exe\t\t45\n" +
            "2027-01-09\t3\tcode.exe\tnext year\t20\n", new UTF8Encoding(true));   // and a byte order mark
        File.WriteAllText(Path.Combine(od, "usage-2026-12.tsv"), "");
        File.WriteAllText(Path.Combine(od, "sessions-2026-11.tsv"),
            "2026-11-01\t100\t50\tcode.exe\n" +
            "2026-11-01\tx\ty\tz\n" +
            "2026-11-01\t10\t20\n" +
            "2026-11-01\t300\t400\tcode.exe\n" +
            "2026-11-01\t10\t20\tchrome.exe\tWork\n" +
            "2026-11-01\t10\t30\tcode.exe\tWork\textra\n" +
            "2026-11-01\t10\t25\tgame.exe\t\n" +
            "2026-11-01\t10.5\t20.25\tcode.exe\n" +
            "2026-11-01\t1e1\t2e1\tcode.exe\n" +
            "2026-11-01\tNaN\t50\tcode.exe\n" +
            "2026-11-01\t50\tNaN\tcode.exe\n" +
            "2026-11-01\t-1\t50\tcode.exe\n" +
            "2026-11-01\t.\t50\tcode.exe\n" +
            "2026-11-01\t0\t111600\tcode.exe\n" +
            "2026-11-01\t0\t111600.1\tcode.exe\n" +
            "2026-11-01\t5\t6\t\n" +
            "2026-11-02\t90000\t93600\tlate.exe\r\n" +
            "2026-11-31\t10\t20\tcode.exe\n" +
            "2026-11-01\t7\t8\tback.exe\n");
        File.WriteAllText(Path.Combine(od, "stats-2026-11.tsv"),
            "2026-11-01\tin.keys\t5\n" +
            "2026-11-01\tin.keys\t7.5\n" +
            "2026-11-01\t\t5\n" +
            "2026-11-01\tsite" + sep + "chrome.exe" + sep + "github.com\t1800\n" +
            "2026-11-01\tmost\t1e9\n" +
            "2026-11-01\tover the most\t1000000000.1\n" +
            "2026-11-01\tzero\t0\n" +
            "2026-11-01\tminus\t-1\n" +
            "2026-11-01\tnan\tNaN\n" +
            "2026-11-01\tspaced\t 7 \n" +
            "2026-11-01\tfour fields\t3\textra\n" +
            "2026-11-01\tno value\n" +
            "2026-11-02\ton\t40000.125\n" +
            "2026-11-01\tback\t2\n");
        File.WriteAllBytes(Path.Combine(od, "stats-2026-12.tsv"), new byte[] { 0xFF, 0xFE, 0x00, 0x41, 0x09, 0x42, 0x0A, 0xC3, 0x28 });
        File.WriteAllBytes(Path.Combine(od, "sessions-2026-12.tsv"), new byte[] { 0x32, 0x30, 0xC3, 0x28, 0x09, 0xFF, 0x0A });
        Check(LoadsTheSame(od, "odd lines") >= 30, "loader: the odd lines still give data");
        var odd = new UsageStore(od);
        Eq(6, odd.DayCount, "loader: days with usage, none for a line that didn't count");
        Near(0.7, odd.Titles("code.exe", "2026-11-04", "2026-11-04", 100).Find(t => t.Title == "twice").Seconds, "loader: a row in two lines and two files adds up");

        // 3. a made-up year and a bit: enough files for every worker, written by the store itself
        string yd = NewDir();
        var w = new UsageStore(yd);
        var rnd = new Random(7);
        string[] exes = { "code.exe", "chrome.exe", "game.exe", "mail.exe", "notes.exe" };
        for (DateTime d = new DateTime(2025, 1, 1); d < new DateTime(2026, 3, 1); d = d.AddDays(1))
        {
            string day = Fmt.Iso(d);
            double at = 8 * 3600;
            for (int i = 0; i < 24; i++)
            {
                string exe = exes[rnd.Next(exes.Length)];
                w.AddUsage(day, 8 + rnd.Next(14), exe, "window " + rnd.Next(40), rnd.Next(5) == 0 ? "Work" : "", 10 + rnd.Next(900) + rnd.Next(1000) / 1000.0);
                double len = 30 + rnd.Next(600) + rnd.Next(10) / 10.0;
                w.AddSegment(day, exe, rnd.Next(6) == 0 ? "Work" : null, at, at + len);
                at += len + 5 + rnd.Next(60);
                w.AddStat(day, "site" + sep + exe + sep + "site" + rnd.Next(30), 1 + rnd.Next(600));
            }
            w.AddStat(day, "on", 30000 + rnd.Next(20000));
            w.AddStat(day, "in.keys", 1 + rnd.Next(20000));
        }
        w.Save();
        int lines = LoadsTheSame(yd, "a made-up year");
        Check(lines > 20000, "loader: the made-up year is all there (" + lines + " lines)");

        // 4. a file that can't be read stops the start with its own error, not a wrapped one
        Exception err = null;
        using (new FileStream(Path.Combine(yd, "usage-2025-06.tsv"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try { new UsageStore(yd); } catch (Exception ex) { err = ex; }
        }
        if (Path.DirectorySeparatorChar == '\\') Check(err is IOException, "loader: a locked file gives its own error (" + (err == null ? "none" : err.GetType().Name) + ")");
        else Check(!(err is AggregateException), "loader: an error is never a wrapped one");
    }
}
