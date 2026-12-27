using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace TimeTracker
{
    /// <summary>
    /// Where a generic exe's real name can still come from, when neither its version info nor its folder says
    /// (the registry part, the Apps list Windows keeps, is in WinPlatform; the pure matching lives here):
    ///   1. Steam's manifest for the game (appmanifest_*.acf in the library): the store name, exactly.
    ///   2. The Apps list: an entry whose install location holds the exe, or whose icon is the exe.
    ///   3. The title in an RPG Maker game's Game.ini.
    ///   4. The folder (Model.cs), unless it is cryptic.
    ///   5. The window's title, cleaned of versions and brackets: the last resort, once per app.
    /// </summary>
    public static partial class AppNames
    {
        /// <summary>The names of program files that call themselves by a code name ("TslGame") or by a part of the program
        /// ("Steam Client WebHelper"): asked before the version info, when an app is first seen. Only exact file names, and
        /// only files that are one program: a shared one (hl2.exe, javaw.exe) is named by its folder or its window.</summary>
        static readonly Dictionary<string, string> Named = NamedTable(
            "tslgame=PUBG: Battlegrounds", "r5apex=Apex Legends", "r5apex_dx12=Apex Legends", "fortniteclient-win64-shipping=Fortnite",
            "cs2=Counter-Strike 2", "csgo=Counter-Strike: Global Offensive", "dota2=Dota 2", "tf_win64=Team Fortress 2",
            "project8=Deadlock", "gmod=Garry's Mod", "leagueclient=League of Legends", "leagueclientux=League of Legends",
            "riotclientservices=Riot Client", "riotclientux=Riot Client", "steamwebhelper=Steam", "galaxyclient=GOG Galaxy",
            "upc=Ubisoft Connect", "eadesktop=EA app", "xboxpcapp=Xbox", "hd-player=BlueStacks", "dnplayer=LDPlayer",
            "robloxplayerbeta=Roblox", "robloxstudiobeta=Roblox Studio", "minecraft.windows=Minecraft", "osclient=Old School RuneScape",
            "rs2client=RuneScape", "sotgame=Sea of Thieves", "aces=War Thunder", "exefile=EVE Online", "ffxiv_dx11=Final Fantasy XIV",
            "ffxiv=Final Fantasy XIV", "blackdesert64=Black Desert", "gw2-64=Guild Wars 2", "eso64=The Elder Scrolls Online",
            "tesv=The Elder Scrolls V: Skyrim", "skyrimse=Skyrim Special Edition", "re2=Resident Evil 2", "re3=Resident Evil 3",
            "re4=Resident Evil 4", "re7=Resident Evil 7", "re8=Resident Evil Village", "monsterhunterworld=Monster Hunter: World",
            "monsterhunterrise=Monster Hunter Rise", "monsterhunterwilds=Monster Hunter Wilds", "helldivers2=Helldivers 2",
            "witcher3=The Witcher 3", "cyberpunk2077=Cyberpunk 2077", "rdr2=Red Dead Redemption 2", "gta5=Grand Theft Auto V",
            "gtav=Grand Theft Auto V", "bf2042=Battlefield 2042", "bg3=Baldur's Gate 3", "bg3_dx11=Baldur's Gate 3",
            "eu4=Europa Universalis IV", "hoi4=Hearts of Iron IV", "ck3=Crusader Kings III", "ts4_x64=The Sims 4",
            "aoe2de_s=Age of Empires II: Definitive Edition", "reliccardinal=Age of Empires IV", "flightsimulator=Microsoft Flight Simulator",
            "flightsimulator2024=Microsoft Flight Simulator 2024", "forzahorizon5=Forza Horizon 5", "forzahorizon4=Forza Horizon 4",
            "eurotrucks2=Euro Truck Simulator 2", "amtrucks=American Truck Simulator", "acs=Assetto Corsa",
            "ac2-win64-shipping=Assetto Corsa Competizione", "factorygame-win64-shipping=Satisfactory", "isaac-ng=The Binding of Isaac",
            "dspgame=Dyson Sphere Program", "ksp_x64=Kerbal Space Program", "ksp2_x64=Kerbal Space Program 2", "sc2_x64=StarCraft II",
            "heroesofthestorm_x64=Heroes of the Storm", "genshinimpact=Genshin Impact", "yuanshen=Genshin Impact",
            "starrail=Honkai: Star Rail", "zenlesszonezero=Zenless Zone Zero", "bh3=Honkai Impact 3rd", "fallguys_client=Fall Guys",
            "pathofexile_x64steam=Path of Exile", "pathofexilesteam=Path of Exile", "pathofexile_x64=Path of Exile",
            "deadbydaylight-win64-shipping=Dead by Daylight", "rainbowsix=Rainbow Six Siege", "rainbowsix_vulkan=Rainbow Six Siege",
            "rainbowsix_be=Rainbow Six Siege", "warframe.x64=Warframe", "nms=No Man's Sky", "rimworldwin64=RimWorld",
            "hollow_knight=Hollow Knight", "slaythespire=Slay the Spire", "vampiresurvivors=Vampire Survivors",
            "sldworks=SOLIDWORKS", "acad=AutoCAD");

        static Dictionary<string, string> NamedTable(params string[] rows)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string r in rows) { int eq = r.IndexOf('='); d.Add(r.Substring(0, eq), r.Substring(eq + 1)); }
            return d;
        }

        /// <summary>The name a program file is known by (<see cref="Named"/>), or null: from a path, a file name or an app key.</summary>
        public static string KnownName(string pathOrExe)
        {
            string n;
            return Named.TryGetValue(Fmt.Stem(pathOrExe ?? ""), out n) ? n : null;
        }

        /// <summary>The game's name from Steam's own manifest, or null: the exe lies under <c>steamapps\common\&lt;installdir&gt;</c>
        /// and <c>steamapps\appmanifest_&lt;id&gt;.acf</c> names that installdir. Reads at most the manifests of that library.</summary>
        public static string FromSteam(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                string p = path.Replace('/', '\\');
                int at = p.IndexOf("\\steamapps\\common\\", StringComparison.OrdinalIgnoreCase);
                if (at < 0) return null;
                string steamapps = p.Substring(0, at + "\\steamapps".Length);
                string rest = p.Substring(at + "\\steamapps\\common\\".Length);
                int end = rest.IndexOf('\\');
                if (end <= 0) return null;
                string installDir = rest.Substring(0, end);
                if (!Directory.Exists(steamapps)) return null;
                foreach (string acf in Directory.GetFiles(steamapps, "appmanifest_*.acf"))
                {
                    string name = null, dir = null;
                    foreach (string line in File.ReadAllLines(acf, Encoding.UTF8))
                    {
                        string key, value;
                        if (!AcfPair(line, out key, out value)) continue;
                        if (name == null && key == "name") name = value;
                        else if (dir == null && key == "installdir") dir = value;
                        if (name != null && dir != null) break;
                    }
                    if (dir != null && string.Equals(dir, installDir, StringComparison.OrdinalIgnoreCase) && !IsGeneric(name)) return name.Trim();
                }
            }
            catch (Exception ex) { Log.Error("steam manifest for " + path, ex); }
            return null;
        }

        /// <summary>One line of an .acf file: <c>"key"  "value"</c>.</summary>
        static bool AcfPair(string line, out string key, out string value)
        {
            key = value = null;
            string t = line.Trim();
            if (t.Length < 4 || t[0] != '"') return false;
            int k = t.IndexOf('"', 1);
            if (k < 0) return false;
            int v0 = t.IndexOf('"', k + 1);
            if (v0 < 0) return false;
            int v1 = t.LastIndexOf('"');
            if (v1 <= v0) return false;
            key = t.Substring(1, k - 1);
            value = t.Substring(v0 + 1, v1 - v0 - 1);
            return true;
        }

        /// <summary>The title an RPG Maker game gives itself, cleaned like a window's, or null: <c>title=</c> under <c>[Game]</c> in
        /// the Game.ini next to the exe, or above it when the exe is in a player's folder (<c>mkxp-z\windows</c>). A file that
        /// isn't UTF-8 names nothing: which of the old code pages it is in can't be told.</summary>
        public static string FromGameIni(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                string dir = Path.GetDirectoryName(path);
                while (!string.IsNullOrEmpty(dir))
                {
                    string ini = Path.Combine(dir, "Game.ini");
                    if (File.Exists(ini)) return FromTitle(IniTitle(new UTF8Encoding(false, true).GetString(File.ReadAllBytes(ini))));
                    string folder = Key(Path.GetFileName(dir));
                    if (!GenericFolders.Contains(folder) && !GenericNames.Contains(folder)) return null;   // the game's own folder: no further up
                    dir = Path.GetDirectoryName(dir);
                }
            }
            catch (DecoderFallbackException) { }
            catch (Exception ex) { Log.Error("Game.ini for " + path, ex); }
            return null;
        }

        static string IniTitle(string text)
        {
            bool game = false;
            foreach (string raw in text.TrimStart('\uFEFF').Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("[", StringComparison.Ordinal)) { game = line.Equals("[Game]", StringComparison.OrdinalIgnoreCase); continue; }
                int eq = line.IndexOf('=');
                if (game && eq > 0 && line.Substring(0, eq).Trim().Equals("title", StringComparison.OrdinalIgnoreCase)) return line.Substring(eq + 1).Trim();
            }
            return null;
        }

        /// <summary>True when an Apps-list entry is the program the exe belongs to: its icon is that exe, or its install
        /// location holds the exe with no store library in between (Steam's own entry holds every Steam game, and names none).</summary>
        public static bool InstalledAt(string exePath, string installLocation, string displayIcon)
        {
            if (string.IsNullOrEmpty(exePath)) return false;
            string exe = exePath.Replace('/', '\\').TrimEnd('\\');
            string icon = Unquote(displayIcon);
            if (icon.Length > 0)
            {
                int comma = icon.LastIndexOf(',');             // "C:\x\game.exe,0"
                if (comma > 0 && icon.IndexOf('\\', comma) < 0) icon = icon.Substring(0, comma);
                if (string.Equals(icon.Replace('/', '\\'), exe, StringComparison.OrdinalIgnoreCase)) return true;
            }
            string loc = Unquote(installLocation).Replace('/', '\\').TrimEnd('\\');
            if (loc.Length < 4 || loc.IndexOf('\\') < 0) return false;          // not a drive root
            if (!exe.StartsWith(loc + "\\", StringComparison.OrdinalIgnoreCase)) return false;
            string rest = exe.Substring(loc.Length + 1).ToLowerInvariant();
            foreach (string lib in new[] { "steamapps\\", "epic games\\", "goggames\\", "xboxgames\\", "amazon games\\", "windowsapps\\" })
                if (rest.StartsWith(lib) || rest.Contains("\\" + lib)) return false;
            return true;
        }

        static string Unquote(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Trim();
            if (s.Length >= 2 && s[0] == '"') { int q = s.IndexOf('"', 1); if (q > 0) s = s.Substring(1, q - 1); }
            return s.Trim();
        }

        /// <summary>A folder name that names nothing a person would recognise: a hash or an id ("a7f3c9e2", "12345"),
        /// a Store package's folder ("Publisher.Game_8wekyb3d8bbwe") or letters with no vowel ("xqzt").</summary>
        public static bool IsCryptic(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) return true;
            string s = folder.Trim();
            if (Regex.IsMatch(s, @"_[a-z0-9]{13}$")) return true;                 // a Store package family
            int letters = 0, digits = 0, vowels = 0;
            foreach (char c in s)
            {
                if (char.IsDigit(c)) digits++;
                else if (char.IsLetter(c)) { letters++; if ("aeiouyAEIOUY".IndexOf(c) >= 0) vowels++; }
            }
            if (letters == 0) return true;
            if (digits > 0 && digits >= letters) return true;                      // "a7f3c9e2", "ut2004"
            if (digits > 0 && Regex.IsMatch(s, "^[0-9a-fA-F]{6,}$")) return true;  // a hex hash with few digits
            if (vowels == 0 && letters >= 3) return true;                          // "xqzt"
            return false;
        }

        static readonly Regex Brackets = new Regex(@"\s*[\(\[\{][^\)\]\}]*[\)\]\}]", RegexOptions.Compiled);
        static readonly Regex Versions = new Regex(@"(?<!\S)(v(er(sion)?)?\.?\s?\d+(\.\d+)*|build\s?\d+|\d+(\.\d+)+)(?!\S)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        // a "v1.10" after the name, and the notes on the release behind it ("Some Quest v1.10 // second edition, build 1.1")
        static readonly Regex FromVersion = new Regex(@"(?<=\S\s+)(v|ver\.?\s?|version\s?)\d+(\.\d+)*[a-z]?(?!\S).*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly char[] TitleEdges ={ ' ', '-', '–', '—', ':', '|', '·', '•', '_', ',', '.' };

        /// <summary>The app's name as its window title gives it, or null when the title says nothing: brackets and version
        /// numbers go ("Gal*Gun Returns v1.02 (64-bit)" -> "Gal*Gun Returns"), and so does what follows a "v1.02". A generic or
        /// very long title is no name.</summary>
        public static string FromTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;
            string t = Brackets.Replace(title, "");
            t = FromVersion.Replace(t, "");
            t = Versions.Replace(t, "");
            t = Regex.Replace(t, @"\s+", " ").Trim(TitleEdges);
            if (t.Length < 2 || t.Length > 60 || IsGeneric(t)) return null;
            if (t.IndexOf("loading", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("please wait", StringComparison.OrdinalIgnoreCase) >= 0) return null;
            return t;
        }
    }
}
