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
    ///   3. The folder (Model.cs), unless it is cryptic.
    ///   4. The window's title, cleaned of versions and brackets: the last resort, once per app.
    /// </summary>
    public static partial class AppNames
    {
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
        static readonly char[] TitleEdges = { ' ', '-', '–', '—', ':', '|', '·', '•', '_', ',', '.' };

        /// <summary>The app's name as its window title gives it, or null when the title says nothing: brackets and version
        /// numbers go ("Gal*Gun Returns v1.02 (64-bit)" -> "Gal*Gun Returns"), a generic or very long title is no name.</summary>
        public static string FromTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;
            string t = Brackets.Replace(title, "");
            t = Versions.Replace(t, "");
            t = Regex.Replace(t, @"\s+", " ").Trim(TitleEdges);
            if (t.Length < 2 || t.Length > 60 || IsGeneric(t)) return null;
            if (t.IndexOf("loading", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("please wait", StringComparison.OrdinalIgnoreCase) >= 0) return null;
            return t;
        }
    }
}
