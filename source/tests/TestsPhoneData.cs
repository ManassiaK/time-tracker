using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using TimeTracker;

/// <summary>
/// The made-up history behind the phone view's shared fixtures (phone\fixtures), and those files' text: every blob's plain JSON,
/// expected.json (this program's own answers for that data, which the phone's page must give too) and the QR codes.
/// tools\phone.cs writes them to disk and TestPhoneFixtures compares them, so the two can't drift apart. Every answer comes from
/// the app's own code: no rule is told a second time here. What they must hold: docs/phone/PLAN-DESKTOP.md, step 2.
/// </summary>
public static class PhoneData
{
    /// <summary>Wednesday 23 December 2026, 16:05:11 on a PC an hour ahead of UTC, whose day starts at 4 AM.</summary>
    public static readonly DateTime Today = new DateTime(2026, 12, 23), Now = Today.AddSeconds(16 * 3600 + 5 * 60 + 11);
    public const int Offset = 60;
    public const string User = "robin";

    // key, token and pair.link of docs/phone/reference/vectors.json (TestPhoneFixtures compares them)
    public const string Key = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8", Token = "ICEiIyQlJicoKSorLC0uLzAxMjM0NTY3ODk6Ozw9Pj8";
    public const string Link = "https://manassiak.github.io/time-tracker/app/#p=QEFCQ0RFRkdISUpLTE1OTw";

    const string NoTimeline = "2026-09-12", ShortOn = "2026-12-13";   // rows but no timeline; the PC-on time only just began

    /// <summary>Days on which the clocks change somewhere (October has no data anyway). A badge is about using the PC on such a
    /// day, by the time zone Windows is set to: with data on one, the game would come out differently from PC to PC.</summary>
    const string ClocksChange = "2026-09-05 2026-09-06 2026-09-20 2026-09-27 2026-11-01";

    // ---------------------------------------------------------------- the history
    /// <summary>Made-up numbers that are the same on every machine and .NET. Each day has its own, so a change to one day leaves the
    /// others as they are. Seed: any number whose history has every case PhoneHistoryHolds asks for.</summary>
    sealed class Dice
    {
        uint _x;
        public Dice(DateTime day) { _x = Seed * 1000 + (uint)day.DayOfYear; for (int i = 0; i < 8; i++) Next(1); }
        public int Next(int n) { _x ^= _x << 13; _x ^= _x >> 17; _x ^= _x << 5; return (int)(_x % (uint)n); }
        /// <summary>So many minutes, a to b, with more decimals than the files keep.</summary>
        public double Minutes(int a, int b) { return (a + Next(b - a)) * 60 + Next(60000000) / 1000000.0; }
        public bool OneIn(int n) { return Next(n) == 0; }
    }

    /// <summary>Writes a day as the tracker would: one thing after the other, split at the full hours.</summary>
    sealed class Pen
    {
        readonly UsageStore _st; readonly string _day; readonly bool _timeline;
        public double T;   // seconds after the day's midnight
        public Pen(UsageStore st, string day, double start) { _st = st; _day = day; _timeline = day != NoTimeline; T = start; }

        public Pen Use(string exe, double seconds, string title = "", string site = null, string cat = null)
        {
            if (_timeline) _st.AddSegment(_day, exe, cat, T, T + seconds);
            while (seconds > 1e-6)
            {
                int h = (int)(T / 3600);
                double part = Math.Min(seconds, (h + 1) * 3600.0 - T);
                _st.AddUsage(_day, h % 24, exe, title, cat ?? "", part);
                if (site != null) _st.AddStat(_day, StatKeys.Of(StatKeys.Site, exe, site), part);
                T += part; seconds -= part;
            }
            return this;
        }
        public Pen Break(double seconds) { T += seconds; return this; }
        public Pen At(double hour) { T = Math.Max(T, hour * 3600); return this; }
    }

    const uint Seed = 10049;

