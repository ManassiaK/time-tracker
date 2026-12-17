using System;
using System.Collections.Generic;
using System.Text;

namespace TimeTracker
{
    /// <summary>
    /// Which website an address belongs to, and what it is called. The address comes from the browser's own address bar
    /// (WinBrowser) and is cut down to its host at once: the rest of it is never kept. Where no address can be read
    /// (Firefox, for one), the tab title is the guess it always was (<see cref="Extract.SiteOf"/>).
    /// </summary>
    public static class Sites
    {
        /// <summary>The host in what an address bar shows ("en.wikipedia.org/wiki/Clock" gives "en.wikipedia.org"), "" when it is
        /// no website (a new tab, the browser's settings, a file on this PC), or null when the text is no address at all.</summary>
        public static string HostOf(string address)
        {
            if (address == null) return null;
            string t = address.Trim();
            if (t.Length == 0) return "";
            int i = t.IndexOf("://", StringComparison.Ordinal);
            if (i > 0)
            {
                string scheme = t.Substring(0, i).ToLowerInvariant();
                if (scheme != "http" && scheme != "https") return "";   // chrome://, edge://, file://, an extension's page
                t = t.Substring(i + 3);
            }
            else foreach (string s in new[] { "about:", "data:", "blob:", "javascript:", "view-source:", "file:" })
                if (t.StartsWith(s, StringComparison.OrdinalIgnoreCase)) return "";
            if (t.Length >= 2 && char.IsLetter(t[0]) && t[1] == ':') return "";   // C:/Users/...
            i = t.IndexOfAny(new[] { '/', '?', '#', '\\' });
            if (i >= 0) t = t.Substring(0, i);
            t = t.Substring(t.LastIndexOf('@') + 1);
            if (t.StartsWith("[", StringComparison.Ordinal))   // [::1]:8080
            {
                i = t.IndexOf(']');
                return i < 0 ? null : t.Substring(0, i + 1) == "[::1]" ? "localhost" : t.Substring(0, i + 1).ToLowerInvariant();
            }
            i = t.IndexOf(':');
            if (i >= 0)
            {
                for (int k = i + 1; k < t.Length; k++) if (!char.IsDigit(t[k])) return null;
                t = t.Substring(0, i);
            }
            t = t.TrimEnd('.').ToLowerInvariant();
            if (t == "localhost" || t == "127.0.0.1") return "localhost";
            if (t.Length > 253 || t.IndexOf('.') <= 0 || t.Contains("..")) return null;   // one bare word is something being typed
            foreach (char c in t) if (!char.IsLetterOrDigit(c) && c != '.' && c != '-' && c != '_') return null;
            return IsNumeric(t) && t.Split('.').Length != 4 ? null : t;   // 3.14 is no address, 192.168.1.1 is
        }

        static bool IsNumeric(string host)
        {
            foreach (char c in host) if (c != '.' && (c < '0' || c > '9')) return false;
            return true;
        }

        // the part before a country that is no name of its own (bbc.co.uk), and places where everyone has their own subdomain
        static readonly HashSet<string> SecondLevel = new HashSet<string>(StringComparer.Ordinal)
        { "co", "com", "org", "net", "gov", "ac", "edu", "or", "ne", "go", "gob", "gouv", "nhs", "ltd", "plc", "sch" };
        static readonly HashSet<string> Hosting = new HashSet<string>(StringComparer.Ordinal)
        { "github.io", "gitlab.io", "pages.dev", "vercel.app", "netlify.app", "web.app", "herokuapp.com", "blogspot.com" };

        /// <summary>The website a host is part of: docs.python.org gives python.org, news.bbc.co.uk gives bbc.co.uk.</summary>
        public static string DomainOf(string host)
        {
            if (string.IsNullOrEmpty(host) || host[0] == '[' || IsNumeric(host)) return host;
            string[] p = host.Split('.');
            int n = p.Length, take = 2;
            if (n >= 3 && ((p[n - 1].Length == 2 && SecondLevel.Contains(p[n - 2])) || Hosting.Contains(p[n - 2] + "." + p[n - 1]))) take = 3;
            if (take == 3 && p[n - 3] == "www") take = 2;   // www.gov.uk
            return n <= take ? host : string.Join(".", p, n - take, take);
        }

