using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;

namespace TimeTracker
{
    /// <summary>JSON for the phone, written by hand (the app has no serializer): no whitespace, and only what must be escaped
    /// is, so the same data always gives the same bytes.</summary>
    public sealed class PhoneJson
    {
        readonly StringBuilder _s = new StringBuilder();
        readonly List<int> _moving = new List<int>();   // where a number of Moving() starts and ends, in pairs
        bool _comma, _moves;

        PhoneJson Put(string text)
        {
            if (_comma) _s.Append(',');
            if (_moves) { _moving.Add(_s.Length); _moving.Add(_s.Length + text.Length); _moves = false; }
            _s.Append(text);
            _comma = true;
            return this;
        }
        PhoneJson Open(char c) { if (_comma) _s.Append(','); _s.Append(c); _comma = false; return this; }
        PhoneJson Close(char c) { _s.Append(c); _comma = true; return this; }

        public PhoneJson Obj() { return Open('{'); }
        public PhoneJson EndObj() { return Close('}'); }
        public PhoneJson Arr() { return Open('['); }
        public PhoneJson EndArr() { return Close(']'); }
        public PhoneJson Key(string name) { Put(Quoted(name)); _s.Append(':'); _comma = false; return this; }
        /// <summary>A text, or null.</summary>
        public PhoneJson Text(string value) { return Put(value == null ? "null" : Quoted(value)); }
        public PhoneJson Whole(long value) { return Put(value.ToString(Fmt.Inv)); }
        /// <summary>A number with three decimals at most, as the data files hold seconds.</summary>
        public PhoneJson Num(double value) { return Put(value.ToString("0.###", Fmt.Inv)); }
        public PhoneJson Flag(bool value) { return Put(value ? "true" : "false"); }
        /// <summary>The next number changes with the clock alone: <see cref="Still"/> has a 0 there.</summary>
        public PhoneJson Moving() { _moves = true; return this; }
        /// <summary>A value written on its own.</summary>
        public PhoneJson Part(PhoneJson part)
        {
            string text = part.ToString();
            Put(text);
            foreach (int at in part._moving) _moving.Add(_s.Length - text.Length + at);
            return this;
        }
        /// <summary>The text with 0 for the numbers of <see cref="Moving"/>: the same while nothing happened.</summary>
        public string Still()
        {
            string all = _s.ToString();
            var still = new StringBuilder(all.Length);
            int from = 0;
            for (int i = 0; i < _moving.Count; i += 2) { still.Append(all, from, _moving[i] - from).Append('0'); from = _moving[i + 1]; }
            return still.Append(all, from, all.Length - from).ToString();
        }

        static string Quoted(string value)
        {
            var sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            foreach (char c in value)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", Fmt.Inv));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        public override string ToString() { return _s.ToString(); }
    }

    /// <summary>What of a name may reach the phone (docs/phone/PROTOCOL.md, section 3): names as the PC shows them, but not the
    /// Windows user's, and of the websites only what is surely one.</summary>
    public static class PhoneNames
    {
        public const int MaxName = 64, MaxSites = 200;
        // How a domain may end: one of these, or any two letters but the ones that are a file's ending more often than a country.
        const string Endings = " com org net edu gov io dev app info me tv gg xyz ai co uk de fr nl eu ";
        const string FileEndings = " md py sh rs ps pl cs ts js go rb db cc hh ";

        /// <summary>An app's name for the phone. A generic exe is called by its folder, and one that lies loose in a user's
        /// folder would be called by the user: that one goes by its file's name.</summary>
        public static string App(AppInfo a, string userName)
        {
            string name = a.DisplayName;
            if (IsUser(name, a.Path, userName)) name = Fmt.TitleCase(Fmt.Stem(AppNames.FileOf(a.Exe)));
            return Fmt.Clip(name, MaxName);
        }

        static bool IsUser(string name, string path, string userName)
        {
            if (!string.IsNullOrEmpty(userName) && AppNames.Alike(name, userName)) return true;
            string[] p = (path ?? "").Split('\\', '/');
            for (int i = 0; i + 2 < p.Length; i++)
                if (p[i].Equals("Users", StringComparison.OrdinalIgnoreCase) && p[i + 1].Length > 0 && AppNames.Alike(name, p[i + 1])) return true;
            return false;
        }