    public static void Fill(UsageStore st)
    {
        st.EditSettings(s => { s.QuestsFrom = "2026-08-20"; s.InputStats = false; s.TrackTitles = true; });
        App(st, "code.exe", "Code", @"C:\Program Files\Code\code.exe", null);
        App(st, "chrome.exe", "Google Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe", null);
        App(st, "msedge.exe", "Microsoft Edge", @"C:\Program Files\Microsoft\Edge\Application\msedge.exe", null);
        App(st, "excel.exe", "Excel", @"C:\Program Files\Office\excel.exe", null);
        App(st, "discord.exe", "Discord", @"C:\Program Files\Discord\discord.exe", null);
        App(st, "spotify.exe", "Spotify", @"C:\Program Files\Spotify\spotify.exe", null);
        App(st, "steam.exe", "Steam", @"C:\Program Files\Steam\steam.exe", null);
        App(st, "starminer.exe", "Star Miner", @"D:\Star Miner\starminer.exe", "Games");
        App(st, "tidepool.exe", "Tidepool", @"D:\SteamLibrary\steamapps\common\Tidepool\tidepool.exe", null);
        App(st, "notebook.exe", "Notebook", @"C:\Program Files\Notebook\notebook.exe", "Work");
        App(st, "orchard.exe", "Orchard Planner for Small Gardens, Home Edition", @"C:\Program Files\Orchard\orchard.exe", "Garden");
        App(st, "cafe.exe", "Caf\u00e9 \"Nord\" Radio", @"C:\Program Files\Cafe\cafe.exe", "Entertainment");
        App(st, "calculatorapp.exe", "Calculator", @"C:\Windows\calculatorapp.exe", null);
        App(st, "backdrop.exe", "Backdrop", @"C:\Program Files\Backdrop\backdrop.exe", null);
        st.SetIgnored("backdrop.exe", true);
        st.SetRules(new List<TitleRule>
        {
            new TitleRule { Contains = "Deep work", Exe = "code.exe", Category = "Deep work" },
            new TitleRule { Contains = "Chess", Exe = "chrome.exe", Category = "Games" }
        });
        st.SetLimit(Categories.KeyOf("Games"), 7200);
        st.SetLimit("discord.exe", 300);
        st.SetLimit(SiteKey.Of("YouTube"), 2700);
        st.SetLimit("spotify.exe", 3600, LimitScope.Weekends);

        for (DateTime d = new DateTime(2026, 8, 20); d < Today.AddDays(-1); d = d.AddDays(1))
        {
            if (d.Month == 10 || ClocksChange.Contains(Fmt.Iso(d))) continue;   // a month away: no data at all
            var dice = new Dice(d);
            if (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday) DayOff(st, d, dice);
            else WorkDay(st, d, dice);
        }
        Yesterday(st);
        ThisDay(st);
    }

    static void App(UsageStore st, string exe, string name, string path, string category)
    {
        st.UpsertApp(exe, path, name);
        if (category != null) st.SetCategory(exe, category);
    }

    static readonly string[] Pages = { "GitHub", "Wikipedia", "example.com", "GitHub", "Other sites" };

    static void WorkDay(UsageStore st, DateTime d, Dice dice)
    {
        string day = Fmt.Iso(d);
        double start = 8 * 3600 + dice.Minutes(0, 55);
        var pen = new Pen(st, day, start);
        bool november = d.Month == 11 && d.Day < 24;
        while (pen.T < 11.6 * 3600)
        {
            if (dice.OneIn(3)) pen.Use("code.exe", dice.Minutes(20, 45), "Deep work: outline", null, "Deep work");
            else { pen.Use("code.exe", dice.Minutes(9, 25), "main window"); pen.Use("code.exe", dice.Minutes(7, 20), "settings page"); }
            string page = Pages[dice.Next(Pages.Length)];
            pen.Use("chrome.exe", dice.Minutes(3, 12), page, page);
            if (dice.OneIn(2)) pen.Use("discord.exe", dice.Minutes(1, 6));
        }
        pen.Break(dice.Minutes(35, 70));
        while (pen.T < 15.8 * 3600)
        {
            pen.Use(dice.OneIn(3) ? "excel.exe" : "code.exe", dice.Minutes(18, 40), "table");
            if (d >= new DateTime(2026, 12, 18)) pen.Use("notebook.exe", dice.Minutes(4, 15));
            pen.Use("discord.exe", dice.Minutes(1, 7));
        }
        if (november) pen.Use("code.exe", dice.Minutes(30, 55), "main window");
        if (dice.OneIn(3)) pen.Use("backdrop.exe", dice.Minutes(1, 4));
        pen.At(19 + dice.Next(3) * 0.25);
        Evening(pen, dice);
        if (dice.OneIn(7)) pen.At(24.2).Use("starminer.exe", dice.Minutes(15, 55));   // after midnight: still this day
        st.AddStat(day, StatKeys.On, pen.T - start + dice.Minutes(2, 9));
    }