        // Sites with a name of their own, spelt as the tab titles gave it before (Extract.SiteOf) and as the badges know it
        // (CoreKinds.cs). A row counts for every host that ends in it; the longest one wins.
        static readonly Dictionary<string, string> Names = Table(
            "youtube.com|youtu.be=YouTube", "reddit.com|redd.it=Reddit", "twitch.tv=Twitch", "netflix.com=Netflix", "wikipedia.org=Wikipedia",
            "github.com=GitHub", "stackoverflow.com=Stack Overflow", "developer.mozilla.org=MDN", "facebook.com=Facebook", "instagram.com=Instagram", "linkedin.com=LinkedIn",
            "tiktok.com=TikTok", "spotify.com=Spotify", "primevideo.com=Prime Video", "disneyplus.com=Disney+", "hulu.com=Hulu",
            "crunchyroll.com=Crunchyroll", "discord.com=Discord", "whatsapp.com=WhatsApp", "steampowered.com|steamcommunity.com=Steam",
            "notion.so|notion.site|notion.com=Notion", "figma.com=Figma", "news.ycombinator.com=Hacker News", "x.com|twitter.com=X (Twitter)",
            "bsky.app=Bluesky", "craigslist.org=Craigslist",
            // mail, calls, AI
            "mail.google.com=Gmail", "outlook.com|outlook.live.com|outlook.office.com|outlook.office365.com|outlook.cloud.microsoft=Outlook",
            "mail.proton.me=Proton Mail", "mail.yahoo.com=Yahoo Mail", "fastmail.com=Fastmail", "mail.zoho.com=Zoho Mail", "tuta.com=Tuta",
            "meet.google.com=Google Meet", "zoom.us=Zoom", "teams.microsoft.com|teams.live.com=Microsoft Teams", "webex.com=Webex",
            "chatgpt.com|chat.openai.com=ChatGPT", "claude.ai=Claude", "gemini.google.com=Gemini", "aistudio.google.com=Google AI Studio",
            "copilot.microsoft.com=Copilot", "perplexity.ai=Perplexity", "poe.com=Poe", "chat.mistral.ai=Le Chat", "mistral.ai=Mistral",
            "deepseek.com=DeepSeek", "grok.com=Grok", "character.ai=Character.AI",
            // Google's own (Search, Maps, Docs and the like share a host: NameOf looks at the title)
            "docs.google.com=Google Docs", "drive.google.com=Google Drive", "calendar.google.com=Google Calendar", "maps.google.com=Google Maps",
            "news.google.com=Google News", "translate.google.com=Google Translate", "photos.google.com=Google Photos",
            // shops
            "etsy.com=Etsy", "walmart.com=Walmart", "bestbuy.com=Best Buy", "target.com=Target", "temu.com=Temu", "newegg.com=Newegg", "wayfair.com=Wayfair",
            "costco.com=Costco", "homedepot.com=The Home Depot", "argos.co.uk=Argos", "currys.co.uk=Currys", "wish.com=Wish", "bhphotovideo.com=B&H Photo",
            "microcenter.com=Micro Center", "lowes.com=Lowe's",
            // news and weather
            "bbc.com|bbc.co.uk=BBC", "cnn.com=CNN", "nytimes.com=The New York Times", "theguardian.com=The Guardian", "reuters.com=Reuters", "apnews.com=AP News",
            "washingtonpost.com=The Washington Post", "foxnews.com=Fox News", "aljazeera.com=Al Jazeera", "bloomberg.com=Bloomberg", "npr.org=NPR",
            "ft.com=Financial Times", "economist.com=The Economist", "wsj.com=WSJ", "politico.com|politico.eu=Politico", "axios.com=Axios",
            "usatoday.com=USA Today", "theverge.com=The Verge", "arstechnica.com=Ars Technica", "theatlantic.com=The Atlantic", "lemonde.fr=Le Monde",
            "spiegel.de=DER SPIEGEL", "independent.co.uk=The Independent", "thetimes.com|thetimes.co.uk=The Times", "techcrunch.com=TechCrunch",
            "wired.com=Wired", "engadget.com=Engadget", "accuweather.com=AccuWeather", "weather.com=The Weather Channel",
            "wunderground.com=Weather Underground", "metoffice.gov.uk=Met Office", "windy.com=Windy",
            // learning
            "duolingo.com=Duolingo", "khanacademy.org=Khan Academy", "coursera.org=Coursera", "udemy.com=Udemy", "edx.org=edX", "brilliant.org=Brilliant",
            "codecademy.com=Codecademy", "freecodecamp.org=freeCodeCamp", "quizlet.com=Quizlet", "memrise.com=Memrise", "skillshare.com=Skillshare",
            "babbel.com=Babbel", "masterclass.com=MasterClass", "ankiweb.net=AnkiWeb", "busuu.com=Busuu", "rosettastone.com=Rosetta Stone",
            "exercism.org=Exercism", "leetcode.com=LeetCode", "w3schools.com=W3Schools", "udacity.com=Udacity", "pluralsight.com=Pluralsight");

        // the same shop in every country: amazon.de, ebay.co.uk
        static readonly Dictionary<string, string> Brands = Table(
            "amazon=Amazon", "ebay=eBay", "pinterest=Pinterest", "aliexpress=AliExpress", "shein=SHEIN", "ikea=IKEA", "zalando=Zalando", "vinted=Vinted",
            "google=Google", "yahoo=Yahoo");

        static readonly string[] GoogleTitles = { "Google Search", "Google Maps", "Google Docs", "Google Sheets", "Google Slides", "Google Forms" };

