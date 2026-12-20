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

        // every well-known site's name with the address its icon comes from: the first one in its row (tools\icons.cs)
        static readonly Dictionary<string, string> Home = new Dictionary<string, string>(StringComparer.Ordinal);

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

        // Added on 2026-12-20. Before, these sites went by their address ("soundcloud.com"), so where your data already has
        // one under its own address and not yet under this name, it keeps the name it has (NameOf): its time isn't split in
        // two, and a daily limit set on it goes on counting. Sites added later go here too.
        static readonly HashSet<string> Later = Add(Names,
            // search and portals
            "bing.com=Bing", "duckduckgo.com=DuckDuckGo", "search.brave.com=Brave Search", "ecosia.org=Ecosia", "startpage.com=Startpage",
            "kagi.com=Kagi", "baidu.com=Baidu", "naver.com=Naver", "msn.com=MSN", "aol.com=AOL",
            // video, music, films, books
            "vimeo.com=Vimeo", "dailymotion.com=Dailymotion", "kick.com=Kick", "rumble.com=Rumble", "hbomax.com|max.com=HBO Max",
            "paramountplus.com=Paramount+", "peacocktv.com=Peacock", "tv.apple.com=Apple TV", "music.apple.com=Apple Music",
            "podcasts.apple.com=Apple Podcasts", "music.youtube.com=YouTube Music", "soundcloud.com=SoundCloud", "bandcamp.com=Bandcamp",
            "pandora.com=Pandora", "deezer.com=Deezer", "tidal.com=TIDAL", "audible.com=Audible", "pluto.tv=Pluto TV", "tubitv.com=Tubi",
            "plex.tv=Plex", "mubi.com=MUBI", "dazn.com=DAZN", "imdb.com=IMDb", "letterboxd.com=Letterboxd", "rottentomatoes.com=Rotten Tomatoes",
            "myanimelist.net=MyAnimeList", "anilist.co=AniList", "goodreads.com=Goodreads", "fandom.com=Fandom", "9gag.com=9GAG", "imgur.com=Imgur",
            "giphy.com=GIPHY", "ted.com=TED",
            // social
            "tumblr.com=Tumblr", "threads.net|threads.com=Threads", "mastodon.social=Mastodon", "snapchat.com=Snapchat", "telegram.org=Telegram",
            "messenger.com=Messenger", "quora.com=Quora", "medium.com=Medium", "substack.com=Substack", "patreon.com=Patreon", "ko-fi.com=Ko-fi",
            "deviantart.com=DeviantArt", "artstation.com=ArtStation", "behance.net=Behance", "dribbble.com=Dribbble", "flickr.com=Flickr",
            "pixiv.net=pixiv", "vk.com=VK", "weibo.com=Weibo", "bilibili.com=bilibili", "nicovideo.jp=niconico", "nextdoor.com=Nextdoor",
            "meetup.com=Meetup", "strava.com=Strava", "slack.com=Slack",
            // games
            "epicgames.com=Epic Games", "gog.com=GOG", "humblebundle.com=Humble Bundle", "itch.io=itch.io", "roblox.com=Roblox",
            "minecraft.net=Minecraft", "chess.com=Chess.com", "lichess.org=lichess", "ign.com=IGN", "gamespot.com=GameSpot", "polygon.com=Polygon",
            "kotaku.com=Kotaku", "pcgamer.com=PC Gamer", "rockpapershotgun.com=Rock Paper Shotgun", "eurogamer.net=Eurogamer",
            "nexusmods.com=Nexus Mods", "curseforge.com=CurseForge", "modrinth.com=Modrinth", "speedrun.com=Speedrun.com",
            "howlongtobeat.com=HowLongToBeat", "playstation.com=PlayStation", "xbox.com=Xbox", "nintendo.com=Nintendo", "op.gg=OP.GG",
            "tracker.gg=Tracker.gg", "geoguessr.com=GeoGuessr", "poki.com=Poki", "crazygames.com=CrazyGames", "coolmathgames.com=Coolmath Games",
            "steamdb.info=SteamDB", "protondb.com=ProtonDB", "isthereanydeal.com=IsThereAnyDeal", "fextralife.com=Fextralife", "wowhead.com=Wowhead",
            "battle.net=Battle.net", "ea.com=EA", "ubisoft.com=Ubisoft", "rockstargames.com=Rockstar Games",
            // work, files, code
            "gitlab.com=GitLab", "bitbucket.org=Bitbucket", "atlassian.net|atlassian.com=Atlassian", "trello.com=Trello", "asana.com=Asana",
            "monday.com=monday.com", "clickup.com=ClickUp", "linear.app=Linear", "miro.com=Miro", "canva.com=Canva", "airtable.com=Airtable",
            "todoist.com=Todoist", "evernote.com=Evernote", "dropbox.com=Dropbox", "box.com=Box", "onedrive.live.com=OneDrive",
            "sharepoint.com=SharePoint", "office.com|microsoft365.com|m365.cloud.microsoft=Microsoft 365", "icloud.com=iCloud",
            "overleaf.com=Overleaf", "grammarly.com=Grammarly", "deepl.com=DeepL", "calendly.com=Calendly", "docusign.com|docusign.net=Docusign",
            "vercel.com=Vercel", "netlify.com=Netlify", "cloudflare.com=Cloudflare", "aws.amazon.com=AWS", "portal.azure.com|azure.microsoft.com=Azure",
            "cloud.google.com=Google Cloud", "firebase.google.com=Firebase", "digitalocean.com=DigitalOcean", "heroku.com=Heroku", "npmjs.com=npm",
            "pypi.org=PyPI", "python.org=Python", "learn.microsoft.com=Microsoft Learn", "developer.apple.com=Apple Developer",
            "developer.android.com=Android Developers", "react.dev=React", "nodejs.org=Node.js", "rust-lang.org=Rust", "crates.io=crates.io",
            "docs.rs=Docs.rs", "go.dev=Go", "kaggle.com=Kaggle", "huggingface.co=Hugging Face", "replit.com=Replit", "codepen.io=CodePen",
            "codesandbox.io=CodeSandbox", "regex101.com=regex101", "geeksforgeeks.org=GeeksforGeeks", "hackerrank.com=HackerRank",
            "codewars.com=Codewars", "tryhackme.com=TryHackMe", "hackthebox.com=Hack The Box", "docker.com=Docker", "jetbrains.com=JetBrains",
            "unity.com=Unity", "unrealengine.com=Unreal Engine", "godotengine.org=Godot", "blender.org=Blender", "postman.com=Postman",
            "tailwindcss.com=Tailwind CSS", "devdocs.io=DevDocs", "readthedocs.io|readthedocs.org=Read the Docs", "dev.to=DEV Community",
            "sourceforge.net=SourceForge", "openai.com=OpenAI", "anthropic.com=Anthropic",
            // AI
            "notebooklm.google.com=NotebookLM", "midjourney.com=Midjourney", "runwayml.com=Runway", "elevenlabs.io=ElevenLabs", "suno.com=Suno",
            "chat.qwen.ai=Qwen", "kimi.com=Kimi", "meta.ai=Meta AI", "you.com=You.com", "phind.com=Phind", "v0.dev|v0.app=v0", "bolt.new=Bolt",
            "lovable.dev=Lovable", "openrouter.ai=OpenRouter", "leonardo.ai=Leonardo.Ai", "ideogram.ai=Ideogram", "pi.ai=Pi",
            // learning and looking things up
            "scholar.google.com=Google Scholar", "classroom.google.com=Google Classroom", "arxiv.org=arXiv", "researchgate.net=ResearchGate",
            "jstor.org=JSTOR", "archive.org=Internet Archive", "britannica.com=Britannica", "merriam-webster.com=Merriam-Webster",
            "dictionary.com=Dictionary.com", "thesaurus.com=Thesaurus.com", "wiktionary.org=Wiktionary", "urbandictionary.com=Urban Dictionary",
            "wolframalpha.com=WolframAlpha", "desmos.com=Desmos", "geogebra.org=GeoGebra", "chegg.com=Chegg", "wikihow.com=wikiHow",
            "instructables.com=Instructables", "allrecipes.com=Allrecipes", "instructure.com=Canvas", "blackboard.com=Blackboard",
            "brainly.com=Brainly", "sparknotes.com=SparkNotes", "studocu.com=Studocu", "reverso.net=Reverso", "wordreference.com=WordReference",
            "spanishdict.com=SpanishDict", "jisho.org=Jisho", "wanikani.com=WaniKani", "monkeytype.com=Monkeytype", "keybr.com=keybr",
            "typeracer.com=TypeRacer",
            // shops and food
            "bol.com=bol", "otto.de=OTTO", "flipkart.com=Flipkart", "allegro.pl=Allegro", "kleinanzeigen.de=Kleinanzeigen", "marktplaats.nl=Marktplaats",
            "leboncoin.fr=leboncoin", "asos.com=ASOS", "zara.com=Zara", "hm.com=H&M", "nike.com=Nike", "uniqlo.com=UNIQLO", "sephora.com=Sephora",
            "apple.com=Apple", "samsung.com=Samsung", "dell.com=Dell", "lenovo.com=Lenovo", "hp.com=HP", "microsoft.com=Microsoft",
            "instacart.com=Instacart", "doordash.com=DoorDash", "ubereats.com=Uber Eats", "tesco.com=Tesco", "sainsburys.co.uk=Sainsbury's",
            "kroger.com=Kroger", "chewy.com=Chewy", "gamestop.com=GameStop", "alibaba.com=Alibaba", "stockx.com=StockX", "poshmark.com=Poshmark",
            "depop.com=Depop", "mercari.com=Mercari", "johnlewis.com=John Lewis", "macys.com=Macy's", "nordstrom.com=Nordstrom", "kohls.com=Kohl's",
            "samsclub.com=Sam's Club", "jd.com=JD.com", "taobao.com=Taobao", "pcpartpicker.com=PCPartPicker", "rtings.com=RTINGS.com",
            "camelcamelcamel.com=camelcamelcamel", "slickdeals.net=Slickdeals", "hotukdeals.com=hotukdeals", "ticketmaster.com=Ticketmaster",
            "eventbrite.com=Eventbrite", "stubhub.com=StubHub", "yelp.com=Yelp",
            // travel, maps, getting about
            "booking.com=Booking.com", "kayak.com=KAYAK", "hotels.com=Hotels.com", "ryanair.com=Ryanair", "easyjet.com=easyJet",
            "thetrainline.com=Trainline", "openstreetmap.org=OpenStreetMap", "waze.com=Waze", "flightradar24.com=Flightradar24", "trip.com=Trip.com",
            "agoda.com=Agoda", "vrbo.com=Vrbo", "hostelworld.com=Hostelworld", "uber.com=Uber",
            // money
            "paypal.com=PayPal", "venmo.com=Venmo", "wise.com=Wise", "revolut.com=Revolut", "chase.com=Chase", "bankofamerica.com=Bank of America",
            "wellsfargo.com=Wells Fargo", "capitalone.com=Capital One", "americanexpress.com=American Express", "citi.com=Citi",
            "robinhood.com=Robinhood", "coinbase.com=Coinbase", "binance.com=Binance", "kraken.com=Kraken", "tradingview.com=TradingView",
            "investing.com=Investing.com", "finance.yahoo.com=Yahoo Finance", "marketwatch.com=MarketWatch", "cnbc.com=CNBC",
            "morningstar.com=Morningstar", "ynab.com=YNAB", "creditkarma.com=Credit Karma", "monzo.com=Monzo", "klarna.com=Klarna",
            "stripe.com=Stripe", "shopify.com=Shopify", "fidelity.com=Fidelity", "vanguard.com=Vanguard", "schwab.com=Charles Schwab",
            "etoro.com=eToro", "n26.com=N26",
            // news, sport, weather
            "nbcnews.com=NBC News", "cbsnews.com=CBS News", "abcnews.go.com=ABC News", "news.sky.com=Sky News", "news.yahoo.com=Yahoo News",
            "dailymail.co.uk=Daily Mail", "telegraph.co.uk=The Telegraph", "latimes.com=Los Angeles Times", "huffpost.com=HuffPost", "vox.com=Vox",
            "vice.com=VICE", "buzzfeed.com=BuzzFeed", "businessinsider.com=Business Insider", "forbes.com=Forbes", "cnet.com=CNET",
            "zdnet.com=ZDNET", "tomshardware.com=Tom's Hardware", "9to5mac.com=9to5Mac", "9to5google.com=9to5Google", "macrumors.com=MacRumors",
            "androidauthority.com=Android Authority", "xda-developers.com=XDA", "gizmodo.com=Gizmodo", "mashable.com=Mashable",
            "lifehacker.com=Lifehacker", "slashdot.org=Slashdot", "lobste.rs=Lobsters", "theregister.com=The Register",
            "newscientist.com=New Scientist", "scientificamerican.com=Scientific American", "nature.com=Nature",
            "nationalgeographic.com=National Geographic", "time.com=TIME", "newsweek.com=Newsweek", "newyorker.com=The New Yorker",
            "rollingstone.com=Rolling Stone", "variety.com=Variety", "hollywoodreporter.com=The Hollywood Reporter", "deadline.com=Deadline",
            "nypost.com=New York Post", "slate.com=Slate", "propublica.org=ProPublica", "ground.news=Ground News", "thesun.co.uk=The Sun",
            "mirror.co.uk=Daily Mirror", "metro.co.uk=Metro", "irishtimes.com=The Irish Times", "rte.ie=RTÉ", "espn.com=ESPN",
            "skysports.com=Sky Sports", "goal.com=GOAL", "nfl.com=NFL", "nba.com=NBA", "mlb.com=MLB", "nhl.com=NHL", "fifa.com=FIFA",
            "uefa.com=UEFA", "formula1.com=Formula 1", "zeit.de=ZEIT ONLINE", "faz.net=FAZ", "sueddeutsche.de=Süddeutsche Zeitung", "bild.de=BILD",
            "tagesschau.de=tagesschau", "lefigaro.fr=Le Figaro", "elpais.com=EL PAÍS", "elmundo.es=El Mundo", "corriere.it=Corriere della Sera",
            "repubblica.it=la Repubblica", "nos.nl=NOS", "abc.net.au=ABC (Australia)", "cbc.ca=CBC", "smh.com.au=The Sydney Morning Herald",
            "timesofindia.indiatimes.com=The Times of India", "hindustantimes.com=Hindustan Times", "ndtv.com=NDTV",
            "scmp.com=South China Morning Post", "japantimes.co.jp=The Japan Times", "dw.com=DW", "france24.com=France 24", "euronews.com=Euronews",
            "theonion.com=The Onion", "weather.gov=National Weather Service",
            // health, jobs, homes, parcels, everyday tools
            "myfitnesspal.com=MyFitnessPal", "webmd.com=WebMD", "mayoclinic.org=Mayo Clinic", "nhs.uk=NHS", "healthline.com=Healthline",
            "indeed.com=Indeed", "glassdoor.com=Glassdoor", "upwork.com=Upwork", "fiverr.com=Fiverr", "zillow.com=Zillow",
            "rightmove.co.uk=Rightmove", "redfin.com=Redfin", "realtor.com=Realtor.com", "gov.uk=GOV.UK", "usps.com=USPS", "ups.com=UPS",
            "fedex.com=FedEx", "dhl.com=DHL", "royalmail.com=Royal Mail", "17track.net=17TRACK", "speedtest.net=Speedtest", "fast.com=FAST.com",
            "downdetector.com=Downdetector", "haveibeenpwned.com=Have I Been Pwned", "virustotal.com=VirusTotal", "web.de=WEB.DE", "hey.com=HEY");

        static readonly HashSet<string> LaterBrands = Add(Brands,
            "yandex=Yandex", "airbnb=Airbnb", "tripadvisor=Tripadvisor", "skyscanner=Skyscanner", "expedia=Expedia", "mercadolibre=Mercado Libre",
            "rakuten=Rakuten", "shopee=Shopee", "lazada=Lazada", "adidas=adidas", "deliveroo=Deliveroo", "decathlon=Decathlon", "lidl=Lidl",
            "mediamarkt=MediaMarkt", "gmx=GMX");

        static readonly string[] GoogleTitles = { "Google Search", "Google Maps", "Google Docs", "Google Sheets", "Google Slides", "Google Forms" };

        // the names NameOf finds in a title on Google's own hosts, and where their icons are
        static readonly bool GoogleHomes = AddHomes("Google Search=google.com/search", "Google Sheets=docs.google.com/spreadsheets",
            "Google Slides=docs.google.com/presentation", "Google Forms=docs.google.com/forms");

        static Dictionary<string, string> Table(params string[] rows)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            Add(d, rows);
            return d;
        }

        /// <summary>Rows "a.com|b.com=Name" (or a shop's "label=Name"), into <paramref name="d"/>. Returns the names.</summary>
        static HashSet<string> Add(Dictionary<string, string> d, params string[] rows)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (string r in rows)
            {
                int eq = r.IndexOf('=');
                string name = r.Substring(eq + 1);
                string[] domains = r.Substring(0, eq).Split('|');
                foreach (string domain in domains) d.Add(domain, name);   // a domain twice is a mistake: the tests fail
                if (!Home.ContainsKey(name)) Home[name] = domains[0].IndexOf('.') < 0 ? domains[0] + ".com" : domains[0];
                names.Add(name);
            }
            return names;
        }

        static bool AddHomes(params string[] rows)
        {
            foreach (string r in rows) { int eq = r.IndexOf('='); Home[r.Substring(0, eq)] = r.Substring(eq + 1); }
            return true;
        }

        // a site's name, address or spelling -> the well-known name it is (KnownName); built after every table above
        static readonly Dictionary<string, string> BySpelling = SpellingTable();

        static bool IsLater(string name) { return Later.Contains(name) || LaterBrands.Contains(name); }

        /// <summary>The name of a site everyone knows, or null. <paramref name="asBefore"/>: as it was before the sites added
        /// later (<see cref="Later"/>) were on the list.</summary>
        static string WellKnown(string host, string title, bool asBefore = false)
        {
            string name = null, n;
            for (string h = host; ; h = h.Substring(h.IndexOf('.') + 1))
            {
                if (Names.TryGetValue(h, out n) && !(asBefore && IsLater(n))) { name = n; break; }
                if (h.IndexOf('.') < 0) break;
            }
            if (name == null && Brands.TryGetValue(Label(DomainOf(host)), out n) && !(asBefore && IsLater(n))) name = n;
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
            if (yours != null && yours.IsLimited(byTitle) && !Home.ContainsKey(byTitle)) return byTitle;
            string known = WellKnown(host, title);
            if (known != null)
            {
                if (known == "Amazon" && byTitle == "Prime Video") return byTitle;
                if (yours != null && IsLater(known) && !yours.Has(known))
                {
                    // a site put on the list later keeps what your data already calls it ("soundcloud.com", or "YouTube" for
                    // YouTube Music), until the list's name is in it too
                    string before = WellKnown(host, title, true) ?? yours.Find(DomainOf(host));
                    if (before != null && yours.Has(before)) return before;
                }
                return known;
            }
            string domain = DomainOf(host);
            return (yours != null ? yours.Find(domain) : null) ?? domain;
        }

        /// <summary>Every well-known site's name, with the address its icon comes from (tools\icons.cs fetches them).</summary>
        public static SortedDictionary<string, string> Known() { return new SortedDictionary<string, string>(Home, StringComparer.Ordinal); }

        /// <summary>The well-known site a website in your data is, for its icon: the name itself ("YouTube"), the site at an
        /// address ("soundcloud.com", "old.reddit.com") or a spelling of either ("Soundcloud", "hackernews"). Null for any other.</summary>
        public static string KnownName(string site)
        {
            if (string.IsNullOrEmpty(site)) return null;
            if (Home.ContainsKey(site)) return site;
            if (site.IndexOf(' ') < 0 && site.IndexOf('.') > 0 && !site.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                string host = HostOf(site);
                string k = host != null && host.Length > 0 ? WellKnown(host, "") : null;
                if (k != null) return k;
                if (host != null && host.Length > 0) site = Label(DomainOf(host));   // "ycombinator.com": the name in it
            }
            string s;
            return BySpelling.TryGetValue(SiteNames.Spelling(site), out s) ? s : null;
        }

        /// <summary>Every name spelt plainly ("hackernews"), then the name in each site's home address ("ycombinator") where no
        /// name is spelt so.</summary>
        static Dictionary<string, string> SpellingTable()
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in Home.Keys) { string s = SiteNames.Spelling(name); if (s.Length >= 2 && !d.ContainsKey(s)) d[s] = name; }
            foreach (var kv in Home)
            {
                string host = HostOf(kv.Value);
                if (host == null || host.Length == 0) continue;
                string s = SiteNames.Spelling(Label(DomainOf(host)));
                if (s.Length >= 3 && !d.ContainsKey(s)) d[s] = kv.Key;
            }
            return d;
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

        /// <summary>Whether this very name has time in your data (of the names spelt alike, the one with the most).</summary>
        public bool Has(string name)
        {
            KeyValuePair<string, double> e;
            return name != null && _bySpelling.TryGetValue(Spelling(name), out e) && e.Key == name;
        }

        /// <summary>Your name for a domain, the one spelt like it: "Kottke" or "kottke.org" for kottke.org, whichever has more
        /// time. Null for none.</summary>
        public string Find(string domain)
        {
            KeyValuePair<string, double> name, full;
            bool a = _bySpelling.TryGetValue(Spelling(Sites.Label(domain)), out name), b = _bySpelling.TryGetValue(Spelling(domain), out full);
            return a && (!b || name.Value >= full.Value) ? name.Key : b ? full.Key : null;
        }

        internal static string Spelling(string name)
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
