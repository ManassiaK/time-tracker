using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using TimeTracker;

/// <summary>What the phone view sends, and when (docs/phone/PROTOCOL.md, sections 4 and 5): CorePhone.cs against a relay that is
/// a few dictionaries, with a clock that stands until it is moved.</summary>
static partial class T
{
    /// <summary>Everything the rigs made up that must never reach the log.</summary>
    static readonly List<string> phoneSecrets = new List<string>();
    static int phoneRandoms;

    static byte[] PhoneBytes(int count)
    {
        using (var sha = SHA256.Create())
        {
            var b = new byte[count];
            Array.Copy(sha.ComputeHash(BitConverter.GetBytes(++phoneRandoms)), b, count);
            phoneSecrets.Add(PhoneCrypto.B64Url(b)); phoneSecrets.Add(PhoneCrypto.Hex(b)); phoneSecrets.Add(PhoneCrypto.Hex(PhoneCrypto.Derive(b).Id));
            return b;
        }
    }

    static PhoneReply Reply(int status, int retryAfter = 0) { return new PhoneReply { Status = status, RetryAfter = retryAfter, FromRelay = true }; }

    /// <summary>The relay as PROTOCOL describes it, without its limits. Log: what was asked, in short.</summary>
    sealed class PhoneRelay
    {
        public sealed class Feed { public string Token; public bool Dead; public readonly SortedDictionary<string, byte[]> Blobs = new SortedDictionary<string, byte[]>(StringComparer.Ordinal); }
        public readonly Dictionary<string, Feed> Feeds = new Dictionary<string, Feed>();
        public readonly Dictionary<string, byte[]> Codes = new Dictionary<string, byte[]>();   // null: used
        public readonly List<string> Log = new List<string>();
        public Func<PhoneRequest, PhoneReply> Answer = q => null;   // null: as usual
        public int Every = 300, Puts;
        public bool Stale;   // a blob changed since the last head

        public PhoneReply Send(PhoneRequest q)
        {
            string[] p = q.Path.Split('/');   // "", v1, f or p, id, name
            string name = p.Length > 4 ? p[4] : null;
            Log.Add(p[2] == "p" ? (name ?? "code") : name == null ? "drop" : q.Method == "DELETE" ? "-" + name : name);
            PhoneReply own = Answer(q);
            if (own != null) return own;
            if (q.Token == null != (p[2] == "p")) return Reply(401);
            if (q.Body != null && (q.Body.Length < 68 || q.Body[0] != 'T' || q.Method == "DELETE")) return Reply(400);
            string id = p[3];
            if (p[2] == "p")
            {
                byte[] kept;
                bool there = Codes.TryGetValue(id, out kept);
                if (name == null) { if (there) return Reply(409); Codes[id] = q.Body; return Reply(201); }
                if (!there) return Reply(404);
                if (kept == null) return Reply(410);
                Codes[id] = null;
                return new PhoneReply { Status = 200, Body = kept, FromRelay = true };
            }
            Feed f;
            bool had = Feeds.TryGetValue(id, out f);
            if (had && f.Token != q.Token) return Reply(401);
            if (q.Method == "DELETE")
            {
                if (!had) return Reply(404);
                if (name == null) { f.Dead = true; f.Blobs.Clear(); }
                else if (f.Blobs.Remove(name)) Stale = true;
                return Reply(204);
            }
            bool made = !had || f.Dead;
            if (!had) Feeds[id] = f = new Feed { Token = q.Token };
            f.Dead = false;
            f.Blobs[name] = q.Body;
            Puts++;
            Stale = name != "head";
            return new PhoneReply { Status = made ? 201 : 200, FromRelay = true, Body = Encoding.ASCII.GetBytes("{\"every\":" + Every.ToString(Fmt.Inv) + "}") };
        }
    }

    /// <summary>A data folder with its service, a relay and a clock.</summary>
    sealed class PhoneRig
    {
        public readonly string Dir = NewDir();
        public readonly PhoneRelay Relay = new PhoneRelay();
        public DateTime Now = new DateTime(2026, 12, 23, 15, 0, 0);
        public UsageStore Store; public Tracker Tracker; public Service Svc;
        public Func<string, bool, PhoneIcon> Icons;   // null: this PC sends none
        double _mono;

        /// <summary>months: with a day of data each, the last of them this one, plus yesterday and today.</summary>
        public PhoneRig(int months = 3, bool pair = true)
        {
            Store = new UsageStore(Dir);
            for (int i = 0; i < months; i++) Day(new DateTime(2026, 12, 5).AddMonths(-i));
            Day(new DateTime(2026, 12, 22));
            Day(new DateTime(2026, 12, 23));
            Start();
            if (pair) { Svc.PhonePair(); Settle(); }
        }

        public void Day(DateTime d)
        {
            Store.AddUsage(Fmt.Iso(d), 10, "code.exe", "x", 1800 + d.Day + d.Month / 8.0);
            Store.AddUsage(Fmt.Iso(d), 11, "excel.exe", "x", 600);
            Store.AddStat(Fmt.Iso(d), StatKeys.On, 5000);
        }

        /// <summary>The program starts (again) on this folder.</summary>
        public void Start()
        {
            Store.Save();
            Store = new UsageStore(Dir);
            Tracker = new Tracker(Store, () => null, p => null, 1.0);
            Svc = new Service(Store, Tracker, () => Tracker.LogicalDay(Now, 4))
            {
                Clock = () => Now, PhoneOffsetMinutes = t => 60, PhoneUserName = "robin", PhoneRandom = PhoneBytes, PhoneMaySend = true, PhoneIconOf = Icons,
                PhoneProtect = b => Array.ConvertAll(b, x => (byte)(x ^ 0x5A)), PhoneUnprotect = b => Array.ConvertAll(b, x => (byte)(x ^ 0x5A))
            };
            Front("code.exe");
        }