        /// <summary>Whether a website's name may be sent: a well-known site, or written exactly like a domain. Any other was
        /// guessed from a tab's title or is a file's name. An allow-list on purpose: the data doesn't say where a name is from.</summary>
        public static bool SiteOk(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (IsDomain(name)) return true;
            // KnownName also finds the brand in "google.docx" and in "github.com/someone/something": not enough by itself
            string known = Sites.KnownName(name);
            return known != null && (known == name || name.IndexOfAny(new[] { '.', '/', '\\', ':' }) < 0 || IsDomain(name.ToLowerInvariant()));
        }

        static bool IsDomain(string name)
        {
            string[] labels = name.Split('.');
            if (labels.Length < 2 || labels.Length > 4) return false;
            foreach (string l in labels)
            {
                if (l.Length < 1 || l.Length > 63) return false;
                foreach (char c in l) if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-')) return false;
            }
            string last = labels[labels.Length - 1];
            if (Endings.Contains(" " + last + " ")) return true;
            return last.Length == 2 && last[0] >= 'a' && last[1] >= 'a' && !FileEndings.Contains(" " + last + " ");
        }

        /// <summary>A website's name as it is sent: itself, cut like an app's, or "Other sites".</summary>
        public static string Site(string name) { return SiteOk(name) ? Fmt.Clip(name, MaxName) : Extract.OtherSites; }

        /// <summary>A day's websites (browser, name -> milliseconds) as they are sent: names by <see cref="Site"/>, rows under a
        /// second and all but the 200 biggest added to their browser's "Other sites". In the order they are written.</summary>
        public static SortedDictionary<PhoneSite, long> DaySites(IEnumerable<KeyValuePair<PhoneSite, long>> stored)
        {
            var sums = new SortedDictionary<PhoneSite, long>();
            foreach (var kv in stored) Add(sums, kv.Key.App, kv.Value < 1000 ? Extract.OtherSites : Site(kv.Key.Name), kv.Value);
            if (sums.Count <= MaxSites) return sums;

            var other = new HashSet<string>(StringComparer.Ordinal);   // the browsers with an "Other sites" row
            var rest = new List<KeyValuePair<PhoneSite, long>>();
            foreach (var kv in sums) if (kv.Key.Name == Extract.OtherSites) other.Add(kv.Key.App); else rest.Add(kv);
            rest.Sort((a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : a.Key.CompareTo(b.Key));
            int keep;
            for (;;)   // what is dropped can give a browser its first "Other sites" row, which counts too
            {
                keep = Math.Max(0, MaxSites - other.Count);
                bool grew = false;
                for (int i = keep; i < rest.Count; i++) grew |= other.Add(rest[i].Key.App);
                if (!grew) break;
            }
            for (int i = keep; i < rest.Count; i++) { sums.Remove(rest[i].Key); Add(sums, rest[i].Key.App, Extract.OtherSites, rest[i].Value); }
            return sums;
        }

        static void Add(SortedDictionary<PhoneSite, long> sums, string app, string name, long ms)
        {
            var key = new PhoneSite(app, name);
            long cur;
            sums.TryGetValue(key, out cur);
            sums[key] = cur + ms;
        }
    }

    /// <summary>A website in a browser (its app id), in the order the feed lists them: app id, then name. For sorted tables only:
    /// it has no hash of its own.</summary>
    public struct PhoneSite : IComparable<PhoneSite>
    {
        public readonly string App, Name;
        public PhoneSite(string app, string name) { App = app; Name = name; }
        public int CompareTo(PhoneSite o)
        {
            int c = string.CompareOrdinal(App, o.App);
            return c != 0 ? c : string.CompareOrdinal(Name, o.Name);
        }
    }

    /// <summary>The blob "head". Still: the same with 0 for what the clock alone changes (at, day.on, game.left): two heads with one
    /// Still say the same.</summary>
    public sealed class PhoneHeadText { public string Json, Still, Today, State; }

    /// <summary>A daily limit as the phone gets it. Kind: "app", "cat" or "site".</summary>
    public sealed class PhoneLimit { public string Kind, Name; public LimitStatus Status; }

    /// <summary>
    /// The phone's copy of your totals: the plain JSON of its blobs, "head" (today, the state, the limits, the game), "names"
    /// and one a month (the icons: CorePhoneIcons.cs), exactly as docs/phone/PROTOCOL.md, section 3, lists them. CorePhoneCrypto.cs seals them. Apps go by an id
    /// made with a key nobody but this PC has (PhoneCrypto.AppKey), never by their exe. The same data gives the same bytes,
    /// before and after a restart, so a blob is only sent again when it changed.
    /// </summary>
    public sealed partial class Service
    {
        /// <summary>The Windows user's name, which must not reach the phone. Tests set a made-up one.</summary>
        public string PhoneUserName = Environment.UserName;

