using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TimeTracker;

/// <summary>The icons of the phone view (CorePhoneIcons.cs, docs/phone/PROTOCOL.md section 3): who gets one, what is in the blobs, and
/// when they are sent. The pictures are made up; the real ones (PhoneIcons.cs) are looked at in UiTestsPhone.cs.</summary>
static partial class T
{
    static int PhoneIconCount(SortedDictionary<string, string> blobs, string what)
    {
        int n = 0;
        foreach (string json in blobs.Values) n += Obj(Json.Parse(json), what).Count;
        return n;
    }

    static void TestPhoneIcons()
    {
        const string d = "2026-12-22";
        byte[] key = PhoneKeyOf(1);
        var st = new UsageStore(NewDir());
        st.AddUsage(d, 9, "chrome.exe", "", 3000); st.AddUsage(d, 10, "code.exe", "", 2000); st.AddUsage(d, 11, "cafe.exe", "", 1000);
        foreach (string s in new[] { "GitHub", "YouTube", "example.com", "github.com/someone/secret", "letter.docx", Extract.OtherSites }) st.AddStat(d, StatKeys.Of(StatKeys.Site, "chrome.exe", s), 60);
        st.AddStat(d, StatKeys.Of(StatKeys.Site, "msedge.exe", "GitHub"), 60);
        Service svc = Svc(st, new DateTime(2026, 12, 23));
        Eq(0, svc.PhoneIconBlobs(key).Count, "phone icons: none without a maker of them");
        var asked = new List<string>();
        svc.PhoneIconOf = (name, site) => { asked.Add((site ? "site " : "") + name); return PhoneData.IconOf(name, site); };
        SortedDictionary<string, string> blobs = svc.PhoneIconBlobs(key);
        Eq("chrome.exe, code.exe, cafe.exe, site GitHub, site YouTube", string.Join(", ", asked.ToArray()), "phone icons: the apps, then the well-known sites, each once, the most used first");
        foreach (var kv in blobs)
        {
            object blob = Json.Parse(kv.Value);
            Check((double)Obj(blob)["v"] == 1 && Obj(blob).Count == 3, "phone icons: a version, apps and sites");
            foreach (var a in Obj(blob, "apps")) Check(a.Key.StartsWith(kv.Key, StringComparison.Ordinal) && a.Key.Length == 12, "phone icons: an app is where its id says");
        }
        string code = PhoneCrypto.AppId(key, "code.exe");
        var icon = (List<object>)Obj(Json.Parse(blobs[code.Substring(0, 1)]), "apps")[code];
        Check((double)icon[0] == 0 && Convert.ToBase64String(PhoneCrypto.FromB64Url((string)icon[1])) == Convert.ToBase64String(PhoneData.IconOf("code.exe", false).Png), "phone icons: the picture as it was made");
        // SHA-256 of "GitHub" begins with f, that of "YouTube" too
        Check(blobs["f"].Contains("\"sites\":{\"GitHub\":[1,\"iVBOR") && blobs["f"].Contains("],\"YouTube\":[0,\"iVBOR"), "phone icons: a site is where its name says (" + string.Join(" ", new List<string>(blobs.Keys).ToArray()) + ")");
        Check(PhoneIconCount(blobs, "apps") == 2 && PhoneIconCount(blobs, "sites") == 2, "phone icons: what has none is left out");
        Lacks(blobs, "phone icons: no stored key, address or file", ".exe", "example.com", "someone", "secret", "letter");

        // as many as there is room for, the most used first
        st = new UsageStore(NewDir());
        for (int i = 0; i < 130; i++) st.AddUsage(d, i % 24, "app" + i.ToString("000", Fmt.Inv) + ".exe", "", 1000 - i);
        List<string> known = new List<string>(Sites.Known().Keys);
        for (int i = 0; i < 80; i++) st.AddStat(d, StatKeys.Of(StatKeys.Site, "app000.exe", known[i]), 500 - i);
        svc = Svc(st, new DateTime(2026, 12, 23));
        asked.Clear();
        svc.PhoneIconOf = (name, site) => { asked.Add(name); return new PhoneIcon { Png = new byte[900] }; };
        blobs = svc.PhoneIconBlobs(key);
        Check(asked.Count == 160 && asked[99] == "app099.exe" && asked[100] == known[0] && asked[159] == known[59], "phone icons: 100 apps and 60 sites");
        Check(blobs.Count == 16 && PhoneIconCount(blobs, "apps") == 100 && PhoneIconCount(blobs, "sites") == 60, "phone icons: in 16 blobs");
        svc.PhoneIconOf = (name, site) => new PhoneIcon { Png = new byte[Service.PhoneIconBytes + (site ? 1 : 0)] };
        Eq(0, PhoneIconCount(svc.PhoneIconBlobs(key), "sites"), "phone icons: one that is too big is left out");

        // the biggest blobs there can be still fit the relay
        var noise = new Random(7);   // can't be packed any smaller
        svc.PhoneIconOf = (name, site) => { var png = new byte[7000]; noise.NextBytes(png); return new PhoneIcon { Png = png }; };
        blobs = svc.PhoneIconBlobs(key);
        PhoneCrypto.Keys k = PhoneCrypto.Derive(PhoneCrypto.FromB64Url(PhoneData.Key));
        int biggest = 0, most = 0;
        foreach (var kv in blobs)
        {
            biggest = Math.Max(biggest, PhoneCrypto.Seal(k, "i-" + kv.Key, PhoneCrypto.Gzip(Encoding.UTF8.GetBytes(kv.Value))).Length);
            most = Math.Max(most, Obj(Json.Parse(kv.Value), "apps").Count + Obj(Json.Parse(kv.Value), "sites").Count);
        }
        Check(most == 8 && biggest > 56000 && biggest < 64 * 1024, "phone icons: a full blob fits the relay (" + most + " icons, " + biggest + " bytes)");
        string first = PhoneCrypto.AppId(key, "app000.exe");
        Check(Obj(Json.Parse(blobs[first.Substring(0, 1)]), "apps").ContainsKey(first), "phone icons: what is dropped is the least used");
    }