    static void DayOff(UsageStore st, DateTime d, Dice dice)
    {
        string day = Fmt.Iso(d);
        bool lately = d >= new DateTime(2026, 12, 12);   // the last two weekends: both there, with as much radio (a change of "\u2013")
        if (day != NoTimeline && !lately && dice.OneIn(4)) return;   // nothing at all
        double start = 10 * 3600 + dice.Minutes(0, 50);
        var pen = new Pen(st, day, start);
        pen.Use("chrome.exe", dice.Minutes(10, 30), "Wikipedia", "Wikipedia");
        if (day != ShortOn) pen.Use("orchard.exe", dice.Minutes(20, 80));
        pen.Use("cafe.exe", lately ? 960.1234 + d.Day * 0.4321 : dice.Minutes(8, 25));
        if (d == new DateTime(2026, 12, 12)) pen.Use("calculatorapp.exe", 75.1234);
        if (d == new DateTime(2026, 12, 19)) pen.Use("calculatorapp.exe", 98.7654).Use("notebook.exe", 1260.6543);
        pen.At(14).Use("steam.exe", dice.Minutes(1, 3)).Use("tidepool.exe", dice.Minutes(40, 120));
        pen.Break(dice.Minutes(20, 60));
        Evening(pen, dice);
        st.AddStat(day, StatKeys.On, day == ShortOn ? 42.4242 : pen.T - start + dice.Minutes(2, 9));
    }

    static void Evening(Pen pen, Dice dice)
    {
        if (dice.OneIn(2)) pen.Use(dice.OneIn(2) ? "chrome.exe" : "msedge.exe", dice.Minutes(9, 40), "a video", "YouTube");
        if (dice.OneIn(4)) pen.Use("chrome.exe", dice.Minutes(8, 25), "Chess: a game", "Chess.com", "Games");
        if (dice.OneIn(2)) pen.Use("steam.exe", dice.Minutes(1, 3)).Use("starminer.exe", dice.Minutes(25, 95));
        if (dice.OneIn(3)) pen.Use("spotify.exe", dice.Minutes(4, 18));
    }

    /// <summary>Until 4:05 PM nearly the same total as <see cref="ThisDay"/>: the chip says "About the same as ...".</summary>
    static void Yesterday(UsageStore st)
    {
        var pen = new Pen(st, "2026-12-22", 8 * 3600 + 1260.4321);
        pen.Use("code.exe", 2710.1234, "main window").Use("chrome.exe", 615.3456, "GitHub", "GitHub").Use("code.exe", 1420.7654, "settings page");
        pen.Break(900).Use("excel.exe", 1105.2468, "table").Use("discord.exe", 388.1357);
        pen.At(13).Use("spotify.exe", 905.9876).Use("msedge.exe", 840.2468, "a video", "YouTube").Use("notebook.exe", 1621.3579);
        pen.At(18).Use("starminer.exe", 4210.8765).Use("discord.exe", 655.4321);
        st.AddStat("2026-12-22", StatKeys.On, 30210.9753);
    }

    /// <summary>Halves and quarters of a second only, so that Excel's 1,200.25 of 9,602 is exactly an eighth: 12.5% shows as "12%".</summary>
    static void ThisDay(UsageStore st)
    {
        const string day = "2026-12-23";
        var pen = new Pen(st, day, 8 * 3600 + 730.25);
        pen.Use("code.exe", 1530.25, "Deep work: outline", null, "Deep work").Use("chrome.exe", 610, "GitHub", "GitHub").Use("discord.exe", 420.75);
        pen.Break(1800).Use("code.exe", 1000.25, "main window").Use("chrome.exe", 130.25, "Other sites", "Other sites");
        pen.Break(600).Use("excel.exe", 1200.25, "table").Use("backdrop.exe", 161.75);
        pen.At(13.21).Use("chrome.exe", 480.75, "a video", "YouTube").Use("chrome.exe", 89.75, "example.com", "example.com").Use("notebook.exe", 640);
        pen.Use("chrome.exe", 500.25, "Chess: a game", "Chess.com", "Games").Use("steam.exe", 12.25).Use("starminer.exe", 1450.25);
        pen.T = 56535.5;   // Code until 16:05:10.75
        pen.Use("code.exe", 375, "main window").Use("code.exe", 1000.25, "settings page");
        st.AddStat(day, StatKeys.On, 27060.25);
    }