        /// <summary>One day's rows and websites with their apps as ids, before the blob's tables are known.</summary>
        sealed class PhoneDay
        {
            public string Day;
            public readonly SortedDictionary<PhoneRow, long> Rows = new SortedDictionary<PhoneRow, long>();
            public SortedDictionary<PhoneSite, long> Sites = new SortedDictionary<PhoneSite, long>();
            public long OnMs;
            public double First = -1, Last;
        }

        struct PhoneRow : IComparable<PhoneRow>
        {
            public int Hour;
            public string App, Cat;   // Cat: a title rule's category, "" = the app's own
            public int CompareTo(PhoneRow o)
            {
                int c = Hour.CompareTo(o.Hour);
                if (c == 0) c = string.CompareOrdinal(App, o.App);
                return c != 0 ? c : string.CompareOrdinal(Cat, o.Cat);
            }
        }

        /// <summary>The ids of one blob: the exes come up in every row, and an id costs an HMAC.</summary>
        sealed class PhoneIds
        {
            readonly byte[] _key;
            readonly Dictionary<string, string> _ids = new Dictionary<string, string>(StringComparer.Ordinal);
            public PhoneIds(byte[] appKey) { _key = appKey; }
            public string Of(string exe)
            {
                string id;
                if (!_ids.TryGetValue(exe, out id)) _ids[exe] = id = PhoneCrypto.AppId(_key, exe);
                return id;
            }
        }

        // ---------------------------------------------------------------- days
        /// <summary>The recorded days of a range (a month at most: UsageStore.StoredRows), with everything a day object holds.</summary>
        List<PhoneDay> PhoneDays(string start, string end, PhoneIds ids)
        {
            var days = new List<PhoneDay>();
            var byDay = new Dictionary<string, PhoneDay>(StringComparer.Ordinal);
            foreach (UsageRow r in _store.StoredRows(start, end))
            {
                PhoneDay d;
                if (!byDay.TryGetValue(r.Day, out d)) { byDay[r.Day] = d = new PhoneDay { Day = r.Day }; days.Add(d); }
                var key = new PhoneRow { Hour = r.Hour, App = ids.Of(r.Exe), Cat = r.Cat ?? "" };
                long cur;
                d.Rows.TryGetValue(key, out cur);
                d.Rows[key] = cur + UsageStore.StoredMs(r.Seconds);
            }

            var sites = new Dictionary<string, SortedDictionary<PhoneSite, long>>(StringComparer.Ordinal);
            foreach (var e in _store.StatsByDay(start, end, StatKeys.Prefix(StatKeys.Site)))
            {
                string[] p = e.Value.Key.Split(Sep);
                long ms = UsageStore.StoredMs(e.Value.Value), cur;
                if (p.Length < 3 || ms <= 0 || !byDay.ContainsKey(e.Key)) continue;
                SortedDictionary<PhoneSite, long> of;
                if (!sites.TryGetValue(e.Key, out of)) sites[e.Key] = of = new SortedDictionary<PhoneSite, long>();
                var key = new PhoneSite(ids.Of(p[1]), p[2]);
                of.TryGetValue(key, out cur);
                of[key] = cur + ms;
            }
            foreach (var kv in sites) byDay[kv.Key].Sites = PhoneNames.DaySites(kv.Value);

            foreach (var e in _store.StatsByDay(start, end, StatKeys.On))
                if (e.Value.Key == StatKeys.On && byDay.ContainsKey(e.Key)) byDay[e.Key].OnMs = UsageStore.StoredMs(e.Value.Value);

            foreach (PhoneDay d in days)
                foreach (Segment g in _store.Segments(d.Day))
                {
                    // as sessions-*.tsv holds them, and without what loading it drops
                    double a = StoredTenth(g.Start), b = StoredTenth(g.End);
                    if (a < 0 || b <= a || b > 31 * 3600) continue;
                    if (d.First < 0 || a < d.First) d.First = a;
                    if (b > d.Last) d.Last = b;
                }
            return days;
        }

        static double StoredTenth(double seconds) { return double.Parse(seconds.ToString("0.#", Fmt.Inv), Fmt.Inv); }

        static SortedDictionary<string, int> PhoneTable(IEnumerable<string> names)
        {
            var table = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (string n in names) table[n] = 0;
            int i = 0;
            foreach (string n in new List<string>(table.Keys)) table[n] = i++;
            return table;
        }

