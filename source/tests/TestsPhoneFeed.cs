using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using TimeTracker;

/// <summary>The phone's copy of the totals (CorePhoneFeed.cs, docs/phone/PROTOCOL.md section 3): the shared fixtures, the same data
/// giving the same bytes, and what must never be in it.</summary>
static partial class T
{
    static byte[] PhoneKeyOf(byte first) { var k = new byte[32]; for (int i = 0; i < 32; i++) k[i] = (byte)(first + i); return PhoneCrypto.AppKey(k); }

    /// <summary>A day object of a blob, or of the head when there is no day given.</summary>
    static Dictionary<string, object> PhoneDayOf(SortedDictionary<string, string> blobs, string day)
    {
        if (day == null) return Obj(Json.Parse(blobs["head"]), "day");
        foreach (object d in (List<object>)Obj(Json.Parse(blobs["m-" + day.Substring(0, 7)]))["days"]) if (Str(d, "d") == day) return Obj(d);
        return null;
    }

    /// <summary>A day's websites: the browser's name as the phone shows it, the site and the seconds.</summary>
    static List<KeyValuePair<string, double>> PhoneSitesOf(SortedDictionary<string, string> blobs)
    {
        var apps = (List<object>)Obj(Json.Parse(blobs["head"]))["apps"];
        Dictionary<string, object> day = PhoneDayOf(blobs, null), names = Obj(Json.Parse(blobs["names"]), "apps");
        var list = new List<KeyValuePair<string, double>>();
        if (!day.ContainsKey("s")) return list;
        foreach (object o in (List<object>)day["s"])
        {
            var r = (List<object>)o;
            string id = (string)apps[(int)(double)r[0]];
            list.Add(new KeyValuePair<string, double>((names.ContainsKey(id) ? (string)((List<object>)names[id])[0] : id) + "|" + r[1], (double)r[2]));
        }
        return list;
    }

    static double PhoneSiteSum(List<KeyValuePair<string, double>> sites) { double t = 0; foreach (var kv in sites) t += kv.Value; return t; }

    static void InCulture(string name, Action a)
    {
        CultureInfo was = Thread.CurrentThread.CurrentCulture;
        try { Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(name); a(); }
        finally { Thread.CurrentThread.CurrentCulture = was; }
    }

    static string Rest(string json, string from, string to)
    {
        int i = json.IndexOf(from, StringComparison.Ordinal), j = json.IndexOf(to, i + 1, StringComparison.Ordinal);
        return json.Substring(i, j - i);
    }