        static Dictionary<string, string> Table(params string[] rows)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string r in rows)
            {
                int eq = r.IndexOf('=');
                foreach (string domain in r.Substring(0, eq).Split('|')) d.Add(domain, r.Substring(eq + 1));
            }
            return d;
        }

        /// <summary>The name of a site everyone knows, or null.</summary>
        static string WellKnown(string host, string title)
        {
            string name = null;
            for (string h = host; name == null; h = h.Substring(h.IndexOf('.') + 1))
            {
                if (Names.TryGetValue(h, out name) || h.IndexOf('.') < 0) break;
            }
            if (name == null) Brands.TryGetValue(Label(DomainOf(host)), out name);
            if (name == "Google" || name == "Google Docs")
            {
                string t = Extract.StripBrowser(title);
                foreach (string g in GoogleTitles) if (t.EndsWith(g, StringComparison.OrdinalIgnoreCase)) return g;
            }
            return name;
        }

        /// <summary>The website's name for a host from <see cref="HostOf"/>, or null for none. A well-known site has its usual name;
        /// any other is its domain, unless it already has a name in your data (<paramref name="yours"/>).</summary>
        public static string NameOf(string host, string exe, string title, SiteNames yours)
        {
            // a PDF in the browser is listed by its file's name, wherever it is from (the badges count them)
            string byTitle = Extract.SiteOf(exe, title);
            if (byTitle != null && byTitle.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) return byTitle;
            if (string.IsNullOrEmpty(host)) return null;
            // a daily limit set on the name the titles gave goes on counting; a title that only mentions a well-known site doesn't
            if (yours != null && yours.IsLimited(byTitle) && !Names.ContainsValue(byTitle) && !Brands.ContainsValue(byTitle)) return byTitle;
            string known = WellKnown(host, title);
            if (known != null) return known == "Amazon" && byTitle == "Prime Video" ? byTitle : known;
            string domain = DomainOf(host);
            return (yours != null ? yours.Find(domain) : null) ?? domain;
        }

        /// <summary>The name in a domain: theverge.com gives theverge.</summary>
        internal static string Label(string domain) { int i = domain.IndexOf('.'); return i < 0 ? domain : domain.Substring(0, i); }
    }

    /// <summary>
    /// The site names already in your data, so a site keeps the one its tab titles gave it ("Kottke" stays "Kottke", and a daily
    /// limit on it goes on counting) now that the address tells which site it is.
    /// </summary>
    public sealed class SiteNames
    {
        readonly Dictionary<string, KeyValuePair<string, double>> _bySpelling = new Dictionary<string, KeyValuePair<string, double>>(StringComparer.Ordinal);
        readonly HashSet<string> _limited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <param name="seconds">Every website in the data with its total time.</param>
        public SiteNames(IEnumerable<KeyValuePair<string, double>> seconds)
        {
            foreach (var e in seconds)
            {
                if (e.Key == Extract.OtherSites) continue;
                string s = Spelling(e.Key);
                KeyValuePair<string, double> had;
                if (s.Length >= 2 && (!_bySpelling.TryGetValue(s, out had) || e.Value > had.Value)) _bySpelling[s] = e;
            }
        }

        /// <summary>The websites with a daily limit: their names.</summary>
        public void SetLimited(IEnumerable<string> names)
        {
            _limited.Clear();
            foreach (string n in names) _limited.Add(n);
        }

        public bool IsLimited(string name) { return name != null && _limited.Contains(name); }

        /// <summary>Your name for a domain, the one spelt like it: "Kottke" or "kottke.org" for kottke.org, whichever has more
        /// time. Null for none.</summary>
        public string Find(string domain)
        {
            KeyValuePair<string, double> name, full;
            bool a = _bySpelling.TryGetValue(Spelling(Sites.Label(domain)), out name), b = _bySpelling.TryGetValue(Spelling(domain), out full);
            return a && (!b || name.Value >= full.Value) ? name.Key : b ? full.Key : null;
        }

        static string Spelling(string name)
        {
            var sb = new StringBuilder(name.Length);
            foreach (char c in name) if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }
    }

    /// <summary>
    /// What is in the address bar of one window is not always where you are: while the cursor is in it, it holds what you are
    /// typing, and half an address stays there when you click back into the page. So the last address read before that holds
    /// until the page's title changes.
    /// </summary>
    public sealed class AddressGuard
    {
        string _title, _host;
        bool _typed;

        /// <summary>The host to count, or null when it can't be told (the title decides then).</summary>
        public string Host(string title, string host, bool typing)
        {
            if (typing)
            {
                // another page, with the cursor still up there: the same site if the address still says so, else unknown
                if (title != _title) { _title = title; if (host != _host) _host = null; }
                _typed = true;
                return _host;
            }
            if (_typed && title == _title && _host != null) return _host;
            _typed = false; _title = title; _host = host;
            return host;
        }
    }
}
