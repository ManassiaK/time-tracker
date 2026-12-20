using System;
using System.Collections.Generic;
using System.Text;

namespace TimeTracker
{
    /// <summary>
    /// Spicy content: adult websites and videos, and fan-service games (Gal*Gun, Senran Kagura...). Worked out on this PC
    /// from names alone; nothing is looked up online. Any one of these is enough:
    /// <list type="bullet">
    /// <item>a known title inside a name: a fan-service game series, an adult website, a store or studio that sells adult games;</item>
    /// <item>a spicy word in a name ("hentai", "nsfw", "uncensored", "18+"...), or an adult ending on an address (.xxx);</item>
    /// <item>for a game or a video app, either of those in the folders it is installed in (D:\Games\NSFW\...);</item>
    /// <item>while you use it, the window title: the tracker keeps the "spicy" title flag (<see cref="Extract.TitleFlags"/>,
    /// only the flag, never the title). That is how a video in a media player, or a page on any website, counts.</item>
    /// </list>
    /// Your own marks (right-click a row: <see cref="Service.MarkSpicy"/>) win over the guess. The pepper on the list rows and
    /// the spicy badges (CoreBadges.cs) both go through <see cref="Service.IsSpicyApp"/> and <see cref="Service.IsSpicyName"/>.
    /// A word or title added here counts for all of your history at the next start (the game is replayed from the data).
    /// </summary>
    public static class Spicy
    {
        /// <summary>The title flag the tracker records (stats tf|exe|spicy).</summary>
        public const string Flag = "spicy";

        // adult websites, by the name in their address or as a tab title spells it (pornhub.com, "PMVHaven"): found inside a name
        static readonly string[] SiteBrands =
        {
            "pornhub", "spankbang", "pmvhaven", "xvideos", "xhamster", "xnxx", "redtube", "youporn", "tube8", "spankwire", "eporner",
            "onlyfans", "fansly", "chaturbate", "stripchat", "bongacams", "camsoda", "livejasmin", "myfreecams", "nhentai", "hanime",
            "gelbooru", "danbooru", "rule34", "sankakucomplex", "f95zone", "fapello", "redgifs", "literotica", "nutaku", "fakku",
            "brazzers", "manyvids", "clips4sale", "scrolller", "thothub", "simpcity", "javlibrary", "xxxbunker", "tnaflix", "empflix",
            "drtuber", "imagefap", "boyfriendtv", "realitykings", "bangbros", "naughtyamerica", "hclips", "sxyprn", "noodlemagazine"
        };
        // short or everyday words that are an adult website only as the whole name of one (kemono.su, beeg.com)
        static readonly HashSet<string> SiteLabels = Set("beeg", "cam4", "erome", "iwara", "kemono", "coomer", "hitomi", "nozomi", "jable",
            "missav", "thisvid", "motherless", "luscious", "txxx", "e621", "paheal", "nijie", "pururin", "tsumino", "supjav", "javhd", "vjav");
        // address endings only adult websites use
        static readonly HashSet<string> AdultEndings = Set("xxx", "porn", "sex", "adult", "sexy");

        // fan-service games, and the stores and studios that sell adult games: found inside a name, a file or a folder
        static readonly string[] Games =
        {
            "galgun", "senrankagura", "skburst", "peachbeachsplash", "doaxvv", "deadoralivextreme", "venusvacation", "omegalabyrinth",
            "nekopara", "huniepop", "huniecam", "honeyselect", "koikatsu", "roomgirl", "aishoujo", "honeycome", "summermemories",
            "subverse", "valkyriedrive", "bulletgirls", "moerochronicle", "moerocrystal", "criminalgirls", "kandagawajetgirls",
            "monstermonpiece", "akibastrip", "taimanin", "kamidori", "sakuradungeon", "sakuraswim", "sakuraspace", "sakurabeach",
            "oneechanbara", "mugensouls", "bunnygarden", "peachball", "beingadik", "summertimesaga", "treasureofnadia", "lusttheory",
            "dlsite", "kaguragames", "mangagamer", "jastusa", "johren", "denpasoft", "shiravune", "illgames"
        };
        // words that are spicy wherever they are, inside longer words too (PornHub, somehentai.net)
        static readonly string[] Inside =
        {
            "porn", "hentai", "nsfw", "erotic", "ecchi", "lewd", "boobs", "ahegao", "bukkake", "gangbang", "creampie", "blowjob",
            "handjob", "futanari", "paizuri", "oppai", "succubus", "bdsm", "camgirl"
        };
        // words that count only on their own: "sex" but not Essex, "milf" but not milfoil, "xxx" but not XXXTentacion
        static readonly HashSet<string> Words = Set("sex", "xxx", "nude", "nudes", "nudity", "uncensored", "milf", "jav", "pmv", "fap",
            "titty", "titties", "eroge", "nukige", "yaoi", "futa", "smut", "horny", "r18");
        // a folder a game is installed in can say it too ("D:\Adult games\...")
        static readonly HashSet<string> FolderWords = Set("adult", "hgame", "hgames");