    // ---------------------------------------------------------------- the service on it
    public static byte[] AppKey() { return PhoneCrypto.AppKey(PhoneCrypto.FromB64Url(Token)); }

    /// <summary>The service at the fixtures' moment, with Code in front.</summary>
    public static Service Open(UsageStore st)
    {
        var tracker = new Tracker(st, () => null, p => null, 1.0);
        tracker.Tick(0, Now, new Sample("code.exe", null, "main window", 0));
        return new Service(st, tracker, () => Today) { Clock = () => Now, PhoneOffsetMinutes = t => Offset, PhoneUserName = User };
    }

    /// <summary>Every blob the PC would have on the relay: name -> plain JSON.</summary>
    public static SortedDictionary<string, string> Blobs(Service svc, byte[] appKey)
    {
        var blobs = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var months = new List<KeyValuePair<string, string>>();
        foreach (string m in svc.PhoneMonths())
        {
            string json = svc.PhoneMonth(m, appKey);
            if (json == null) continue;
            blobs["m-" + m] = json;
            months.Add(new KeyValuePair<string, string>(m, Hash(json)));
        }
        blobs["names"] = svc.PhoneNamesBlob(appKey);
        blobs["head"] = svc.PhoneHead(appKey, Hash(blobs["names"]), months, false);
        return blobs;
    }

    // ---------------------------------------------------------------- made-up icons
    /// <summary>A round icon with a shape in it: as real a PNG as any, written byte by byte so that it is the same everywhere. Some
    /// apps and sites have none.</summary>
    public static PhoneIcon IconOf(string name, bool site)
    {
        int i = Array.IndexOf(Pictured, name);
        if (i < 0) return null;
        int plate = i % 5 == 3 ? 1 : i % 5 == 4 ? 2 : 0;
        int back = plate == 1 ? 0x1B1F23 : plate == 2 ? 0xF7F7F9 : new[] { 0x2F80ED, 0xE2574C, 0x27AE60, 0xF2994A, 0x9B51E0, 0x00A3A3 }[i % 6];
        return new PhoneIcon { Png = Png(back, plate == 2 ? 0xC4CBD4 : plate == 1 ? 0x57606A : 0xFFFFFF, i % 3), Plate = plate };
    }
    static readonly string[] Pictured = { "code.exe", "chrome.exe", "excel.exe", "GitHub", "Wikipedia", "discord.exe", "spotify.exe", "YouTube", "steam.exe", "notebook.exe", "starminer.exe" };