    // ---------------------------------------------------------------- the fixtures
    static void TestPhoneFixtures()
    {
        SortedDictionary<string, string> files = null;
        InCulture("de-DE", () => files = PhoneData.Files(NewDir()));

        // the committed files are these, byte for byte
        string folder = Path.Combine(Path.Combine(RepoTop(), "phone"), "fixtures");
        if (Directory.Exists(folder))
        {
            const string how = ": if the change is meant, run .\\tools\\tools.bat phone ..\\phone\\fixtures, look at the diff and commit phone/fixtures with it";
            foreach (var kv in files)
            {
                string file = Path.Combine(folder, kv.Key);
                string had = File.Exists(file) ? Convert.ToBase64String(File.ReadAllBytes(file)) : null;
                Check(had == Convert.ToBase64String(new UTF8Encoding(false).GetBytes(kv.Value)), "phone: phone/fixtures/" + kv.Key + (had == null ? " is missing" : " is not what the app gives") + how);
            }
            foreach (string f in Directory.GetFiles(folder)) Check(files.ContainsKey(Path.GetFileName(f)), "phone: phone/fixtures has a file nobody writes: " + Path.GetFileName(f));
        }
        else Console.WriteLine("(phone\\fixtures not found: not compared)");

        // the same bytes in another culture, asked twice, and before the first save (raw seconds in memory)
        string dir = NewDir();
        var raw = new UsageStore(dir);
        PhoneData.Fill(raw);
        SortedDictionary<string, string> before = null, again = null;
        InCulture("de-DE", () => before = PhoneData.Blobs(PhoneData.Open(raw), PhoneData.AppKey()));
        raw.Save();
        Service svc = PhoneData.Open(new UsageStore(dir));
        InCulture("tr-TR", () => again = PhoneData.Blobs(svc, PhoneData.AppKey()));
        Eq(again["head"], PhoneData.Blobs(svc, PhoneData.AppKey())["head"], "phone: asked twice, the same head");
        int blobs = 0;
        foreach (var kv in again)
        {
            blobs++;
            Check(files[kv.Key + ".json"] == kv.Value, "phone: the same " + kv.Key + " in any culture");
            if (kv.Key != "head") Check(before[kv.Key] == kv.Value, "phone: the same " + kv.Key + " before and after a restart");
        }
        Eq(6, blobs, "phone: a head, the names and four months (one month has no data)");
        Eq(Rest(again["head"], "\"apps\":", ",\"limits\""), Rest(before["head"], "\"apps\":", ",\"limits\""), "phone: the same day in the head before and after a restart");

        // sealed and opened again; the head names each blob's hash
        PhoneCrypto.Keys k = PhoneCrypto.Derive(PhoneCrypto.FromB64Url(PhoneData.Key));
        object head = Json.Parse(again["head"]);
        foreach (var kv in again)
        {
            byte[] json = Encoding.UTF8.GetBytes(kv.Value), sealed_ = PhoneCrypto.Seal(k, kv.Key, PhoneCrypto.Gzip(json));
            Check(Convert.ToBase64String(json) == Convert.ToBase64String(Unsealed(k, kv.Key, sealed_)), "phone: " + kv.Key + " sealed and opened is the same");
            if (kv.Key == "names") Eq(PhoneCrypto.HashOf(json), Str(head, "names"), "phone: the head has the names' hash");
            else if (kv.Key != "head") Eq(PhoneCrypto.HashOf(json), Str(head, "months", kv.Key.Substring(2)), "phone: the head has the hash of " + kv.Key);
        }

        Dictionary<string, object> v = PhoneVectors();
        if (v == null) return;
        Check(PhoneData.Key == Str(v, "key") && PhoneData.Token == Str(v, "token") && PhoneData.Link == Str(v, "pair", "link"), "phone: the fixtures use the vectors' keys");
        Eq("Code", (string)((List<object>)Obj(Json.Parse(again["names"]), "apps")["278b6469215e"])[0], "phone: the docs' id for code.exe is in the fixtures");
        PhoneHistoryHolds(files);
    }

