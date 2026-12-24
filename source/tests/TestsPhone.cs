using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TimeTracker;

/// <summary>The phone view (docs/phone/PROTOCOL.md, the contract): the envelope.</summary>
static partial class T
{
    /// <summary>The repository's top folder: tests.exe runs from source\build.</summary>
    static string RepoTop() { return Path.GetFullPath(Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."), "..")); }

    /// <summary>A small JSON reader for the tests (the app has none): objects as Dictionary, arrays as List, numbers as double.
    /// It is strict, because it also reads what the app writes by hand: anything that isn't JSON throws.</summary>
    sealed class Json
    {
        readonly string _s; int _i;
        Json(string s) { _s = s; }

        public static object Parse(string s)
        {
            var j = new Json(s);
            object v = j.Value();
            j.Space();
            if (j._i != s.Length) throw j.Bad("something after the end");
            return v;
        }

        FormatException Bad(string what) { return new FormatException("JSON at " + _i + ": " + what); }
        void Space() { while (_i < _s.Length && " \t\r\n".IndexOf(_s[_i]) >= 0) _i++; }
        char Peek() { if (_i >= _s.Length) throw Bad("cut off"); return _s[_i]; }
        void Take(string word) { if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) throw Bad("expected " + word); _i += word.Length; }

        object Value()
        {
            Space();
            char c = Peek();
            if (c == '{')
            {
                var o = new Dictionary<string, object>(StringComparer.Ordinal);
                _i++; Space();
                if (Peek() == '}') { _i++; return o; }
                for (;;)
                {
                    Space();
                    string key = Text();
                    Space(); Take(":");
                    if (o.ContainsKey(key)) throw Bad("the key " + key + " twice");
                    o[key] = Value();
                    Space();
                    if (Peek() == '}') { _i++; return o; }
                    Take(",");
                }
            }
            if (c == '[')
            {
                var a = new List<object>();
                _i++; Space();
                if (Peek() == ']') { _i++; return a; }
                for (;;)
                {
                    a.Add(Value());
                    Space();
                    if (Peek() == ']') { _i++; return a; }
                    Take(",");
                }
            }
            if (c == '"') return Text();
            if (c == 't') { Take("true"); return true; }
            if (c == 'f') { Take("false"); return false; }
            if (c == 'n') { Take("null"); return null; }
            var m = System.Text.RegularExpressions.Regex.Match(_s.Substring(_i, Math.Min(40, _s.Length - _i)), @"^-?(0|[1-9]\d*)(\.\d+)?([eE][+-]?\d+)?");
            if (!m.Success) throw Bad("no value");
            _i += m.Length;
            return double.Parse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        string Text()
        {
            Take("\"");
            var sb = new StringBuilder();
            for (;;)
            {
                char c = Peek(); _i++;
                if (c == '"') return sb.ToString();
                if (c < ' ') throw Bad("a control character in a text");
                if (c != '\\') { sb.Append(c); continue; }
                c = Peek(); _i++;
                if (c == 'u')
                {
                    if (_i + 4 > _s.Length) throw Bad("cut off");
                    sb.Append((char)int.Parse(_s.Substring(_i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
                    _i += 4;
                    continue;
                }
                int at = "\"\\/bfnrt".IndexOf(c);
                if (at < 0) throw Bad("an escape that isn't one");
                sb.Append("\"\\/\b\f\n\r\t"[at]);
            }
        }
    }

    static Dictionary<string, object> Obj(object o, params string[] path)
    {
        foreach (string p in path) o = ((Dictionary<string, object>)o)[p];
        return (Dictionary<string, object>)o;
    }
    static string Str(object o, params string[] path)
    {
        foreach (string p in path) o = ((Dictionary<string, object>)o)[p];
        return (string)o;
    }

    /// <summary>docs/phone/reference/vectors.json, or null when the tests run without the docs.</summary>
    static Dictionary<string, object> PhoneVectors()
    {
        string file = Path.Combine(RepoTop(), Path.Combine(Path.Combine("docs", "phone"), Path.Combine("reference", "vectors.json")));
        return File.Exists(file) ? Obj(Json.Parse(File.ReadAllText(file, Encoding.UTF8))) : null;
    }

    /// <summary>What the windows say about the numbers (CoreGlance.cs), and the page's port says after them.</summary>
    static void TestGlanceRules()
    {
        // the state line
        Eq("Tracking \u00b7 Code", Glance.StateLine(new Status { State = "active", Name = "Code" }, "Paused"), "glance: the app in front");
        Eq("Tracking \u00b7 " + new string('a', 27) + "\u2026", Glance.StateLine(new Status { State = "active", Name = new string('a', 29) }, null), "glance: a long name is cut at 28");
        Eq("Tracking \u00b7 ", Glance.StateLine(new Status { State = "active" }, null), "glance: an app without a name");
        Eq("Paused \u00b7 you're away", Glance.StateLine(new Status { State = "idle" }, "Paused"), "glance: away");
        Eq("Paused until 3:40 PM", Glance.StateLine(new Status { State = "paused", Name = "Code" }, "Paused until 3:40 PM"), "glance: paused says until when");
        Eq("Not tracking \u00b7 ignored app", Glance.StateLine(new Status { State = "ignored" }, null), "glance: an app that isn't tracked");
        Eq("Waiting for a window", Glance.StateLine(new Status { State = "none" }, null), "glance: no window");

        // the top apps: five, from 30 seconds, without the ones that aren't tracked
        var apps = new List<AppTotal>();
        foreach (double s in new[] { 900.0, 800, 700, 600, 500, 400, 30, 29.9 }) apps.Add(new AppTotal { Exe = s + ".exe", Name = "App " + s, Seconds = s });
        apps.Insert(1, new AppTotal { Exe = "x.exe", Name = "Not tracked", Seconds = 850, Ignored = true });
        int more;
        List<AppTotal> top = Glance.TopApps(apps, out more);
        Eq("900 800 700 600 500 + 2", string.Join(" ", top.ConvertAll(a => a.Seconds.ToString(Fmt.Inv)).ToArray()) + " + " + more, "glance: the top apps and how many more");
        Eq(0, Glance.TopApps(new List<AppTotal>(), out more).Count + more, "glance: no apps");
        Eq(null, Glance.MoreText(0), "glance: nothing left over"); Eq("+1 more app", Glance.MoreText(1), "glance: one more"); Eq("+12 more apps", Glance.MoreText(12), "glance: more");

        // the game's two lines
        var g = new GameState { QuestSecondsLeft = 42889 };
        Eq("No streak yet", Glance.StreakLine(g), "glance: no streak"); Eq("New quests in 11h 55m", Glance.QuestsLeft(g), "glance: the countdown rounds up");
        g.Quests.Add(new Quest { Progress = 1, Target = 1 });
        Eq("0-day streak", Glance.StreakLine(g), "glance: a first day that counts");
        g.Streak = 57; g.QuestSecondsLeft = 0;
        Eq("57-day streak", Glance.StreakLine(g), "glance: a streak"); Eq("New quests in 1m", Glance.QuestsLeft(g), "glance: at least a minute");
        g.QuestSecondsLeft = -1;
        Eq(null, Glance.QuestsLeft(g), "glance: no countdown while the clock isn't on today");

        // an app's row
        Check(Glance.IsNew(60, 0.9) && !Glance.IsNew(59.9, 0) && !Glance.IsNew(3600, 1), "glance: a new app");
        Eq("", Glance.ChangeText(3600, true), "glance: a new app has no change"); Eq("\u2013", Glance.ChangeText(-59.9, false), "glance: under a minute apart");
        Eq("\u25B2 40m", Glance.ChangeText(2400, false), "glance: more"); Eq("\u25BC 25m", Glance.ChangeText(-1500, false), "glance: less");
        Eq("12%", Glance.ShareText(0.125), "glance: half a per cent goes to the even number"); Eq("14%", Glance.ShareText(0.135), "glance: up as well as down");
        Eq("100%", Glance.ShareText(1), "glance: the whole");

        // a limit
        var l = new LimitStatus { LimitSeconds = 7200, UsedSeconds = 6000 };
        Eq("1h 40m of 2h 00m", Glance.LimitText(l), "glance: a limit");
        l.UsedSeconds = 7200;
        Eq("2h 00m of 2h 00m \u00b7 reached", Glance.LimitText(l), "glance: a limit that is reached");
        l.Today = false;
        Eq("2h 00m \u00b7 not today", Glance.LimitText(l), "glance: a limit for other days");

        // the tiles
        var d = new Summary { Kind = "hour" };
        var dl = new DayLength();
        Eq("Most used=\u2014, Apps=0", Tiles(Glance.DayTiles(d, dl, false, Fmt.Inv)), "glance: an empty day's tiles");
        Check(Glance.Busiest(d) == null, "glance: no busiest hour on an empty day");
        d.Total = 5400;
        d.Buckets.Add(new Bucket { Key = "9", Total = 1800 }); d.Buckets.Add(new Bucket { Key = "13", Total = 1800 });
        d.Apps.Add(new AppTotal { Exe = "a.exe", Name = "A rather long name for an app", Seconds = 5400 });
        dl.First = new DateTime(2026, 12, 23, 9, 10, 0); dl.Last = new DateTime(2026, 12, 23, 16, 5, 0); dl.OnSeconds = 59.9;
        Eq("Busiest hour=9 AM \u00b7 30m, Most used=A rather long name for \u2026, First \u2013 last=9:10 AM \u2013 4:05 PM, Categories=1", Tiles(Glance.DayTiles(d, dl, true, Fmt.Inv)), "glance: a day's tiles; the first of two equal hours");
        dl.OnSeconds = 60;
        Check(Tiles(Glance.DayTiles(d, dl, true, Fmt.Inv)).EndsWith(", PC on=1m", StringComparison.Ordinal), "glance: how long the PC was on, from a minute");
        var p = new Summary { Kind = "week", Total = 5400, DailyAvg = 2700 };
        p.Buckets.Add(new Bucket { Key = "2025-12-29", Total = 5400 });
        System.Globalization.CultureInfo was = System.Threading.Thread.CurrentThread.CurrentCulture;
        System.Threading.Thread.CurrentThread.CurrentCulture = Fmt.Inv;
        try { Eq("Daily average=45m, Busiest week=Dec 29, 2025 \u00b7 1h 30m, Most used=\u2014, Apps=0", Tiles(Glance.PeriodTiles(p, new DateTime(2026, 1, 3), false)), "glance: a period's tiles, a date in another year"); }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = was; }
    }

    static string Tiles(List<KeyValuePair<string, string>> tiles) { return string.Join(", ", tiles.ConvertAll(t => t.Key + "=" + t.Value).ToArray()); }

    /// <summary>The keys and the envelope against the vectors both sides share (the browser's side: envelope.mjs).</summary>
    static void TestPhoneCrypto()
    {
        Dictionary<string, object> v = PhoneVectors();
        if (v == null) { Console.WriteLine("(docs/phone not found next to the tests: the phone vectors are skipped)"); return; }

        // the keys: K gives enc, mac and the id; the app key comes from the write token, never from K
        byte[] key = PhoneCrypto.FromB64Url(Str(v, "key")), token = PhoneCrypto.FromB64Url(Str(v, "token"));
        Eq(Str(v, "key"), PhoneCrypto.B64Url(key), "phone: base64url there and back");
        PhoneCrypto.Keys k = PhoneCrypto.Derive(key);
        Eq(Str(v, "enc"), PhoneCrypto.Hex(k.Enc), "phone: the encryption key out of the link key");
        Eq(Str(v, "mac"), PhoneCrypto.Hex(k.Mac), "phone: the tag's key out of the link key");
        Eq(Str(v, "id"), PhoneCrypto.Hex(k.Id), "phone: the feed's id out of the link key");
        byte[] app = PhoneCrypto.AppKey(token);
        Eq(Str(v, "app"), PhoneCrypto.Hex(app), "phone: the app key out of the write token");
        Check(PhoneCrypto.Hex(PhoneCrypto.AppKey(key)) != Str(v, "app"), "phone: the link key does not give the app key");
        int ids = 0;
        foreach (KeyValuePair<string, object> a in Obj(v, "appIds"))
            if (a.Key != "about") { ids++; Eq((string)a.Value, PhoneCrypto.AppId(app, a.Key), "phone: the id of " + a.Key); }
        Eq(3, ids, "phone: every app id of the vectors was looked at");
        Eq("278b6469215e", PhoneCrypto.AppId(app, "code.exe"), "phone: the id the docs give for code.exe");

        // RFC 5869, the case the vectors carry
        Dictionary<string, object> h = Obj(v, "hkdf");
        byte[] prk = PhoneCrypto.HkdfExtract(PhoneCrypto.FromHex(Str(h, "salt")), PhoneCrypto.FromHex(Str(h, "ikm")));
        Eq(Str(h, "okm"), PhoneCrypto.Hex(PhoneCrypto.HkdfExpand(prk, PhoneCrypto.FromHex(Str(h, "info")), Str(h, "okm").Length / 2)), "phone: HKDF as RFC 5869 has it");

        // sealing: byte for byte with a given IV; a new IV every time without one
        byte[] body = Encoding.UTF8.GetBytes(Str(v, "seal", "body"));
        Eq(Str(v, "seal", "envelope"), PhoneCrypto.Hex(PhoneCrypto.Seal(k, Str(v, "seal", "name"), body, PhoneCrypto.FromHex(Str(v, "seal", "iv")))), "phone: the sealed bytes");
        byte[] one = PhoneCrypto.Seal(k, "head", body), two = PhoneCrypto.Seal(k, "head", body);
        Check(PhoneCrypto.Hex(one) != PhoneCrypto.Hex(two), "phone: sealing the same thing twice gives other bytes (a new IV)");
        Eq(PhoneCrypto.Hex(body), PhoneCrypto.Hex(PhoneCrypto.Open(k, "head", one)), "phone: and it opens again");

        // opening: a blob from each side, down to the JSON and its hash
        foreach (string from in new[] { "open", "openFromBrowser" })
        {
            byte[] json = Unsealed(k, Str(v, from, "name"), PhoneCrypto.FromHex(Str(v, from, "envelope")));
            Eq(Str(v, from, "json"), json == null ? null : Encoding.UTF8.GetString(json), "phone: the blob opens (" + from + ")");
            if (from == "open" && json != null) Eq(Str(v, from, "hash"), PhoneCrypto.HashOf(json), "phone: the blob's hash");
        }

        // refused: what the vectors name, and every other way to be wrong
        int refused = 0;
        foreach (KeyValuePair<string, object> r in Obj(v, "refuse"))
            if (r.Key != "about") { refused++; Check(PhoneCrypto.Open(k, Str(r.Value, "name"), PhoneCrypto.FromHex(Str(r.Value, "envelope"))) == null, "phone: refused: " + r.Key); }
        Eq(3, refused, "phone: every refusal of the vectors was looked at");
        Check(PhoneCrypto.Open(k, "head", null) == null && PhoneCrypto.Open(k, "head", new byte[0]) == null && PhoneCrypto.Open(k, "head", new byte[67]) == null, "phone: nothing, or too little, is refused");
        for (int i = 0; i < one.Length; i++)
        {
            var bad = (byte[])one.Clone();
            bad[i] ^= 1;
            if (PhoneCrypto.Open(k, "head", bad) != null) { Check(false, "phone: a flipped bit in byte " + i + " is refused"); break; }
            if (i == one.Length - 1) Check(true, "phone: a flipped bit is refused wherever it is");
        }

        // a pairing code: its own keys, its own blob, and nothing that the link key opens
        PhoneCrypto.Keys p = PhoneCrypto.Derive(PhoneCrypto.FromB64Url(Str(v, "pair", "code")));
        Eq(Str(v, "pair", "enc"), PhoneCrypto.Hex(p.Enc), "phone: the code's encryption key");
        Eq(Str(v, "pair", "mac"), PhoneCrypto.Hex(p.Mac), "phone: the code's tag key");
        Eq(Str(v, "pair", "id"), PhoneCrypto.Hex(p.Id), "phone: the code's id");
        byte[] pair = PhoneCrypto.FromHex(Str(v, "pair", "envelope")), opened = Unsealed(p, "pair", pair);
        Eq(Str(v, "pair", "json"), opened == null ? null : Encoding.UTF8.GetString(opened), "phone: the code opens its blob");
        if (opened != null) Eq(Str(v, "key"), Str(Json.Parse(Encoding.UTF8.GetString(opened)), "k"), "phone: which holds the link key");
        Check(PhoneCrypto.Open(k, "pair", pair) == null, "phone: the link key does not open a code's blob");
        string link = Str(v, "pair", "link");
        Check(link.EndsWith("#p=" + Str(v, "pair", "code"), StringComparison.Ordinal) && link.Length == 70, "phone: the pairing link carries the code and is 70 characters long");

        // unpacking stops at 4 MB
        byte[] most = PhoneCrypto.Gunzip(PhoneCrypto.Gzip(new byte[PhoneCrypto.MaxPlain]));
        Check(most != null && most.Length == PhoneCrypto.MaxPlain, "phone: exactly the most a blob may unpack to");
        Check(PhoneCrypto.Gunzip(PhoneCrypto.Gzip(new byte[PhoneCrypto.MaxPlain + 1])) == null, "phone: one byte more is refused");
    }

    static byte[] Unsealed(PhoneCrypto.Keys k, string name, byte[] envelope)
    {
        byte[] body = PhoneCrypto.Open(k, name, envelope);
        return body == null ? null : PhoneCrypto.Gunzip(body);
    }

    /// <summary>The QR codes of the phone fixtures: a file of phone/fixtures and the text in it (PLAN-DESKTOP.md, step 5).</summary>
    const string PairLink = "https://manassiak.github.io/time-tracker/app/#p=QEFCQ0RFRkdISUpLTE1OTw";

    /// <summary>The encoder against a reader of its own below, which follows the standard from the other end: format, mask,
    /// codewords, their correction, the text. (The phone's half reads the fixtures with somebody else's decoder.)</summary>
    static void TestQr()
    {
        // the smallest version that holds it: the most bytes of each version at correction M, and one more
        int[] most = { 14, 26, 42, 62, 84, 106, 122, 152, 180, 213 };
        for (int v = 1; v <= 10; v++)
        {
            string text = new string('a', most[v - 1] - 3) + "x/Z";
            Eq(17 + 4 * v, Qr.Encode(text).GetLength(0), "qr: " + most[v - 1] + " bytes fit version " + v);
            CheckQr(Qr.Encode(text), text, "a full version " + v);
            if (v < 10) Eq(21 + 4 * v, Qr.Encode(text + "+").GetLength(0), "qr: one byte more takes version " + (v + 1));
        }
        bool threw = false;
        try { Qr.Encode(new string('a', 214)); } catch (ArgumentException) { threw = true; }
        Check(threw, "qr: 214 bytes are too long for version 10");

        // every mask, not only the one that is chosen, and the chosen one is the best of them
        foreach (string text in new[] { "TimeTracker", PairLink, PairLink + PairLink + PairLink, "", "caf\u00e9" })
        {
            string what = text.Length > 20 ? text.Length + " characters" : "\"" + text + "\"";
            int least = int.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                bool[,] m = Qr.Encode(text, mask);
                Eq(mask, CheckQr(m, text, what + ", mask " + mask), "qr: the format says mask " + mask);
                least = Math.Min(least, Qr.Penalty(m));
            }
            bool[,] chosen = Qr.Encode(text);
            Eq(least, Qr.Penalty(chosen), "qr: the mask with the lowest penalty is taken: " + what);
            CheckQr(chosen, text, what);
        }
        Eq(37, Qr.Encode(PairLink).GetLength(0), "qr: the pairing link is a version 5, 37 modules wide");
        Eq(21, Qr.Encode("TimeTracker").GetLength(0), "qr: 11 characters are a version 1");
        Eq(57, Qr.Encode(PairLink + PairLink + PairLink).GetLength(0), "qr: 210 characters are a version 10");

        // the penalty rules, each on a square where only the count matters
        Eq(2 * 21 * (3 + 16) + 3 * 20 * 20 + 100, Qr.Penalty(new bool[21, 21]), "qr: the penalty of an empty square");
    }

    /// <summary>Checks everything a scanner relies on and that the text comes out again; gives the mask the format names.</summary>
    static int CheckQr(bool[,] m, string text, string what)
    {
        int size = m.GetLength(0), version = (size - 17) / 4;
        what = "qr: " + what + ": ";

        // the finders in three corners with their light border, the timing lines, the dark module
        string[] finder = { "#######.", "#.....#.", "#.###.#.", "#.###.#.", "#.###.#.", "#.....#.", "#######.", "........" };
        bool finders = true, timing = true;
        for (int r = 0; r < 8; r++)
            for (int c = 0; c < 8; c++)
            {
                bool on = finder[r][c] == '#';
                if (m[r, c] != on || m[r, size - 1 - c] != on || m[size - 1 - r, c] != on) finders = false;
            }
        for (int i = 8; i < size - 8; i++) if (m[6, i] != (i % 2 == 0) || m[i, 6] != (i % 2 == 0)) timing = false;
        Check(finders, what + "the finder patterns");
        Check(timing, what + "the timing lines");
        Check(m[size - 8, 8], what + "the dark module");

        // the format, both copies: correction M (00), the mask, and their check bits. As the standard lists them, highest bit first
        string one = "", two = "";
        for (int c = 0; c <= 5; c++) one += Bit(m[8, c]);
        one += Bit(m[8, 7]) + Bit(m[8, 8]) + Bit(m[7, 8]);
        for (int r = 5; r >= 0; r--) one += Bit(m[r, 8]);
        for (int r = size - 1; r >= size - 7; r--) two += Bit(m[r, 8]);
        for (int c = size - 8; c < size; c++) two += Bit(m[8, c]);
        // correction M, masks 0 to 7: the table in the standard (Annex C)
        int mask = Array.IndexOf(new[] { "101010000010010", "101000100100101", "101111001111100", "101101101001011", "100010111111001", "100000011001110", "100111110010111", "100101010100000" }, one);
        Check(mask >= 0 && one == two, what + "the format says M and a mask, twice");
        if (mask < 0) return -1;

        // the version, from 7 on: the table in the standard (Annex D)
        if (version >= 7)
        {
            string a = "", b = "";
            for (int i = 17; i >= 0; i--) { a += Bit(m[i / 3, size - 11 + i % 3]); b += Bit(m[size - 11 + i % 3, i / 3]); }
            string want = new[] { "000111110010010100", "001000010110111100", "001001101010011001", "001010010011010011" }[version - 7];
            Check(a == want && b == want, what + "the version information");
        }

        // which modules are not data
        int[][] aligned = { new int[0], new[] { 6, 18 }, new[] { 6, 22 }, new[] { 6, 26 }, new[] { 6, 30 }, new[] { 6, 34 },
                            new[] { 6, 22, 38 }, new[] { 6, 24, 42 }, new[] { 6, 26, 46 }, new[] { 6, 28, 50 } };
        var fixedOnes = new bool[size, size];
        bool alignment = true;
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
                fixedOnes[r, c] = r == 6 || c == 6 || r < 9 && c < 9 || r < 9 && c >= size - 8 || r >= size - 8 && c < 9
                    || version >= 7 && (r < 6 && c >= size - 11 || c < 6 && r >= size - 11);
        foreach (int r in aligned[version - 1])
            foreach (int c in aligned[version - 1])
            {
                if (r == 6 && c == 6 || r == 6 && c == size - 7 || r == size - 7 && c == 6) continue;
                for (int i = 0; i < 25; i++)
                {
                    int rr = r - 2 + i / 5, cc = c - 2 + i % 5;
                    fixedOnes[rr, cc] = true;
                    if (m[rr, cc] != ("#####" + "#...#" + "#.#.#" + "#...#" + "#####")[i].Equals('#')) alignment = false;
                }
            }
        Check(alignment, what + "the alignment patterns");

        // the codewords, unmasked
        var bits = new List<bool>();
        for (int pair = 0, right = size - 1; right > 0; pair++, right -= right == 8 ? 3 : 2)
            for (int i = 0; i < 2 * size; i++)
            {
                int r = pair % 2 == 0 ? size - 1 - i / 2 : i / 2, c = right - i % 2;
                if (fixedOnes[r, c]) continue;
                int p = r * c;
                bool flip = new[] { (r + c) % 2, r % 2, c % 3, (r + c) % 3, (r / 2 + c / 3) % 2, p % 2 + p % 3, (p % 2 + p % 3) % 2, ((r + c) % 2 + p % 3) % 2 }[mask] == 0;
                bits.Add(m[r, c] != flip);
            }
        int total = new[] { 26, 44, 70, 100, 134, 172, 196, 242, 292, 346 }[version - 1];
        Eq(total, bits.Count / 8, what + "the number of codewords");
        var words = new int[total];
        for (int i = 0; i < 8 * total; i++) words[i / 8] = words[i / 8] * 2 + (bits[i] ? 1 : 0);

        // back into blocks (the data in the standard's table 9, correction M), each one right by its correction: every power of 2 is a root
        int[] sizes = new[] { new[] { 16 }, new[] { 28 }, new[] { 44 }, new[] { 32, 32 }, new[] { 43, 43 }, new[] { 27, 27, 27, 27 }, new[] { 31, 31, 31, 31 },
                              new[] { 38, 38, 39, 39 }, new[] { 36, 36, 36, 37, 37 }, new[] { 43, 43, 43, 43, 44 } }[version - 1];
        var blocks = new List<List<int>>();
        int data = 0, at = 0;
        foreach (int s in sizes) { blocks.Add(new List<int>()); data += s; }
        for (int i = 0; at < data; i++) for (int b = 0; b < sizes.Length; b++) if (i < sizes[b]) blocks[b].Add(words[at++]);
        int ecc = (total - data) / sizes.Length;
        for (int i = 0; i < ecc; i++) foreach (List<int> b in blocks) b.Add(words[at++]);
        bool sound = true;
        var all = new List<int>();
        for (int b = 0; b < blocks.Count; b++)
        {
            for (int k = 0, root = 1; k < ecc; k++, root = Double(root))
            {
                int sum = 0;
                foreach (int w in blocks[b]) sum = Mul(sum, root) ^ w;
                if (sum != 0) sound = false;
            }
            all.AddRange(blocks[b].GetRange(0, sizes[b]));
        }
        Check(sound, what + "the correction agrees with the data");

        // mode, length, text, and the padding
        string stream = "";
        foreach (int w in all) stream += Convert.ToString(w, 2).PadLeft(8, '0');
        int lengthBits = version < 10 ? 8 : 16, length = Convert.ToInt32(stream.Substring(4, lengthBits), 2), start = 4 + lengthBits;
        Eq("0100", stream.Substring(0, 4), what + "byte mode");
        var got = new byte[Math.Min(length, (stream.Length - start) / 8)];
        for (int i = 0; i < got.Length; i++) got[i] = Convert.ToByte(stream.Substring(start + 8 * i, 8), 2);
        Eq(text, Encoding.UTF8.GetString(got), what + "the text comes out again");
        string rest = stream.Substring(start + 8 * got.Length), pad = "";
        int zeros = Math.Min(4, rest.Length);
        while ((start + zeros) % 8 != 0 && zeros < rest.Length) zeros++;
        for (int i = 0; pad.Length < rest.Length - zeros; i++) pad += i % 2 == 0 ? "11101100" : "00010001";
        Eq(new string('0', zeros) + pad, rest, what + "the padding");
        return mask;
    }

    static string Bit(bool on) { return on ? "1" : "0"; }
    static int Double(int a) { a *= 2; return a > 255 ? a ^ 0x11D : a; }
    static int Mul(int a, int b) { int r = 0; for (; b > 0; b /= 2, a = Double(a)) if (b % 2 == 1) r ^= a; return r; }
}