        static HashSet<string> Set(params string[] words) { return new HashSet<string>(words, StringComparer.Ordinal); }

        static readonly Dictionary<string, bool> NameCache = new Dictionary<string, bool>(StringComparer.Ordinal),
            ExeCache = new Dictionary<string, bool>(StringComparer.Ordinal);

        static bool Cached(Dictionary<string, bool> cache, string key, Func<string, bool> work)
        {
            if (key == null) return false;
            lock (cache)
            {
                bool v;
                if (cache.TryGetValue(key, out v)) return v;
                v = work(key);
                if (cache.Count > 50000) cache.Clear();   // the names in years of data are a few thousand
                cache[key] = v;
                return v;
            }
        }

        /// <summary>A website, a document or a video by its name: "pornhub.com", "PMVHaven", "something uncensored.mp4".</summary>
        public static bool IsName(string name) { return Cached(NameCache, name, NameUncached); }

        static bool NameUncached(string name)
        {
            string lower = name.Trim().ToLowerInvariant();
            if (lower.Length == 0) return false;
            if (lower.IndexOf(' ') < 0 && lower.IndexOf('.') > 0 && lower.Length <= 253)   // an address: pornhub.com, kemono.su
            {
                string domain = Sites.DomainOf(lower);
                int dot = domain.LastIndexOf('.');
                if (SiteLabels.Contains(Sites.Label(domain)) || (dot >= 0 && AdultEndings.Contains(domain.Substring(dot + 1)))) return true;
            }
            return IsText(lower);
        }

        /// <summary>A window title: the page in a browser (without the browser's own name), the file in a media player, a game's
        /// title. Code editors and terminals are left out: their titles are files and commands, not what you watch.</summary>
        public static bool IsTitle(string exe, string title)
        {
            if (string.IsNullOrWhiteSpace(title) || (exe != null && Service.IsCodeApp(exe))) return false;
            string t = Extract.IsBrowser(exe) ? Extract.StripBrowser(title) : title;
            return IsText(t.ToLowerInvariant());
        }

        /// <summary>The guess for an app (no mark of yours), by its key, its names, and for a game or a video app its folders.</summary>
        public static bool IsApp(string exe, AppInfo a)
        {
            return a != null ? a.SpicyGuess : Cached(ExeCache, exe, e => IsText(e.ToLowerInvariant()));
        }

        /// <summary>Worked out once per app and kept on it (<see cref="AppInfo.SpicyGuess"/>).</summary>
        internal static bool AppGuess(AppInfo a)
        {
            if (a.Exe != null && IsText(a.Exe.ToLowerInvariant())) return true;   // the file, and the folder of a generic one
            if (!string.IsNullOrEmpty(a.Name) && IsText(a.Name.ToLowerInvariant())) return true;
            if (!string.IsNullOrEmpty(a.CustomName) && IsText(a.CustomName.ToLowerInvariant())) return true;
            if (string.IsNullOrEmpty(a.Path)) return false;
            // the folders only for a game or a video app: a tool that happens to sit in a game's folder (a checksum checker in a
            // download) is no game
            string cat = a.CategoryName;
            if (!string.Equals(cat, "Games", StringComparison.OrdinalIgnoreCase) && !string.Equals(cat, "Entertainment", StringComparison.OrdinalIgnoreCase)) return false;
            string path = a.Path.ToLowerInvariant();
            if (IsText(path)) return true;
            foreach (string w in Tokens(path)) if (FolderWords.Contains(w)) return true;
            return false;
        }

        /// <summary>Text from a name, a path or a window title, in lower case.</summary>
        static bool IsText(string lower)
        {
            string squashed = Squash(lower);   // "Gal*Gun Returns" -> galgunreturns, "SENRAN KAGURA" -> senrankagura
            foreach (string b in SiteBrands) if (squashed.IndexOf(b, StringComparison.Ordinal) >= 0) return true;
            foreach (string g in Games) if (squashed.IndexOf(g, StringComparison.Ordinal) >= 0) return true;
            foreach (string w in Inside) if (lower.IndexOf(w, StringComparison.Ordinal) >= 0) return true;
            foreach (string w in Tokens(lower)) if (Words.Contains(w)) return true;
            return HasAgeMark(lower);
        }