    /// <summary>What the made-up history must hold for the phone's half to test its port of the rules on it, and what it must not
    /// (PLAN-DESKTOP.md, step 2): a changed history that loses a case fails here, not silently there.</summary>
    static void PhoneHistoryHolds(SortedDictionary<string, string> files)
    {
        Dictionary<string, object> e = Obj(Json.Parse(files["expected.json"])), head = Obj(Json.Parse(files["head.json"]));
        bool toned = false, small = false, same = false, none = false, eighth = false, isNew = false, flat = false, after = false;
        foreach (object o in (List<object>)e["periods"])
        {
            Dictionary<string, object> p = Obj(o);
            string key = (string)p["key"];
            if (!p.ContainsKey("chip")) none = true;
            else
            {
                string text = Str(p, "chip", "text");
                double tone = (double)Obj(p, "chip")["tone"];
                if (text.StartsWith("About the same", StringComparison.Ordinal)) same = true; else if (tone == 0) small = true; else toned = true;
            }
            foreach (string list in new[] { "apps", "cats", "sites", "games", "bars" })
            {
                var totals = new List<double>();
                foreach (object row in (List<object>)p[list]) totals.Add(list == "bars" ? (double)((List<object>)row)[1] : (double)Obj(row)["s"]);
                totals.RemoveAll(t => t == 0);
                totals.Sort();
                for (int i = 1; i < totals.Count; i++) Check(totals[i] - totals[i - 1] > 0.01, "phone data: no two equal totals (" + key + ", " + list + ", " + totals[i] + ")");
                if (list != "bars") totals.Add((double)p["total"]);
                foreach (double t in totals)
                    if (list != "bars") Check(Math.Abs(t % 1 - 0.5) > 0.0015 && t % 60 > 0.0015 && t % 60 < 59.9985, "phone data: no total on a rounding edge (" + key + ", " + list + ", " + t + ")");
            }
            foreach (object a in (List<object>)p["apps"])
            {
                Dictionary<string, object> row = Obj(a);
                if ((double)row["s"] / (double)p["total"] == 0.125) { eighth = true; Eq("12%", (string)row["share"], "phone data: an eighth is 12%"); }
                if (row.ContainsKey("change") && key == "7") { if ((string)row["change"] == "") isNew = true; if ((string)row["change"] == "\u2013") flat = true; }
            }
            if (key == "all") Check((string)p["kind"] == "week" && Fmt.ParseDay((string)p["start"]).DayOfWeek == DayOfWeek.Thursday, "phone data: all time has weeks, the first cut short");
        }
        Check(toned && small && same && none, "phone data: a chip with a tone, one without, one about the same, and none");
        Check(eighth && isNew && flat, "phone data: a share of an eighth, a new app and one that hardly changed");
        foreach (var kv in files)
            if (kv.Key.StartsWith("m-", StringComparison.Ordinal))
                foreach (object d in (List<object>)Obj(Json.Parse(kv.Value))["days"]) if (Obj(d).ContainsKey("fl") && (double)((List<object>)Obj(d)["fl"])[1] > 86400) after = true;
        Check(after && !files.ContainsKey("m-2026-10.json"), "phone data: a day that goes on after midnight, and a month with no data");
        // a badge goes by the days the clocks change: with data on one, the head would differ from PC to PC, by their time zones
        var days = new List<DateTime>();
        foreach (var kv in files)
            if (kv.Key.StartsWith("m-", StringComparison.Ordinal)) foreach (object d in (List<object>)Obj(Json.Parse(kv.Value))["days"]) days.Add(Fmt.ParseDay(Str(d, "d")));
        string changes = "";
        foreach (TimeZoneInfo zone in TimeZoneInfo.GetSystemTimeZones())
            if (zone.SupportsDaylightSavingTime)
                foreach (DateTime d in days)
                    if (zone.GetUtcOffset(d.AddHours(0.5)) != zone.GetUtcOffset(d.AddHours(23.5))) changes += Fmt.Iso(d) + " (" + zone.Id + ") ";
        Check(days.Count > 60 && changes == "", "phone data: nothing on a day the clocks change somewhere (add it to ClocksChange): " + changes);
        Eq("+1 more app", Str(e, "glance", "more"), "phone data: six apps over half a minute today, and one under");
        Eq(1, ((List<object>)e["limits"]).FindAll(l => (bool)Obj(l)["over"]).Count, "phone data: one limit is reached");
        Eq(3, ((List<object>)e["limits"]).Count, "phone data: a limit of each kind holds today, the weekend's doesn't");
        Dictionary<string, object> game = Obj(head, "game");
        var quests = (List<object>)game["quests"];
        Check((double)game["streak"] > 0 && quests.Exists(q => (bool)Obj(q)["done"]) && quests.Exists(q => !(bool)Obj(q)["done"]) && !files["head.json"].Contains("Typing goal"), "phone data: a streak, quests done and not, no typing quest");
        Eq(8, ((List<object>)game["recent"]).Count, "phone data: eight families of badges");
    }

    // ---------------------------------------------------------------- the website rule and the JSON
    static readonly string[] GuessedSites =
    {
        "x.pdf", "X.PDF", "notes.txt", "thesis.tex", "Budget.v2", "Jane.Doe", "jane.doe", "main.py", "clip.mkv", "Q3.budget.final", "passwords.kdbx", "v2.1",
        "google.docx", "Netflix.kdbx", "github.com/someone/secret-plan", "https://discord.com/channels/1", "An article about nothing"
    };