        /// <summary>A blob's "apps" and "cats": the ids and rule categories its days use (and the app in front, for the head).</summary>
        static void PhoneTables(List<PhoneDay> days, string front, out SortedDictionary<string, int> apps, out SortedDictionary<string, int> cats)
        {
            var a = new List<string>();
            var c = new List<string>();
            if (front != null) a.Add(front);
            foreach (PhoneDay d in days)
            {
                foreach (PhoneRow r in d.Rows.Keys) { a.Add(r.App); if (r.Cat.Length > 0) c.Add(r.Cat); }
                foreach (PhoneSite s in d.Sites.Keys) a.Add(s.App);
            }
            apps = PhoneTable(a);
            cats = PhoneTable(c);
        }

        static void PhoneList(PhoneJson j, string key, IEnumerable<string> names)
        {
            j.Key(key).Arr();
            foreach (string n in names) j.Text(n);
            j.EndArr();
        }

        static void PhoneDayObject(PhoneJson j, PhoneDay d, SortedDictionary<string, int> apps, SortedDictionary<string, int> cats)
        {
            j.Obj().Key("d").Text(d.Day).Key("r").Arr();
            foreach (var r in d.Rows)
                j.Arr().Whole(r.Key.Hour).Whole(apps[r.Key.App]).Whole(r.Key.Cat.Length > 0 ? cats[r.Key.Cat] : -1).Num(r.Value / 1000.0).EndArr();
            j.EndArr();
            if (d.Sites.Count > 0)
            {
                j.Key("s").Arr();
                foreach (var s in d.Sites) j.Arr().Whole(apps[s.Key.App]).Text(s.Key.Name).Num(s.Value / 1000.0).EndArr();
                j.EndArr();
            }
            if (d.OnMs > 0) j.Key("on").Moving().Num(d.OnMs / 1000.0);
            if (d.First >= 0) j.Key("fl").Arr().Num(d.First).Num(d.Last).EndArr();
            j.EndObj();
        }

        // ---------------------------------------------------------------- the blobs
        /// <summary>The calendar months from the first recorded day through yesterday's (yyyy-MM), oldest first. None on the first day.</summary>
        public List<string> PhoneMonths()
        {
            var months = new List<string>();
            string first = _store.FirstDay(), last = Fmt.Iso(Today.AddDays(-1)).Substring(0, 7);
            if (first == null || string.CompareOrdinal(first, Fmt.Iso(Today)) >= 0) return months;
            for (DateTime m = Fmt.ParseDay(first.Substring(0, 7) + "-01"); string.CompareOrdinal(Fmt.Iso(m).Substring(0, 7), last) <= 0; m = m.AddMonths(1))
                months.Add(Fmt.Iso(m).Substring(0, 7));
            return months;
        }

        /// <summary>The blob "m-yyyy-MM": the month's recorded days before today. Null when there are none.</summary>
        public string PhoneMonth(string month, byte[] appKey)
        {
            _tracker.Commit();
            DateTime from = Fmt.ParseDay(month + "-01"), to = from.AddMonths(1).AddDays(-1), yesterday = Today.AddDays(-1);
            List<PhoneDay> days = PhoneDays(Fmt.Iso(from), Fmt.Iso(to < yesterday ? to : yesterday), new PhoneIds(appKey));
            if (days.Count == 0) return null;
            SortedDictionary<string, int> apps, cats;
            PhoneTables(days, null, out apps, out cats);
            PhoneJson j = new PhoneJson().Obj().Key("v").Whole(1).Key("month").Text(month);
            PhoneList(j, "apps", apps.Keys);
            PhoneList(j, "cats", cats.Keys);
            j.Key("days").Arr();
            foreach (PhoneDay d in days) PhoneDayObject(j, d, apps, cats);
            return j.EndArr().EndObj().ToString();
        }

        /// <summary>The blob "names": what the apps with recorded time and the categories are called.</summary>
        public string PhoneNamesBlob(byte[] appKey)
        {
            _tracker.Commit();
            var meta = _store.GetApps();
            var keys = new List<string>();
            foreach (var kv in _store.SecondsByApp()) if (UsageStore.StoredMs(kv.Value) > 0) keys.Add(kv.Key);
            keys.Sort(string.CompareOrdinal);
            var byId = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string exe in keys) { string id = PhoneCrypto.AppId(appKey, exe); if (!byId.ContainsKey(id)) byId[id] = exe; }