        /// <summary>"18+" or "R-18" (not 118+, not R-180).</summary>
        static bool HasAgeMark(string lower)
        {
            for (int i = lower.IndexOf("18+", StringComparison.Ordinal); i >= 0; i = lower.IndexOf("18+", i + 1, StringComparison.Ordinal))
                if (i == 0 || !char.IsDigit(lower[i - 1])) return true;
            for (int i = lower.IndexOf("r-18", StringComparison.Ordinal); i >= 0; i = lower.IndexOf("r-18", i + 1, StringComparison.Ordinal))
                if ((i == 0 || !char.IsLetterOrDigit(lower[i - 1])) && (i + 4 >= lower.Length || !char.IsDigit(lower[i + 4]))) return true;
            return false;
        }

        static string Squash(string lower)
        {
            var sb = new StringBuilder(lower.Length);
            foreach (char c in lower) if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>The words in a text: runs of letters and digits.</summary>
        static IEnumerable<string> Tokens(string lower)
        {
            int start = -1;
            for (int i = 0; i <= lower.Length; i++)
            {
                bool part = i < lower.Length && char.IsLetterOrDigit(lower[i]);
                if (part && start < 0) start = i;
                else if (!part && start >= 0) { yield return lower.Substring(start, i - start); start = -1; }
            }
        }
    }

    /// <summary>
    /// Your marks, as settings.ini keeps them ("spicy_marks"): entries joined by '|', each '+' (spicy) or '-' (not) and a key,
    /// an app's key or "site:Name" / "doc:Name" (<see cref="NameKey"/>). Only marks that differ from the guess are kept.
    /// </summary>
    public static class SpicyMarks
    {
        public static string NameKey(string kind, string name) { return kind + ":" + name; }

        public static Dictionary<string, bool> Parse(string text)
        {
            var d = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(text)) return d;
            foreach (string part in text.Split('|'))
            {
                string p = part.Trim();
                if (p.Length < 2 || (p[0] != '+' && p[0] != '-')) continue;
                d[p.Substring(1).Replace("%7C", "|").Replace("%25", "%")] = p[0] == '+';
            }
            return d;
        }

        public static string Write(Dictionary<string, bool> marks)
        {
            var keys = new List<string>(marks.Keys);
            keys.Sort(StringComparer.OrdinalIgnoreCase);
            var sb = new StringBuilder();
            foreach (string k in keys)
            {
                if (sb.Length > 0) sb.Append('|');
                sb.Append(marks[k] ? '+' : '-').Append(k.Replace("%", "%25").Replace("|", "%7C"));
            }
            return sb.ToString();
        }
    }