    static void TestPhoneNames()
    {
        foreach (string ok in new[] { "example.com", "news.example.co.uk", "YouTube", "Booking.com", "GOV.UK", "Soundcloud", "Reddit.com", "crates.io", "a.b.example.de", "my-site.app", "4chan.org", new string('a', 63) + ".com" })
            Check(PhoneNames.SiteOk(ok), "phone: a website: " + ok);
        var not = new List<string>(GuessedSites) { "", "localhost", "a.b.c.example.com", "example..com", ".com", "example.", new string('a', 64) + ".com", "my_site.com", "caf\u00e9.com", "Example.org", "x.c1", "x.1a", "a b.com", "example.com/page", "x.toolong" };
        foreach (string file in "md py sh rs ps pl cs ts js go rb db cc hh".Split(' ')) not.Add("main." + file);
        foreach (string no in not) Check(!PhoneNames.SiteOk(no), "phone: not a website for sure: " + no);
        Check(!PhoneNames.SiteOk(null) && PhoneNames.Site("thesis.tex") == Extract.OtherSites, "phone: any other name is one of the other sites");
        foreach (var known in Sites.Known()) if (!PhoneNames.SiteOk(known.Key)) Check(false, "phone: a well-known site may be sent: " + known.Key);

        // the user's name out of a folder
        Func<string, string, string, string> name = (exe, path, user) => PhoneNames.App(new AppInfo { Exe = exe, Path = path, Name = "game" }, user);
        Eq("Game", name(@"marlowe\game.exe", @"C:\Users\Marlowe\game.exe", "someone"), "phone: an app loose in a user's folder is not called by the user");
        Eq("Game", name("game.exe", @"C:\Users\marlowe\Game.exe", "someone"), "phone: nor one whose key an older build made");
        Eq("Game", name(@"marlowe\game.exe", "", "MARLOWE"), "phone: nor one without a path, by the Windows user's name");
        Eq("Game", name(@"mary-lowe\game.exe", null, "Mary Lowe"), "phone: in any spelling");
        Eq("Moon Farm", name(@"moon farm\game.exe", @"C:\Users\marlowe\Moon Farm\game.exe", "marlowe"), "phone: a folder of its own names the app");
        Eq("Marlowe", name(@"marlowe\game.exe", @"D:\Marlowe\game.exe", "someone"), "phone: a folder that is no user's does too");
        Eq(new string('n', 63) + "\u2026", PhoneNames.App(new AppInfo { Exe = "n.exe", Name = new string('n', 10000) }, ""), "phone: a long name is cut to 64");

        Eq("{\"a\\\"\\\\\":[1,0.125,-1,null,true,\"\\u0001\\u000a\\u001f\u007f/\u00e9\\u0009\"],\"b\":{}}",
           new PhoneJson().Obj().Key("a\"\\").Arr().Whole(1).Num(0.12549).Num(-1).Text(null).Flag(true).Text("\u0001\n\u001f\u007f/\u00e9\t").EndArr().Key("b").Obj().EndObj().EndObj().ToString(), "phone: the JSON writer");
    }

    // ---------------------------------------------------------------- what must not be in it
    static void Lacks(SortedDictionary<string, string> blobs, string what, params string[] texts)
    {
        foreach (var kv in blobs) foreach (string t in texts)
            if (kv.Value.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0) Check(false, "phone: \"" + t + "\" is in " + kv.Key + ": " + what);
        Check(true, what);
    }