        public void Front(string exe, double idle = 0) { Tracker.Tick(_mono += 100, Now, new Sample(exe, null, "x", idle)); }
        public void Idle(bool away) { Front("code.exe", away ? 100000 : 0); }
        public PhoneRig After(int seconds) { Now = Now.AddSeconds(seconds); return this; }
        public bool Due { get { return Svc.PhoneDue(Now); } }
        public PhoneInfo Status { get { return Svc.PhoneStatus(Now); } }

        /// <summary>One run: what it asked, in order. whole: it came to its end, so the head fits what lies there.</summary>
        public string Run(bool whole = true)
        {
            Relay.Log.Clear();
            Svc.PhoneSync(Now, Relay.Send);
            Holds(whole);
            return string.Join(" ", Relay.Log.ToArray());
        }

        /// <summary>Goes on as the program does, every 30 seconds, for so long. What was asked, runs apart by "|"; those that asked
        /// nothing only count in Runs.</summary>
        public string Pass(int seconds)
        {
            var asked = new List<string>();
            Runs = 0;
            for (int s = 0; s < seconds; s += 30) if (After(30).Due) { Runs++; string run = Run(); if (run != "") asked.Add(run); }
            return string.Join("|", asked.ToArray());
        }
        public int Runs;
        public void Settle() { Run(); Pass(180); }

        public string Line(string name) { string[] all = Lines(name); return all.Length > 0 ? all[0] : null; }
        public string[] Lines(string name)
        {
            string file = Path.Combine(Dir, Service.PhoneStateFile);
            if (!File.Exists(file)) return new string[0];
            return Array.ConvertAll(Array.FindAll(File.ReadAllText(file).Split('\n'), l => l.StartsWith(name + "=", StringComparison.Ordinal)), l => l.Substring(name.Length + 1));
        }
        public byte[] Key { get { byte[] k, w; return Service.ReadPhoneKey(Dir, Svc.PhoneUnprotect, out k, out w) ? k : null; } }
        public PhoneRelay.Feed Feed { get { PhoneRelay.Feed f; return Key != null && Relay.Feeds.TryGetValue(PhoneCrypto.Hex(PhoneCrypto.Derive(Key).Id), out f) ? f : null; } }
        public string Blob(string name)
        {
            byte[] sealedBlob;
            return Feed != null && Feed.Blobs.TryGetValue(name, out sealedBlob) ? Encoding.UTF8.GetString(PhoneCrypto.Gunzip(PhoneCrypto.Open(PhoneCrypto.Derive(Key), name, sealedBlob))) : null;
        }
        public Dictionary<string, object> Head { get { return Obj(Json.Parse(Blob("head"))); } }
        public string MonthsNamed { get { return string.Join(" ", new List<string>(Obj(Head, "months").Keys).ToArray()); } }

