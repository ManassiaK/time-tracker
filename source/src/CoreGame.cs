using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    /// <summary>One of today's three quests.</summary>
    public sealed class Quest
    {
        public string Id, Text;
        public string Short;              // the same in a few words, for the small row on Progress
        public double Progress, Target;   // seconds when IsTime, else a count (yes/no quests have Target 1)
        public bool IsTime;
        public int Xp;
        public bool Bonus;                // the optional fourth quest (from level 30): never needed for "all three"
        public bool Done { get { return Progress >= Target; } }
        public double Fraction { get { return Target <= 0 ? 1 : Math.Max(0, Math.Min(1, Progress / Target)); } }

        /// <summary>"1h 12m of 2h", "3 of 5", or "Not yet" for yes/no quests; "Done" once done.</summary>
        public string ProgressText
        {
            get
            {
                if (Done) return "Done";
                if (IsTime) return Game.Span(Progress) + " of " + Game.Span(Target);
                if (Target <= 1) return "Not yet";
                return Game.Num(Progress) + " of " + Game.Num(Target);
            }
        }
    }

    /// <summary>One tier of an achievement, e.g. Marathon (Silver): 4 hours in one app without a break.</summary>
    public sealed class Badge
    {
        public string Id;                 // "marathon|2"
        public string Family, Name, Glyph, Text;
        public string Art;                // its picture (BadgeArt): the family's id, or "<id>.decoy" while a prank shows its decoy
        public string Section;            // e.g. "Time", "Games": the heading it's listed under
        public bool Secret;               // shown as "???" until earned
        public bool NoDate;               // earned from your setup (an app renamed...), not on a day of history
        public bool Input;                // needs key / mouse counting (hidden when it is off)
        public int Tier;                  // 1 bronze, 2 silver, 3 gold, 4 platinum, 5 diamond, 6 special (one-off badges)
        public double Target, Progress;   // Progress stops at Target
        public bool IsTime;
        public string EarnedDay;          // null while locked
        public int Xp;
        public bool Earned { get { return EarnedDay != null; } }
        public string TierName { get { return Game.TierNames[Tier]; } }
        public double Fraction { get { return Target <= 0 ? 1 : Math.Max(0, Math.Min(1, Progress / Target)); } }
        public string ProgressText
        {
            get { return IsTime ? Game.Span(Progress) + " of " + Game.Span(Target) : Game.Num(Progress) + " of " + Game.Num(Target); }
        }
    }

    /// <summary>An app passing an hour milestone (10, 20, 50... hours in all), and the day it happened.</summary>
    public sealed class MilestoneHit { public string Exe, Name, Day; public int Hours; }

    public sealed class GameState
    {
        public long Xp, TodayXp;
        public int Level;
        public long LevelStart, NextLevel;    // total XP where this level began and where the next one begins
        public long TimeXp, QuestXp, BadgeXp, FocusXp, StreakXp;
        public List<Quest> Quests = new List<Quest>();
        public int Streak, BestStreak, Freezes, FreezesUsed, QuestsDone;
        public List<Badge> Badges = new List<Badge>();
        public List<MilestoneHit> Milestones = new List<MilestoneHit>();   // newest first
        public Dictionary<string, double> AppTotals = new Dictionary<string, double>(StringComparer.Ordinal);   // exe -> all-time seconds (for milestones)
        public Reward NextReward;             // the next thing a level unlocks, null past the last (CoreRewards.cs)
        public int FreezeMax = Game.FreezeBase;   // streak freezes you can hold (more at higher levels)

        public double LevelFraction { get { return NextLevel <= LevelStart ? 0 : Math.Max(0, Math.Min(1, (double)(Xp - LevelStart) / (NextLevel - LevelStart))); } }
        public long XpToNext { get { return Math.Max(0, NextLevel - Xp); } }
        /// <summary>Today's main quests done (the bonus quest isn't counted in "2 of 3").</summary>
        public int QuestsDoneToday { get { int n = 0; foreach (Quest q in Quests) if (q.Done && !q.Bonus) n++; return n; } }
        public int MainQuestCount { get { int n = 0; foreach (Quest q in Quests) if (!q.Bonus) n++; return n; } }
        /// <summary>Today's bonus quest (from level 30), or null.</summary>
        public Quest BonusQuest { get { foreach (Quest q in Quests) if (q.Bonus) return q; return null; } }
        /// <summary>A quest is done today (the bonus one counts too), so today keeps the streak going.</summary>
        public bool TodayCounts { get { foreach (Quest q in Quests) if (q.Done) return true; return false; } }
        public int BadgesEarned { get { int n = 0; foreach (Badge b in Badges) if (b.Earned) n++; return n; } }
    }

    /// <summary>The player card: who you are by your habits.</summary>
    public sealed class PlayerCard
    {
        public int Level; public long Xp;
        public string Title;              // e.g. "Seasoned Code Wizard"
        public string HabitTitle;         // the automatic part from your habits, e.g. "Code Wizard"
        public double TotalSeconds;
        public string TopApp, TopExe; public double TopAppSeconds;
        public int Streak, BestStreak, BadgesEarned, BadgesTotal;
        public string Since;              // first tracked day
        public List<Badge> Showcase = new List<Badge>();   // up to 3: best tier first, then newest
        public List<Badge> Recent = new List<Badge>();     // up to 3, newest first; empty when the showcase already has them all
        public DateTime Today;            // the day "Today" and "Yesterday" are told from
    }

    /// <summary>A level-up or a new badge, for the notification and the card in the window.</summary>
    public sealed class GameEvent
    {
        public string Kind, Title, Text;                     // Kind: level | badge
        public int Level, Tier, Xp;
        public string Name, Glyph;                           // a badge: "Marathon (Gold)" and its icon
        public string Art;                                   // its picture (Badge.Art), "many" for several at once
        public List<string> Details = new List<string>();    // more about a badge, most telling first (Game.BadgeEvent)
    }

    /// <summary>What one day looked like, as far as quests and achievements care.</summary>
    public sealed class DayFacts
    {
        public string Day;
        public double Total, Work, Games;
        public double Night, Early;        // seconds between midnight and 4 AM / between 5 and 7 AM
        public double MorningWork;         // Work from the day's start until noon
        public double Longest;             // longest unbroken stretch in one app
        public double WorkStretch;         // longest stretch of Work (gaps of up to 2 minutes bridged)
        public double FirstStart = -1;     // first activity, seconds after midnight; -1 = no timeline that day
        public bool HadBreak;              // 15+ minutes away between two stretches of use
        public int FocusDone, Sites;
        public double FocusMinutes, Keys;
        public Dictionary<string, double> Apps = new Dictionary<string, double>(StringComparer.Ordinal);
        public int AppsUsed { get { int n = 0; foreach (double v in Apps.Values) if (v >= 60) n++; return n; } }

        // ---- for the badges (see CoreBadges.cs)
        public DateTime Date;
        public int DayStartHour = 4;
        public double[] Hours = new double[24], WorkHours = new double[24], GameHours = new double[24];   // by clock hour
        public int FirstHour = -1, LastHour = -1;      // first / last clock hour with a minute of use, in the day's order
        public Dictionary<string, double> Cats = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, double> GameApps = new Dictionary<string, double>(StringComparer.Ordinal);   // games played, exe -> seconds
        public Dictionary<string, double> Kinds = new Dictionary<string, double>(StringComparer.Ordinal);      // "code", "music"... -> seconds
        public string TopApp; public double TopShare;
        public int Switches, Breaks10;                 // app changes; gaps of 10+ minutes
        public bool LunchBreak, QuickWork, At333, AtPi;
        public double FirstStretch, LongestGame, LastEnd = -1;
        public double Clicks, RightClicks, MiddleClicks, Scroll, MouseMm;
        public double Backspace, Tab, Enter, Shift, Esc, Space, F5;
        public int Letters;                            // different letters A-Z typed
        public List<string> SiteNames = new List<string>(), DocNames = new List<string>();
        public double Wiki;                            // seconds on Wikipedia
        public double FocusLongest;                    // minutes, longest finished session
        public int FocusFlawless;                      // finished sessions without a distraction
        public bool HasLimits, WithinLimits;
        public bool CloseShave, HalfLimits;            // stopped within 2 minutes of a limit / at half of every limit

        // more keys, from the per-key counts
        public double Ctrl, Alt, Win, Numpad, Arrows, PrintScreen, CapsLock, OddKeys, Insert;   // OddKeys: Scroll Lock and Pause
        public int FKeys, KeyKinds;                    // different F1-F12 keys / different keys pressed
        public double CornerClicks;                    // clicks in the four corner cells of the click map
        // more of the timeline
        public double[] EntHours = new double[24], VoiceHours = new double[24];   // Entertainment / voice chat, by clock hour
        public bool[] Minutes = new bool[1440];        // clock minutes with activity (from the timeline)
        public int MaxSwitchHour, Gaps5, ShortGames, TaskMgrOpens;   // most switches in a clock hour; 5-min gaps; game sessions under 15 min
        public double WorkGapMax;                      // longest time between two stretches of Work
        public bool Siesta, PowerNap, LanParty, Lurk;
        public bool FocusEarly, FocusMidnight, FocusFlow;
        // windows, websites and documents
        public Dictionary<string, double> Flags = new Dictionary<string, double>(StringComparer.Ordinal);   // title flags -> seconds (Extract.TitleFlags)
        public Dictionary<string, double> SiteTime = NoNames, DocTime = NoNames;   // every website / document of the day, with seconds
        public List<string> Browsers = new List<string>();   // browsers used 5+ minutes
        public int Editors;                            // code editors used 5+ minutes
        public double Spicy, SpicyGames;               // seconds of spicy content / of it in Games (CoreSpicy.cs, Service.AddSpicy)
        public List<string> SpicyNames;                // spicy apps and names with a minute ("app:exe", "site:Name"); null = none

        static readonly Dictionary<string, double> NoNames = new Dictionary<string, double>();
        public double Kind(string k) { double v; Kinds.TryGetValue(k, out v); return v; }
        public double IdleOn;                          // seconds the PC was on beyond the time you used it (the "on" stat)
        public double OtherScreen, Calls, BackSound;   // seconds: an app on another screen / in a call / sound behind another app (never more than Total)
        public double Flag(string k) { double v; Flags.TryGetValue(k, out v); return v; }
        public double App(string exe) { double v; Apps.TryGetValue(exe, out v); return v; }
        /// <summary>Active at this minute of the clock (from the timeline).</summary>
        public bool At(int hour, int minute) { return Minutes[(hour * 60 + minute) % 1440]; }
    }

    /// <summary>Your setup, for the badges about it (they aren't tied to a day of history).</summary>
    public sealed class GameEnv
    {
        public int Renamed, Categorized, Rules, Limits;
        public int Dressed, DayStart, BackupCopy, CardSaved, Paused, Looks, BackupDay, Exported;
    }

    /// <summary>The rules: XP, levels, quests, streaks and badges. All of it is worked out again from your
    /// history (see Service.GetGame), so it never drifts from the data and past days count too.</summary>
    public static partial class Game
    {
        public static readonly string[] TierNames = { "", "Bronze", "Silver", "Gold", "Platinum", "Diamond", "Master", "Legend", "Special" };
        public static readonly int[] TierXp = { 0, 25, 50, 100, 250, 500, 750, 1000, 50 };   // a bonus, not the main source of XP
        public const int SpecialTier = 8;
        public const int TopTier = 7;                  // legend: the highest a tiered badge goes
        /// <summary>How much a tier counts when ranking news or the card's showcase: a one-off ranks like gold.</summary>
        public static int TierWeight(int tier) { return tier == SpecialTier ? 3 : tier; }
        public const int AllQuestsBonus = 50;          // all three quests in a day
        public const int FocusXpPerMinute = 2;         // on top of the time itself, for finished focus sessions
        public const double StreakDaySeconds = 60;     // under a minute tracked = a day off: the streak waits
        public const int FreezeEvery = 7;              // how many you can hold: FreezeMaxFor(level), CoreRewards.cs
        public static readonly int[] StreakSteps = { 3, 7, 30, 100 };
        public static readonly int[] StreakBonus = { 50, 150, 750, 2500 };
        public const double GamerSeconds = 1800;       // 30+ minutes of games in the last 14 days brings the games quest
        public const double WorkGap = 120;             // short detours inside a stretch of Work

        /// <summary>Total XP needed to reach a level. Each level costs 50 XP more than the one before (100, 150, 200...).</summary>
        public static long XpForLevel(int level)
        {
            long n = Math.Max(0, level - 1);
            return 100 * n + 25 * n * (n - 1);
        }

        public static int LevelFor(long xp)
        {
            if (xp <= 0) return 1;
            // solve 25n^2 + 75n - xp = 0 for n = level - 1, then fix rounding
            int lv = 1 + (int)Math.Floor((-75 + Math.Sqrt(5625.0 + 100.0 * xp)) / 50);
            while (lv > 1 && XpForLevel(lv) > xp) lv--;
            while (XpForLevel(lv + 1) <= xp) lv++;
            return lv;
        }

        /// <summary>The word in front of the player title, by level.</summary>
        public static string Rank(int level)
        {
            return level < 5 ? "Rookie" : level < 15 ? "Rising" : level < 30 ? "Seasoned" : level < 50 ? "Veteran" : level < 80 ? "Elite" : "Legendary";
        }

        /// <summary>Flame size and colour step for a streak: 0 none, 1 (1-2 days), 2 (3+), 3 (7+, gold), 4 (30+, blue), 5 (100+, purple).</summary>
        public static int FlameTier(int streak)
        {
            return streak >= 100 ? 5 : streak >= 30 ? 4 : streak >= 7 ? 3 : streak >= 3 ? 2 : streak >= 1 ? 1 : 0;
        }

        public static string Num(double v) { return ((long)Math.Floor(v + 1e-9)).ToString("N0", CultureInfo.CurrentCulture); }

        /// <summary>A duration for progress text: "239h" past 10 hours, "4h" on the hour, else "1h 12m" / "45m".</summary>
        public static string Span(double seconds)
        {
            if (seconds >= 36000) return Num(seconds / 3600) + "h";
            long s = (long)Math.Round(seconds);
            if (s >= 3600 && s % 3600 < 60) return (s / 3600) + "h";
            return Fmt.Dur(seconds);
        }

        internal static string Hours(double seconds) { double h = seconds / 3600; return Num(h) + (h == 1 ? " hour" : " hours"); }
        internal static string Times(double n, string what) { return Num(n) + " " + what + (n == 1 ? "" : "s"); }

        // ------------------------------------------------------------ quests
        sealed class QuestDef
        {
            readonly string _id, _text, _short; readonly double _target; readonly bool _time; readonly int _xp; readonly Func<DayFacts, double> _measure;
            public QuestDef(string id, string text, string brief, double target, bool time, int xp, Func<DayFacts, double> measure)
            {
                _id = id; _text = text; _short = brief; _target = target; _time = time; _xp = xp; _measure = measure;
            }
            public string Id { get { return _id; } }
            public Quest Make(DayFacts f)
            {
                return new Quest { Id = _id, Text = _text, Short = _short, Target = _target, IsTime = _time, Xp = _xp, Progress = Math.Max(0, _measure(f)) };
            }
        }

        static readonly QuestDef[] WorkQuests =
        {
            new QuestDef("work2h", "Work for 2 hours", "2 hours of Work", 7200, true, 50, f => f.Work),
            new QuestDef("deep45", "Work 45 minutes without a break", "45m Work, no break", 2700, true, 50, f => f.WorkStretch),
            new QuestDef("morning", "Do 1 hour of Work before noon", "1h Work before noon", 3600, true, 50, f => f.MorningWork),
            new QuestDef("work3h", "Work for 3 hours", "3 hours of Work", 10800, true, 75, f => f.Work),
        };
        static readonly QuestDef GamesQuest = new QuestDef("games1h", "Play games for over an hour", "1 hour of games", 3600, true, 50, f => f.Games);
        static readonly QuestDef AppsQuest = new QuestDef("apps5", "Use 5 different apps", "5 different apps", 5, false, 50, f => f.AppsUsed);
        static readonly QuestDef SitesQuest = new QuestDef("sites5", "Visit 5 different websites", "5 different websites", 5, false, 50, f => f.Sites);
        static readonly QuestDef FocusQuest = new QuestDef("focus", "Finish a focus session", "1 focus session", 1, false, 75, f => f.FocusDone);
        static readonly QuestDef EarlyQuest = new QuestDef("early", "Get going before 10 AM", "Start before 10 AM", 1, false, 50, f => f.FirstStart >= 0 && f.FirstStart < 10 * 3600 ? 1 : 0);
        static readonly QuestDef BreakQuest = new QuestDef("break", "Take a 15-minute break", "15-minute break", 1, false, 50, f => f.HadBreak ? 1 : 0);
        static readonly QuestDef KeysQuest = new QuestDef("keys", "Type 2,000 keys", "Type 2,000 keys", 2000, false, 50, f => f.Keys);

        /// <summary>A day's three quests: one Work quest, one for play or variety (games for gamers on most days),
        /// and one habit. Picked from the date, so they stay put all day and past days can be checked.</summary>
        public static List<Quest> QuestsFor(DayFacts f, bool gamer, bool sites, bool keys, bool bonus)
        {
            List<Quest> list = QuestsFor(f, gamer, sites, keys);
            if (!bonus) return list;
            // the optional fourth quest (a level-30 perk): a habit or variety quest not already picked today
            var pool = new List<QuestDef> { AppsQuest, FocusQuest, EarlyQuest, BreakQuest };
            if (sites) pool.Add(SitesQuest);
            if (keys) pool.Add(KeysQuest);
            pool.RemoveAll(d => list.Exists(q => q.Id == d.Id));
            if (pool.Count == 0) return list;
            Quest b = pool[(int)(Hash(f.Day + "|bonus") % (uint)pool.Count)].Make(f);
            b.Bonus = true;
            b.Xp = BonusQuestXp;
            list.Add(b);
            return list;
        }

        public static List<Quest> QuestsFor(DayFacts f, bool gamer, bool sites, bool keys)
        {
            var list = new List<Quest>();
            list.Add(WorkQuests[Hash(f.Day + "|work") % (uint)WorkQuests.Length].Make(f));
            var variety = new List<QuestDef> { AppsQuest };
            if (sites) variety.Add(SitesQuest);
            uint p = Hash(f.Day + "|play");
            list.Add(gamer && p % 3 != 0 ? GamesQuest.Make(f) : variety[(int)(p / 3 % (uint)variety.Count)].Make(f));
            var habits = new List<QuestDef> { FocusQuest, EarlyQuest, BreakQuest };
            if (keys) habits.Add(KeysQuest);
            list.Add(habits[(int)(Hash(f.Day + "|habit") % (uint)habits.Count)].Make(f));
            return list;
        }

        /// <summary>A stable hash (string.GetHashCode may differ between runs): FNV-1a with a final mix.</summary>
        public static uint Hash(string s)
        {
            uint h = 2166136261;
            foreach (char c in s) { h ^= c; h *= 16777619; }
            h ^= h >> 16; h *= 0x85ebca6b; h ^= h >> 13; h *= 0xc2b2ae35; h ^= h >> 16;
            return h;
        }

    }

    /// <summary>XP, levels, quests, streaks, badges and the player card.</summary>
    public sealed partial class Service
    {
        // ------------------------------------------------------------ notifications
        /// <summary>Level-ups and badges since the last call. The first time, everything already earned from your
        /// history is remembered quietly, so there's no flood of old news.</summary>
        static int Rank(GameEvent e) { return Game.TierWeight(e.Tier); }

        public List<GameEvent> NewGameEvents()
        {
            GameState g = GetGame();
            bool seeded = _store.GetSettings().GameLevel > 0;
            var events = new List<GameEvent>();
            string today = Fmt.Iso(Today);
            foreach (Badge b in g.Badges)
            {
                if (!b.Earned) continue;
                string key = "badge|" + b.Id;
                if (_store.HasMilestone(key)) continue;
                _store.AddMilestone(key);
                // only today's are news: badges your history already earned (e.g. ones added in an update) unlock quietly
                if (seeded && b.EarnedDay == today)
                    events.Add(Game.BadgeEvent(b, g.Badges));
            }
            events.Sort((a, b) => Rank(b).CompareTo(Rank(a)));   // the biggest news first
            if (events.Count > 3) events = new List<GameEvent> { Game.BadgesEvent(events, g.Badges) };   // a big day: one notification, not a pile
            int seen = _store.GetSettings().GameLevel;
            if (g.Level > seen)
            {
                int lv = g.Level;
                _store.EditSettings(x => x.GameLevel = lv);
                if (seeded)
                {
                    List<Reward> got = Game.RewardsBetween(seen, lv);
                    string unlocked = got.Count > 0 ? "Unlocked: " + Game.RewardList(got, 2) + ". " : "";
                    events.Insert(0, new GameEvent { Kind = "level", Level = lv, Title = "Level up! You're level " + lv, Text = unlocked + Game.Num(g.XpToNext) + " XP to level " + (lv + 1) + "." });
                }
            }
            return events;
        }

        // ------------------------------------------------------------ player card
        static readonly HashSet<string> CodeApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "code.exe", "cursor.exe", "devenv.exe", "idea64.exe", "pycharm64.exe", "rider64.exe", "webstorm64.exe", "clion64.exe", "goland64.exe",
            "studio64.exe", "eclipse.exe", "sublime_text.exe", "notepad++.exe", "zed.exe", "nvim.exe", "vim.exe", "windowsterminal.exe", "wt.exe",
            "cmd.exe", "powershell.exe", "pwsh.exe"
        };
        static readonly HashSet<string> WriteApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "winword.exe", "notepad.exe", "obsidian.exe", "notion.exe", "onenote.exe", "scrivener.exe" };
        static readonly HashSet<string> ArtApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "figma.exe", "photoshop.exe", "illustrator.exe", "blender.exe", "gimp-2.10.exe", "inkscape.exe", "afterfx.exe", "premiere.exe",
            "resolve.exe", "krita.exe", "clipstudiopaint.exe"
        };

        /// <summary>The player card: level, a title from the last 30 days' habits, all-time hours, top app, the best badges
        /// and the newest.</summary>
        public PlayerCard GetPlayerCard(GameState g)
        {
            _tracker.Commit();
            var meta = _store.GetApps();
            DateTime today = Today;
            var card = new PlayerCard { Level = g.Level, Xp = g.Xp, Streak = g.Streak, BestStreak = g.BestStreak, BadgesTotal = g.Badges.Count, Since = _store.FirstDay(), Today = today };
            var allApps = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (UsageRow r in _store.Rows(null, Fmt.Iso(today)))
            {
                AppInfo a;
                if (meta.TryGetValue(r.Exe, out a) && a.Ignored) continue;
                card.TotalSeconds += r.Seconds;
                double c; allApps.TryGetValue(r.Exe, out c); allApps[r.Exe] = c + r.Seconds;
            }
            foreach (var kv in allApps)
                if (kv.Value > card.TopAppSeconds) { card.TopAppSeconds = kv.Value; card.TopExe = kv.Key; }
            if (card.TopExe != null) card.TopApp = AppName(meta, card.TopExe);
            card.HabitTitle = HabitTitle(meta, Fmt.Iso(today.AddDays(-29)), Fmt.Iso(today));
            string word = Game.TitleWord(GetLook(g).Title);   // a title reward you chose, else the one your habits give
            card.Title = Game.Rank(g.Level) + " " + (word ?? card.HabitTitle);

            var earned = g.Badges.FindAll(b => b.Earned);
            earned.Sort((a, b) => a.Tier != b.Tier ? Game.TierWeight(b.Tier).CompareTo(Game.TierWeight(a.Tier)) : string.CompareOrdinal(b.EarnedDay, a.EarnedDay));
            var families = new HashSet<string>();
            foreach (Badge b in earned)
            {
                if (card.Showcase.Count >= 3) break;
                if (families.Add(b.Family)) card.Showcase.Add(b);   // one per family: the best tier
            }
            card.BadgesEarned = earned.Count;
            List<Badge> recent = Game.RecentBadges(g.Badges, 3);
            if (recent.Exists(b => !card.Showcase.Contains(b))) card.Recent = recent;   // the first few badges would only show twice
            return card;
        }

        /// <summary>"Code Wizard", "Gamer", "All-Rounder"... from where the time went in a day range.</summary>
        string HabitTitle(Dictionary<string, AppInfo> meta, string start, string end)
        {
            var cats = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var work = new Dictionary<string, double>(StringComparer.Ordinal);
            double total = 0;
            foreach (UsageRow r in _store.Rows(start, end))
            {
                AppInfo a;
                if (meta.TryGetValue(r.Exe, out a) && a.Ignored) continue;
                string cat = RowCategory(meta, r);
                total += r.Seconds;
                double c; cats.TryGetValue(cat, out c); cats[cat] = c + r.Seconds;
                if (IsCat(cat, "Work")) { work.TryGetValue(r.Exe, out c); work[r.Exe] = c + r.Seconds; }
            }
            if (total < 3600) return "Newcomer";
            string top = null; double best = 0; int big = 0;
            foreach (var kv in cats)
            {
                if (kv.Value >= total * 0.15) big++;
                if (IsCat(kv.Key, "System") || IsCat(kv.Key, "Other")) continue;
                if (kv.Value > best) { best = kv.Value; top = kv.Key; }
            }
            if (top == null) return "Tinkerer";
            if (best < total * 0.4 && big >= 3) return "All-Rounder";
            if (IsCat(top, "Work"))
            {
                double code = 0, write = 0, art = 0;
                foreach (var kv in work)
                {
                    if (CodeApps.Contains(kv.Key)) code += kv.Value;
                    else if (WriteApps.Contains(kv.Key)) write += kv.Value;
                    else if (ArtApps.Contains(kv.Key)) art += kv.Value;
                }
                if (string.Equals(TopKey(work), "excel.exe", StringComparison.OrdinalIgnoreCase)) return "Spreadsheet Sage";
                double most = Math.Max(code, Math.Max(write, art));
                if (most < best * 0.3) return "Workhorse";
                return most == code ? "Code Wizard" : most == write ? "Wordsmith" : "Pixel Artist";
            }
            if (IsCat(top, "Games")) return "Gamer";
            if (IsCat(top, "Browsing")) return "Web Surfer";
            if (IsCat(top, "Social")) return "Social Butterfly";
            if (IsCat(top, "Entertainment")) return "Media Buff";
            return "Tinkerer";
        }

        static string TopKey(Dictionary<string, double> d)
        {
            string top = null; double best = -1;
            foreach (var kv in d) if (kv.Value > best) { best = kv.Value; top = kv.Key; }
            return top;
        }

        // ------------------------------------------------------------ app milestones
        /// <summary>An app's all-time total and the hour milestones on either side of it (prev 0 = none yet; next 0 = all passed).</summary>
        public double AppMilestone(string exe, out int prevHours, out int nextHours)
        {
            _tracker.Commit();
            double total = 0;
            foreach (DayTotal d in _store.AppDays(exe, null, null)) total += d.Seconds;
            MilestoneAround(total, out prevHours, out nextHours);
            return total;
        }

        /// <summary>The hour milestones on either side of an all-time total (prev 0 = none yet; next 0 = all passed).</summary>
        public static void MilestoneAround(double total, out int prevHours, out int nextHours)
        {
            prevHours = 0; nextHours = 0;
            foreach (int h in MilestoneHours)
            {
                if (total >= h * 3600.0) prevHours = h;
                else { nextHours = h; break; }
            }
        }

        /// <summary>Medal tier for an app's all-time hours: 10h bronze, 20h silver, 50h gold, 100h platinum, 200h diamond.</summary>
        public static readonly int[] MedalHours = { 10, 20, 50, 100, 200 };

        public static int MilestoneTier(double hours)
        {
            int t = 0;
            for (int i = 0; i < MedalHours.Length; i++) if (hours >= MedalHours[i]) t = i + 1;
            return t;
        }

        // ------------------------------------------------------------ celebrations setting
        public bool Celebrate { get { return _store.GetSettings().Celebrate; } }

        public void SetCelebrate(bool on)
        {
            _store.EditSettings(s => s.Celebrate = on);
            _store.Save();
        }
    }
}
