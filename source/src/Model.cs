using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace TimeTracker
{
    /// <summary>Bad input from the user (shown as a message, not logged as a crash).</summary>
    public sealed class UserException : Exception
    {
        public UserException(string message) : base(message) { }
    }

    /// <summary>What the foreground window looked like at one instant.</summary>
    public sealed class Sample
    {
        public readonly string Exe;          // lower-case file name, e.g. "chrome.exe"
        public readonly string Path;         // full path, or null when Windows won't tell us
        public readonly string Title;
        public readonly double IdleSeconds;  // since last keyboard / mouse / controller input
        public readonly string[] Others;     // apps showing on the other screens (exe names), or null: Insights > Other screens
        public readonly bool Private;        // a private / incognito window although its title doesn't say so (WinBrowser)
        public readonly string Host;         // the website's host from the address bar, "" = no website, null = can't tell (Sites)

        public Sample(string exe, string path, string title, double idleSeconds, string[] others = null, bool isPrivate = false, string host = null)
        {
            Exe = exe; Path = path; Title = title ?? ""; IdleSeconds = idleSeconds; Others = others; Private = isPrivate; Host = host;
        }

        /// <summary>The program's file name in lower case. Not always the one in the key: AppNames.KeyFor.</summary>
        public string FileName { get { return AppNames.FileOf((Path ?? Exe).ToLowerInvariant()); } }

        /// <summary>Nothing about this window's page may be written down: not its title, its site or a name made from them.</summary>
        public bool Hidden { get { return Private || Extract.IsPrivateWindow(Exe, Title); } }
    }

    public sealed class AppInfo
    {
        public string Exe, Path, Name, CustomName;
        public string Category;                 // null = automatic (see Categories.Guess)
        public bool Ignored;

        public string CategoryName
        {
            get
            {
                if (!string.IsNullOrEmpty(Category)) return Category;
                // asked for every app on every refresh: the answer is kept until the path or the name changes
                string[] m = _guess;
                if (m == null || !ReferenceEquals(m[0], Path) || !ReferenceEquals(m[1], Name))
                    _guess = m = new[] { Path, Name, Categories.Guess(Exe, Path, Name) };
                return m[2];
            }
        }
        string[] _guess;   // { path, name, category }, replaced as a whole (read from several threads)

        /// <summary>Spicy by its names and folders (Spicy.AppGuess; your mark is in Service.IsSpicyApp), kept like the category.</summary>
        public bool SpicyGuess
        {
            get
            {
                object[] m = _spicy;
                if (m == null || !ReferenceEquals(m[0], Path) || !ReferenceEquals(m[1], Name) || !ReferenceEquals(m[2], CustomName) || !ReferenceEquals(m[3], Category))
                    _spicy = m = new object[] { Path, Name, CustomName, Category, Spicy.AppGuess(this) };
                return (bool)m[4];
            }
        }
        object[] _spicy;   // { path, name, your name, category, spicy }

        public AppInfo Clone() { return (AppInfo)MemberwiseClone(); }

        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(CustomName)) return CustomName;
                // a generic name ("Game", stored by an older build or made from the file name) gives way to the folder:
                // the one in the path, else the one in the key
                string shown = AppNames.Better(!string.IsNullOrEmpty(Name) ? Name : Fmt.TitleCase(Fmt.Stem(Exe)), Path);
                if (AppNames.IsGeneric(shown)) return AppNames.FolderOfKey(Exe) ?? shown;
                return shown;
            }
        }
    }

    /// <summary>
    /// Names for apps whose exe says nothing: many games ship as "game.exe", "launcher.exe" or "Win64-Shipping.exe",
    /// with no version info or a generic one. Then the folder they are installed in names them
    /// (steamapps\common\Castlevania Anniversary Collection\game.exe -> "Castlevania Anniversary Collection").
    /// </summary>
    public static partial class AppNames   // the Steam manifest, the window title and cryptic folders: CoreAppNames.cs
    {
        // Compared with spaces, dots, dashes and underscores taken out, lower case.
        static readonly HashSet<string> GenericNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "game", "games", "launcher", "gamelauncher", "app", "application", "client", "gameclient", "main", "start",
            "play", "run", "program", "player", "runtime", "engine", "nw", "electron", "unity", "unityplayer", "godot",
            "ue4game", "ue5game", "unreal", "bootstrappackagedgame", "win64shipping", "win32shipping", "shipping",
            "x64", "x86", "win64", "win32", "release", "bin", "exe", "default", "project", "mygame", "rpgrt", "rpgmv", "nwjs",
            "rgssplayer", "rgss2player", "rgss3player", "mkxp", "mkxpz"   // RPG Maker's players, and the open one that replaces them
        };

        // Folders that only hold the exe somewhere inside a game's own folder, or hold many games.
        static readonly HashSet<string> GenericFolders = new HashSet<string>(StringComparer.Ordinal)
        {
            "bin", "bin32", "bin64", "binaries", "win64", "win32", "x64", "x86", "amd64", "windows", "windowsnoeditor",
            "release", "debug", "shipping", "game", "games", "app", "apps", "application", "client", "launcher", "data",
            "build", "builds", "retail", "pc", "exe", "common", "steamapps", "steam", "steamlibrary", "programfiles",
            "programfilesx86", "programs", "epicgames", "goggames", "gog", "galaxy", "xboxgames", "content",
            "windowsapps", "users", "appdata", "local", "roaming", "desktop", "downloads", "nwjs", "electron", "current"
        };

        static string Key(string s)
        {
            if (s == null) return "";
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char c in s.ToLowerInvariant())
                if (c != ' ' && c != '.' && c != '-' && c != '_' && c != '(' && c != ')') sb.Append(c);
            return sb.ToString();
        }

        /// <summary>True for a name that doesn't say which app it is ("Game", "Launcher", "UE4Game-Win64-Shipping").</summary>
        public static bool IsGeneric(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return true;
            string k = Key(name);
            if (k.Length == 0 || GenericNames.Contains(k)) return true;
            if (k.EndsWith("win64shipping") || k.EndsWith("win32shipping"))   // Unreal: "<Project>-Win64-Shipping"
                return IsGeneric(name.Substring(0, name.LastIndexOf("Win", StringComparison.OrdinalIgnoreCase)));
            foreach (string arch in new[] { "x8664", "i686" })   // "mkxp-z.x86_64"
                if (k.EndsWith(arch)) return k.Length == arch.Length || GenericNames.Contains(k.Substring(0, k.Length - arch.Length));
            if (k.EndsWith("x64") || k.EndsWith("x86")) return k.Length == 3 || GenericNames.Contains(k.Substring(0, k.Length - 3));
            if (k.EndsWith("64") || k.EndsWith("32")) return GenericNames.Contains(k.Substring(0, k.Length - 2));
            return false;
        }

        /// <summary>The folder that names the app the exe belongs to, or null: the folder under steamapps\common
        /// (or another store's library), else the nearest folder above the exe that isn't a generic one. A cryptic
        /// folder ("a7f3c9e2") names nothing either: the window title is a better guess then.</summary>
        public static string FromFolder(string path) { return OwnFolder(path, false); }

        /// <summary>The folder that is the app's own, cryptic or not: it tells two generic exes apart (<see cref="KeyFor"/>).</summary>
        static string OwnFolder(string path, bool cryptic)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string[] parts = path.Replace('/', '\\').Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return null;
            // a store library: the folder right under it is the game's own
            for (int i = 0; i + 1 < parts.Length - 1; i++)
            {
                string p = Key(parts[i]);
                bool library = (p == "common" && i > 0 && Key(parts[i - 1]) == "steamapps")
                    || p == "epicgames" || p == "goggames" || p == "xboxgames" || p == "amazongames" || p == "ubisoftgamelauncher";
                if (library && !GenericFolders.Contains(Key(parts[i + 1])))
                    return cryptic || !IsCryptic(parts[i + 1]) ? Clean(parts[i + 1]) : null;
            }
            // otherwise the nearest meaningful folder above the exe (never the drive)
            for (int i = parts.Length - 2; i >= 1; i--)
            {
                parts[i] = Versionless(parts[i]);
                string k = Key(parts[i]);
                if (k.Length == 0 || GenericFolders.Contains(k) || GenericNames.Contains(k)) continue;
                if (k.StartsWith("v") && k.Length > 1 && char.IsDigit(k[1])) continue;      // "v1.2"
                if (char.IsDigit(k[0]) && k.Trim("0123456789".ToCharArray()).Length == 0) continue;
                return cryptic || !IsCryptic(parts[i]) ? Clean(parts[i]) : null;
            }
            return null;
        }

        static readonly System.Text.RegularExpressions.Regex PackageFolder = new System.Text.RegularExpressions.Regex(
            @"^(.+?)[_ ]\d+(\.\d+){3}[_ ]+(x64|x86|arm64|arm|neutral)([_ ].*)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        static readonly System.Text.RegularExpressions.Regex VersionedFolder = new System.Text.RegularExpressions.Regex(
            @"^(.*?)[-_ ]?v?\d+(\.\d+){2,}$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>A folder's name without the version in it, which changes at every update: "Publisher.App_1.2.3.0_x64__8wek" (a
        /// Store app) is "Publisher.App", "app-1.2.3" is "app". Two numbers ("Quest 1.2") may belong to the name and stay.</summary>
        public static string Versionless(string folder)
        {
            var m = PackageFolder.Match(folder);
            if (!m.Success) m = VersionedFolder.Match(folder);
            return m.Success ? m.Groups[1].Value : folder;
        }

        static string Clean(string folder)
        {
            string s = folder.Replace('_', ' ').Trim();
            // "castlevania-anniversary-collection" -> "Castlevania Anniversary Collection"; keep "Hollow Knight" as it is
            if (s.IndexOf(' ') < 0 && s.IndexOf('-') > 0) s = s.Replace('-', ' ');
            if (s == s.ToLowerInvariant()) s = Fmt.TitleCase(s);
            return s;
        }

        /// <summary>The name to show: the given one, unless it is generic and the exe's folder names the app.</summary>
        public static string Better(string name, string path)
        {
            if (!IsGeneric(name)) return name;
            string folder = FromFolder(path);
            return string.IsNullOrEmpty(folder) ? name : folder;
        }

        /// <summary>The key an app's time is stored under: the exe's file name in lower case ("chrome.exe"). For a generic
        /// one ("game.exe") the folder that names the game goes in front ("castlevania anniversary collection\game.exe"),
        /// so two games shipped as game.exe stay two apps. A key given again, or one with no naming folder, comes back as it is.
        /// mkxp plays an RPG Maker game in place of the game's own game.exe: it gets that one's key, so both are one app.</summary>
        public static string KeyFor(string exe, string path)
        {
            if (string.IsNullOrEmpty(exe) || exe.IndexOf('\\') >= 0 || !IsGeneric(Fmt.Stem(exe))) return exe;
            string folder = OwnFolder(path, true);
            if (string.IsNullOrEmpty(folder)) return exe;
            return folder.ToLowerInvariant() + "\\" + (Key(exe).StartsWith("mkxp", StringComparison.Ordinal) ? "game.exe" : exe);
        }

        /// <summary>The folder a key carries, as a name ("Castlevania Anniversary Collection"), or null for a plain exe.</summary>
        public static string FolderOfKey(string key)
        {
            if (key == null) return null;
            int i = key.LastIndexOf('\\');
            return i <= 0 ? null : Clean(key.Substring(0, i));
        }

        /// <summary>The exe's file name out of a key: "game.exe" from "castlevania anniversary collection\game.exe".</summary>
        public static string FileOf(string key)
        {
            if (key == null) return null;
            int i = key.LastIndexOf('\\');
            return i < 0 ? key : key.Substring(i + 1);
        }

        /// <summary>True when two names are the same but for case, spaces, dots and dashes ("Gal*Gun Returns" ~ "GalGun Returns" is not,
        /// "pixel-farm" ~ "Pixel Farm" is).</summary>
        public static bool Alike(string a, string b) { return Key(a) == Key(b); }
    }

    /// <summary>One row of the list: an app, or a category when grouping (then Exe is "cat:Name").</summary>
    public sealed class AppTotal { public string Exe, Name; public double Seconds; public bool Ignored; }

    public sealed class Bucket
    {
        public string Key;                      // hour "0".."23", day "yyyy-MM-dd", or week-start day
        public double Total;
        public Dictionary<string, double> Apps = new Dictionary<string, double>();
    }

    public sealed class Summary
    {
        public string Start, End, Kind;         // Kind: hour | day | week
        public double Total, DailyAvg;
        public int Days;
        public List<AppTotal> Apps = new List<AppTotal>();
        public List<Bucket> Buckets = new List<Bucket>();
        /// <summary>A single day with a timeline: its 24 hours as 96 quarter-hour buckets (keys "13:15"), which the chart
        /// draws instead of the hours. Null otherwise. They add up to Buckets (Service.QuarterBuckets).</summary>
        public List<Bucket> Quarters;
    }

    public sealed class DayTotal { public string Day; public double Seconds; }
    public sealed class DayRecord { public string Day, TopApp; public double Seconds; }
    public sealed class TitleTotal { public string Title; public double Seconds; }

    public sealed class AppDetail
    {
        public string Exe, Name, CustomName, Category, AutoCategory;
        public bool CategoryIsAuto;
        public double? LimitSeconds;            // the every-day limit
        public string DayLimits = "";           // the ones for weekdays or weekends that replace it (Service.DayLimitsText)
        public bool Ignored;
        public List<DayTotal> Days = new List<DayTotal>();
        public List<TitleTotal> Titles = new List<TitleTotal>();
    }

    public sealed class Status
    {
        public string State;                    // active | idle | paused | ignored | none
        public string Exe, Name, Title;
        public double TodaySeconds;
    }

    public sealed class Settings
    {
        public int IdleMinutes = 5;
        public bool TrackTitles;
        public string RecapWeek;                // Monday of the last week a recap was shown for
        public string LastBackup;               // day of the last automatic backup
        public string BackupCopy = "";          // folder that also gets each backup (in its "Time Tracker backups" subfolder); "" = off
        public int DayStartHour = 4;            // 0..6: time before this counts as the previous day
        public bool MediaActive = true;         // sound from the app in front / full-screen keeps you "active"
        public bool TrackSites = true;          // website names from browser tab titles
        public bool TrackDocs = true;           // document names from editor window titles
        public bool InputStats = true;          // key / click / mouse counts
        public int SummaryHour = 22;            // end-of-day notification hour, -1 = off
        public string LastSummaryDay;
        public bool MilestonesSeeded;
        public int YearReviewShown;             // last year a "year in review is ready" notice was shown for
        public int UiScale = 120;               // window size in percent, on top of Windows' display scaling (see Service.UiScales)
        public int NightStart = 0, NightEnd = 8;   // hours drawn narrower on the hourly chart / timeline; NightStart -1 = off
        public bool FitHours = true;            // the day's chart and timeline give the hours you used the room (HourAxis.Fit); off = NightStart..NightEnd
        public bool ChartFolded;                // hourly chart folded away on the main window, so the app list gets the room
        public string WindowPlacement;          // main window "x,y,w,h,scale,maximized" (scale = Theme.S when saved), null = default
        public string LastView;                 // main window "range,group", e.g. "7,categories"; null = today, apps
        public string ProgressSize;             // Progress window client "w,h" in 96-DPI px (divided by Theme.S), null = default
        public int GameLevel;                   // last level announced (0 = not yet: the first check is quiet, see Service.NewGameEvents)
        public bool Celebrate = true;           // confetti in the window on a level-up or a new badge
        // level rewards you chose (Reward keys, CoreRewards.cs); "" = the default. Kept even while locked (see Game.Equipped)
        public string GameColor = "", GameConfetti = "", GameFrame = "", GameTitle = "";
        public string PauseUntil = "";          // when a timed pause ends ("yyyy-MM-ddTHH:mm:ss", Tracker.PauseFor); "" = none
        public int BreakReminder = 0;           // minutes without a break before one quiet notification (CoreNotices); 0 = off
        public bool UpdateCheck = true;         // look for a newer version once a day (CoreUpdate.cs); nothing about the user is sent
        public int Welcome;                     // the first-run welcome: 0 not decided, 1 still to show, 2 shown (or not needed)
        public string SeenVersion = "";         // the version that last ran here: a different one means an update, and one "what's new" notice
        public string UpdateNotified = "";      // the newest version already announced in the tray: one notice per version
        public bool GlanceHotkey;               // Ctrl+Alt+T opens the tray's quick glance from any app (Program registers it); off by default
        public int TitleMonths;                 // window titles older than this many whole months are forgotten once a day (Service.TidyHistory); 0 = kept
        public bool ShareSummary;               // write summary.tsv (time per day per game, app, project, site) for other apps, three times a day (CoreShare.cs)
        public bool SpicyOn;                    // spicy content (CoreSpicy.cs): the pepper, its badges and the "spicy" title flag; off unless turned on
        public string SpicyMarks = "";          // your spicy / not spicy marks over the guess (SpicyMarks: "+key|-site:Name")
        public string LimitsFrom;               // the day the first limit was set: the limits streak counts from it; null = the limits are older than this setting (all days count)
        public string LimitBadgesFrom;          // the limit badges count days from here (set with the first limit); null = every day, as builds before it did: badges earned that way stay
        public string LimitsShown = "";         // the limits already announced: the day, then one text per limit (Service.NewlyReachedLimits)
        public string QuestsFrom;               // the first day with the 2026-12 quests; days before keep the first ones (CoreQuests.cs); set once

        // tray notifications that can be switched off (Settings > Notifications); what they announce is still noted as shown
        public bool NotifyRecap = true;         // last week's recap on Mondays, and the year in review
        public bool NotifyMilestones = true;    // an app passing 10, 20, 50, 100... hours
        public bool NotifyGame = true;          // level-ups and badges (the confetti has its own switch)

        public Settings Clone() { return (Settings)MemberwiseClone(); }
    }

    /// <summary>"If the window title contains X (in app Y) it counts as category Z."</summary>
    public sealed class TitleRule
    {
        public string Contains, Exe, Category;   // Exe empty = any app

        public bool Matches(string exe, string title)
        {
            if (string.IsNullOrEmpty(Contains) || string.IsNullOrEmpty(title)) return false;
            if (!string.IsNullOrEmpty(Exe) && !string.Equals(Exe, exe, StringComparison.OrdinalIgnoreCase)) return false;
            return title.IndexOf(Contains, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    public sealed class FocusRecord
    {
        public DateTime Start;
        public int Minutes;                      // planned length
        public double Focused, Distracted;       // seconds
        public bool Completed;
    }

    public sealed class NameTime { public string Name, Detail; public double Seconds; }

    /// <summary>An app inside a category (see Service.AppsInCategory). Category is the app's own category.</summary>
    public sealed class CategoryApp
    {
        public string Exe, Name, Category;
        public double Seconds, RuleSeconds;
        public bool OnlyByRule { get { return RuleSeconds >= Seconds - 0.5; } }
    }

    public sealed class SearchHit { public string Day, Kind, AppName, Text; public double Seconds; }

    public sealed class InputSummary
    {
        public double Keys, LeftClicks, RightClicks, MiddleClicks, Scrolls, DistanceMm;
        public double Clicks { get { return LeftClicks + RightClicks + MiddleClicks; } }
        public List<NameTime> PerAppKeys = new List<NameTime>();     // Seconds field holds the count
        public List<NameTime> PerAppClicks = new List<NameTime>();
        public Dictionary<int, double> KeyCounts = new Dictionary<int, double>();          // virtual-key -> presses
        public Dictionary<int, double> Heat = new Dictionary<int, double>();               // cell (y*GridW+x) -> clicks
    }

    public sealed class GameInfo
    {
        public string Exe, Name, FirstDay, LastDay;
        public double Total, Longest;
        public int Sessions;
    }

    public sealed class PlaySession { public DateTime Start, End; public double Length { get { return (End - Start).TotalSeconds; } } }

    public sealed class DayLength
    {
        public DateTime? First, Last;            // first and last activity
        public double OnSeconds, ActiveSeconds;  // app running with the PC awake / time actually counted
    }

    /// <summary>A stretch of continuous use of one app (seconds since midnight).</summary>
    public sealed class Segment
    {
        public string Exe, Cat;                 // Cat: category from a title rule, or null
        public double Start, End;
        public double Length { get { return End - Start; } }
    }

    /// <summary>"vs last week" style comparison for the totals.</summary>
    public sealed class Comparison
    {
        public double Current, Previous;
        public string Label;                    // e.g. "vs previous 7 days"
        /// <summary>Previous-period seconds per app (exe) and per category key ("cat:Name", title rules included).</summary>
        public Dictionary<string, double> PrevApps = new Dictionary<string, double>(StringComparer.Ordinal);
        public Dictionary<string, double> PrevCats = new Dictionary<string, double>(StringComparer.Ordinal);
        /// <summary>Previous-period seconds for an app or "cat:" key (0 if none).</summary>
        public double PreviousOf(string key)
        {
            double v;
            if (Categories.IsKey(key)) PrevCats.TryGetValue(key, out v); else PrevApps.TryGetValue(key, out v);
            return v;
        }
        public double Delta { get { return Current - Previous; } }
    }

    public sealed class LimitStatus
    {
        public string Key, Name;                // key: exe, "cat:Name" or "site:Name"
        public string Scope = LimitScope.All;   // every day, weekdays or weekends
        public bool Today = true;               // whether this limit is the one that holds today
        public double LimitSeconds, UsedSeconds;
        public bool Over { get { return Today && UsedSeconds >= LimitSeconds; } }
    }

    /// <summary>One line of limits.tsv: a daily limit for a key, every day or on weekdays or weekends only.</summary>
    public sealed class LimitRule { public string Key, Scope; public double Seconds; }

    /// <summary>When a daily limit holds: every day (no third column in limits.tsv), "weekdays" (Monday to Friday) or
    /// "weekends". On its days a weekday or weekend limit replaces the every-day one. Builds before 2026.12.13 ignore
    /// the column and hold every such limit every day.</summary>
    public static class LimitScope
    {
        public const string All = "", Weekdays = "weekdays", Weekends = "weekends";
        public static readonly string[] Each = { All, Weekdays, Weekends };
        public static readonly string[] Labels = { "Every day", "Weekdays", "Weekends" };

        public static string Clean(string scope) { return scope == Weekdays || scope == Weekends ? scope : All; }
        public static int IndexOf(string scope) { return scope == Weekdays ? 1 : scope == Weekends ? 2 : 0; }

        public static bool Applies(string scope, DateTime day)
        {
            bool weekend = day.DayOfWeek == DayOfWeek.Saturday || day.DayOfWeek == DayOfWeek.Sunday;
            return scope == Weekdays ? !weekend : scope == Weekends ? weekend : true;
        }

        /// <summary>The limits that hold on a day: key -> seconds.</summary>
        public static Dictionary<string, double> ForDay(IEnumerable<LimitRule> rules, DateTime day)
        {
            var r = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (LimitRule l in rules) if (l.Scope == All) r[l.Key] = l.Seconds;
            foreach (LimitRule l in rules) if (l.Scope != All && Applies(l.Scope, day)) r[l.Key] = l.Seconds;
            return r;
        }
    }

    /// <summary>A day, week, month or year at a glance: Insights > Reports, and the Monday recap (a week).</summary>
    public sealed class Recap
    {
        public string Kind = "week";            // day | week | month | year (Service.RecapKinds)
        public string Start, End;               // the whole period (a week is Monday .. Sunday); End can be after today
        public int DaysCounted;                 // days from Start to End or today, whichever comes first
        public bool Running;                    // the period has today in it
        public double Total, PrevTotal, DailyAvg;
        public string PrevLabel;                // "vs the week before", "vs the same days last month"...; "" = nothing to compare with
        public List<AppTotal> TopApps = new List<AppTotal>();
        public List<AppTotal> TopCategories = new List<AppTotal>();
        public DayTotal BusiestDay;
        public Segment LongestSession; public string LongestSessionDay, LongestSessionName;
    }

    public sealed class Records
    {
        public double AllTime; public int DaysTracked;
        public DayTotal BusiestDay;
        public List<DayRecord> TopDays = new List<DayRecord>();   // biggest days first (up to 5)
        public AppTotal MostUsedApp;
        public Segment LongestSession; public string LongestSessionDay, LongestSessionName;
        public int CurrentStreak, BestStreak;  // days in a row within all limits
        public bool HasLimits;
        public int ActiveStreak, BestActiveStreak;   // days in a row with any tracked time
        public int FocusSessions; public double FocusSeconds;   // completed focus sessions
    }

    /// <summary>A website as a limit key: "site:YouTube" in limits.tsv. Its time is every site|*|name stat of the day, so
    /// the same site in two browsers counts once. Builds before 2026.12.13 keep such a key as it is and never reach it.</summary>
    public static class SiteKey
    {
        public const string Prefix = "site:";
        public static bool Is(string key) { return key != null && key.StartsWith(Prefix, StringComparison.Ordinal); }
        public static string Of(string site) { return Prefix + site; }
        public static string NameOf(string key) { return Is(key) ? key.Substring(Prefix.Length) : key; }
    }

    /// <summary>Built-in categories and a best guess for well-known programs.</summary>
    public static class Categories
    {
        public const string Prefix = "cat:";
        public static readonly string[] Defaults = { "Games", "Work", "Browsing", "Social", "Entertainment", "System", "Other" };

        /// <summary>
        /// How time in a category reads: +1 productive (Work), -1 distracting (Social, Entertainment), 0 neutral (Games and the rest).
        /// Colours the "change vs before" arrows: more productive / less distracting time is good news.
        /// </summary>
        public static int Tone(string category)
        {
            if (string.IsNullOrEmpty(category)) return 0;
            if (category.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) category = category.Substring(Prefix.Length);
            if (string.Equals(category, "Work", StringComparison.OrdinalIgnoreCase)) return 1;
            foreach (string c in new[] { "Social", "Entertainment" })
                if (string.Equals(category, c, StringComparison.OrdinalIgnoreCase)) return -1;
            return 0;
        }

        /// <summary>The category an app gets when the user hasn't picked one: from its program file, its folder and the
        /// name its publisher gave it (the rules are in <see cref="CategoryGuess"/>). "Other" only when nothing is known.</summary>
        public static string Guess(string exe, string path, string name = null) { return CategoryGuess.Guess(exe, path, name); }

        public static bool IsKey(string key) { return key != null && key.StartsWith(Prefix, StringComparison.Ordinal); }
        public static string KeyOf(string category) { return Prefix + category; }
        public static string NameOf(string key) { return IsKey(key) ? key.Substring(Prefix.Length) : key; }

        public static string Clean(string name)
        {
            name = (name ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (name.Length > 30) name = name.Substring(0, 30).Trim();
            return name;
        }
    }

    public sealed class UsageRow { public string Day; public int Hour; public string Exe, Cat; public double Seconds; }

    /// <summary>
    /// The horizontal axis of the hourly chart and the timeline: 24 hour slots starting at the day-start hour, where
    /// some are drawn narrower: the hours without use (<see cref="Fit"/>), or with that setting off the night hours
    /// (Settings.NightStart..NightEnd). Positions are fractions 0..1 of the plot width. Both controls use the same axis,
    /// so a timeline moment always sits under its chart bar.
    /// </summary>
    public sealed class HourAxis
    {
        public const double NightWeight = 0.25;   // a night hour is this fraction of a normal hour's width

        readonly double[] _left = new double[25];   // by slot (hours after day start); _left[24] = 1
        readonly bool[] _narrow = new bool[24];
        public readonly int DayStart;

        public HourAxis(int dayStartHour, int nightStart, int nightEnd)
        {
            DayStart = ((dayStartHour % 24) + 24) % 24;
            var weights = new double[24];
            for (int i = 0; i < 24; i++)
            {
                _narrow[i] = IsNight((DayStart + i) % 24, nightStart, nightEnd);
                weights[i] = _narrow[i] ? NightWeight : 1;
            }
            Place(weights);
        }

        HourAxis(int dayStartHour, double[] weights, bool[] narrow)
        {
            DayStart = ((dayStartHour % 24) + 24) % 24;
            narrow.CopyTo(_narrow, 0);
            Place(weights);
        }

        void Place(double[] weights)
        {
            double total = 0, acc = 0;
            foreach (double w in weights) total += w;
            for (int i = 0; i < 24; i++) { _left[i] = acc / total; acc += weights[i]; }
            _left[24] = 1;
        }

        public const double UsedSeconds = 60;        // less than this in an hour doesn't open it up (its time still shows, small)
        const double RunBase = 0.035, RunHour = 0.0025, RunsMost = 0.3, NewHour = 0.25;

        /// <summary>
        /// An axis that follows the day: the hours with use share the room, and each run of hours without any (before the
        /// first, a long break, everything still to come) folds up into a strip of a few percent. So a day two hours old
        /// fills the chart with those two hours, and the others join as they are used.
        /// </summary>
        /// <param name="seconds">Time used in each of the 24 slots, from the day-start hour.</param>
        /// <param name="until">Today: when it was last used, in seconds after the day start; the hour being used starts small
        /// and widens as it passes, so the chart doesn't jump each hour. Negative for a day that is over.</param>
        /// <returns>null when nothing was used: there is nothing to follow.</returns>
        public static HourAxis Fit(int dayStartHour, double[] seconds, double until)
        {
            double least = UsedSeconds, most = 0;
            foreach (double s in seconds) most = Math.Max(most, s);
            if (most <= 0) return null;
            if (most < least) least = 1e-9;   // the first minute of a day
            var weights = new double[24]; var narrow = new bool[24];
            double used = 0;
            int last = -1;
            for (int i = 0; i < 24; i++) { narrow[i] = seconds[i] < least; if (!narrow[i]) { weights[i] = 1; used++; last = i; } }
            if (until >= 0 && (int)(until / 3600) == last)
            {
                weights[last] = Math.Max(NewHour, Math.Min(1, until / 3600 - last));
                used += weights[last] - 1;
            }
            // each run's share of the width: a little more for a long one, all of them never more than RunsMost
            var share = new double[24];   // at the run's first slot
            var length = new int[24];
            double sum = 0;
            for (int i = 0; i < 24; i++)
            {
                if (!narrow[i]) continue;
                int from = i;
                while (i + 1 < 24 && narrow[i + 1]) i++;
                length[from] = i - from + 1;
                share[from] = RunBase + RunHour * length[from];
                sum += share[from];
            }
            double scale = sum > RunsMost ? RunsMost / sum : 1, hour = (1 - sum * scale) / used, all = 0;
            for (int i = 0; i < 24; i++) all += share[i] = Math.Min(share[i] * scale, hour * length[i] / 2);   // an empty hour is at most half a used one
            for (int i = 0; i < 24; i++) if (!narrow[i]) weights[i] *= (1 - all) / used;
            for (int i = 0; i < 24; i++) for (int k = 0; k < length[i]; k++) weights[i + k] = share[i] / length[i];
            return new HourAxis(dayStartHour, weights, narrow);
        }

        /// <summary>Evenly spaced hours (no night squeeze).</summary>
        public static HourAxis Linear(int dayStartHour) { return new HourAxis(dayStartHour, -1, -1); }

        /// <summary>Is this clock hour (0-23) a night hour? start &lt; 0 or start == end means off; the range may wrap past midnight.</summary>
        public static bool IsNight(int clockHour, int start, int end)
        {
            if (start < 0 || end < 0 || start == end) return false;
            return start < end ? clockHour >= start && clockHour < end : clockHour >= start || clockHour < end;
        }

        public int ClockHour(int slot) { return (DayStart + slot) % 24; }
        public int SlotOf(int clockHour) { return ((clockHour - DayStart) % 24 + 24) % 24; }
        /// <summary>One of the narrower hours: unused, or a night hour.</summary>
        public bool IsNarrow(int slot) { return _narrow[slot]; }
        public double Left(int slot) { return _left[slot]; }
        public double Width(int slot) { return _left[slot + 1] - _left[slot]; }

        /// <summary>Position of a moment, in seconds after the day-start hour (clamped to the 24 hours shown).</summary>
        public double At(double secondsAfterDayStart)
        {
            if (secondsAfterDayStart <= 0) return 0;
            if (secondsAfterDayStart >= 86400) return 1;
            int slot = (int)(secondsAfterDayStart / 3600);
            return _left[slot] + (secondsAfterDayStart - slot * 3600) / 3600 * Width(slot);
        }

        /// <summary>The slot under a position, or -1 outside 0..1.</summary>
        public int SlotAt(double fraction)
        {
            if (fraction < 0 || fraction >= 1) return -1;
            for (int i = 0; i < 24; i++) if (fraction < _left[i + 1]) return i;
            return 23;
        }
    }

    public static class Release
    {
        /// <summary>The version from AssemblyInfo.cs ("2026.12.3"); "" in a build without it (core.dll in the tests).</summary>
        public static string Version
        {
            get
            {
                var a = (System.Reflection.AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
                    typeof(Release).Assembly, typeof(System.Reflection.AssemblyInformationalVersionAttribute));
                return a != null ? a.InformationalVersion : "";
            }
        }
    }

    public static class Fmt
    {
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>"+1h 05m vs the week before", "About the same vs ..." (under a minute) or "" when both are 0.</summary>
        public static string Delta(double cur, double prev, string label)
        {
            double d = cur - prev;
            if (prev <= 0 && cur <= 0) return "";
            if (Math.Abs(d) < 60) return "About the same " + label;
            return (d > 0 ? "+" : "−") + Dur(Math.Abs(d)) + " " + label;
        }

        public static string Iso(DateTime d) { return d.ToString("yyyy-MM-dd", Inv); }

        public static bool TryParseDay(string s, out DateTime d)
        {
            d = default(DateTime);
            if (s == null) return false;
            if (!DateTime.TryParseExact(s.Trim(), "yyyy-MM-dd", Inv, DateTimeStyles.None, out d)) return false;
            d = d.Date;
            return true;
        }

        public static DateTime ParseDay(string s)
        {
            DateTime d;
            if (TryParseDay(s, out d)) return d;
            throw new UserException("Bad day \"" + s + "\". Use YYYY-MM-DD, for example 2026-12-02.");
        }

        /// <summary>"45s", "12m", "3h 05m".</summary>
        public static string Dur(double seconds)
        {
            long s = (long)Math.Round(seconds, MidpointRounding.AwayFromZero);
            if (s < 0) s = 0;
            if (s < 60) return s + "s";
            long h = s / 3600, m = s % 3600 / 60;
            return h == 0 ? m + "m" : h.ToString("#,0", Inv) + "h " + m.ToString("00", Inv) + "m";   // "2,031h 05m"
        }

        /// <summary>The compact form for tight spots: "45s", "20m", "1h", "1h 30m" (Dur gives "1h 00m").</summary>
        /// <summary>A file size: "12 B", "840 KB", "12.3 MB", "1.2 GB".</summary>
        public static string Bytes(long bytes)
        {
            if (bytes < 1024) return bytes.ToString(Inv) + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return kb.ToString("0", Inv) + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString(mb < 100 ? "0.0" : "0", Inv) + " MB";
            return (mb / 1024.0).ToString("0.0", Inv) + " GB";
        }

        public static string DurShort(double seconds)
        {
            long s = (long)Math.Round(seconds, MidpointRounding.AwayFromZero);
            if (s < 0) s = 0;
            if (s < 60) return s + "s";
            long h = s / 3600, m = s % 3600 / 60;
            return h == 0 ? m + "m" : m == 0 ? h.ToString("#,0", Inv) + "h" : h.ToString("#,0", Inv) + "h " + m + "m";
        }

        public static string HourLabel(int h, bool shortForm)
        {
            if (shortForm)
                return h == 0 ? "12a" : h < 12 ? h + "a" : h == 12 ? "12p" : (h - 12) + "p";
            return h == 0 ? "12 AM" : h < 12 ? h + " AM" : h == 12 ? "12 PM" : (h - 12) + " PM";
        }

        public static string ShortDay(DateTime d) { return d.ToString("MMM d", CultureInfo.CurrentCulture); }
        /// <summary>"Dec 2", or "Dec 2, 2025" for a day in another year than today: for any day that can be long ago.</summary>
        public static string ShortDay(DateTime d, DateTime today) { return d.Year == today.Year ? ShortDay(d) : d.ToString("MMM d, yyyy", CultureInfo.CurrentCulture); }

        public static string DayLabel(DateTime d, bool withYear)
        {
            return d.ToString(withYear ? "ddd, MMM d, yyyy" : "ddd, MMM d", CultureInfo.CurrentCulture);
        }

        public static string Clip(string text, int max)
        {
            text = text ?? "";
            return text.Length <= max ? text : text.Substring(0, max - 1) + "…";
        }

        public static string Stem(string pathOrExe)
        {
            if (string.IsNullOrEmpty(pathOrExe)) return "";
            int slash = Math.Max(pathOrExe.LastIndexOf('\\'), pathOrExe.LastIndexOf('/'));
            string file = slash >= 0 ? pathOrExe.Substring(slash + 1) : pathOrExe;
            int dot = file.LastIndexOf('.');
            return dot > 0 ? file.Substring(0, dot) : file;
        }

        public static string TitleCase(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace('_', ' ').Replace('-', ' ').Trim();
            return s.Length == 0 ? "" : Inv.TextInfo.ToTitleCase(s.ToLowerInvariant());
        }

        /// <summary>Nice axis for a stacked chart: unit (seconds per tick label), tick values, top value.</summary>
        public static void NiceTicks(double maxSeconds, out double unit, out List<double> ticks, out double top, out bool hours)
        {
            hours = maxSeconds >= 5400;
            unit = hours ? 3600 : 60;
            double[] steps = hours ? new[] { 0.5, 1, 2, 3, 4, 6, 12, 24, 50, 100, 200, 500, 1000, 2000, 5000 } : new double[] { 1, 2, 5, 10, 15, 30 };
            double v = Math.Max(maxSeconds / unit, 1);
            double step = steps[steps.Length - 1];
            foreach (double s in steps) { if (v / s <= 4) { step = s; break; } }
            top = Math.Ceiling(v / step) * step;
            ticks = new List<double>();
            for (double t = 0; t <= top + 1e-9; t += step) ticks.Add(t);
        }

        public static string TickLabel(double t, bool hours)
        {
            string n = Math.Abs(t - Math.Round(t)) < 1e-9 ? ((long)Math.Round(t)).ToString(Inv) : t.ToString("0.0", Inv);
            return n + (hours ? "h" : "m");
        }

        public static string CsvSafe(string text)
        {
            text = text ?? "";
            if (text.Length > 0 && "=+-@\t\r".IndexOf(text[0]) >= 0) return "'" + text;
            return text;
        }

        public static string CsvCell(string text)
        {
            text = CsvSafe(text);
            if (text.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0) return "\"" + text.Replace("\"", "\"\"") + "\"";
            return text;
        }
    }

    /// <summary>Tiny rolling log file. Never throws.</summary>
    public static class Log
    {
        static readonly object Gate = new object();
        public static string Path;

        public static void Info(string msg) { Write("INFO", msg); }
        public static void Error(string msg, Exception ex) { Write("ERROR", msg + (ex != null ? "\n" + ex : "")); }

        static void Write(string level, string msg)
        {
            if (Path == null) return;
            try
            {
                lock (Gate)
                {
                    var fi = new FileInfo(Path);
                    if (fi.Exists && fi.Length > 500000)
                    {
                        string old = Path + ".1";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(Path, old);
                    }
                    File.AppendAllText(Path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Fmt.Inv) + " " + level + " " + msg + "\n");
                }
            }
            catch { }
        }
    }
}