        /// <summary>Every blob there opens with the key under its own name and is JSON; and after a whole run the head names just
        /// what lies there, or some of it while there is more.</summary>
        void Holds(bool whole)
        {
            if (Relay.Log.Count == 0 || Feed == null || Feed.Dead) return;
            var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in Feed.Blobs.Keys)
            {
                string json = Blob(name);
                Check((double)Obj(Json.Parse(json))["v"] == 1, "phone sync: " + name + " is a blob of version 1");
                hashes[name] = PhoneData.Hash(json);
            }
            if (!whole) return;
            Check(!Relay.Stale, "phone sync: the head goes up after everything it names");
            Dictionary<string, object> head = Head;
            string there = "", named = "";
            foreach (var kv in Obj(head, "months")) named += kv.Key + kv.Value + " ";
            foreach (var kv in hashes)
                if (kv.Key.StartsWith("m-", StringComparison.Ordinal) && (!(bool)head["more"] || named.Contains(kv.Key.Substring(2)))) there += kv.Key.Substring(2) + kv.Value + " ";
            Eq(there + hashes["names"], named + head["names"], "phone sync: the head names what is there");
            there = named = "";
            if (head.ContainsKey("icons")) foreach (var kv in Obj(head, "icons")) named += kv.Key + kv.Value + " ";
            foreach (var kv in hashes) if (kv.Key.StartsWith("i-", StringComparison.Ordinal)) there += kv.Key.Substring(2) + kv.Value + " ";
            Eq(there, named, "phone sync: the head names the icons that are there");
        }
    }

    static void TestPhoneSync()
    {
        // the first time: today at once, then the months, newest first, twelve a run
        var r = new PhoneRig(30, false);
        Check(!r.Due && r.Status.Mode == PhoneMode.Off && r.Run() == "" && r.Key == null, "phone sync: off, nothing is due and nothing is asked");
        r.Svc.PhonePair();
        Check(r.Due && r.Status.Mode == PhoneMode.On, "phone sync: set up, a run is due at once");
        Eq("names head", r.Run(), "phone sync: the first run sends today only");
        Check((bool)r.Head["more"] && r.MonthsNamed == "", "phone sync: the first head says there is more");
        Eq("Sending older months\u2026", r.Status.Text, "phone sync: the status while months are missing");
        Check(!r.After(29).Due && r.After(1).Due, "phone sync: the next months come 30 seconds later");
        string twelve = r.Run();
        Check(twelve.StartsWith("m-2026-12 m-2026-11 m-2026-10 ") && twelve.EndsWith(" m-2025-12 head"), "phone sync: yesterday's month and twelve more, newest first (" + twelve + ")");
        Check((bool)r.Head["more"] && r.Line("all") == null, "phone sync: still more");
        r.After(30).Run();
        Eq("m-2024-11 m-2024-10 m-2024-09 m-2024-08 m-2024-07 head", r.After(30).Run(), "phone sync: the last five months");
        Check(!(bool)r.Head["more"] && r.Line("all") != null && r.Status.Text == "Last sent just now.", "phone sync: everything is there");
        Check(!r.After(299).Due && r.After(1).Due, "phone sync: from then on every 5 minutes");
        Eq("Last sent 5 minutes ago.", r.Status.Text, "phone sync: the status says how long ago");

        // a start looks at everything once and sends nothing that is there
        r.Start();
        Check(r.Due && r.Run() == "" && r.Pass(120) == "" && r.Runs == 3 && r.Pass(150) == "" && r.Runs == 0, "phone sync: after a start all months are checked, not sent");
        File.Delete(Path.Combine(r.Dir, Service.PhoneStateFile));
        r.Start();
        Eq("names head", r.Run(), "phone sync: a lost phone.state: today first");
        Check(r.Pass(90).Split(' ', '|').Length == 33 && r.Line("all") != null && r.Runs == 3, "phone sync: then every month again");

        // nothing happened: only the heartbeat
        r = new PhoneRig();
        r.After(300).Run();
        DateTime sent = r.Now;
        r.Idle(true);
        r.After(300);
        Eq("head", r.Run(), "phone sync: idle is news");
        for (int i = 0; i < 5; i++)
        {
            r.Store.AddStat("2026-12-23", StatKeys.On, 290);
            Eq("", r.After(300).Run(), "phone sync: the PC being on is no news");
        }
        Eq("head", r.After(300).Run(), "phone sync: after half an hour the head goes up all the same");

        // no past days, and no days at all
        r = new PhoneRig(0, false);
        r.Store.DeleteUsage("code.exe", "2026-12-22"); r.Store.DeleteUsage("excel.exe", "2026-12-22");
        r.Svc.PhonePair();
        Check(r.Run() == "names head" && !(bool)r.Head["more"] && !r.After(30).Due, "phone sync: only today: one run and it is all there");
    }

    static void TestPhoneSyncWaits()
    {
        var r = new PhoneRig();
        r.After(300).Run();
        r.Idle(true);
        Check(!r.After(30).Due && r.After(30).Due && r.Run() == "head" && (string)r.Head["state"] == "idle", "phone sync: a new state goes up after a minute");
        r.Idle(false);
        r.After(60).Run();
        r.Front("excel.exe");
        Check(!r.After(60).Due && !r.After(180).Due && r.After(60).Due && r.Run() == "head", "phone sync: another app in front waits for the 5 minutes");
        r.After(3600).Run();
        for (int i = 0; i < 6; i++) { r.Idle(i % 2 == 0); Check(r.After(60).Due, "phone sync: change " + (i + 1) + " within the hour"); r.Run(); }
        r.Idle(true);
        Check(!r.After(60).Due && !r.After(210).Due && r.After(30).Due, "phone sync: the seventh change waits for the 5 minutes");

        r.Run();
        r.Relay.Puts = 0;
        for (int i = 0; i < 360; i++) { r.Idle(i % 2 == 0); r.Pass(60); }
        Check(r.Relay.Puts > 75 && r.Relay.Puts < 100, "phone sync: a state that changes every minute for six hours: " + r.Relay.Puts + " uploads, of the relay's 400 a day");

        // the clock put back an hour
        r.Now = r.Now.AddHours(-1);
        Check(r.Due && r.Run() == "head" && !r.Due, "phone sync: a clock set back doesn't stop it");

        // the relay's brake
        r = new PhoneRig();
        r.Relay.Every = 600;
        r.Idle(true); r.After(300).Run();
        Check(!r.After(570).Due && r.After(30).Due, "phone sync: every 600: a routine run every 10 minutes");
        r.Run(); r.Idle(false);
        Check(!r.After(90).Due && r.After(30).Due, "phone sync: every 600: a new state after two minutes");
        r.Relay.Answer = q => Reply(0); r.Run(false);
        Check(!r.After(210).Due && r.After(30).Due, "phone sync: every 600: 4 minutes after a failure");
        r = new PhoneRig(30, false);
        r.Relay.Every = 600;
        r.Svc.PhonePair(); r.Run();
        Check(!r.After(30).Due && r.After(30).Due, "phone sync: every 600: older months once a minute");
    }

    static void TestPhoneSyncChanges()
    {
        var r = new PhoneRig(30);
        r.Pass(60);
        r.Store.SetDayTotal("code.exe", "2026-07-05", 3000);
        Eq("m-2026-07 head", r.After(300).Run(), "phone sync: an edited day sends its month");
        r.Svc.DeleteUsage("excel.exe", "2026-06-05");
        Eq("m-2026-06 head", r.Pass(600), "phone sync: so does a deleted app");
        r.Store.SetCustomName("excel.exe", "Tables");
        Eq("names head", r.After(300).Run(), "phone sync: a new name sends the names");
        Eq("", r.Pass(300), "phone sync: and that is all");

        // a change that can reach every day, seen by a run that succeeds: the others follow
        for (int i = 0; i < 30; i++) r.Store.SetDayTotal("code.exe", Fmt.Iso(new DateTime(2026, 12, 5).AddMonths(-i)), 1234);
        string all = r.Pass(420);
        Check(r.Runs == 3 && all.Split(' ', '|').Length == 33 && all.EndsWith("m-2024-07 head"), "phone sync: all thirty months, twelve a run (" + all + ")");

        // the same with a failure in the middle
        for (int i = 0; i < 30; i++) r.Store.SetDayTotal("code.exe", Fmt.Iso(new DateTime(2026, 12, 5).AddMonths(-i)), 2345);
        r.Relay.Answer = q => q.Path.EndsWith("m-2026-03") ? Reply(0) : null;
        r.After(300).Run(false);
        r.Relay.Answer = q => null;
        all = r.Pass(300);
        Check(all.StartsWith("m-2026-03 m-2026-02 ") && all.EndsWith("m-2024-07 head"), "phone sync: after a failure it goes on where it stopped (" + all + ")");

        // the day ends
        r = new PhoneRig();
        r.Now = new DateTime(2026, 12, 24, 3, 59, 0);
        r.Run();
        r.Now = new DateTime(2026, 12, 24, 4, 5, 0);
        Eq("m-2026-12 head", r.Run(), "phone sync: the day that ended goes into its month, before the head");
        Check(r.Blob("m-2026-12").Contains("\"d\":\"2026-12-23\"") && (string)r.Head["today"] == "2026-12-24", "phone sync: with that day in it");
        r.Now = new DateTime(2026, 12, 31, 20, 0, 0);
        r.Day(r.Now);
        r.Run();
        r.Now = new DateTime(2027, 1, 2, 10, 0, 0);
        Eq("m-2026-12 head", r.Run(), "phone sync: a month's end slept through");
        Check(r.Blob("m-2026-12").Contains("\"d\":\"2026-12-31\"") && r.MonthsNamed == "2026-10 2026-11 2026-12", "phone sync: the 31st is in");

        // days that go
        r = new PhoneRig();
        r.Svc.DeleteUsage("code.exe", "2026-10-05"); r.Svc.DeleteUsage("excel.exe", "2026-10-05");
        Eq("-m-2026-10 head", r.Pass(300), "phone sync: a month without days is deleted");
        Eq("2026-11 2026-12", r.MonthsNamed, "phone sync: and the head no longer names it");
        r.Svc.ClearAll();
        Eq("-m-2026-12 -m-2026-11 names head", r.Pass(300), "phone sync: all data deleted: every month goes");
        Check(r.Head["first"] == null && r.MonthsNamed == "" && r.Feed.Blobs.Count == 2, "phone sync: and the head is one of an empty history");

        // the files stay out of backups, and a restore leaves them alone
        r = new PhoneRig();
        r.Store.CreateBackup("kept");
        string key = Path.Combine(r.Dir, Service.PhoneKeyFile), state = Path.Combine(r.Dir, Service.PhoneStateFile), was = File.ReadAllText(key) + File.ReadAllText(state);
        Check(Directory.GetFiles(Path.Combine(r.Store.BackupRoot, "kept"), "phone.*").Length == 0, "phone sync: a backup holds neither file");
        r.Svc.RestoreBackup("kept");
        Eq(was, File.ReadAllText(key) + File.ReadAllText(state), "phone sync: a restore touches neither");
        Eq("", r.Pass(300), "phone sync: the restored data is the same: nothing to send");
    }

    static void TestPhoneSyncAnswers()
    {
        // no answer: 2 minutes, then every 10
        var r = new PhoneRig();
        r.Idle(true);
        r.Relay.Answer = q => new PhoneReply();
        Eq("head", r.After(300).Run(false), "phone sync: it tries");
        Check(r.Status.Mode == PhoneMode.Problem && r.Status.Text == "Couldn't reach the relay since 3:08 PM. Trying again." && r.Line("problem").StartsWith("0 "), "phone sync: no answer: " + r.Status.Text);
        Check(!r.After(90).Due && r.After(30).Due, "phone sync: again after 2 minutes");
        r.Relay.Answer = q => new PhoneReply { Status = 200, Body = Encoding.ASCII.GetBytes("<html>") };   // a proxy's page
        r.Run(false);
        Check(!r.After(570).Due && r.After(30).Due, "phone sync: then every 10");
        r.Run(false);
        Check(!r.After(570).Due && r.After(30).Due && r.Status.Text.Contains("since 3:08 PM"), "phone sync: and every 10, since the first time");
        r.Start();
        Check(r.Status.Text.Contains("since 3:08 PM") && r.Due, "phone sync: a start remembers the problem and tries at once");
        r.Relay.Answer = q => null;
        Eq("head", r.Run(), "phone sync: nothing new, but only an answer says it is back");
        Check(r.Status.Mode == PhoneMode.On && r.Line("problem") == null, "phone sync: a success clears it");

        // 400: a bug, 403: six hours, 429 and 503: as the relay says, ten minutes at least
        r = new PhoneRig();
        bool away = false;
        foreach (int status in new[] { 503, 429, 400, 500, 403 })
            foreach (int after in status == 503 || status == 429 ? new[] { 7200, 60 } : new[] { 0 })
            {
                r.Idle(away = !away);
                r.Relay.Answer = q => Reply(status, after);
                r.After(300).Run(false);
                int wait = status == 403 ? 21600 : status == 429 || status == 503 ? Math.Max(600, after) : 120;
                Check(!r.After(wait - 30).Due && r.After(30).Due, "phone sync: after a " + status + " (" + after + ") again in " + wait + " s");
                Eq(status.ToString(), r.Line("problem").Split(' ')[0], "phone sync: a " + status + " is noted");
                string text = status == 403 ? "The relay isn't taking new PCs right now." : status == 400 || status == 500 ? "The relay refused an upload." : "The relay is taking a break. ";
                r.After(-60);
                Check(r.Status.Mode == PhoneMode.Problem && r.Status.Text.StartsWith(text), "phone sync: the status after a " + status + ": " + r.Status.Text);
                if (status == 503 && after == 7200) Eq("The relay is taking a break. Next try at 5:08 PM.", r.Status.Text, "phone sync: with the time of the next try");
                r.Relay.Answer = q => null;
                Check(r.After(60).Run() == "head" && r.Status.Mode == PhoneMode.On, "phone sync: fine again after a " + status);
            }

        // 401: this key is done, also after a start
        r = new PhoneRig();
        r.Idle(true);
        r.Feed.Token = "another";
        r.After(300).Run(false);
        Check(r.Status.Text.Contains("Disconnect phones") && !r.After(86400).Due && r.Run(false) == "", "phone sync: a 401 stops this key");
        r.Start();
        Check(!r.Due && r.Status.Mode == PhoneMode.Problem, "phone sync: also after a start");
        r.Svc.PhoneNewCode();
        Check(r.Due && r.Run(false) == "code" && !r.Due, "phone sync: a code still goes out, no upload");
        r.Svc.PhoneDisconnect();
        Eq("take drop names head", r.Run(), "phone sync: a new key starts afresh, and the 401 to the old feed's delete is no matter");
        Check(r.Status.Mode == PhoneMode.On && r.Line("drop") == null, "phone sync: the old feed is given up");

        // 413
        r = new PhoneRig();
        r.Relay.Answer = q => q.Path.EndsWith("m-2026-11") && q.Method == "PUT" ? Reply(413) : null;
        r.Store.SetDayTotal("code.exe", "2026-11-05", 4000);
        Eq("m-2026-11 -m-2026-11 head", r.After(300).Run(), "phone sync: too big: the older copy goes, the rest goes on");
        Check(r.MonthsNamed == "2026-10 2026-12" && r.Line("big").StartsWith("m-2026-11 "), "phone sync: the head doesn't name it");
        Check(r.Status.Mode == PhoneMode.Problem && r.Status.Text.Contains("too big"), "phone sync: the status says so, whatever else went well");
        r.Relay.Answer = q => null;
        r.Store.SetCategory("excel.exe", "Games");   // every month is looked at again
        Eq("names head", r.After(300).Run(), "phone sync: it isn't tried again as it is");
        r.Store.SetDayTotal("code.exe", "2026-11-05", 4100);
        Eq("m-2026-11 head", r.After(300).Run(), "phone sync: it is when it changed");
        Check(r.Line("big") == null && r.Status.Mode == PhoneMode.On, "phone sync: and then all is well");
        r.Relay.Answer = q => q.Path.EndsWith("/head") || q.Path.EndsWith("/names") ? Reply(413) : null;
        r.Store.SetCustomName("code.exe", "Editor"); r.Idle(true);
        Eq("names head", r.After(300).Run(false), "phone sync: names and a head that are too big");
        Eq("", r.After(300).Run(false), "phone sync: neither is tried again");
        r.Relay.Answer = q => null;
        r.Store.SetCustomName("code.exe", "Code"); r.Idle(false);
        Check(r.After(300).Run() == "head" && r.Line("big") == null, "phone sync: the names as they were: only the head goes up");

        // 201 where there was a feed: the relay lost it
        r = new PhoneRig();
        r.Relay.Feeds.Clear();
        r.Store.SetDayTotal("code.exe", "2026-11-05", 4000);
        Eq("m-2026-11", r.After(300).Run(false), "phone sync: the relay lost the feed: the run ends");
        Check(r.Line("m-2026-11") != null && r.Line("m-2026-12") == null && r.Line("all") == null && r.Line("today") == null && r.Line("names") == null, "phone sync: and everything but this is forgotten");
        Eq("names head|m-2026-12 m-2026-10 head", r.Pass(90), "phone sync: it all goes up again");
        r.Relay.Feeds.Clear();
        r.Idle(true);
        r.After(300).Run(false);
        Check(r.Line("head") != null && r.Line("today") == null && r.Line("all") == null, "phone sync: the same found out by a head");
        Eq("names head|m-2026-12 m-2026-11 m-2026-10 head", r.Pass(90), "phone sync: and again");
        Check(!(bool)r.Head["more"], "phone sync: until all is there");
    }

    static void TestPhoneLinkEnds()
    {
        // turned off: the relay's copy goes with the next run
        var r = new PhoneRig();
        PhoneRelay.Feed feed = r.Feed;
        r.Svc.PhoneUnpair();
        Check(r.Key == null && r.Status.Mode == PhoneMode.Off && r.Due && r.Lines("drop").Length == 1 && r.Line("names") == null, "phone link: off at once, with the feed noted");
        r.Relay.Answer = q => new PhoneReply();
        Eq("drop", r.Run(), "phone link: it tries to delete it");
        Check(!r.After(90).Due && r.After(30).Due && r.Run() == "drop" && !r.After(570).Due && r.After(30).Due, "phone link: again in 2 minutes, then every 10");
        r.Start();
        Check(r.Due && r.Run() == "drop" && r.Status.Text.StartsWith("No more updates are sent."), "phone link: also after a start");
        r.Relay.Answer = q => Reply(503, 60);
        r.After(600).Run();
        Eq(1, r.Lines("drop").Length, "phone link: a 503 leaves it for the next time");
        r.Relay.Answer = q => null;
        r.After(600).Run();
        Check(feed.Dead && r.Lines("drop").Length == 0 && !r.After(86400).Due && r.Status.Text.StartsWith("Nothing is sent."), "phone link: deleted, and nothing more is due");

        // given up after 30 days
        r = new PhoneRig();
        r.Svc.PhoneUnpair();
        r.Relay.Answer = q => new PhoneReply();
        r.After(29 * 86400).Run();
        Eq(1, r.Lines("drop").Length, "phone link: after 29 days it still tries");
        Check(r.After(86400).Due && r.Run() == "" && r.Lines("drop").Length == 0, "phone link: after 30 it gives up");

        // whatever the relay says to an old feed's delete, the live one goes on
        r = new PhoneRig();
        foreach (int status in new[] { 400, 401, 404, 410, 429, 503 })
        {
            r.Svc.PhoneDisconnect();
            r.Relay.Answer = q => q.Method == "DELETE" ? Reply(status, 7200) : null;
            Eq("drop names head", r.Run(), "phone link: the uploads follow a " + status + " to the old feed");
            Eq(status == 429 || status == 503 ? 1 : 0, r.Lines("drop").Length, "phone link: the old feed after a " + status);
            Check(r.Status.Mode == PhoneMode.On && r.Line("problem") == null && !r.After(29).Due && r.After(1).Due, "phone link: no problem, no other wait after a " + status);
            r.Relay.Answer = q => null;
            r.Pass(90);
        }

        // turned off in the middle of a run
        r = new PhoneRig();
        r.Store.SetDayTotal("code.exe", "2026-12-05", 4000); r.Store.SetDayTotal("code.exe", "2026-11-05", 4000);
        r.Relay.Answer = q => { if (q.Method == "PUT") r.Svc.PhoneUnpair(); return null; };
        Eq("m-2026-12", r.After(300).Run(false), "phone link: turned off during a run: no upload after that");
        Check(r.Lines("drop").Length == 1 && r.Line("m-2026-12") == null && r.Due, "phone link: nothing of the run is noted, the delete waits");
        Check(r.Run() == "drop" && r.Lines("drop").Length == 0, "phone link: and comes next");

        // a new key in the middle of a run, the clock standing still
        r = new PhoneRig();
        byte[] old = r.Key;
        string made = r.Line("made"), before = r.Blob("m-2026-12");
        feed = r.Feed;
        r.Store.SetDayTotal("code.exe", "2026-12-05", 4000);
        r.Relay.Answer = q => { if (q.Path.EndsWith("m-2026-12") && r.Key != null && PhoneCrypto.Hex(r.Key) == PhoneCrypto.Hex(old)) { r.Svc.PhoneDisconnect(); r.Svc.PhoneDisconnect(); } return null; };
        r.After(300).Run(false);
        Check(PhoneCrypto.Hex(r.Key) != PhoneCrypto.Hex(old) && r.Line("made") != made && r.Lines("m-2026-12").Length == 0 && r.Lines("drop").Length == 2, "phone link: a new key during a run: nothing of the old run reaches it");
        Eq("drop drop names head|m-2026-12 m-2026-11 m-2026-10 head", r.Pass(90), "phone link: the old feeds go, the new one gets everything");
        Check(feed.Dead && r.Blob("m-2026-12") != before && r.Lines("drop").Length == 0, "phone link: under other app ids");
        string file = Path.Combine(r.Dir, Service.PhoneStateFile);
        File.WriteAllText(file, File.ReadAllText(file).Replace("made=" + r.Line("made"), "made=" + made));
        r.Start();
        Eq("names head", r.Run(), "phone link: a phone.state of another key counts for nothing");

        // two keys within one second, off in between
        r = new PhoneRig(1, false);
        r.Svc.PhonePair(); made = r.Line("made");
        r.Svc.PhoneUnpair(); r.Svc.PhonePair();
        Check(long.Parse(r.Line("made"), Fmt.Inv) == long.Parse(made, Fmt.Inv) + 1, "phone link: two keys never have the same time");
        r.Svc.PhonePair();
        Eq(1, r.Lines("drop").Length, "phone link: set up while it is on changes nothing");

        // a key this account can't open: off, and left alone
        r = new PhoneRig();
        string keyFile = Path.Combine(r.Dir, Service.PhoneKeyFile), was = File.ReadAllText(keyFile);
        foreach (Func<byte[], byte[]> refuses in new Func<byte[], byte[]>[] { b => null, b => { throw new CryptographicException("no"); }, b => new byte[5] })
        {
            r.Start();
            r.Svc.PhoneUnprotect = refuses;
            r.Svc.PhoneUnpair(); r.Svc.PhoneNewCode();
            Check(r.Status.Mode == PhoneMode.Off && !r.Due && r.Run() == "" && File.ReadAllText(keyFile) == was, "phone link: a key that doesn't open is off and stays as it is");
        }
        foreach (string bad in new[] { was.Replace("v=1", "v=2"), was.Replace("token=", "taken="), was.Replace("made=", "male="), "", "key", was.Replace("key=", "key=*") })
        {
            File.WriteAllText(keyFile, bad);
            r.Start();
            Check(r.Status.Mode == PhoneMode.Off && !r.Due, "phone link: a damaged key is off");
        }
        r.Svc.PhonePair();
        Check(r.Status.Mode == PhoneMode.On && r.Key != null, "phone link: set up writes a new one over it");
        File.WriteAllText(Path.Combine(r.Dir, Service.PhoneStateFile), "v=1\nmade=" + r.Line("made") + "\nm-=x\nm-2026-99=x\ntoday=never\nproblem=\nproblem=x 1\nbig=\ndrop=1 2\nsent=-5\n=\n\nnonsense");
        r.Start();
        Eq("names head", r.Run(), "phone link: a damaged phone.state is as good as none");

        // the gates: read-only data, no protection, not allowed to send
        r = new PhoneRig();
        r.Svc.PhoneNewCode(); r.Run(); r.Svc.PhoneDisconnect();
        r.Svc.PhoneMaySend = false;
        Check(!r.After(3600).Due && r.Run() == "", "phone link: not allowed to send: no code, no delete, no upload");
        Eq(PhoneMode.Unavailable, r.Status.Mode, "phone link: and the page says it can't be had");
        r.Svc.PhoneMaySend = true;
        r.Svc.PhoneProtect = null;
        r.Start(); r.Svc.PhoneUnprotect = null;
        Check(!r.Due && r.Status.Mode == PhoneMode.Unavailable && r.Run() == "", "phone link: without Windows' protection it can't be had");
        Throws(() => r.Svc.PhonePair(), "phone link: setting it up then");
        r = new PhoneRig(1, false);
        r.Store.Save();
        File.AppendAllText(Path.Combine(r.Dir, "settings.ini"), "data_version=99\n");
        r.Store = new UsageStore(r.Dir);
        r.Svc = new Service(r.Store, r.Tracker, () => r.Now) { PhoneMaySend = true, PhoneProtect = b => b, PhoneUnprotect = b => b };
        Check(r.Store.ReadOnly && !r.Due && r.Status.Mode == PhoneMode.Unavailable && r.Run() == "", "phone link: read-only data: unavailable");
        Throws(() => r.Svc.PhonePair(), "phone link: read-only data can't be paired");
        Eq(0, Directory.GetFiles(r.Dir, "phone.*").Length, "phone link: and nothing is written");

        // a folder that can't be written: nothing changed
        r = new PhoneRig();
        using (File.Open(Path.Combine(r.Dir, Service.PhoneKeyFile), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Throws(() => r.Svc.PhoneDisconnect(), "phone link: a key file in use");
            Throws(() => r.Svc.PhoneUnpair(), "phone link: a key file in use, turning off");
        }
        r.Idle(true);
        Check(r.Lines("drop").Length == 0 && r.After(300).Run() == "head", "phone link: then the old link goes on");
    }

    static void TestPhoneCodes()
    {
        var r = new PhoneRig();
        r.After(300).Run();
        r.Svc.PhoneNewCode();
        Check(r.Due && r.Svc.PhoneCodeNow.Step == PhoneCodeStep.Waiting && r.Svc.PhoneCodeNow.Link == null, "phone code: it waits for the relay");
        Eq("code", r.Run(), "phone code: a run for the code alone");
        PhoneCodeInfo shown = r.Svc.PhoneCodeNow;
        Check(shown.Step == PhoneCodeStep.Ready && shown.Link.Length == 70 && shown.Link.StartsWith(Service.PhoneLinkStart) && !r.Due, "phone code: there it is");
        byte[] p = PhoneCrypto.FromB64Url(shown.Link.Substring(Service.PhoneLinkStart.Length));
        string id = PhoneCrypto.Hex(PhoneCrypto.Derive(p).Id);
        byte[] blob = r.Relay.Codes[id];
        Eq("{\"v\":1,\"k\":\"" + PhoneCrypto.B64Url(r.Key) + "\"}", Encoding.UTF8.GetString(PhoneCrypto.Gunzip(PhoneCrypto.Open(PhoneCrypto.Derive(p), "pair", blob))), "phone code: the code opens it, and the link key is in it");
        Check(PhoneCrypto.Open(PhoneCrypto.Derive(r.Key), "pair", blob) == null, "phone code: the link key doesn't open it");
        string files = File.ReadAllText(Path.Combine(r.Dir, Service.PhoneKeyFile)) + File.ReadAllText(Path.Combine(r.Dir, Service.PhoneStateFile));
        Check(!files.Contains(PhoneCrypto.B64Url(p)) && !files.Contains(id) && !files.Contains(PhoneCrypto.B64Url(r.Key)), "phone code: neither file holds the code, nor the key as it is");

        // hidden: withdrawn, before anything else
        r.Svc.PhoneForgetCode();
        Check(r.Svc.PhoneCodeNow.Step == PhoneCodeStep.None && r.Svc.PhoneCodeNow.Link == null && r.Due, "phone code: hidden, and a run is due");
        r.Idle(true);
        Eq("take head", r.After(300).Run(), "phone code: the first thing a run does is take the code");
        Check(r.Relay.Codes[id] == null && r.Svc.PhoneCodeNow.Text == null && !r.Due, "phone code: nobody else gets it any more");

        // a phone was faster
        r.Svc.PhoneNewCode(); r.Run();
        r.Relay.Send(new PhoneRequest { Method = "POST", Path = "/v1/p/" + PhoneCrypto.Hex(PhoneCrypto.Derive(PhoneCrypto.FromB64Url(r.Svc.PhoneCodeNow.Link.Substring(Service.PhoneLinkStart.Length))).Id) + "/take" });
        r.Svc.PhoneForgetCode();
        r.Run();
        Eq("A phone used this code.", r.Svc.PhoneCodeNow.Text, "phone code: a phone has it");
        r.Svc.PhoneForgetCode();
        Check(r.Svc.PhoneCodeNow.Text != null && !r.Due, "phone code: closing the page keeps that");
        r.Svc.PhoneNewCode();
        Eq(null, r.Svc.PhoneCodeNow.Text, "phone code: the next code starts afresh");

        // replaced: the first is taken, the second is there
        r.Run();
        string first = r.Svc.PhoneCodeNow.Link;
        r.Svc.PhoneNewCode();
        Eq("take code", r.Run(), "phone code: a second code withdraws the first");
        Check(r.Svc.PhoneCodeNow.Step == PhoneCodeStep.Ready && r.Svc.PhoneCodeNow.Link != first, "phone code: and is another");

        // whatever a withdrawal is answered, the uploads follow
        r = new PhoneRig();
        bool away = false;
        foreach (int status in new[] { 200, 404, 410, 429, 503 })
        {
            r.Relay.Answer = q => null;
            r.Svc.PhoneNewCode(); r.Run(); r.Svc.PhoneForgetCode(); r.Idle(away = !away);
            r.Relay.Answer = q => q.Path.EndsWith("/take") ? Reply(status, 7200) : null;
            Eq("take head", r.After(300).Run(), "phone code: the uploads follow a " + status + " to the withdrawal");
            Check(r.Due == (status > 410) && r.Line("problem") == null, "phone code: a withdrawal after a " + status);
        }

        // no answer to a withdrawal: again and again, until the ten minutes are over
        r = new PhoneRig();
        r.Svc.PhoneNewCode(); r.Run(); r.Svc.PhoneForgetCode();
        r.Relay.Answer = q => new PhoneReply();
        r.After(30);
        Check(r.Run() == "take" && r.After(30).Due && r.Run() == "take" && r.Line("problem") == null, "phone code: no answer, tried again");
        r.After(540);
        r.Relay.Log.Clear();
        r.Svc.PhoneSync(r.Now, r.Relay.Send);
        Check(!r.Relay.Log.Contains("take"), "phone code: a code that has run out needs no withdrawal");

        // one that was never on its way
        r = new PhoneRig();
        r.Svc.PhoneNewCode(); r.Svc.PhoneForgetCode();
        Check(!r.Due && r.Run() == "", "phone code: hidden before it was sent: nothing to take");

        // refused
        r = new PhoneRig();
        away = false;
        foreach (int status in new[] { 400, 413, 429, 503, 0 })
        {
            r.Idle(away = !away); r.After(300);
            r.Svc.PhoneNewCode();
            r.Relay.Answer = q => q.Path.StartsWith("/v1/p/") ? Reply(status) : null;
            Eq(status == 0 ? "code" : "code head", r.Run(status != 0), "phone code: refused with " + status + ", the uploads go on if there is a relay");
            Check(r.Svc.PhoneCodeNow.Step == PhoneCodeStep.Failed && r.Svc.PhoneCodeNow.Text.Length > 10 && (r.Line("problem") == null) == (status != 0), "phone code: it failed, with a sentence: " + r.Svc.PhoneCodeNow.Text);
            r.Svc.PhoneForgetCode();
            Check(r.Svc.PhoneCodeNow.Step == PhoneCodeStep.None && r.Svc.PhoneCodeNow.Text == null && !r.Due, "phone code: and is forgotten, with nothing to withdraw");
        }
        r = new PhoneRig();
        r.Svc.PhoneNewCode();
        int asked = 0;
        r.Relay.Answer = q => ++asked == 1 ? Reply(409) : null;
        Check(r.Run() == "code code" && r.Svc.PhoneCodeNow.Step == PhoneCodeStep.Ready && r.Relay.Codes.Count == 1, "phone code: that id is taken: another code");
        r.Svc.PhoneNewCode();
        r.Relay.Answer = q => q.Path.EndsWith("/take") ? null : Reply(409);
        Check(r.Run() == "take code code" && r.Svc.PhoneCodeNow.Step == PhoneCodeStep.Failed, "phone code: twice taken: failed");

        // hidden while it is on its way
        r = new PhoneRig();
        r.Svc.PhoneNewCode();
        r.Relay.Answer = q => { if (!q.Path.EndsWith("/take")) r.Svc.PhoneForgetCode(); return null; };
        Check(r.Run() == "code" && r.Svc.PhoneCodeNow.Step == PhoneCodeStep.None && r.Due && r.Run() == "take", "phone code: hidden on its way: withdrawn next");

        // the key, the token and the code come from PhoneRandom, in that order
        r = new PhoneRig(1, false);
        var asks = new List<int>();
        r.Svc.PhoneRandom = n => { asks.Add(n); return PhoneCrypto.FromHex(asks.Count == 1 ? new string('1', 64) : asks.Count == 2 ? new string('2', 64) : new string('3', 32)); };
        r.Svc.PhonePair(); r.Svc.PhoneNewCode(); r.Run();
        byte[] k, w;
        Check(Service.ReadPhoneKey(r.Dir, r.Svc.PhoneUnprotect, out k, out w) && PhoneCrypto.Hex(k) == new string('1', 64) && PhoneCrypto.Hex(w) == new string('2', 64) && asks.Count == 3, "phone code: key and token from the given bytes");
        Eq(Service.PhoneLinkStart + PhoneCrypto.B64Url(PhoneCrypto.FromHex(new string('3', 32))), r.Svc.PhoneCodeNow.Link, "phone code: and the code");
    }

    /// <summary>The tests above, with a log: nothing secret may be in it.</summary>
    static void TestPhoneRuns()
    {
        string logWas = Log.Path;
        Log.Path = Path.Combine(NewDir(), "tracker.log");
        try
        {
            Run(TestPhoneSync); Run(TestPhoneSyncWaits); Run(TestPhoneSyncChanges); Run(TestPhoneSyncAnswers); Run(TestPhoneIcons); Run(TestPhoneIconsSent); Run(TestPhoneLinkEnds); Run(TestPhoneCodes);
            string log = File.ReadAllText(Log.Path);
            Check(log.Contains("phone: the relay answered 429") && log.Contains("phone: no answer") && phoneSecrets.Count > 200, "phone log: it says what the relay answered");
            Eq(null, phoneSecrets.Find(log.Contains), "phone log: no key, token, code or id");
        }
        finally { Log.Path = logWas; }
    }
}
