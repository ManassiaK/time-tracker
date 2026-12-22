using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>
    /// Pulls a website name out of a browser tab title, or a document name out of an editor title.
    /// Titles only, so this is a best guess: for websites only where the address bar can't be read (Sites, CoreSites.cs).
    /// </summary>
    public static class Extract
    {
        static readonly HashSet<string> Browsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "opera.exe", "opera_gx.exe", "vivaldi.exe",
            "iexplore.exe", "arc.exe", "zen.exe", "librewolf.exe", "waterfox.exe", "floorp.exe", "thorium.exe"
        };

        // Browser name suffixes, longest first so "Mozilla Firefox Private Browsing" wins over "Mozilla Firefox".
        static readonly string[] BrowserSuffixes =
        {
            "Mozilla Firefox Private Browsing", "Mozilla Firefox", "Google Chrome", "Microsoft\u200b Edge", "Microsoft Edge",
            "Brave", "Opera", "Vivaldi", "Firefox", "Chromium", "Arc", "Zen Browser", "LibreWolf", "Waterfox", "Floorp", "Thorium"
        };

        public const string OtherSites = "Other sites";   // a title that names no site

        static readonly string[] Seps = { " - ", " \u2014 ", " \u2013 ", " | ", " \u00b7 ", " : " };

        // Well-known sites: if the title mentions one, that's the site.
        static readonly string[][] Known =
        {
            new[] { "YouTube", "YouTube" }, new[] { "Reddit", "Reddit" }, new[] { "Twitch", "Twitch" }, new[] { "Netflix", "Netflix" },
            new[] { "Gmail", "Gmail" }, new[] { "Outlook", "Outlook" }, new[] { "Wikipedia", "Wikipedia" }, new[] { "GitHub", "GitHub" },
            new[] { "Stack Overflow", "Stack Overflow" }, new[] { "Facebook", "Facebook" }, new[] { "Instagram", "Instagram" },
            new[] { "LinkedIn", "LinkedIn" }, new[] { "TikTok", "TikTok" }, new[] { "Amazon", "Amazon" }, new[] { "eBay", "eBay" },
            new[] { "Google Docs", "Google Docs" }, new[] { "Google Sheets", "Google Sheets" }, new[] { "Google Slides", "Google Slides" },
            new[] { "Google Drive", "Google Drive" }, new[] { "Google Search", "Google Search" }, new[] { "Google Calendar", "Google Calendar" },
            new[] { "Google Maps", "Google Maps" }, new[] { "ChatGPT", "ChatGPT" }, new[] { "Claude", "Claude" }, new[] { "Spotify", "Spotify" },
            new[] { "Prime Video", "Prime Video" }, new[] { "Disney+", "Disney+" }, new[] { "Hulu", "Hulu" }, new[] { "Crunchyroll", "Crunchyroll" },
            new[] { "Discord", "Discord" }, new[] { "WhatsApp", "WhatsApp" }, new[] { "Facebook Marketplace", "Facebook Marketplace" },
            new[] { "Steam Community", "Steam" }, new[] { "Steam Store", "Steam" }, new[] { "Pinterest", "Pinterest" },
            new[] { "Notion", "Notion" }, new[] { "Figma", "Figma" }, new[] { "Hacker News", "Hacker News" }, new[] { "Twitter", "X (Twitter)" },
            new[] { " / X", "X (Twitter)" }, new[] { "Bluesky", "Bluesky" }, new[] { "Craigslist", "Craigslist" }
        };

        public static bool IsBrowser(string exe) { return exe != null && Browsers.Contains(exe); }

        // How browsers mark a private window in its title (Chrome doesn't: IsPrivateName). Only the browser's own parts at the end are looked at, so a page
        // titled "What is Private Browsing" in a normal window doesn't count.
        static readonly string[] PrivateEnds = { "Private Browsing", "(Incognito)", "(Private)", "(InPrivate)" };
        static readonly string[] PrivateParts = { "[InPrivate]", "InPrivate", "Incognito", "Private", "Private Browsing" };

        /// <summary>True for a browser's private / incognito / InPrivate window, whose pages should never be stored.</summary>
        public static bool IsPrivateWindow(string exe, string title)
        {
            if (!IsBrowser(exe) || string.IsNullOrEmpty(title)) return false;
            string t = title.Trim();
            // the last part (the browser's name, e.g. "Mozilla Firefox Private Browsing" or "Google Chrome (Incognito)")
            foreach (string e in PrivateEnds)
                if (t.EndsWith(e, StringComparison.OrdinalIgnoreCase)) return true;
            // or a part of its own just before the browser's name ("Page - [InPrivate] - Microsoft Edge")
            for (int n = 0; n < 3; n++)
            {
                int cut = -1, len = 0;
                foreach (string sep in Seps)
                {
                    int i = t.LastIndexOf(sep, StringComparison.Ordinal);
                    if (i > cut) { cut = i; len = sep.Length; }
                }
                if (cut < 0) break;
                string part = t.Substring(cut + len).Trim();
                if (n == 1)
                    foreach (string p in PrivateParts)
                        if (string.Equals(part, p, StringComparison.OrdinalIgnoreCase)) return true;
                if (n == 2 && string.Equals(part, "[InPrivate]", StringComparison.OrdinalIgnoreCase)) return true;
                t = t.Substring(0, cut).TrimEnd();
            }
            return false;
        }

        static readonly string[] Channels = { "Beta", "Dev", "Canary", "Nightly" };

        /// <summary>True when a browser window's accessible name (WinBrowser) marks it as private: "Page - Google Chrome (Incognito)".
        /// The word is translated, so any bracket right after the browser's name counts. A guest window has one too, and its pages
        /// are left out the same way. A profile's name comes after a dash: "Page - Google Chrome - Work".</summary>
        public static bool IsPrivateName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            int end = -1;   // where the last browser name in it ends: a page may be about one
            foreach (string b in BrowserSuffixes)
            {
                int i = name.LastIndexOf(b, StringComparison.OrdinalIgnoreCase);
                if (i >= 0) end = Math.Max(end, i + b.Length);
            }
            if (end < 0) return false;
            string rest = name.Substring(end).TrimStart();
            foreach (string c in Channels)
                if (rest.StartsWith(c + " ", StringComparison.OrdinalIgnoreCase)) rest = rest.Substring(c.Length).TrimStart();
            return rest.Length > 0 && (rest[0] == '(' || rest[0] == '[' || rest[0] == '\uff08');
        }

        /// <summary>Title with the trailing browser name (and Edge's "and N more pages" / profile parts) removed.</summary>
        public static string StripBrowser(string title)
        {
            string t = (title ?? "").Trim();
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (string sep in Seps)
                    foreach (string b in BrowserSuffixes)
                        if (t.EndsWith(sep + b, StringComparison.OrdinalIgnoreCase)) { t = t.Substring(0, t.Length - sep.Length - b.Length).TrimEnd(); changed = true; }
                // Edge: "Page and 3 more pages - Profile 1 - Microsoft Edge"
                int idx = t.LastIndexOf(" - ", StringComparison.Ordinal);
                if (idx > 0 && (t.Substring(idx + 3).StartsWith("Profile", StringComparison.OrdinalIgnoreCase) || t.Substring(idx + 3) == "Personal" || t.Substring(idx + 3) == "Work"))
                { t = t.Substring(0, idx).TrimEnd(); changed = true; }
                int more = t.LastIndexOf(" and ", StringComparison.Ordinal);
                if (more > 0 && IsMorePages(t.Substring(more + 5))) { t = t.Substring(0, more).TrimEnd(); changed = true; }
            }
            return t;
        }

        /// <summary>"3 more pages" or "1 more page", as Edge counts a window's other tabs.</summary>
        static bool IsMorePages(string s)
        {
            int n = 0;
            while (n < s.Length && char.IsDigit(s[n])) n++;
            return n > 0 && (s.Substring(n) == " more pages" || s.Substring(n) == " more page");
        }

        /// <summary>Website name for a browser window, or null.</summary>
        public static string SiteOf(string exe, string title)
        {
            if (!IsBrowser(exe) || string.IsNullOrWhiteSpace(title)) return null;
            string t = StripBrowser(title);
            if (t.Length == 0 || t == "New Tab" || t == "New tab" || t == "Start Page" || t == "New Private Tab") return null;
            foreach (string[] k in Known)
                if (t.IndexOf(k[0], StringComparison.OrdinalIgnoreCase) >= 0) return k[1];
            // Otherwise the last short " - " part is usually the site name ("Article title - The Verge").
            foreach (string sep in Seps)
            {
                int i = t.LastIndexOf(sep, StringComparison.Ordinal);
                if (i > 0)
                {
                    string last = t.Substring(i + sep.Length).Trim();
                    if (last.Length >= 2 && last.Length <= 32) return Clean(last);
                }
            }
            if (t.Contains(".") && !t.Contains(" ") && t.Length <= 60) return Clean(t);   // "example.com/page" style titles
            return OtherSites;
        }

        static readonly Dictionary<string, string[]> DocApps = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            // exe -> app names that appear at the end of the title
            { "winword.exe", new[] { "Word" } }, { "excel.exe", new[] { "Excel" } }, { "powerpnt.exe", new[] { "PowerPoint" } },
            { "onenote.exe", new[] { "OneNote" } }, { "code.exe", new[] { "Visual Studio Code" } }, { "devenv.exe", new[] { "Microsoft Visual Studio" } },
            { "notepad.exe", new[] { "Notepad" } }, { "notepad++.exe", new[] { "Notepad++" } }, { "sublime_text.exe", new[] { "Sublime Text" } },
            { "acrobat.exe", new[] { "Adobe Acrobat Pro DC", "Adobe Acrobat Pro", "Adobe Acrobat", "Adobe Acrobat Reader" } },
            { "acrord32.exe", new[] { "Adobe Acrobat Reader DC", "Adobe Acrobat Reader" } }, { "sumatrapdf.exe", new[] { "SumatraPDF" } },
            { "obsidian.exe", new[] { "Obsidian" } }, { "blender.exe", new[] { "Blender" } }, { "photoshop.exe", new[] { "Adobe Photoshop" } },
            { "illustrator.exe", new[] { "Adobe Illustrator" } }, { "idea64.exe", new string[0] }, { "pycharm64.exe", new string[0] },
            { "rider64.exe", new string[0] }, { "webstorm64.exe", new string[0] }, { "soffice.bin", new[] { "LibreOffice Writer", "LibreOffice Calc" } },
            { "wordpad.exe", new[] { "WordPad" } }, { "gimp-2.10.exe", new[] { "GIMP" } }, { "krita.exe", new[] { "Krita" } }
        };

        /// <summary>Document name for an editor window, or null.</summary>
        public static string DocOf(string exe, string title)
        {
            string[] names;
            if (exe == null || !DocApps.TryGetValue(exe, out names) || string.IsNullOrWhiteSpace(title)) return null;
            string t = title.Trim();
            foreach (string n in names)
                foreach (string sep in Seps)
                    if (t.EndsWith(sep + n, StringComparison.OrdinalIgnoreCase)) { t = t.Substring(0, t.Length - sep.Length - n.Length).TrimEnd(); break; }
            if (names.Length == 0)   // JetBrains: "project – file.cs" -> take the last part
            {
                int j = t.LastIndexOf(" \u2013 ", StringComparison.Ordinal);
                if (j > 0) t = t.Substring(j + 3);
            }
            // "file.cs - folder" (VS Code), "C:\path\file.txt" (Notepad++), "Document1" (Word)
            int k = t.IndexOf(" - ", StringComparison.Ordinal);
            if (k < 0) k = t.IndexOf(" \u2014 ", StringComparison.Ordinal);
            if (k > 0) t = t.Substring(0, k);
            t = t.TrimStart('\u25cf', '*', ' ', '\u2022').TrimEnd('*', ' ');
            int at = t.IndexOf(" @ ", StringComparison.Ordinal);   // Photoshop "file.psd @ 66.7% (RGB/8)"
            if (at > 0) t = t.Substring(0, at);
            int slash = Math.Max(t.LastIndexOf('\\'), t.LastIndexOf('/'));
            if (slash >= 0 && slash < t.Length - 1) t = t.Substring(slash + 1);
            t = t.Trim();
            if (t.Length == 0 || t.Length > 120) return null;
            if (t == "Welcome" || t == "Untitled" || t.StartsWith("Get Started", StringComparison.Ordinal)) return null;
            return Clean(t);
        }

        // editors whose title names the open workspace: the last " - " part (VS Code: "file.cs - Workspace - Visual Studio Code")
        static readonly Dictionary<string, string> WorkspaceLast = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "code.exe", "Visual Studio Code" }, { "code - insiders.exe", "Visual Studio Code - Insiders" }, { "codium.exe", "VSCodium" },
            { "cursor.exe", "Cursor" }, { "windsurf.exe", "Windsurf" }, { "devenv.exe", "Microsoft Visual Studio" }, { "zed.exe", "Zed" }
        };
        // JetBrains: the first " – " part ("project – file.cs", "project [C:\path] – file.cs")
        static readonly HashSet<string> WorkspaceFirst = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "idea64.exe", "pycharm64.exe", "rider64.exe", "webstorm64.exe", "clion64.exe", "goland64.exe", "phpstorm64.exe", "rubymine64.exe", "datagrip64.exe"
        };
        // apps whose title is the file's full path: its folder is the project ("C:\Users\me\notes\todo.txt - Notepad++")
        static readonly Dictionary<string, string> PathApps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "notepad++.exe", "Notepad++" }, { "sumatrapdf.exe", "SumatraPDF" }
        };
        static readonly string[] WorkspaceNoise = { "(Running)", "(Debugging)", "(Administrator)", "[Administrator]", "(Workspace)" };

        /// <summary>The project a window belongs to, or null: an editor's open workspace or solution (VS Code and its forks,
        /// Visual Studio, Zed: the last part of the title; JetBrains: the first), Sublime's "(project)", or the folder of a file
        /// whose path is in the title (Notepad++). Only the name is kept, never the path.</summary>
        public static string ProjectOf(string exe, string title)
        {
            if (exe == null || string.IsNullOrWhiteSpace(title)) return null;
            string t = title.Trim(), name = null, app;
            if (WorkspaceLast.TryGetValue(exe, out app))
            {
                t = StripEnd(t, app);
                if (t == null) return null;
                // "file.cs - Workspace", "Workspace" alone (Visual Studio) or "file.cs" alone (no folder open: nothing)
                var parts = new List<string>(t.Split(new[] { " - " }, StringSplitOptions.None));
                if (parts.Count < 2 && exe.ToLowerInvariant() != "devenv.exe") return null;
                name = parts[parts.Count - 1];
            }
            else if (WorkspaceFirst.Contains(exe))
            {
                int d = t.IndexOf(" \u2013 ", StringComparison.Ordinal);
                if (d <= 0) return null;
                name = t.Substring(0, d);
                int br = name.IndexOf(" [", StringComparison.Ordinal);
                if (br > 0) name = name.Substring(0, br);
            }
            else if (string.Equals(exe, "sublime_text.exe", StringComparison.OrdinalIgnoreCase))
            {
                t = StripEnd(t, "Sublime Text");
                if (t == null) return null;
                int open = t.LastIndexOf(" (", StringComparison.Ordinal);
                if (open <= 0 || !t.EndsWith(")", StringComparison.Ordinal)) return null;
                name = t.Substring(open + 2, t.Length - open - 3);
            }
            else if (PathApps.TryGetValue(exe, out app))
            {
                t = StripEnd(t, app);
                if (t == null) return null;
                t = t.TrimStart('*', ' ');
                int slash = Math.Max(t.LastIndexOf('\\'), t.LastIndexOf('/'));
                if (slash <= 0) return null;
                string folder = t.Substring(0, slash);
                int up = Math.Max(folder.LastIndexOf('\\'), folder.LastIndexOf('/'));
                name = up >= 0 ? folder.Substring(up + 1) : folder;
                if (name.EndsWith(":", StringComparison.Ordinal)) return null;   // a file straight in a drive's root
            }
            if (name == null) return null;
            foreach (string noise in WorkspaceNoise)
                if (name.EndsWith(noise, StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - noise.Length);
            name = name.TrimStart('\u25cf', '*', ' ', '\u2022').Trim();
            if (name.Length == 0 || name.Length > 80) return null;
            if (name.StartsWith("Untitled", StringComparison.OrdinalIgnoreCase) || name == "Welcome") return null;
            return Clean(name);
        }

        /// <summary>The title without its " - App" end, or null when it is not there (another window of the app).</summary>
        static string StripEnd(string t, string app)
        {
            foreach (string sep in Seps)
                if (t.EndsWith(sep + app, StringComparison.OrdinalIgnoreCase)) return t.Substring(0, t.Length - sep.Length - app.Length).TrimEnd();
            return null;
        }

        // editors and git tools, for the "merge conflict" flag
        static readonly HashSet<string> ConflictApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "code.exe", "cursor.exe", "windsurf.exe", "devenv.exe", "idea64.exe", "rider64.exe", "pycharm64.exe", "webstorm64.exe", "clion64.exe",
            "goland64.exe", "phpstorm64.exe", "sublime_text.exe", "sublime_merge.exe", "zed.exe", "githubdesktop.exe", "gitkraken.exe", "fork.exe",
            "smartgit.exe", "tortoisegitmerge.exe", "meld.exe", "kdiff3.exe", "notepad++.exe"
        };

        /// <summary>Little facts about a window title for the badges ("newtab", "404", "untitled", "hung", "error", "localhost",
        /// "conflict", "rick", "cat", "99plus", "spicy"), or null. Only these words are ever stored, never the title.</summary>
        public static string[] TitleFlags(string exe, string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;
            bool browser = IsBrowser(exe);
            string t = browser ? StripBrowser(title) : title.Trim();
            var r = new List<string>(2);
            if (browser && (t == "New Tab" || t == "New tab" || t == "Start Page" || t == "Speed Dial")) r.Add("newtab");
            if (browser && (HasWord(t, "404") || t.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0)) r.Add("404");
            if (t.TrimStart('*', '●', ' ').StartsWith("Untitled", StringComparison.OrdinalIgnoreCase)) r.Add("untitled");
            if (title.IndexOf("(Not Responding)", StringComparison.OrdinalIgnoreCase) >= 0) r.Add("hung");
            if (HasWord(t, "error")) r.Add("error");
            if (browser && (t.IndexOf("localhost", StringComparison.OrdinalIgnoreCase) >= 0 || t.Contains("127.0.0.1"))) r.Add("localhost");
            if (exe != null && ConflictApps.Contains(exe) && t.IndexOf("conflict", StringComparison.OrdinalIgnoreCase) >= 0) r.Add("conflict");
            if (t.IndexOf("Rick Astley", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("Never Gonna Give You Up", StringComparison.OrdinalIgnoreCase) >= 0) r.Add("rick");
            if (browser && (t.IndexOf("YouTube", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("TikTok", StringComparison.OrdinalIgnoreCase) >= 0)
                && (HasWord(t, "cat") || HasWord(t, "cats") || HasWord(t, "kitten") || HasWord(t, "kittens") || HasWord(t, "kitty"))) r.Add("cat");
            if (title.Contains("(99+)")) r.Add("99plus");
            if (Spicy.IsTitle(exe, title)) r.Add(Spicy.Flag);
            return r.Count == 0 ? null : r.ToArray();
        }

        /// <summary>The word on its own (not inside a longer word), ignoring case.</summary>
        static bool HasWord(string s, string word)
        {
            for (int i = s.IndexOf(word, StringComparison.OrdinalIgnoreCase); i >= 0; i = s.IndexOf(word, i + 1, StringComparison.OrdinalIgnoreCase))
            {
                bool before = i == 0 || !char.IsLetterOrDigit(s[i - 1]);
                bool after = i + word.Length >= s.Length || !char.IsLetterOrDigit(s[i + word.Length]);
                if (before && after) return true;
            }
            return false;
        }

        static string Clean(string s)
        {
            return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Replace('\u001f', ' ').Trim();
        }
    }
}
