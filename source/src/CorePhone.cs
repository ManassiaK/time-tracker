using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TimeTracker
{
    /// <summary>What a run asks of the relay. Path: from /v1/ on. Token: what goes behind "Bearer", or null.</summary>
    public sealed class PhoneRequest { public string Method, Path, Token; public byte[] Body; }

    /// <summary>The relay's answer. Status 0: none at all. RetryAfter: seconds, 0 without the header. FromRelay: it carries the
    /// relay's headers; one that doesn't (a proxy's page, Cloudflare's own) counts as no answer.</summary>
    public sealed class PhoneReply { public int Status, RetryAfter; public byte[] Body; public bool FromRelay; }

    public enum PhoneMode { Off, On, Problem, Unavailable }
    public sealed class PhoneInfo { public PhoneMode Mode; public string Text; }

    public enum PhoneCodeStep { None, Waiting, Ready, Failed }
    /// <summary>The pairing code: Link once it is Ready; Text: why it Failed or, with None, what became of the last one.</summary>
    public sealed class PhoneCodeInfo { public PhoneCodeStep Step; public string Link, Text; }

    // The phone view's link and its sending (docs/phone/PROTOCOL.md, sections 4 and 5): the key, what is on the relay, pairing
    // codes, when something is due, and one run through a transport that Phone.cs gives. No network in here.
    //
    // Two files in the data folder, "name=value" lines. Their endings keep them out of every backup, copy and restore
    // (UsageStore.IsDataFile): a restore must not bring back a link that was cut, and two PCs must never write one feed.
    //   phone.key     v=1, key= and token= (K and W, protected for this Windows account), made= (Unix seconds).
    //                 The feature is on while this file is there and opens. One that doesn't open is left alone: off.
    //   phone.state   what is on the relay. Lost, it costs one pass over the months. v=1, made= (the key these lines belong
    //                 to; of another key only the drop= lines count), sent=, head= (its hash with the clock's numbers as
    //                 0), today=, all= (when every month had been sent once), names=, m-yyyy-MM=, i-0= to i-f=, icons= (what
    //                 they were made for), problem=status since, big=blob hash (refused as too big), drop=id token since (a
    //                 feed that was switched off).
    //
    // K, W, a code, an id or a link never goes to the log, nor into an exception's text.
    public sealed partial class Service
    {
        public const string PhoneKeyFile = "phone.key", PhoneStateFile = "phone.state";
        public const string PhoneLinkStart = "https://manassiak.github.io/time-tracker/app/#p=";
        // what the page says is sent and what isn't (DialogsPhone.cs). README.txt says the same; PROTOCOL.md, section 3, has the
        // list they are made from
        public static readonly string[] PhoneGets =
        {
            "Your time by hour, app and category",
            "The names and icons of your apps as this PC shows them. One that nothing names better goes by its file's name without the ending, its folder's name or its window's first title",
            "The websites you spent time on, by name or by domain, well known or not. Never the page or the rest of the address",
            "What this PC is doing right now: the app in front, away or paused, and when a pause ends",
            "The first and last tracked time of each day, and how long the PC was on",
            "Your limits, level, streak, quests and newest badges",
        };
        public static readonly string[] PhoneKeeps =
        {
            "Window titles (but for one that is an app's only name), document and project names, file paths",
            "Programs' file names as they are stored",
            "Your Windows user name and this PC's name",
            "Counts of keys, clicks and mouse travel",
            "The minute-by-minute timeline",
            "Your title rules",
        };
        public const string PhoneRelaySees = "The copy waits on a relay on the internet. The relay sees when this PC sends and when your phone looks, how much, and from which network addresses. It can't read what is in it.";

        const int PhoneRoutine = 300, PhoneFlipWait = 60, PhoneNextMonths = 30, PhoneFlipsAnHour = 6;   // the waits between runs, in seconds
        const int PhoneHeartbeat = 1800, PhoneMonthsARun = 12, PhoneCodeLife = 600, PhoneDropLife = 30 * 86400;

        /// <summary>Windows' protection for this account (WinPlatform; plain ones in tests). Until they are set: unavailable.</summary>
        public Func<byte[], byte[]> PhoneProtect, PhoneUnprotect;
        /// <summary>Random bytes for K, then W, then every pairing code. Tests and pictures set their own.</summary>
        public Func<int, byte[]> PhoneRandom = PhoneCrypto.Random;
        /// <summary>Only Program sets it, and not for a run on a copy of the data: tests and tools are offline by construction.</summary>
        public volatile bool PhoneMaySend;

        // Guards everything below and both files. Never held while the relay is asked.
        readonly object _phoneGate = new object();
        bool _phoneLoaded, _phoneBusy;
        PhoneFeed _phoneFeed;            // null: off
        PhoneSent _phoneSent = new PhoneSent();
        long _phoneKeyMade;
        PhoneCode _phoneCode;            // the code that waits or is shown
        string _phoneCodeText;
        bool _phoneCodeFailed;
        string _phoneLastCode;           // the id of the code that was forgotten last
        readonly List<PhoneCode> _phoneOldCodes = new List<PhoneCode>();   // to be withdrawn
        bool _phoneDropNow;
        long _phoneDropRan;
        int _phoneDropFails;

        /// <summary>The feed this PC writes. The first part is its key; the rest is known to this run of the program only, so a new
        /// key starts afresh, and what a run for the old one still writes here reaches nobody.</summary>
        sealed class PhoneFeed
        {
            public readonly byte[] K, W, AppKey;
            public readonly PhoneCrypto.Keys Keys;
            public readonly string Id, Token;

            public bool Now = true;                 // due at once: just started, just paired
            public long Ran, HoldFrom, HoldUntil;   // the last run; the time the relay asked to be left alone
            public int Fails;                       // runs in a row that failed
            public double Stretch = 1;              // the relay's brake: every wait of ours times this
            public string State;                    // the tracker's state in the last head
            public readonly List<long> Flips = new List<long>();   // the runs a change of that state brought
            public bool Fill = true;                // every month has to be looked at once
            public readonly List<string> Pending = new List<string>();   // the months still to look at, newest first
            public int Epoch;                       // UsageStore.Epoch when Pending was last filled
            public bool IconsWait;                  // the icons are still to come (CorePhoneIcons.cs)
            public long IconsLooked;                // when the list of who gets an icon was last looked at

            public PhoneFeed(byte[] k, byte[] w)
            {
                K = k; W = w; AppKey = PhoneCrypto.AppKey(w); Keys = PhoneCrypto.Derive(k); Id = PhoneCrypto.Hex(Keys.Id); Token = PhoneCrypto.B64Url(w);
            }
        }

        /// <summary>A feed that was switched off and is still to be deleted. W is null when it doesn't open here.</summary>
        sealed class PhoneDrop { public string Id, Kept; public byte[] W; public long At; }

        /// <summary>phone.state.</summary>
        sealed class PhoneSent
        {
            public long Made, At, All, ProblemAt;
            public int Problem = -1;   // the status, 0 for no answer, -1 for none
            public string Head, Today, Names, IconsKey;
            public readonly SortedDictionary<string, string> Months = new SortedDictionary<string, string>(StringComparer.Ordinal);
            public readonly SortedDictionary<string, string> Icons = new SortedDictionary<string, string>(StringComparer.Ordinal);
            public readonly SortedDictionary<string, string> Big = new SortedDictionary<string, string>(StringComparer.Ordinal);
            public readonly List<PhoneDrop> Drops = new List<PhoneDrop>();

            public bool Any { get { return Head != null || Names != null || Months.Count > 0; } }
            public void Forget() { Head = Today = Names = IconsKey = null; All = 0; Months.Clear(); Icons.Clear(); Big.Clear(); }

            /// <summary>What the relay has, for a run to work on; the drops stay where they are.</summary>
            public PhoneSent Copy()
            {
                var c = new PhoneSent { Made = Made, At = At, All = All, Problem = Problem, ProblemAt = ProblemAt, Head = Head, Today = Today, Names = Names, IconsKey = IconsKey };
                foreach (var kv in Months) c.Months[kv.Key] = kv.Value;
                foreach (var kv in Icons) c.Icons[kv.Key] = kv.Value;
                foreach (var kv in Big) c.Big[kv.Key] = kv.Value;
                return c;
            }
        }

        /// <summary>A pairing code. Posted: when it was last on its way to the relay, 0 = never.</summary>
        sealed class PhoneCode { public byte[] P, Blob; public string Id; public bool Ready; public long Posted; }

        // ---------------------------------------------------------------- the two files
        static List<KeyValuePair<string, string>> PhoneLines(string path)
        {
            var lines = new List<KeyValuePair<string, string>>();
            if (!File.Exists(path)) return lines;
            foreach (string line in File.ReadAllText(path, Encoding.UTF8).Split('\n'))
            {
                int eq = line.IndexOf('=');
                if (eq > 0) lines.Add(new KeyValuePair<string, string>(line.Substring(0, eq), line.Substring(eq + 1).TrimEnd('\r')));
            }
            return lines;
        }

        /// <summary>The link key and the write token of a data folder. False: there are none, or not for this Windows account.
        /// Throws when the file can't be read just now.</summary>
        public static bool ReadPhoneKey(string dir, Func<byte[], byte[]> unprotect, out byte[] k, out byte[] w)
        {
            long made;
            return ReadPhoneKey(dir, unprotect, out k, out w, out made);
        }

        static bool ReadPhoneKey(string dir, Func<byte[], byte[]> unprotect, out byte[] k, out byte[] w, out long made)
        {
            string v = null, key = null, token = null;
            k = w = null; made = 0;
            foreach (var line in PhoneLines(Path.Combine(dir, PhoneKeyFile)))
                if (line.Key == "v") v = line.Value;
                else if (line.Key == "key") key = line.Value;
                else if (line.Key == "token") token = line.Value;
                else if (line.Key == "made") long.TryParse(line.Value, NumberStyles.None, Fmt.Inv, out made);
            if (v != "1" || made <= 0) return false;
            k = PhoneOpened(key, unprotect); w = PhoneOpened(token, unprotect);
            if (k != null && w != null) return true;
            k = w = null;
            return false;
        }

        static byte[] PhoneOpened(string kept, Func<byte[], byte[]> unprotect)
        {
            if (string.IsNullOrEmpty(kept)) return null;
            try { byte[] b = unprotect(PhoneCrypto.FromB64Url(kept)); return b != null && b.Length == 32 ? b : null; }
            catch (Exception) { return null; }   // refused, or not even base64: nothing of it belongs in a log
        }

        string PhoneKept(byte[] secret)
        {
            byte[] b = PhoneProtect(secret);
            if (b == null) throw new IOException("Windows couldn't protect the key.");
            return PhoneCrypto.B64Url(b);
        }

        PhoneSent ReadPhoneState()
        {
            var s = new PhoneSent();
            foreach (var line in PhoneLines(Path.Combine(_store.Dir, PhoneStateFile)))
            {
                string[] p = line.Value.Split(' ');
                long n;
                long.TryParse(p[p.Length - 1], NumberStyles.None, Fmt.Inv, out n);
                switch (line.Key)
                {
                    case "made": s.Made = n; break;
                    case "sent": s.At = n; break;
                    case "all": s.All = n; break;
                    case "head": s.Head = line.Value; break;
                    case "names": s.Names = line.Value; break;
                    case "icons": s.IconsKey = line.Value; break;
                    case "today": { DateTime day; if (Fmt.TryParseDay(line.Value, out day)) s.Today = line.Value; break; }
                    case "problem": { int status; if (p.Length == 2 && int.TryParse(p[0], NumberStyles.None, Fmt.Inv, out status)) { s.Problem = status; s.ProblemAt = n; } break; }
                    case "big": if (p.Length == 2) s.Big[p[0]] = p[1]; break;
                    case "drop": if (p.Length == 3) s.Drops.Add(new PhoneDrop { Id = p[0], Kept = p[1], W = PhoneOpened(p[1], PhoneUnprotect), At = n }); break;
                    default: { DateTime day; if (line.Key.Length == 3 && line.Key.StartsWith("i-", StringComparison.Ordinal)) s.Icons[line.Key.Substring(2)] = line.Value; else if (line.Key.StartsWith("m-", StringComparison.Ordinal) && Fmt.TryParseDay(line.Key.Substring(2) + "-01", out day)) s.Months[line.Key.Substring(2)] = line.Value; break; }
                }
            }
            return s;
        }

        void WritePhoneState()
        {
            PhoneSent s = _phoneSent;
            var t = new StringBuilder("v=1\n");
            Action<string, string> line = (name, value) => t.Append(name).Append('=').Append(value).Append('\n');
            line("made", s.Made.ToString(Fmt.Inv));
            if (s.At > 0) line("sent", s.At.ToString(Fmt.Inv));
            if (s.Head != null) line("head", s.Head);
            if (s.Today != null) line("today", s.Today);
            if (s.All > 0) line("all", s.All.ToString(Fmt.Inv));
            if (s.Names != null) line("names", s.Names);
            foreach (var kv in s.Months) line("m-" + kv.Key, kv.Value);
            foreach (var kv in s.Icons) line("i-" + kv.Key, kv.Value);
            if (s.IconsKey != null) line("icons", s.IconsKey);
            if (s.Problem >= 0) line("problem", s.Problem.ToString(Fmt.Inv) + " " + s.ProblemAt.ToString(Fmt.Inv));
            foreach (var kv in s.Big) line("big", kv.Key + " " + kv.Value);
            foreach (PhoneDrop d in s.Drops) line("drop", d.Id + " " + d.Kept + " " + d.At.ToString(Fmt.Inv));
            UsageStore.WriteAtomic(Path.Combine(_store.Dir, PhoneStateFile), t.ToString());
        }

        /// <summary>In a run: what isn't on the disk is still in memory, and lost it costs one pass over the months.</summary>
        void SavePhoneState()
        {
            try { WritePhoneState(); }
            catch (Exception ex) { Log.Error("phone: what was sent couldn't be noted", ex); }
        }

        /// <summary>Under the gate. False while the feature can't be had: read-only data, no protection, a file in use.</summary>
        bool PhoneReady()
        {
            if (_store.ReadOnly || PhoneProtect == null || PhoneUnprotect == null) return false;
            if (_phoneLoaded) return true;
            try
            {
                byte[] k, w;
                bool on = ReadPhoneKey(_store.Dir, PhoneUnprotect, out k, out w, out _phoneKeyMade);
                PhoneSent s = ReadPhoneState();
                if (on && s.Made != _phoneKeyMade)
                {
                    var own = new PhoneSent { Made = _phoneKeyMade };
                    own.Drops.AddRange(s.Drops);
                    s = own;
                }
                _phoneSent = s;
                _phoneFeed = on ? new PhoneFeed(k, w) : null;
                _phoneDropNow = s.Drops.Count > 0;
                _phoneLoaded = true;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        void PhoneMustBeReady()
        {
            if (_store.ReadOnly) throw new UserException(UsageStore.ReadOnlyText);
            if (!PhoneReady()) throw new UserException("The phone view can't be used right now: its files can't be read. Try again in a moment.");
        }

        // ---------------------------------------------------------------- the link
        /// <summary>"Set up": a new key. The first run is due at once.</summary>
        public void PhonePair() { lock (_phoneGate) { PhoneMustBeReady(); if (_phoneFeed == null) PhoneSwitch(true); } }

        /// <summary>"Turn off": the key goes, and the next run deletes what is on the relay.</summary>
        public void PhoneUnpair() { lock (_phoneGate) { PhoneMustBeReady(); if (_phoneFeed != null) PhoneSwitch(false); } }

        /// <summary>"Disconnect phones": both in one. Every phone has to scan a new code.</summary>
        public void PhoneDisconnect() { lock (_phoneGate) { PhoneMustBeReady(); if (_phoneFeed != null) PhoneSwitch(true); } }

        void PhoneSwitch(bool on)
        {
            PhoneSent was = _phoneSent;
            long now = PhoneUnix(Clock()), before = Math.Max(_phoneKeyMade, was.Made);
            // two keys of this PC never have the same "made", also when they are made within one second
            var fresh = new PhoneSent { Made = on ? Math.Max(now, before + 1) : before };
            PhoneFeed feed = null;
            string key = Path.Combine(_store.Dir, PhoneKeyFile);
            try
            {
                if (on)
                {
                    byte[] k = PhoneRandom(32), w = PhoneRandom(32);
                    feed = new PhoneFeed(k, w);
                }
                fresh.Drops.AddRange(was.Drops);
                if (_phoneFeed != null) fresh.Drops.Add(new PhoneDrop { Id = _phoneFeed.Id, W = _phoneFeed.W, Kept = PhoneKept(_phoneFeed.W), At = now });
                // the feed to delete is noted before its key goes: cut off in between, it is deleted and sent again
                _phoneSent = fresh;
                WritePhoneState();
                if (on) UsageStore.WriteAtomic(key, "v=1\nkey=" + PhoneKept(feed.K) + "\ntoken=" + PhoneKept(feed.W) + "\nmade=" + fresh.Made.ToString(Fmt.Inv) + "\n");
                else File.Delete(key);
            }
            catch (Exception ex)
            {
                _phoneSent = was;
                SavePhoneState();
                throw new UserException("Nothing was changed: the data folder couldn't be written. " + ex.Message);
            }
            PhoneForgetCode();
            _phoneFeed = feed;
            _phoneKeyMade = fresh.Made;
            _phoneDropNow = fresh.Drops.Count > 0;
            _phoneDropFails = 0;
        }

        // ---------------------------------------------------------------- pairing codes
        /// <summary>"Show code": a fresh one every time, in memory only. The next run brings it to the relay.</summary>
        public void PhoneNewCode()
        {
            lock (_phoneGate)
            {
                PhoneMustBeReady();
                if (_phoneFeed == null) return;
                PhoneForgetCode();
                _phoneCodeText = null;
                _phoneCode = MakePhoneCode();
            }
        }

        PhoneCode MakePhoneCode()
        {
            byte[] p = PhoneRandom(16);
            PhoneCrypto.Keys keys = PhoneCrypto.Derive(p);
            string json = new PhoneJson().Obj().Key("v").Whole(1).Key("k").Text(PhoneCrypto.B64Url(_phoneFeed.K)).EndObj().ToString();
            return new PhoneCode { P = p, Id = PhoneCrypto.Hex(keys.Id), Blob = PhoneCrypto.Seal(keys, "pair", PhoneCrypto.Gzip(Encoding.UTF8.GetBytes(json))) };
        }

        /// <summary>"Hide code", and when the page closes. On the relay the code would stay good for the rest of its ten minutes,
        /// for whoever took a picture of it: the next run takes it, which is what a phone does with it.</summary>
        public void PhoneForgetCode()
        {
            lock (_phoneGate)
            {
                if (_phoneCode == null && !_phoneCodeFailed) return;   // what became of the last one stays readable
                if (_phoneCode != null)
                {
                    if (_phoneCode.Posted > 0) _phoneOldCodes.Add(_phoneCode);
                    _phoneLastCode = _phoneCode.Id;
                }
                _phoneCode = null;
                _phoneCodeText = null;
                _phoneCodeFailed = false;
            }
        }

        /// <summary>What the page shows of the code.</summary>
        public PhoneCodeInfo PhoneCodeNow
        {
            get
            {
                lock (_phoneGate)
                {
                    if (_phoneCode == null) return new PhoneCodeInfo { Step = _phoneCodeFailed ? PhoneCodeStep.Failed : PhoneCodeStep.None, Text = _phoneCodeText };
                    if (!_phoneCode.Ready) return new PhoneCodeInfo { Step = PhoneCodeStep.Waiting };
                    return new PhoneCodeInfo { Step = PhoneCodeStep.Ready, Link = PhoneLinkStart + PhoneCrypto.B64Url(_phoneCode.P) };
                }
            }
        }

        // ---------------------------------------------------------------- the status
        /// <summary>Whether it is on and how it goes, as the page says it.</summary>
        public PhoneInfo PhoneStatus(DateTime now)
        {
            lock (_phoneGate)
            {
                if (_store.ReadOnly) return new PhoneInfo { Mode = PhoneMode.Unavailable, Text = UsageStore.ReadOnlyText };
                if (!PhoneMaySend) return new PhoneInfo { Mode = PhoneMode.Unavailable, Text = "This copy of Time Tracker can't send anything." };   // a run on a copy of the data, or no relay
                if (!PhoneReady()) return new PhoneInfo { Mode = PhoneMode.Unavailable, Text = "The phone view can't be used right now." };
                PhoneSent s = _phoneSent;
                if (_phoneFeed == null)
                    return new PhoneInfo { Mode = PhoneMode.Off, Text = s.Drops.Count > 0 ? "No more updates are sent. The online copy is deleted as soon as the relay can be reached." : "Nothing is sent. Everything stays on this PC." };
                long u = PhoneUnix(now);
                if (s.Problem >= 0) return new PhoneInfo { Mode = PhoneMode.Problem, Text = PhoneProblem(s, u, now) };
                foreach (string big in s.Big.Keys)
                    if (!big.StartsWith("i-", StringComparison.Ordinal)) return new PhoneInfo { Mode = PhoneMode.Problem, Text = "One part of your history is too big for the relay and was left out." };
                return new PhoneInfo { Mode = PhoneMode.On, Text = s.At == 0 ? "Sending for the first time\u2026" : s.All == 0 ? "Sending older months\u2026" : "Last sent " + PhoneAgo(s.At, u, now) + "." };
            }
        }

        string PhoneProblem(PhoneSent s, long u, DateTime now)
        {
            switch (s.Problem)
            {
                case 0: return "Couldn't reach the relay since " + PhoneTime(s.ProblemAt, now) + ". Trying again.";
                case 401: return "The relay no longer accepts this PC's link. Choose Disconnect phones\u2026 to start again.";
                case 403: return "The relay isn't taking new PCs right now.";
                case 429:
                case 503: return "The relay is taking a break. " + (PhoneOnHold(u) ? "Next try at " + PhoneTime(_phoneFeed.HoldUntil, now) + "." : "Trying again soon.");
                default: return "The relay refused an upload.";
            }
        }

        string PhoneAgo(long then, long now, DateTime pcNow)
        {
            long s = Math.Max(0, now - then);
            if (s < 60) return "just now";
            if (s < 3600) return s / 60 == 1 ? "1 minute ago" : s / 60 + " minutes ago";
            if (s < 86400) return s / 3600 == 1 ? "1 hour ago" : s / 3600 + " hours ago";
            return PhoneTime(then, pcNow);
        }

        /// <summary>"3:40 PM", with the date in front when it is on another day than now and half a day away.</summary>
        string PhoneTime(long unix, DateTime now)
        {
            DateTime utc = new DateTime(1970, 1, 1).AddSeconds(unix), t = utc.AddMinutes(PhoneOffsetMinutes(utc.AddMinutes(PhoneOffsetMinutes(utc))));
            string time = t.ToString("h:mm tt", CultureInfo.CurrentCulture);
            return t.Date == now.Date || Math.Abs((t - now).TotalHours) < 12 ? time : Fmt.ShortDay(t, now) + ", " + time;
        }

        // ---------------------------------------------------------------- when a run is due
        /// <summary>Whether <see cref="PhoneSync"/> has something to do. Cheap: the window's thread asks every 30 seconds.</summary>
        public bool PhoneDue(DateTime now)
        {
            lock (_phoneGate)
            {
                if (!PhoneMaySend || _phoneBusy || !PhoneReady()) return false;
                long u = PhoneUnix(now);
                bool flip;
                ForgetOldCodes(u);
                return (_phoneCode != null && !_phoneCode.Ready) || _phoneOldCodes.Count > 0 || PhoneDropDue(u) || PhoneUploadDue(u, out flip);
            }
        }

        /// <summary>A feed to delete that is left over: 2 minutes later, then every 10.</summary>
        bool PhoneDropDue(long u)
        {
            return _phoneSent.Drops.Exists(d => d.W != null || u - d.At >= PhoneDropLife)
                && (_phoneDropNow || u < _phoneDropRan || u - _phoneDropRan >= (_phoneDropFails == 1 ? 120 : 600));
        }

        bool PhoneOnHold(long u) { return u >= _phoneFeed.HoldFrom && u < _phoneFeed.HoldUntil; }

        /// <summary>flip: only because the tracker's state changed. After a 401 nothing is, until there is a new key.</summary>
        bool PhoneUploadDue(long u, out bool flip)
        {
            PhoneFeed f = _phoneFeed;
            flip = false;
            if (f == null || _phoneSent.Problem == 401 || PhoneOnHold(u)) return false;
            if (f.Now || u < f.Ran) return true;   // the second: the clock was set back
            double since = (u - f.Ran) / f.Stretch;
            if (f.Fails > 0) return since >= (f.Fails == 1 ? 120 : 600);
            if (since >= PhoneRoutine || (since >= PhoneNextMonths && (_phoneSent.All == 0 || f.Pending.Count > 0 || f.IconsWait))) return true;
            if (since < PhoneFlipWait || f.State == null || f.State == _tracker.State) return false;
            f.Flips.RemoveAll(t => t > u || u - t >= 3600);
            return flip = f.Flips.Count < PhoneFlipsAnHour;
        }

        void ForgetOldCodes(long u) { _phoneOldCodes.RemoveAll(c => u - c.Posted >= PhoneCodeLife); }

        // ---------------------------------------------------------------- one run
        /// <summary>One run's own things: the feed it started with and its copy of what the relay has.</summary>
        sealed class PhoneRun { public PhoneFeed Feed; public PhoneSent Sent; public long U; public Func<PhoneRequest, PhoneReply> Send; }

        /// <summary>Sends what is due: codes to withdraw, a code that waits, feeds to delete, then the months, the names and the
        /// head. On a worker thread. When the link changes meanwhile, the run ends and leaves nothing behind.</summary>
        public void PhoneSync(DateTime now, Func<PhoneRequest, PhoneReply> send)
        {
            var run = new PhoneRun { U = PhoneUnix(now), Send = send };
            bool upload, flip;
            lock (_phoneGate)
            {
                if (!PhoneMaySend || _phoneBusy || !PhoneReady()) return;
                _phoneBusy = true;
                upload = PhoneUploadDue(run.U, out flip);
                if (_phoneFeed != null) { run.Feed = _phoneFeed; run.Sent = _phoneSent.Copy(); }
                if (upload)
                {
                    run.Feed.Now = false;
                    run.Feed.Ran = run.U;
                    if (flip) run.Feed.Flips.Add(run.U);
                }
            }
            try
            {
                bool there = PhoneErrands(run);
                if (upload && there) PhoneUpload(run);
                else if (upload) PhoneFailed(run, new PhoneReply(), null);
            }
            catch
            {
                if (upload) lock (_phoneGate) run.Feed.Fails++;   // a bug of ours: not again at once
                throw;
            }
            finally { lock (_phoneGate) _phoneBusy = false; }
        }

        /// <summary>An answer that isn't the relay's own is none.</summary>
        static PhoneReply AskRelay(PhoneRun run, string method, string path, string token, byte[] body)
        {
            PhoneReply r = run.Send(new PhoneRequest { Method = method, Path = path, Token = token, Body = body });
            return r != null && r.FromRelay && r.Status > 0 ? r : new PhoneReply();
        }

        /// <summary>Codes and old feeds. Whatever the relay answers here says nothing about the live feed; false when it doesn't
        /// answer at all.</summary>
        bool PhoneErrands(PhoneRun run)
        {
            List<PhoneCode> old;
            lock (_phoneGate) { ForgetOldCodes(run.U); old = new List<PhoneCode>(_phoneOldCodes); }
            foreach (PhoneCode c in old)
            {
                int status = AskRelay(run, "POST", "/v1/p/" + c.Id + "/take", null, null).Status;
                if (status == 0) return false;
                if (status != 200 && status != 404 && status != 410) continue;
                lock (_phoneGate)
                {
                    _phoneOldCodes.Remove(c);
                    if (status == 410 && _phoneCode == null && _phoneLastCode == c.Id) _phoneCodeText = "A phone used this code.";
                }
            }
            return PhonePostCode(run) && PhoneDrops(run);
        }

        bool PhonePostCode(PhoneRun run)
        {
            for (int tries = 1; ; tries++)
            {
                PhoneCode code;
                lock (_phoneGate)
                {
                    code = _phoneCode;
                    if (code == null || code.Ready) return true;
                    code.Posted = PhoneUnix(Clock());   // from here on the relay may have it, whatever is heard of it
                }
                int status = AskRelay(run, "POST", "/v1/p/" + code.Id, null, code.Blob).Status;
                if (status == 413 || status == 400) Log.Error("phone: the relay answered " + status + " to a code", null);
                lock (_phoneGate)
                {
                    if (_phoneCode != code) return status != 0;   // hidden or replaced meanwhile
                    if (status == 201) { code.Ready = true; return true; }
                    if (status == 409 && tries == 1) { _phoneCode = MakePhoneCode(); continue; }
                    _phoneCode = null;   // nobody has seen it: nothing to withdraw
                    _phoneCodeFailed = true;
                    _phoneCodeText = status == 0 ? "No connection: a code needs the internet for a moment."
                        : status == 429 ? "The relay has given out too many codes today. Try again tomorrow."
                        : status == 503 ? "The relay is taking a break. Try again later." : "The relay refused the code. Try again.";
                    return status != 0;
                }
            }
        }

        bool PhoneDrops(PhoneRun run)
        {
            List<PhoneDrop> drops;
            lock (_phoneGate) { drops = new List<PhoneDrop>(_phoneSent.Drops); _phoneDropNow = false; _phoneDropRan = run.U; }
            bool there = true;
            foreach (PhoneDrop d in drops)
            {
                if (run.U - d.At < PhoneDropLife)
                {
                    if (d.W == null || !there) continue;
                    int status = AskRelay(run, "DELETE", "/v1/f/" + d.Id, PhoneCrypto.B64Url(d.W), null).Status;
                    if (status == 0) there = false;
                    if (status != 204 && status != 404 && status != 400 && status != 401 && status != 410) continue;
                }
                // whatever the key is by now
                lock (_phoneGate) { _phoneSent.Drops.RemoveAll(x => x.Id == d.Id); SavePhoneState(); }
            }
            lock (_phoneGate) _phoneDropFails = _phoneSent.Drops.Count > 0 ? _phoneDropFails + 1 : 0;
            return there;
        }

        // ---------------------------------------------------------------- the uploads
        /// <summary>Notes one confirmed thing, in the run's copy and in phone.state. False: the link changed, the run is over.</summary>
        bool PhoneNote(PhoneRun run, Action<PhoneSent> change)
        {
            lock (_phoneGate)
            {
                if (_phoneFeed != run.Feed) return false;
                change(run.Sent);
                change(_phoneSent);
                SavePhoneState();
                return true;
            }
        }

        bool PhoneStillOn(PhoneRun run) { lock (_phoneGate) return _phoneFeed == run.Feed; }

        /// <summary>The run ends here. what: the blob, null when it didn't come to one.</summary>
        bool PhoneFailed(PhoneRun run, PhoneReply r, string what)
        {
            int status = r.Status;
            lock (_phoneGate)
            {
                if (_phoneFeed != run.Feed) return false;
                run.Feed.Fails++;
                run.Feed.HoldFrom = run.U;
                run.Feed.HoldUntil = run.U + (status == 403 ? 6 * 3600 : status == 429 || status == 503 ? Math.Min(Math.Max(600, r.RetryAfter), 7 * 86400) : 0);
            }
            bool known = status == 0 || status == 401 || status == 403 || status == 429 || status == 503;
            if (!known) Log.Error("phone: the relay answered " + status + " to " + what, null);
            if (run.Sent.Problem == status) return false;   // since when: the first time
            if (known) Log.Info(status == 0 ? "phone: no answer from the relay" : "phone: the relay answered " + status);
            PhoneNote(run, s => { s.Problem = status; s.ProblemAt = run.U; });
            return false;
        }

        /// <summary>Sends a blob and notes it. hash: what says whether it changed. True: the run goes on, also without a blob that
        /// is too big for the relay.</summary>
        bool PhonePut(PhoneRun run, string name, string json, string hash, Action<PhoneSent> note)
        {
            string big;
            if (run.Sent.Big.TryGetValue(name, out big) && big == hash) return true;   // refused as it is: not again until it changes
            if (!PhoneStillOn(run)) return false;
            PhoneFeed f = run.Feed;
            PhoneReply r = AskRelay(run, "PUT", "/v1/f/" + f.Id + "/" + name, f.Token, PhoneCrypto.Seal(f.Keys, name, PhoneCrypto.Gzip(Encoding.UTF8.GetBytes(json))));
            if (r.Status == 413)
            {
                Log.Info("phone: " + name + " is too big for the relay");
                return PhoneNote(run, s => s.Big[name] = hash);
            }
            if (r.Status != 200 && r.Status != 201) return PhoneFailed(run, r, name);

            bool lost = r.Status == 201 && run.Sent.Any;   // a new feed, though this one was there: everything goes up again
            if (!PhoneNote(run, s =>
            {
                if (lost) s.Forget();
                s.Problem = -1;
                s.Big.Remove(name);
                note(s);
                if (lost) s.Today = null;
            })) return false;
            lock (_phoneGate)
            {
                f.Stretch = PhoneStretch(r.Body);
                if (lost) { f.Fill = true; f.Pending.Clear(); f.Fails = 0; }
            }
            return !lost;
        }

        /// <summary>The relay's brake: {"every":600} makes every wait twice as long.</summary>
        static double PhoneStretch(byte[] body)
        {
            const string key = "\"every\":";
            string text = body == null ? "" : Encoding.UTF8.GetString(body, 0, Math.Min(body.Length, 200));
            int at = text.IndexOf(key, StringComparison.Ordinal), every = 0;
            if (at >= 0) for (at += key.Length; at < text.Length && text[at] >= '0' && text[at] <= '9' && every < 86400; at++) every = every * 10 + (text[at] - '0');
            return Math.Max(1, Math.Min(every, 86400) / (double)PhoneRoutine);
        }

        void PhoneUpload(PhoneRun run)
        {
            PhoneFeed f = run.Feed;
            foreach (string m in MonthsToCheck(run))
            {
                if (!PhoneMonthUp(run, m)) return;
                lock (_phoneGate) f.Pending.Remove(m);
            }
            bool all;
            lock (_phoneGate) all = f.Pending.Count == 0;
            if (all && run.Sent.All == 0 && !PhoneNote(run, s => s.All = run.U)) return;

            string names = PhoneNamesBlob(f.AppKey), hash = PhoneHash(names);
            bool named = hash != run.Sent.Names;
            if (!named) { if (!PhoneFits(run, "names")) return; }
            else if (!PhonePut(run, "names", names, hash, s => s.Names = hash)) return;
            if (!PhoneIconsUp(run, named)) return;

            // last, so that it never names a hash that isn't there
            PhoneHeadText head = PhoneHeadNow(f.AppKey, run.Sent.Names, run.Sent.Months, run.Sent.All == 0, run.Sent.Icons);
            string still = PhoneHash(head.Still);
            bool same = still == run.Sent.Head && run.U >= run.Sent.At && run.U - run.Sent.At < PhoneHeartbeat;
            // after a failure it goes up all the same: only an answer says that the relay is back
            if (!(same && run.Sent.Problem < 0) && !PhonePut(run, "head", head.Json, still, s => { s.Head = still; s.At = run.U; s.Today = head.Today; })) return;
            lock (_phoneGate) { f.Fails = 0; f.State = head.State; }
        }

        static string PhoneHash(string json) { return PhoneCrypto.HashOf(Encoding.UTF8.GetBytes(json)); }

        /// <summary>The blob is again as the relay has it, so an older note that it is too big goes.</summary>
        bool PhoneFits(PhoneRun run, string name) { return !run.Sent.Big.ContainsKey(name) || PhoneNote(run, s => s.Big.Remove(name)); }

        /// <summary>The months this run looks at, newest first. In every run: from the month of the last head's today through
        /// yesterday's, so the day that just ended is in, also after a month's end slept through. Then at most twelve of those
        /// still to look at: all of them once after every start, and after a change those it can reach.</summary>
        List<string> MonthsToCheck(PhoneRun run)
        {
            PhoneFeed f = run.Feed;
            string yesterday = Fmt.Iso(Today.AddDays(-1)).Substring(0, 7);
            var now = new List<string>();
            if (run.Sent.Today != null)   // null: this feed never had a head, and every month is on the list below
            {
                string from = run.Sent.Today.Substring(0, 7);
                if (string.CompareOrdinal(from, yesterday) > 0) from = yesterday;
                for (DateTime m = Fmt.ParseDay(yesterday + "-01"); string.CompareOrdinal(Fmt.Iso(m).Substring(0, 7), from) >= 0; m = m.AddMonths(-1)) now.Add(Fmt.Iso(m).Substring(0, 7));
            }

            int epoch = _store.Epoch;   // before asking: what changes in between is found the next time
            string since = f.Fill ? "" : _store.EarliestChangeSince(f.Epoch);
            var reached = new SortedDictionary<string, bool>(StringComparer.Ordinal);
            if (since != null)
            {
                if (since.Length > 7) since = since.Substring(0, 7);
                foreach (string m in PhoneMonths()) if (string.CompareOrdinal(m, since) >= 0) reached[m] = true;
                foreach (string m in run.Sent.Months.Keys) if (string.CompareOrdinal(m, since) >= 0) reached[m] = true;   // also one that has lost its days
            }
            // the phone has today first: none of the list in the run that fills it, nor before there is a head
            bool wait = f.Fill || (run.Sent.Head == null && !run.Sent.Big.ContainsKey("head"));
            lock (_phoneGate)
            {
                foreach (string m in reached.Keys) if (!f.Pending.Contains(m)) f.Pending.Add(m);
                f.Pending.RemoveAll(now.Contains);
                f.Pending.Sort((a, b) => string.CompareOrdinal(b, a));
                f.Fill = false;
                f.Epoch = epoch;
                if (!wait) now.AddRange(f.Pending.GetRange(0, Math.Min(PhoneMonthsARun, f.Pending.Count)));
            }
            return now;
        }

        /// <summary>One month: sent when it changed, deleted when it has no day left.</summary>
        bool PhoneMonthUp(PhoneRun run, string month)
        {
            string name = "m-" + month, json = PhoneMonth(month, run.Feed.AppKey), had;
            string hash = json != null ? PhoneHash(json) : null;
            run.Sent.Months.TryGetValue(month, out had);
            if (json != null && hash != had)
            {
                if (!PhonePut(run, name, json, hash, s => s.Months[month] = hash)) return false;
                if (!run.Sent.Big.ContainsKey(name)) return true;
            }
            else if (had == null || json != null) return PhoneFits(run, name);

            // no day left, or too big as it is now: an older copy would show wrong numbers without a word
            return had == null || PhoneGone(run, name, s => { s.Months.Remove(month); if (json == null) s.Big.Remove(name); });
        }

        /// <summary>Deletes a blob on the relay and notes it.</summary>
        bool PhoneGone(PhoneRun run, string name, Action<PhoneSent> note)
        {
            if (!PhoneStillOn(run)) return false;
            PhoneReply r = AskRelay(run, "DELETE", "/v1/f/" + run.Feed.Id + "/" + name, run.Feed.Token, null);
            if (r.Status != 204 && r.Status != 404) return PhoneFailed(run, r, name);
            return PhoneNote(run, s => { s.Problem = -1; note(s); });
        }
    }
}