            PhoneJson j = new PhoneJson().Obj().Key("v").Whole(1);
            PhoneList(j, "cats", AllCategories());
            j.Key("apps").Obj();
            foreach (var kv in byId)
            {
                AppInfo a;
                bool ignored = meta.TryGetValue(kv.Value, out a) && a.Ignored;
                j.Key(kv.Key).Arr().Text(PhoneAppName(meta, kv.Value)).Text(CategoryOf(meta, kv.Value))
                 .Whole((ignored ? 1 : 0) + (Launchers.Contains(kv.Value) ? 2 : 0)).EndArr();
            }
            return j.EndObj().EndObj().ToString();
        }

        string PhoneAppName(Dictionary<string, AppInfo> meta, string exe)
        {
            AppInfo a;
            return PhoneNames.App(meta.TryGetValue(exe, out a) ? a : new AppInfo { Exe = exe }, PhoneUserName);
        }

        long PhoneUnix(DateTime pcTime)
        {
            return (long)Math.Floor((pcTime.AddMinutes(-PhoneOffsetMinutes(pcTime)) - new DateTime(1970, 1, 1)).TotalSeconds);
        }

        /// <summary>The blob "head": today, what the PC is doing, and the hashes of the others. <paramref name="months"/>: the
        /// blobs that are on the relay (yyyy-MM -> hash); <paramref name="more"/>: older ones are still to come;
        /// <paramref name="icons"/>: the icon blobs there (last digit -> hash).</summary>
        public string PhoneHead(byte[] appKey, string names, IEnumerable<KeyValuePair<string, string>> months, bool more, SortedDictionary<string, string> icons = null)
        {
            return PhoneHeadNow(appKey, names, months, more, icons).Json;
        }

        public PhoneHeadText PhoneHeadNow(byte[] appKey, string names, IEnumerable<KeyValuePair<string, string>> months, bool more, SortedDictionary<string, string> icons = null)
        {
            _tracker.Commit();
            var ids = new PhoneIds(appKey);
            DateTime now = Clock();
            string today = Fmt.Iso(Today), state = _tracker.State;
            string[] current = _tracker.Current;   // exe and title: only the exe is used
            string front = state == "active" && current != null ? ids.Of(current[0]) : null;
            DateTime? until = _tracker.PausedUntil;
            List<PhoneDay> days = PhoneDays(today, today, ids);
            if (days.Count == 0) days.Add(new PhoneDay { Day = today });
            SortedDictionary<string, int> apps, cats;
            PhoneTables(days, front, out apps, out cats);

            PhoneJson j = new PhoneJson().Obj().Key("v").Whole(1).Key("app").Text(Release.Version)
                .Key("at").Moving().Whole(PhoneUnix(now)).Key("off").Whole(PhoneOffsetMinutes(now)).Key("dayStart").Whole(DayStartHour)
                .Key("today").Text(today).Key("first").Text(_store.FirstDay()).Key("more").Flag(more)
                .Key("state").Text(state).Key("now").Whole(front != null ? apps[front] : -1).Key("until").Whole(until.HasValue ? PhoneUnix(until.Value) : 0);
            PhoneList(j, "apps", apps.Keys);
            PhoneList(j, "cats", cats.Keys);
            PhoneDayObject(j.Key("day"), days[0], apps, cats);
            j.Key("limits").Arr();
            foreach (PhoneLimit l in PhoneLimits())
                j.Obj().Key("kind").Text(l.Kind).Key("name").Text(l.Name).Key("limit").Num(l.Status.LimitSeconds)
                 .Key("used").Num(l.Status.UsedSeconds).Key("over").Flag(l.Status.Over).EndObj();
            j.EndArr();
            j.Key("game");
            PhoneJson game = PhoneGame();
            if (game != null) j.Part(game); else j.Text(null);
            j.Key("names").Text(names).Key("months").Obj();
            var sorted = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var kv in months) sorted[kv.Key] = kv.Value;
            foreach (var kv in sorted) j.Key(kv.Key).Text(kv.Value);
            j.EndObj();
            if (icons != null && icons.Count > 0)
            {
                j.Key("icons").Obj();
                foreach (var kv in icons) j.Key(kv.Key).Text(kv.Value);
                j.EndObj();
            }
            j.EndObj();
            return new PhoneHeadText { Json = j.ToString(), Still = j.Still(), Today = today, State = state };
        }