    /// <summary>Spicy content in the Service: your marks over the guess, the setting for the pepper, and the day facts the spicy
    /// badges read (seconds and names, from apps, website and document names, and the spicy title flag).</summary>
    public sealed partial class Service
    {
        string _marksText;
        Dictionary<string, bool> _marks = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Your marks, parsed once per change.</summary>
        Dictionary<string, bool> SpicyMarksOf(Settings s)
        {
            lock (_marks)
            {
                if (_marksText != s.SpicyMarks)
                {
                    var m = SpicyMarks.Parse(s.SpicyMarks);
                    _marks.Clear();
                    foreach (var kv in m) _marks[kv.Key] = kv.Value;
                    _marksText = s.SpicyMarks;
                }
                return new Dictionary<string, bool>(_marks, StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>Settings > General, the last row: spicy content is off unless you turn it on. Off, there is no pepper, no
        /// "Spicy" in the right-click menus, no spicy badges (the game replays without them) and the tracker keeps no "spicy"
        /// title flag. The marks are kept either way.</summary>
        public bool SpicyOn { get { return _store.GetSettings().SpicyOn; } }

        public void SetSpicyOn(bool on)
        {
            _store.EditSettings(s => s.SpicyOn = on);
            _store.Save();
            _tracker.Reload();   // the "spicy" title flag starts or stops
        }

        /// <summary>Your marks right now, for a list that asks about many rows (<see cref="IsSpicyApp(Dictionary{string, bool}, string, AppInfo)"/>).</summary>
        public Dictionary<string, bool> SpicyMarksNow() { return SpicyMarksOf(_store.GetSettings()); }

        /// <summary>Whether an app is spicy: your mark, else the guess.</summary>
        public static bool IsSpicyApp(Dictionary<string, bool> marks, string exe, AppInfo a)
        {
            bool m;
            return marks.TryGetValue(exe, out m) ? m : Spicy.IsApp(exe, a);
        }

        /// <summary>Whether a website or document (kind = StatKeys.Site / Doc) is spicy: your mark, else the guess.</summary>
        public static bool IsSpicyName(Dictionary<string, bool> marks, string kind, string name)
        {
            bool m;
            return marks.TryGetValue(SpicyMarks.NameKey(kind, name), out m) ? m : Spicy.IsName(name);
        }

        /// <summary>Your mark: an app (key = its key) or a name (<see cref="SpicyMarks.NameKey"/>) is spicy or not. The same as the
        /// guess takes the mark away. The game counts it again from the start (the marks are in its key).</summary>
        public void MarkSpicy(string key, bool spicy)
        {
            int colon = key.IndexOf(':');
            string kind = colon > 0 ? key.Substring(0, colon) : null;
            bool guess;
            if (kind == StatKeys.Site || kind == StatKeys.Doc) guess = Spicy.IsName(key.Substring(colon + 1));
            else
            {
                AppInfo a;
                _store.GetApps().TryGetValue(key, out a);
                guess = Spicy.IsApp(key, a);
            }
            _store.EditSettings(s =>
            {
                var m = SpicyMarks.Parse(s.SpicyMarks);
                if (spicy == guess) m.Remove(key); else m[key] = spicy;
                s.SpicyMarks = SpicyMarks.Write(m);
            });
            _store.Save();
        }

        /// <summary>One day's spicy stats: per app, seconds on spicy websites and documents [0] and with a spicy window title [1];
        /// and the spicy names ("site:Name") with their seconds.</summary>
        internal sealed class SpicyDay
        {
            public readonly Dictionary<string, double[]> ByApp = new Dictionary<string, double[]>(StringComparer.Ordinal);
            public readonly Dictionary<string, double> Names = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        }

        Dictionary<string, SpicyDay> SpicyByDay(string start, string end, Dictionary<string, bool> marks)
        {
            var r = new Dictionary<string, SpicyDay>(StringComparer.Ordinal);
            foreach (string kind in new[] { StatKeys.Site, StatKeys.Doc, StatKeys.TitleFlag })
            {
                bool flag = kind == StatKeys.TitleFlag;
                foreach (var e in _store.StatsByDay(start, end, kind + Sep))
                {
                    string k = e.Value.Key;
                    int a = k.IndexOf(Sep), b = a < 0 ? -1 : k.IndexOf(Sep, a + 1);
                    if (b < 0) continue;
                    string name = k.Substring(b + 1);
                    if (flag ? name != Spicy.Flag : !IsSpicyName(marks, kind, name)) continue;
                    SpicyDay d;
                    if (!r.TryGetValue(e.Key, out d)) { d = new SpicyDay(); r[e.Key] = d; }
                    string exe = k.Substring(a + 1, b - a - 1);
                    double[] v;
                    if (!d.ByApp.TryGetValue(exe, out v)) { v = new double[2]; d.ByApp[exe] = v; }
                    v[flag ? 1 : 0] += e.Value.Value;
                    if (!flag) AddTo(d.Names, SpicyMarks.NameKey(kind, name), e.Value.Value);
                }
            }
            return r;
        }

        /// <summary>The day's spicy seconds and names (DayFacts.Spicy, SpicyGames, SpicyNames), after the apps are added up: a
        /// spicy app counts whole; any other app counts its spicy websites and documents or its spicy titles, whichever is
        /// more (a spicy page is usually both), never more than its own time. An app you marked not spicy counts nothing.</summary>
        static void AddSpicy(DayFacts f, Dictionary<string, AppInfo> meta, Dictionary<string, bool> marks, SpicyDay sd)
        {
            foreach (var kv in f.Apps)
            {
                AppInfo a;
                meta.TryGetValue(kv.Key, out a);
                bool mark;
                if (marks.TryGetValue(kv.Key, out mark) && !mark) continue;
                if (IsSpicyApp(marks, kv.Key, a))
                {
                    f.Spicy += kv.Value;
                    double g;
                    if (f.GameApps.TryGetValue(kv.Key, out g)) f.SpicyGames += g;
                    if (kv.Value >= 60) SpicyName(f, "app:" + kv.Key);
                    continue;
                }
                double[] s;
                if (sd != null && sd.ByApp.TryGetValue(kv.Key, out s)) f.Spicy += Math.Min(kv.Value, Math.Max(s[0], s[1]));
            }
            if (sd != null) foreach (var kv in sd.Names) if (kv.Value >= 60) SpicyName(f, kv.Key);
        }

        static void SpicyName(DayFacts f, string key)
        {
            if (f.SpicyNames == null) f.SpicyNames = new List<string>();
            f.SpicyNames.Add(key);
        }
    }

    /// <summary>The spicy badges' counters (CoreBadges.cs: Scoville Scale, Fan Service, Spice Rack, Some Like It Hot, Three-Alarm Chili).</summary>
    internal sealed partial class GameRun
    {
        public HashSet<string> SpicySet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // spicy apps and names with a minute on a day

        void TrackSpicy(DayFacts f)
        {
            if (f.Spicy <= 0) return;
            Add("spicy", f.Spicy);
            Add("spicygames", f.SpicyGames);
            If(f.Spicy >= 900, "hotdays");
            If(f.Spicy >= 3 * 3600, "threealarm");
            if (f.SpicyNames != null) foreach (string n in f.SpicyNames) SpicySet.Add(n);
        }
    }
}