    static byte[] Png(int back, int front, int shape)
    {
        var rows = new MemoryStream();
        for (int y = 0; y < 64; y++)
        {
            rows.WriteByte(0);
            for (int x = 0; x < 64; x += 4)
            {
                int four = 0;
                for (int n = 0; n < 4; n++)
                {
                    int dx = 2 * (x + n) - 63, dy = 2 * y - 63;   // twice the way from the middle
                    bool inside = shape == 0 ? Math.Abs(dx) + Math.Abs(dy) < 34 : shape == 1 ? Math.Max(Math.Abs(dx), Math.Abs(dy)) < 24 : dx * dx + dy * dy < 30 * 30 && dx * dx + dy * dy > 14 * 14;
                    four = four << 2 | (dx * dx + dy * dy > 61 * 61 ? 0 : inside ? 2 : 1);
                }
                rows.WriteByte((byte)four);
            }
        }
        byte[] raw = rows.ToArray();
        uint a = 1, b = 0;
        foreach (byte x in raw) { a = (a + x) % 65521; b = (b + a) % 65521; }
        var data = new MemoryStream();   // not packed: what a packer makes differs from one .NET to another
        data.Write(new byte[] { 0x78, 1, 1, (byte)raw.Length, (byte)(raw.Length >> 8), (byte)~raw.Length, (byte)(~raw.Length >> 8) }, 0, 7);
        data.Write(raw, 0, raw.Length);
        data.Write(Four(b << 16 | a), 0, 4);
        var png = new MemoryStream();
        png.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 13, 10, 26, 10 }, 0, 8);
        Chunk(png, "IHDR", new byte[] { 0, 0, 0, 64, 0, 0, 0, 64, 2, 3, 0, 0, 0 });
        Chunk(png, "PLTE", new byte[] { 0, 0, 0, (byte)(back >> 16), (byte)(back >> 8), (byte)back, (byte)(front >> 16), (byte)(front >> 8), (byte)front });
        Chunk(png, "tRNS", new byte[] { 0 });
        Chunk(png, "IDAT", data.ToArray());
        Chunk(png, "IEND", new byte[0]);
        return png.ToArray();
    }

    static byte[] Four(uint n) { return new[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n }; }

    static void Chunk(Stream to, string kind, byte[] data)
    {
        var all = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(kind).CopyTo(all, 0);
        data.CopyTo(all, 4);
        uint crc = 0xFFFFFFFF;
        foreach (byte x in all) { crc ^= x; for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1; }
        to.Write(Four((uint)data.Length), 0, 4); to.Write(all, 0, all.Length); to.Write(Four(~crc), 0, 4);
    }

    /// <summary>icons.json: the icon blobs of the made-up history, name -> plain JSON as a text. Apart from the feed's own files, whose
    /// head names none, so the page is tested with and without them.</summary>
    static string Icons(Service svc)
    {
        svc.PhoneIconOf = IconOf;
        PhoneJson j = new PhoneJson().Obj();
        foreach (var kv in svc.PhoneIconBlobs(AppKey())) j.Key("i-" + kv.Key).Text(kv.Value);
        svc.PhoneIconOf = null;
        return j.EndObj().ToString();
    }

    public static string Hash(string json) { return PhoneCrypto.HashOf(Encoding.UTF8.GetBytes(json)); }

    /// <summary>Every fixture: file name -> text (UTF-8, no BOM, LF). dir: an empty folder to work in.</summary>
    public static SortedDictionary<string, string> Files(string dir)
    {
        CultureInfo was = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;   // some of the answers are written as the PC writes dates
        try { return AllFiles(dir); }
        finally { Thread.CurrentThread.CurrentCulture = was; }
    }

    static SortedDictionary<string, string> AllFiles(string dir)
    {
        var filled = new UsageStore(Path.Combine(dir, "data"));
        Fill(filled);
        if (!filled.Save()) throw new IOException("the made-up history couldn't be saved");
        Service svc = Open(new UsageStore(Path.Combine(dir, "data")));   // loaded again: three decimals, as the feed has them

        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in Blobs(svc, AppKey())) files[kv.Key + ".json"] = kv.Value;
        files["expected.json"] = Expected(svc, new Tracker(new UsageStore(Path.Combine(dir, "paused")), () => null, p => null, 1.0));
        files["icons.json"] = Icons(svc);
        foreach (var kv in QrTexts()) files[kv.Key] = Matrix(Qr.Encode(kv.Value));
        return files;
    }

    static KeyValuePair<string, string>[] QrTexts()
    {
        return new[]
        {
            new KeyValuePair<string, string>("qr-link.txt", Link), new KeyValuePair<string, string>("qr-v1.txt", "TimeTracker"),
            new KeyValuePair<string, string>("qr-v10.txt", Link + Link + Link)
        };
    }

    static string Matrix(bool[,] m)
    {
        var sb = new StringBuilder();
        for (int y = 0; y < m.GetLength(0); y++) { for (int x = 0; x < m.GetLength(1); x++) sb.Append(m[y, x] ? '#' : '.'); sb.Append('\n'); }
        return sb.ToString();
    }

    // ---------------------------------------------------------------- expected.json
    static string Id(string exe) { return PhoneCrypto.AppId(AppKey(), exe); }
    static long Unix(DateTime pcTime) { return (long)(pcTime.AddMinutes(-Offset) - new DateTime(1970, 1, 1)).TotalSeconds; }

    static void Tiles(PhoneJson j, List<KeyValuePair<string, string>> tiles)
    {
        j.Key("tiles").Arr();
        foreach (var t in tiles) j.Arr().Text(t.Key).Text(t.Value).EndArr();
        j.EndArr();
    }

    static string Expected(Service svc, Tracker pause)
    {
        string today = Fmt.Iso(Today);
        PhoneJson j = new PhoneJson().Obj().Key("v").Whole(1);
        j.Key("clock").Obj().Key("at").Whole(Unix(Now)).Key("off").Whole(Offset).Key("today").Text(today).Key("dayStart").Whole(svc.DayStartHour).EndObj();
        j.Key("dur").Arr();
        foreach (double s in new[] { 0, 0.4, 0.5, 44.5, 59.5, 60, 3599.5, 3600, 3660, 86400, 7311600 })
            j.Obj().Key("s").Num(s).Key("dur").Text(Fmt.Dur(s)).Key("short").Text(Fmt.DurShort(s)).EndObj();
        j.EndArr().Key("hourLabel").Arr();
        for (int h = 0; h < 24; h++) j.Obj().Key("h").Whole(h).Key("long").Text(Fmt.HourLabel(h, false)).Key("short").Text(Fmt.HourLabel(h, true)).EndObj();
        j.EndArr().Key("clip").Arr();
        foreach (string t in new[] { "A name of just 28 characters", "Another one of 29 characters.", "A very long application name, version 12" })
            foreach (int max in new[] { 28, 24 }) j.Obj().Key("text").Text(t).Key("max").Whole(max).Key("out").Text(Fmt.Clip(t, max)).EndObj();
        j.EndArr().Key("span").Arr();
        foreach (double s in new double[] { 59, 3600, 35999, 36000, 7311600 }) j.Obj().Key("s").Num(s).Key("text").Text(Game.Span(s)).EndObj();
        j.EndArr().Key("hourOrder").Arr();
        foreach (Bucket b in svc.GetSummary(today, today).Buckets) j.Whole(int.Parse(b.Key, Fmt.Inv));
        j.EndArr().Key("periods").Arr();
        foreach (Period p in Period.All) OnePeriod(j, svc, p);
        j.EndArr();

        Summary now = svc.GetSummary(today, today);
        int more;
        j.Key("glance").Obj().Key("total").Text(Fmt.Dur(now.Total)).Key("top").Arr();
        foreach (AppTotal a in Glance.TopApps(now.Apps, out more)) j.Obj().Key("id").Text(Id(a.Exe)).Key("name").Text(a.Name).Key("s").Num(a.Seconds).Key("text").Text(Fmt.Dur(a.Seconds)).EndObj();
        j.EndArr();
        if (Glance.MoreText(more) != null) j.Key("more").Text(Glance.MoreText(more));
        j.EndObj().Key("dayTiles").Arr();
        foreach (string d in new[] { today, ShortOn, NoTimeline })
        {
            Tiles(j.Obj().Key("d").Text(d), Glance.DayTiles(svc.GetSummary(d, d), svc.GetDayLength(d), false, CultureInfo.InvariantCulture));
            j.EndObj();
        }

        j.EndArr().Key("states").Arr();
        State(j, "active", "Code", Now, pause);
        State(j, "active", "Orchard Planner for Small Gardens, Home Edition", Now, pause);
        State(j, "idle", "", Now, pause);
        State(j, "ignored", "", Now, pause);
        State(j, "none", "", Now, pause);
        pause.PauseFor(0, Now);
        State(j, "paused", "", Now, pause);
        pause.PauseFor(15, Today.AddHours(15).AddMinutes(25));
        State(j, "paused", "", Today.AddHours(15).AddMinutes(30), pause);
        pause.PauseFor(-1, Now);   // until the next day starts, seen from that day, the day before and the last night hour
        State(j, "paused", "", Now, pause);
        State(j, "paused", "", Now.AddDays(-1), pause);
        State(j, "paused", "", Today.AddDays(1).AddHours(1), pause);

        j.EndArr().Key("limits").Arr();
        foreach (PhoneLimit l in svc.PhoneLimits())
            j.Obj().Key("kind").Text(l.Kind).Key("name").Text(l.Name).Key("limit").Num(l.Status.LimitSeconds).Key("used").Num(l.Status.UsedSeconds).Key("over").Flag(l.Status.Over)
             .Key("usedText").Text(Fmt.Dur(l.Status.UsedSeconds)).Key("limitText").Text(Fmt.Dur(l.Status.LimitSeconds)).Key("text").Text(Glance.LimitText(l.Status)).EndObj();

        j.EndArr().Key("game").Obj().Key("streak").Arr();
        var done = new List<Quest> { new Quest { Progress = 1, Target = 1 } };
        foreach (GameState g in new[] { new GameState(), new GameState { Streak = 57, Quests = done }, new GameState { Streak = 12 }, new GameState { Quests = done } })
            j.Obj().Key("streak").Whole(g.Streak).Key("todayCounts").Flag(g.TodayCounts).Key("line").Text(Glance.StreakLine(g)).EndObj();
        j.EndArr().Key("countdown").Arr();
        foreach (double left in new double[] { 42889, 59, 0, -1 })
        {
            string text = Glance.QuestsLeft(new GameState { QuestSecondsLeft = left });
            j.Obj().Key("left").Num(left);
            if (text != null) j.Key("text").Text(text);
            j.EndObj();
        }
        j.EndArr().EndObj().Key("qr").Obj();
        foreach (var kv in QrTexts()) j.Key(kv.Key).Text(kv.Value);
        return j.EndObj().EndObj().ToString();
    }

    static void State(PhoneJson j, string state, string name, DateTime at, Tracker pause)
    {
        DateTime? until = state == "paused" ? pause.PausedUntil : null;
        j.Obj().Key("state").Text(state).Key("name").Text(name).Key("at").Whole(Unix(at)).Key("off").Whole(Offset).Key("until").Whole(until.HasValue ? Unix(until.Value) : 0)
         .Key("line").Text(Glance.StateLine(new Status { State = state, Name = name }, pause.PausedText(at))).EndObj();
    }

    static void OnePeriod(PhoneJson j, Service svc, Period p)
    {
        string end = p.End(Today), start = p.Start(Today);
        Summary d = svc.GetSummary(start, end), cats = svc.GetSummary(start, end, true);
        Comparison c = svc.GetComparison(start, end, Now);
        int tone;
        string chip = Glance.Chip(c, cats, out tone);
        j.Obj().Key("key").Text(p.Key).Key("start").Text(d.Start).Key("end").Text(d.End).Key("total").Num(d.Total).Key("totalText").Text(Fmt.Dur(d.Total))
         .Key("days").Whole(d.Days).Key("avg").Num(d.DailyAvg).Key("avgText").Text(Fmt.Dur(d.DailyAvg));
        if (c != null) j.Key("cmp").Obj().Key("label").Text(c.Label).Key("current").Num(c.Current).Key("previous").Num(c.Previous).EndObj();
        if (chip != null) j.Key("chip").Obj().Key("text").Text(chip).Key("tone").Whole(tone).EndObj();
        j.Key("kind").Text(d.Kind).Key("bars").Arr();
        foreach (Bucket b in d.Buckets) j.Arr().Text(b.Key).Num(b.Total).EndArr();
        j.EndArr();
        Bucket busiest = Glance.Busiest(d);
        if (busiest != null) j.Key("busiest").Obj().Key("key").Text(busiest.Key).Key("s").Num(busiest.Total).Key("text").Text(Fmt.Dur(busiest.Total)).EndObj();
        j.Key("cats").Arr();
        foreach (AppTotal a in cats.Apps) j.Obj().Key("name").Text(a.Name).Key("s").Num(a.Seconds).Key("text").Text(Fmt.Dur(a.Seconds)).EndObj();
        j.EndArr();
        if (p.Key != "today") Tiles(j, Glance.PeriodTiles(d, d.Kind == "hour" ? svc.GetDayLength(d.Start) : null, Today, false, CultureInfo.InvariantCulture));
        j.Key("apps").Arr();
        foreach (AppTotal a in d.Apps)
        {
            j.Obj().Key("id").Text(Id(a.Exe)).Key("name").Text(a.Name).Key("s").Num(a.Seconds).Key("text").Text(Fmt.Dur(a.Seconds))
             .Key("share").Text(Glance.ShareText(a.Seconds / d.Total)).Key("ignored").Flag(a.Ignored);
            if (c != null) j.Key("change").Text(Glance.ChangeText(a.Seconds - c.PreviousOf(a.Exe), Glance.IsNew(a.Seconds, c.PreviousOf(a.Exe))));
            j.EndObj();
        }
        j.EndArr().Key("sites").Arr();
        foreach (NameTime n in svc.GetSites(start, end)) j.Obj().Key("name").Text(PhoneNames.Site(n.Name)).Key("s").Num(n.Seconds).Key("text").Text(Fmt.Dur(n.Seconds)).EndObj();
        j.EndArr().Key("games").Arr();
        foreach (NameTime n in svc.GetGameTimes(start, end)) j.Obj().Key("id").Text(Id(n.Detail)).Key("name").Text(n.Name).Key("s").Num(n.Seconds).Key("text").Text(Fmt.Dur(n.Seconds)).EndObj();
        j.EndArr().EndObj();
    }
}