        /// <summary>Today's limits as the head lists them: by kind, then name.</summary>
        public List<PhoneLimit> PhoneLimits()
        {
            var meta = _store.GetApps();
            var list = new List<PhoneLimit>();
            foreach (LimitStatus st in GetLimitStatuses(Today))
            {
                if (!st.Today) continue;
                string kind = "app", name;
                if (Categories.IsKey(st.Key)) { kind = "cat"; name = Categories.NameOf(st.Key); }
                else if (SiteKey.Is(st.Key))
                {
                    kind = "site"; name = SiteKey.NameOf(st.Key);
                    if (!PhoneNames.SiteOk(name) && name != Extract.OtherSites) continue;
                    name = PhoneNames.Site(name);
                }
                else name = PhoneAppName(meta, st.Key);
                list.Add(new PhoneLimit { Kind = kind, Name = name, Status = st });
            }
            list.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(a.Kind, b.Kind);
                if (c == 0) c = string.CompareOrdinal(a.Name, b.Name);
                return c != 0 ? c : string.CompareOrdinal(a.Status.Key, b.Status.Key);
            });
            return list;
        }

        /// <summary>The game's part of the head, null when it can't be had. Its sentences are made in the invariant culture, so
        /// the same data gives the same text on every PC.</summary>
        PhoneJson PhoneGame()
        {
            CultureInfo was = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                return PhoneGameObject(GetGame());
            }
            catch (Exception ex) { Log.Error("phone: the game's part is left out", ex); return null; }
            finally { Thread.CurrentThread.CurrentCulture = was; }
        }

        PhoneJson PhoneGameObject(GameState g)
        {
            var meta = _store.GetApps();
            string habit;
            PhoneJson j = new PhoneJson().Obj().Key("level").Whole(g.Level).Key("xp").Whole(g.Xp).Key("levelStart").Whole(g.LevelStart)
                .Key("nextLevel").Whole(g.NextLevel).Key("todayXp").Whole(g.TodayXp).Key("streak").Whole(g.Streak).Key("best").Whole(g.BestStreak)
                .Key("freezes").Whole(g.Freezes).Key("freezeMax").Whole(g.FreezeMax).Key("todayCounts").Flag(g.TodayCounts)
                .Key("title").Text(PlayerTitle(g, meta, false, out habit)).Key("left").Moving().Num(g.QuestSecondsLeft < 0 ? -1 : g.QuestSecondsLeft);
            j.Key("quests").Arr();
            foreach (Quest q in g.Quests)
            {
                bool typing = q.Id == "keys";   // how much you type stays on the PC: neither the goal nor the count is sent
                j.Obj().Key("text").Text(typing ? "Typing goal" : q.Text)
                 .Key("progress").Text(!typing ? q.ProgressText : q.Done ? "Done" : q.Missed ? "Missed" : "Not yet")
                 .Key("p").Num(typing ? (q.Done ? 1 : 0) : q.Progress).Key("of").Num(typing ? 1 : q.Target)
                 .Key("done").Flag(q.Done).Key("missed").Flag(q.Missed).Key("bonus").Flag(q.Bonus).Key("xp").Whole(q.Xp).EndObj();
            }
            j.EndArr().Key("earned").Whole(g.BadgesEarned).Key("recent").Arr();
            var spicy = new HashSet<string>(StringComparer.Ordinal);
            foreach (Game.Family f in Game.Families) if (f.Spicy) spicy.Add(f.Id);
            foreach (Badge b in Game.RecentBadges(g.Badges.FindAll(x => !x.Input && !spicy.Contains(x.Family)), 8))
                j.Obj().Key("name").Text(b.Name).Key("text").Text(b.Text).Key("tier").Whole(b.Tier).Key("tierName").Text(b.TierName)
                 .Key("day").Text(b.EarnedDay).Key("art").Text(b.Family).EndObj();
            j.EndArr();
            if (g.NextReward != null) j.Key("next").Obj().Key("name").Text(g.NextReward.Name).Key("level").Whole(g.NextReward.Level).EndObj();

            var exes = new List<string>(g.AppTotals.Keys);
            exes.Sort(string.CompareOrdinal);
            double total = 0, best = 0;
            string top = "";
            foreach (string exe in exes)
            {
                double s = g.AppTotals[exe];
                total += s;
                if (s > best) { best = s; top = exe; }
            }
            return j.Key("seconds").Num(total).Key("top").Text(top.Length > 0 ? PhoneAppName(meta, top) : "").EndObj();
        }
    }
}