    static void TestPhoneIconsSent()
    {
        // the names of the blobs those two apps are in differ with the key, so a rig's own key says them
        Func<PhoneRig, string, string> of = (x, exe) => "i-" + PhoneCrypto.AppId(PhoneCrypto.AppKey(WriteToken(x)), exe).Substring(0, 1);
        int made = 0;
        Func<string, bool, PhoneIcon> count = (name, site) => { made++; return PhoneData.IconOf(name, site); };
        var r = new PhoneRig(3, false) { Icons = count };
        r.Start();
        r.Svc.PhonePair();
        Eq("names head", r.Run(), "phone icons: not in the first run");
        string second = r.After(30).Run();
        Check(second.StartsWith("m-2026-12 m-2026-11 m-2026-10 ") && !second.Contains("i-") == (r.Line("icons") == null), "phone icons: the months go first (" + second + ")");
        r.Pass(60);
        string code = of(r, "code.exe"), excel = of(r, "excel.exe");
        Check(r.Blob(code).Contains("iVBOR") && r.Blob(excel).Contains("iVBOR") && r.Line("icons") != null && made == 2, "phone icons: they follow, and the head names them");
        Eq("", r.Pass(1200), "phone icons: they are sent once");

        // what brings them again: another list, or another month; and nothing else
        r.Run(); r.Start(); made = 0;
        r.Pass(7200);
        Check(made == 0 && !r.Relay.Log.Contains(code), "phone icons: after a start and for hours no icon is made again");
        r.Store.AddUsage("2026-12-23", 12, "discord.exe", "x", 900);
        string sent = r.After(300).Run(), discord = of(r, "discord.exe");
        Eq("names " + discord + " head", sent, "phone icons: a new app sends its own blob, at once");
        Eq(3, made, "phone icons: for that the list is gone through once");
        r.Store.AddUsage("2026-12-23", 13, "cafe.exe", "x", 900);
        made = 0; sent = r.After(300).Run();
        Check(sent == "names head" && made == 4, "phone icons: an app without an icon sends none (" + sent + ")");
        r.Store.AddStat("2026-12-23", StatKeys.Of(StatKeys.Site, "chrome.exe", "GitHub"), 60);
        r.Pass(300);
        Check(r.Blob("i-f") == null || !r.Blob("i-f").Contains("GitHub"), "phone icons: a new site waits for the hour");
        r.Pass(3600);
        Check(r.Blob("i-f").Contains("GitHub"), "phone icons: and then it is there");
        made = 0;
        r.Now = new DateTime(2027, 1, 1, 9, 0, 0);
        sent = r.Run();
        Check(made == 5 && !sent.Contains("i-"), "phone icons: a new month makes them again, and the same ones are not sent (" + sent + ")");
        r.Icons = (name, site) => name == "code.exe" ? PhoneData.IconOf("excel.exe", false) : count(name, site);
        r.Start(); r.Run(); r.Pass(300);
        Check(!r.Relay.Log.Contains(code), "phone icons: a new picture waits for the month");
        r.Now = new DateTime(2027, 2, 1, 9, 0, 0);
        sent = r.Run();
        Check(sent.Contains(code) && sent.EndsWith(" head"), "phone icons: with a new month it is sent (" + sent + ")");

        // apps that go
        r.Svc.ClearAll();
        sent = r.Pass(300);
        Check(sent.Contains("-" + code) && sent.Contains("-" + discord) && sent.EndsWith("head") && !r.Head.ContainsKey("icons") && r.Feed.Blobs.Count == 2, "phone icons: all data deleted: the icons too (" + sent + ")");

        // the relay says no
        r = new PhoneRig(3) { Icons = count };
        r.Relay.Answer = q => q.Path.Contains("/i-") ? Reply(413) : null;
        r.Start(); r.Run(false); r.Pass(120);
        Check(r.Status.Mode == PhoneMode.On && !r.Head.ContainsKey("icons") && r.Lines("big").Length > 0, "phone icons: too big for the relay: no problem of the user's");
        r.Relay.Answer = q => q.Path.Contains("/i-") ? Reply(429, 3000) : null;
        r.Store.AddUsage("2026-12-23", 12, "discord.exe", "x", 900);
        r.After(300).Run(false);
        Check(r.Status.Mode == PhoneMode.Problem && r.Line("icons") != null, "phone icons: a busy relay is one, as for any blob");
        r.Relay.Answer = q => null;
        r.After(3300).Run();
        Check(r.Status.Mode == PhoneMode.On && r.Blob(of(r, "discord.exe")).Contains("iVBOR"), "phone icons: and later they go up");

        // the relay lost everything
        r = new PhoneRig(3, false) { Icons = count };
        r.Start(); r.Svc.PhonePair(); r.Settle();
        r.Relay.Feeds.Clear();
        r.Idle(true); r.After(300); r.Run(false); r.Pass(300);
        Check(r.Blob(of(r, "code.exe")).Contains("iVBOR") && r.Blob(of(r, "excel.exe")).Contains("iVBOR"), "phone icons: a feed that was lost gets them again");

        // a copy from before there were icons, and a PC that has none
        r = new PhoneRig(3);
        Check(r.Line("icons") == null && !r.Head.ContainsKey("icons") && !r.Relay.Log.Exists(x => x.Contains("i-")), "phone icons: none, and nothing is said about them");
        r.Icons = count; r.Start(); r.Run();
        Check(r.Head.ContainsKey("icons") && Obj(r.Head, "icons").Count > 0, "phone icons: a link from before gets them");
    }

    static byte[] WriteToken(PhoneRig r) { byte[] k, w; Service.ReadPhoneKey(r.Dir, r.Svc.PhoneUnprotect, out k, out w); return w; }
}
