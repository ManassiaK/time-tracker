using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    // What kind of app or website something is (an editor, a music player, an AI site...), for the badges' day facts
    // (CoreGameFacts.cs). Kinds are looked up by name and cached.
    public sealed partial class Service
    {
        static readonly HashSet<string> EditorApps = Set("code.exe", "cursor.exe", "devenv.exe", "idea64.exe", "pycharm64.exe", "rider64.exe", "webstorm64.exe",
            "clion64.exe", "goland64.exe", "phpstorm64.exe", "studio64.exe", "eclipse.exe", "sublime_text.exe", "notepad++.exe", "zed.exe", "nvim.exe", "vim.exe",
            "windsurf.exe", "fleet.exe");
        static readonly HashSet<string> TerminalApps = Set("windowsterminal.exe", "wt.exe", "cmd.exe", "powershell.exe", "pwsh.exe", "conhost.exe", "mintty.exe",
            "alacritty.exe", "wezterm-gui.exe", "putty.exe", "tabby.exe", "warp.exe");
        static readonly HashSet<string> SheetApps = Set("excel.exe", "scalc.exe", "et.exe");
        static readonly HashSet<string> WordApps = Set("winword.exe", "swriter.exe", "wordpad.exe", "wps.exe", "obsidian.exe", "scrivener.exe");
        static readonly HashSet<string> MusicApps = Set("spotify.exe", "itunes.exe", "applemusic.exe", "musicbee.exe", "foobar2000.exe", "aimp.exe", "tidal.exe",
            "deezer.exe", "winamp.exe", "amazon music.exe", "youtubemusic.exe", "music.ui.exe");
        static readonly HashSet<string> ChatApps = Set("discord.exe", "slack.exe", "teams.exe", "ms-teams.exe", "telegram.exe", "whatsapp.exe", "signal.exe",
            "skype.exe", "zoom.exe", "element.exe", "messenger.exe");
        static HashSet<string> Set(params string[] names) { return new HashSet<string>(names, StringComparer.OrdinalIgnoreCase); }

        /// <summary>A code editor or a terminal: its titles are files and commands (Spicy.IsTitle leaves them out).</summary>
        internal static bool IsCodeApp(string exe) { return EditorApps.Contains(exe) || TerminalApps.Contains(exe); }

        // more kinds of app, for the round 3 and 4 badges (an app can be in one of these and one of the kinds above)
        static readonly HashSet<string> StreamApps = Set("obs64.exe", "obs32.exe", "obs.exe", "streamlabs obs.exe", "streamlabs desktop.exe", "xsplit.core.exe", "meld studio.exe");
        static readonly HashSet<string> DawApps = Set("fl64.exe", "fl.exe", "reaper.exe", "studio one.exe", "lmms.exe", "audacity.exe", "bitwig studio.exe", "renoise.exe",
            "musescore4.exe", "musescore3.exe", "cakewalk.exe", "mixcraft.exe");
        static readonly HashSet<string> VideoApps = Set("adobe premiere pro.exe", "premiere.exe", "resolve.exe", "capcut.exe", "shotcut.exe", "kdenlive.exe", "clipchamp.exe",
            "afterfx.exe", "openshot-qt.exe", "hitfilm express.exe", "avidemux.exe", "handbrake.exe");
        static readonly HashSet<string> ThreeDApps = Set("blender.exe", "3dsmax.exe", "maya.exe", "cinema 4d.exe", "zbrush.exe", "fusion360.exe", "sketchup.exe",
            "ultimaker-cura.exe", "cura.exe", "prusa-slicer.exe", "bambu-studio.exe", "bambu studio.exe", "orcaslicer.exe", "houdini.exe", "freecad.exe", "sldworks.exe", "modo.exe");
        static readonly HashSet<string> PdfApps = Set("acrobat.exe", "acrord32.exe", "sumatrapdf.exe", "foxitpdfreader.exe", "foxitreader.exe", "foxitpdfeditor.exe",
            "pdfxedit.exe", "pdfxcview.exe", "nitropdf.exe", "pdfgear.exe");
        static readonly HashSet<string> MailApps = Set("outlook.exe", "olk.exe", "hxoutlook.exe", "thunderbird.exe", "mailspring.exe", "mailclient.exe", "betterbird.exe");
        static readonly HashSet<string> AiApps = Set("chatgpt.exe", "claude.exe", "perplexity.exe", "copilot.exe", "lm studio.exe", "ollama app.exe");
        static readonly HashSet<string> CalcApps = Set("calculatorapp.exe", "calculator.exe", "calc.exe", "win32calc.exe", "speedcrunch.exe", "qalculate-qt.exe");
        static readonly HashSet<string> SettingsApps = Set("systemsettings.exe", "control.exe");
        static readonly HashSet<string> LauncherApps = Set("steam.exe", "steamwebhelper.exe", "epicgameslauncher.exe", "eadesktop.exe", "galaxyclient.exe", "battle.net.exe",
            "ubisoftconnect.exe", "upc.exe", "rockstarlauncher.exe", "riotclientux.exe", "playnite.desktopapp.exe");
        static readonly HashSet<string> MeetApps = Set("teams.exe", "ms-teams.exe", "zoom.exe", "webex.exe", "ciscocollabhost.exe", "gotomeeting.exe");
        static readonly HashSet<string> VoiceApps = Set("discord.exe", "teamspeak.exe", "ts3client_win64.exe", "ts3client_win32.exe", "mumble.exe", "guilded.exe");
        static readonly HashSet<string> WeatherApps = Set("microsoft.msn.weather.exe");
        static readonly HashSet<string> LearnApps = Set("anki.exe", "duolingo.exe");

        static readonly Dictionary<string, string> AppKindCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            SiteKindCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>A kind worked out once per name (the replay asks for the same names day after day).</summary>
        static string CachedKind(Dictionary<string, string> cache, string name, Func<string, string> work)
        {
            lock (cache)
            {
                string k;
                if (!cache.TryGetValue(name, out k)) { k = work(name); cache[name] = k; }
                return k;
            }
        }

        static string AppKind2(string exe) { return CachedKind(AppKindCache, exe, AppKind2Uncached); }
        static string SiteKind(string name) { return CachedKind(SiteKindCache, name, SiteKindUncached); }

        static string AppKind2Uncached(string exe)
        {
            if (StreamApps.Contains(exe)) return "stream";
            if (DawApps.Contains(exe) || exe.StartsWith("ableton live", StringComparison.OrdinalIgnoreCase) || exe.StartsWith("cubase", StringComparison.OrdinalIgnoreCase)) return "daw";
            if (VideoApps.Contains(exe) || exe.StartsWith("vegas", StringComparison.OrdinalIgnoreCase) || exe.StartsWith("filmora", StringComparison.OrdinalIgnoreCase)) return "video";
            if (ThreeDApps.Contains(exe)) return "3d";
            if (PdfApps.Contains(exe)) return "pdf";
            if (MailApps.Contains(exe)) return "mail";
            if (AiApps.Contains(exe)) return "ai";
            if (CalcApps.Contains(exe)) return "calc";
            if (SettingsApps.Contains(exe)) return "settings";
            if (LauncherApps.Contains(exe)) return "launcher";
            if (MeetApps.Contains(exe)) return "meet";
            if (WeatherApps.Contains(exe)) return "weather";
            if (LearnApps.Contains(exe)) return "learn";
            return null;
        }

        // websites by kind: names as Extract.SiteOf gives them (exact, any case), and words a name may contain
        static readonly HashSet<string> AiSites = Set("ChatGPT", "Claude", "Gemini", "Google Gemini", "Copilot", "Microsoft Copilot", "Perplexity", "Poe", "Mistral", "Le Chat",
            "DeepSeek", "Grok", "Character.AI", "HuggingChat", "Google AI Studio");
        static readonly HashSet<string> MailSites = Set("Gmail", "Outlook", "Proton Mail", "Yahoo Mail", "iCloud Mail", "Fastmail", "Zoho Mail", "Mail", "Inbox", "Tuta");
        static readonly HashSet<string> ShopSites = Set("Amazon", "eBay", "Etsy", "AliExpress", "Walmart", "Best Buy", "Target", "Temu", "SHEIN", "IKEA", "Newegg", "Wayfair",
            "Zalando", "Facebook Marketplace", "Craigslist", "Costco", "The Home Depot", "Argos", "Currys", "Vinted", "Wish", "B&H Photo", "Micro Center", "Lowe's");
        static readonly HashSet<string> NewsSites = Set("BBC", "CNN", "The New York Times", "New York Times", "The Guardian", "Reuters", "AP News", "The Washington Post", "Fox News",
            "Al Jazeera", "Bloomberg", "NPR", "Financial Times", "The Economist", "WSJ", "The Wall Street Journal", "Politico", "Axios", "USA Today", "The Verge", "Ars Technica",
            "The Atlantic", "Le Monde", "DER SPIEGEL", "The Independent", "The Times", "Hacker News", "TechCrunch", "Wired", "Engadget");
        static readonly HashSet<string> LearnSites = Set("Duolingo", "Khan Academy", "Coursera", "Udemy", "edX", "Brilliant", "Codecademy", "freeCodeCamp", "Quizlet", "Memrise",
            "Skillshare", "LinkedIn Learning", "Babbel", "MasterClass", "AnkiWeb", "Busuu", "Rosetta Stone", "Exercism", "LeetCode", "W3Schools", "Udacity", "Pluralsight");
        static readonly HashSet<string> MeetSites = Set("Google Meet", "Meet", "Zoom", "Microsoft Teams", "Teams", "Webex");

        static string SiteKindUncached(string name)
        {
            if (AiSites.Contains(name) || name.IndexOf("ChatGPT", StringComparison.OrdinalIgnoreCase) >= 0) return "ai";
            if (MailSites.Contains(name) || name.IndexOf("Gmail", StringComparison.OrdinalIgnoreCase) >= 0) return "mail";
            if (ShopSites.Contains(name) || name.StartsWith("Amazon", StringComparison.OrdinalIgnoreCase)) return "shop";
            if (name.IndexOf("weather", StringComparison.OrdinalIgnoreCase) >= 0 || name == "Met Office" || name == "Windy") return "weather";
            if (MeetSites.Contains(name)) return "meet";
            if (LearnSites.Contains(name) || name.IndexOf("Duolingo", StringComparison.OrdinalIgnoreCase) >= 0) return "learn";
            if (NewsSites.Contains(name) || name.EndsWith(" News", StringComparison.OrdinalIgnoreCase) || name == "News") return "news";
            if (name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) return "pdf";
            return null;
        }

        static void AddTo(Dictionary<string, double> d, string k, double v) { double c; d.TryGetValue(k, out c); d[k] = c + v; }
    }
}