    static void TestPhoneNothingPrivate()
    {
        const string d = "2026-12-22";
        var st = new UsageStore(NewDir());
        st.EditSettings(s => { s.QuestsFrom = "2026-01-01"; s.InputStats = true; });
        string sep = UsageStore.Sep.ToString();
        foreach (string exe in new[] { "code.exe", "chrome.exe", @"moon farm\game.exe" })
            st.UpsertApp(exe, @"C:\Hidden Place\" + exe, exe == "chrome.exe" ? "Google Chrome" : null);
        st.UpsertApp(@"marlowe\game.exe", @"C:\Users\Marlowe\game.exe", "game");
        st.UpsertApp(@"annabel\client.exe", null, "client");
        for (int i = 0; i < 60; i++)
        {
            string day = Fmt.Iso(new DateTime(2026, 12, 22).AddDays(-i));
            st.AddUsage(day, 9, "code.exe", "Private title of a letter", 3000.25); st.AddUsage(day, 10, "chrome.exe", "My diary", 1500);
            st.AddUsage(day, 11, @"marlowe\game.exe", "", 700); st.AddUsage(day, 12, @"annabel\client.exe", "", 800); st.AddUsage(day, 13, @"moon farm\game.exe", "", 900);
            st.AddSegment(day, "code.exe", 9 * 3600, 9 * 3600 + 3000);
            st.AddStat(day, StatKeys.Of(StatKeys.Doc, "code.exe", "Last will.docx"), 900); st.AddStat(day, StatKeys.Of(StatKeys.Project, "code.exe", "hidden-project"), 900);
            st.AddStat(day, StatKeys.Keys, 54321); st.AddStat(day, StatKeys.LeftClicks, 9876); st.AddStat(day, StatKeys.MouseMm, 7654321); st.AddStat(day, "in.vk" + sep + "65", 777777);
        }
        double stored = 0;
        for (int i = 0; i < GuessedSites.Length; i++) { st.AddStat(d, StatKeys.Of(StatKeys.Site, "chrome.exe", GuessedSites[i]), 10.125 + i); stored += 10.125 + i; }
        st.AddStat(d, StatKeys.Of(StatKeys.Site, "chrome.exe", "YouTube"), 60); st.AddStat(d, StatKeys.Of(StatKeys.Site, "chrome.exe", "example.com"), 45.5);
        st.AddStat(d, StatKeys.Of(StatKeys.Site, "chrome.exe", Extract.OtherSites), 5); st.AddStat(d, StatKeys.Of(StatKeys.Site, "chrome.exe", "github.com"), 0.75);
        stored += 60 + 45.5 + 5 + 0.75;
        st.SetLimit(SiteKey.Of("thesis.tex"), 60); st.SetLimit(SiteKey.Of("YouTube"), 600); st.SetLimit(@"marlowe\game.exe", 600);
        st.SetRules(new List<TitleRule> { new TitleRule { Contains = "a secret word", Exe = "", Category = "Work" } });

        // the day whose quests have the typing one, today's count known
        Service svc = null; GameState g = null; DateTime today = new DateTime(2026, 12, 22);
        svc = Svc(st, today); svc.PhoneUserName = "ANNABEL"; svc.Clock = () => today.AddHours(20);
        g = svc.GetGame();
        Quest typing = g.Quests.Find(q => q.Id == "keys");
        for (int i = 1; typing == null && i < 40; i++)
        {
            today = new DateTime(2026, 12, 22).AddDays(-i);
            Service other = Svc(st, today); other.PhoneUserName = "ANNABEL"; DateTime at = today.AddHours(20); other.Clock = () => at;
            typing = other.GetGame().Quests.Find(q => q.Id == "keys");
            if (typing != null) { SortedDictionary<string, string> then = PhoneData.Blobs(other, PhoneKeyOf(1)); PhoneTyping(then, typing); }
        }
        if (g.Quests.Exists(q => q.Id == "keys")) PhoneTyping(PhoneData.Blobs(svc, PhoneKeyOf(1)), typing);
        Check(typing != null, "phone: (a day with the typing quest was found)");

        SortedDictionary<string, string> blobs = PhoneData.Blobs(svc, PhoneKeyOf(1));
        Lacks(blobs, "phone: no title, document, project, path, rule text or count", "Private title", "My diary", "Last will", "hidden-project", "Hidden Place", "secret word", "54321", "54,321", "9876", "7654321", "777777");
        Lacks(blobs, "phone: no stored key of an app", ".exe", "\\\\", "moon farm\\");
        Lacks(blobs, "phone: not the Windows user's name", "marlowe", "annabel");
        Lacks(blobs, "phone: no name guessed from a title, and no file's name", GuessedSites);
        List<KeyValuePair<string, double>> sites = PhoneSitesOf(blobs);
        Eq("Google Chrome|Other sites, Google Chrome|YouTube, Google Chrome|example.com", string.Join(", ", sites.ConvertAll(s => s.Key).ToArray()), "phone: the websites that are sent, in order");
        Near(stored, PhoneSiteSum(sites), "phone: the others' time is in Other sites");
        var limits = (List<object>)Obj(Json.Parse(blobs["head"]))["limits"];
        Eq("app Game, site YouTube", string.Join(", ", limits.ConvertAll(l => Str(l, "kind") + " " + Str(l, "name")).ToArray()), "phone: a limit on such a name stays on the PC");

        // earned badges that need key and mouse counting are not sent
        List<Badge> input = g.Badges.FindAll(b => b.Input && b.Earned);
        Check(input.Count > 0, "phone: (there are earned typing badges)");
        foreach (object r in (List<object>)Obj(Json.Parse(blobs["head"]), "game")["recent"]) Check(!input.Exists(b => b.Family == Str(r, "art")), "phone: a badge that counts keys or clicks is sent: " + Str(r, "art"));
    }

    static void PhoneTyping(SortedDictionary<string, string> blobs, Quest typing)
    {
        object found = ((List<object>)Obj(Json.Parse(blobs["head"]), "game")["quests"]).Find(q => Str(q, "text") == "Typing goal");
        Check(found != null, "phone: the typing quest goes as \"Typing goal\"");
        if (found == null) return;
        Eq((typing.Done ? "Done 1" : (typing.Missed ? "Missed" : "Not yet") + " 0") + " of 1", Str(found, "progress") + " " + Obj(found)["p"] + " of " + Obj(found)["of"], "phone: without its goal and count");
        Lacks(blobs, "phone: the typing quest's numbers stay on the PC", typing.Text, Game.Num(typing.Target), typing.Target.ToString(Fmt.Inv), Game.Num(typing.Progress), typing.Progress.ToString(Fmt.Inv));
    }

    static void TestPhoneSpicy()
    {
        var st = new UsageStore(NewDir());
        st.UpsertApp("bunnyquest.exe", @"D:\Games\NSFW\Bunny Quest\bunnyquest.exe", "Bunny Quest"); st.SetCategory("bunnyquest.exe", "Games");
        for (int i = 1; i <= 12; i++) { string day = "2026-12-" + i.ToString("00", Fmt.Inv); for (int h = 18; h < 24; h++) st.AddUsage(day, h, "bunnyquest.exe", "", 3000); WorkDay(st, day, 3); }
        var ids = new List<string>(); var names = new List<string>();
        foreach (object f in (IEnumerable)typeof(Game).GetField("Families", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null))
            if ((bool)f.GetType().GetField("Spicy").GetValue(f)) { ids.Add((string)f.GetType().GetField("Id").GetValue(f)); names.Add((string)f.GetType().GetField("Name").GetValue(f)); }
        Check(ids.Count >= 5, "phone: (the spicy families were found)");
        foreach (bool on in new[] { false, true })
        {
            st.EditSettings(s => s.SpicyOn = on);
            Service svc = Svc(st, new DateTime(2026, 12, 12));
            Eq(on, svc.GetGame().Badges.Exists(b => b.Earned && ids.Contains(b.Family)), "phone: (spicy badges earned with the setting " + (on ? "on)" : "off)"));
            SortedDictionary<string, string> blobs = PhoneData.Blobs(svc, PhoneKeyOf(1));
            foreach (string id in ids) Lacks(blobs, "phone: no spicy badge, the setting " + (on ? "on" : "off"), "\"" + id + "\"");
            Lacks(blobs, "phone: nor its name", names.ToArray());
            Lacks(blobs, "phone: nor a mark or a flag", "spicy", "nsfw");
        }
    }

    // ---------------------------------------------------------------- bounds, odd stores, ids, the title
    static void TestPhoneBounds()
    {
        const string d = "2026-12-23";
        var st = new UsageStore(NewDir());
        st.UpsertApp("chrome.exe", null, "Google Chrome"); st.UpsertApp("msedge.exe", null, "Microsoft Edge"); st.UpsertApp("long.exe", null, new string('x', 10000));
        st.AddUsage(d, 9, "chrome.exe", "", 3000); st.AddUsage(d, 10, "msedge.exe", "", 3000); st.AddUsage(d, 11, "long.exe", "", 60);
        for (int i = 0; i < 5000; i++) st.AddStat(d, StatKeys.Of(StatKeys.Site, i % 2 == 0 ? "chrome.exe" : "msedge.exe", "site" + i.ToString("0000", Fmt.Inv) + ".example.com"), 1);
        st.AddStat(d, StatKeys.Of(StatKeys.Site, "chrome.exe", "short.example.com"), 0.4);
        string wide = new string('w', 60) + ".example.org";
        st.AddStat(d, StatKeys.Of(StatKeys.Site, "chrome.exe", wide), 7.5);
        Service svc = Svc(st, new DateTime(2026, 12, 23));
        SortedDictionary<string, string> blobs = PhoneData.Blobs(svc, PhoneKeyOf(1));
        List<KeyValuePair<string, double>> sites = PhoneSitesOf(blobs);
        Eq(200, sites.Count, "phone: 200 websites a day at most");
        Near(5000 + 0.4 + 7.5, PhoneSiteSum(sites), "phone: and none of their time is lost");
        Check(sites.Exists(s => s.Key == "Google Chrome|" + wide.Substring(0, 63) + "\u2026" && s.Value == 7.5), "phone: a long address is cut, the biggest stay");
        Check(sites.Exists(s => s.Key == "Google Chrome|Other sites") && sites.Exists(s => s.Key == "Microsoft Edge|Other sites"), "phone: the rest goes to its own browser's Other sites");
        // equal ones by app id, then name: all of one browser before any of the other
        string first = string.CompareOrdinal(PhoneCrypto.AppId(PhoneKeyOf(1), "chrome.exe"), PhoneCrypto.AppId(PhoneKeyOf(1), "msedge.exe")) < 0 ? "Google Chrome|site0" : "Microsoft Edge|site0";
        Eq(197, sites.FindAll(s => s.Key.StartsWith(first, StringComparison.Ordinal)).Count, "phone: of equal ones the first in order stay");
        Eq(blobs["head"], PhoneData.Blobs(svc, PhoneKeyOf(1))["head"], "phone: twice the same");
        PhoneCrypto.Keys k = PhoneCrypto.Derive(PhoneCrypto.FromB64Url(PhoneData.Key));
        int size = PhoneCrypto.Seal(k, "head", PhoneCrypto.Gzip(Encoding.UTF8.GetBytes(blobs["head"]))).Length;
        Check(size < 64 * 1024, "phone: that head still fits the relay (" + size + " bytes)");
        Check(blobs["names"].Contains("\"" + new string('x', 63) + "\u2026\""), "phone: a name of 10,000 characters is cut");

        // what is dropped can give a browser its first Other sites row, which takes a place too
        var many = new List<KeyValuePair<PhoneSite, long>>();
        for (int i = 0; i < 201; i++) many.Add(new KeyValuePair<PhoneSite, long>(new PhoneSite("a" + i % 3, "s" + i + ".com"), 5000 - i));
        SortedDictionary<PhoneSite, long> kept = PhoneNames.DaySites(many);
        long sum = 0, all = 0;
        foreach (long ms in kept.Values) sum += ms;
        foreach (var kv in many) all += kv.Value;
        Check(kept.Count == 200 && sum == all, "phone: 201 sites without Other sites become 200 rows");
        many.RemoveAt(200);
        Check(PhoneNames.DaySites(many).Count == 200 && !PhoneNames.DaySites(many).ContainsKey(new PhoneSite("a0", Extract.OtherSites)), "phone: 200 stay as they are");
    }

    static void TestPhoneOddStores()
    {
        // nothing recorded
        Service empty = Svc(new UsageStore(NewDir()), new DateTime(2026, 12, 23));
        SortedDictionary<string, string> blobs = PhoneData.Blobs(empty, PhoneKeyOf(1));
        Dictionary<string, object> head = Obj(Json.Parse(blobs["head"]));
        Check(blobs.Count == 2 && head["first"] == null && ((List<object>)Obj(head, "day")["r"]).Count == 0 && !Obj(head, "day").ContainsKey("s") && !Obj(head, "day").ContainsKey("fl"), "phone: an empty store gives a head without days");
        Check(Str(head, "state") == "none" && (double)head["now"] == -1 && Str(head, "game", "top") == "" && Obj(head, "months").Count == 0, "phone: and nothing in front");

        // a private window at 1 AM: only the browser, on the day before
        var st = new UsageStore(NewDir());
        st.EditSettings(s => s.TrackTitles = true);
        Tracker tr = MakeTracker(st);
        DateTime night = new DateTime(2026, 12, 24, 1, 0, 0);
        for (int i = 0; i <= 10; i++) tr.Tick(i, night.AddSeconds(i), new Sample("firefox.exe", @"C:\Program Files\Firefox\firefox.exe", "Secret page - Reddit \u2014 Mozilla Firefox Private Browsing", 0));
        var svc = new Service(st, tr, () => new DateTime(2026, 12, 23)) { Clock = () => night.AddSeconds(10), PhoneOffsetMinutes = t => -210 };
        st.AddUsage("2026-12-23", 9, "old.exe", "", 60); st.SetIgnored("old.exe", true);
        blobs = PhoneData.Blobs(svc, PhoneKeyOf(1));
        Lacks(blobs, "phone: a private window's page stays on the PC", "Secret", "Reddit", "private");
        head = Obj(Json.Parse(blobs["head"]));
        string id = PhoneCrypto.AppId(PhoneKeyOf(1), "firefox.exe");
        var apps = (List<object>)head["apps"];
        Check(Str(head, "state") == "active" && (string)apps[(int)(double)head["now"]] == id, "phone: the browser is in front");
        Eq("2026-12-23", Str(head, "today"), "phone: 1 AM is still the day before");
        var rows = (List<object>)Obj(head, "day")["r"];
        Check(rows.Count == 2 && (double)((List<object>)rows[0])[0] == 1 && (double)((List<object>)rows[0])[3] == 10, "phone: its hour is the clock's");
        Eq("90000 90010", string.Join(" ", ((List<object>)Obj(head, "day")["fl"]).ConvertAll(x => ((double)x).ToString(Fmt.Inv)).ToArray()), "phone: first and last count on past midnight");
        Eq((night.AddSeconds(10).AddMinutes(210) - new DateTime(1970, 1, 1)).TotalSeconds, (double)head["at"], "phone: the moment in UTC, from a PC behind it");
        Eq("[Old, Other, 1]", "[" + string.Join(", ", ((List<object>)Obj(Json.Parse(blobs["names"]), "apps")[PhoneCrypto.AppId(PhoneKeyOf(1), "old.exe")]).ConvertAll(x => Convert.ToString(x, Fmt.Inv)).ToArray()) + "]", "phone: an app that is no longer tracked is flagged, not dropped");

        // paused for a while
        tr.PauseFor(60, night);
        Check(PhoneData.Blobs(svc, PhoneKeyOf(1))["head"].Contains("\"state\":\"paused\",\"now\":-1,\"until\":" + ((night.AddMinutes(270) - new DateTime(1970, 1, 1)).TotalSeconds).ToString(Fmt.Inv) + ","), "phone: a timed pause says when it ends");
        Check(PhoneNames.App(new AppInfo { Exe = "x.exe" }, null) == "X", "phone: no user name, no trouble");

        // the game failing takes only the game with it
        int asked = 0;
        svc.Clock = () => { if (++asked > 1) throw new InvalidOperationException("made up"); return night; };
        blobs = PhoneData.Blobs(svc, PhoneKeyOf(1));
        Check(Obj(Json.Parse(blobs["head"]))["game"] == null, "phone: a game that can't be had is null");
    }

    static void TestPhoneIdsAndTitle()
    {
        string dir = NewDir();
        var st = new UsageStore(dir);
        PhoneData.Fill(st);
        st.Save();
        st = new UsageStore(dir);
        Service svc = PhoneData.Open(st);

        // the background's reads keep nothing (the head: today alone, which the tray reads anyway)
        var merged = (ICollection)typeof(UsageStore).GetField("_merged", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(st);
        foreach (string m in svc.PhoneMonths()) svc.PhoneMonth(m, PhoneData.AppKey());
        svc.PhoneNamesBlob(PhoneData.AppKey());
        Eq(0, merged.Count, "phone: the months and the names leave nothing in the cache");
        SortedDictionary<string, string> one = PhoneData.Blobs(svc, PhoneData.AppKey());
        Eq(1, merged.Count, "phone: the head leaves today, nothing older");
        Eq(svc.GetPlayerCard(svc.GetGame()).Title, Str(Json.Parse(one["head"]), "game", "title"), "phone: the title is the player card's");
        st.EditSettings(s => s.GameTitle = "timekeeper");
        string title = Str(Json.Parse(PhoneData.Blobs(svc, PhoneData.AppKey())["head"]), "game", "title");
        Check(title.EndsWith(" Timekeeper", StringComparison.Ordinal) && title == svc.GetPlayerCard(svc.GetGame()).Title, "phone: a chosen title too: " + title);
        st.EditSettings(s => s.GameTitle = "");

        // another write token: other ids, the same names; the link key gives none of them
        SortedDictionary<string, string> two = PhoneData.Blobs(svc, PhoneKeyOf(7));
        byte[] fromK = PhoneCrypto.AppKey(PhoneCrypto.FromB64Url(PhoneData.Key));
        var names = new List<string>[] { new List<string>(), new List<string>() };
        for (int i = 0; i < 2; i++) foreach (object row in Obj(Json.Parse((i == 0 ? one : two)["names"]), "apps").Values) names[i].Add(string.Join("|", ((List<object>)row).ConvertAll(x => Convert.ToString(x, Fmt.Inv)).ToArray()));
        foreach (var l in names) l.Sort(string.CompareOrdinal);
        Eq(string.Join(", ", names[0].ToArray()), string.Join(", ", names[1].ToArray()), "phone: another token, the same names");
        int apps = 0;
        foreach (string exe in st.SecondsByApp().Keys)
        {
            apps++;
            string id = PhoneCrypto.AppId(PhoneData.AppKey(), exe), other = PhoneCrypto.AppId(PhoneKeyOf(7), exe), guess = PhoneCrypto.AppId(fromK, exe);
            foreach (string b in one.Keys)
            {
                Check(!two[b].Contains(id) && !one[b].Contains(other), "phone: another token, other ids (" + b + ")");
                Check(!one[b].Contains(guess) && !two[b].Contains(guess), "phone: the link key gives no id (" + b + ")");
            }
            Check(one["names"].Contains(id) && two["names"].Contains(other), "phone: every app is in the names");
        }
        Eq(14, apps, "phone: (every app was looked at)");
    }
}
