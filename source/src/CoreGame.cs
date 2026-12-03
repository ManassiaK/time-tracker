using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    /// <summary>One of today's three quests.</summary>
    public sealed class Quest
    {
        public string Id, Text;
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
    }

    public sealed class GameEvent { public string Kind, Title, Text; public int Level, Tier; }   // Kind: level | badge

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

        static readonly Dictionary<string, double> NoNames = new Dictionary<string, double>();
        public double Kind(string k) { double v; Kinds.TryGetValue(k, out v); return v; }
        public double Flag(string k) { double v; Flags.TryGetValue(k, out v); return v; }
        public double App(string exe) { double v; Apps.TryGetValue(exe, out v); return v; }
        /// <summary>Active at this minute of the clock (from the timeline).</summary>
        public bool At(int hour, int minute) { return Minutes[(hour * 60 + minute) % 1440]; }
    }

    /// <summary>Your setup, for the badges about it (they aren't tied to a day of history).</summary>
    public sealed class GameEnv
    {
        public int Renamed, Categorized, Rules, Limits;
        public int Dressed, DayStart, BackupCopy, CardSaved, Paused, Looks, BackupDay;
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
            readonly string _id, _text; readonly double _target; readonly bool _time; readonly int _xp; readonly Func<DayFacts, double> _measure;
            public QuestDef(string id, string text, double target, bool time, int xp, Func<DayFacts, double> measure)
            {
                _id = id; _text = text; _target = target; _time = time; _xp = xp; _measure = measure;
            }
            public string Id { get { return _id; } }
            public Quest Make(DayFacts f)
            {
                return new Quest { Id = _id, Text = _text, Target = _target, IsTime = _time, Xp = _xp, Progress = Math.Max(0, _measure(f)) };
            }
        }

        static readonly QuestDef[] WorkQuests =
        {
            new QuestDef("work2h", "Work for 2 hours", 7200, true, 50, f => f.Work),
            new QuestDef("deep45", "Work 45 minutes without a break", 2700, true, 50, f => f.WorkStretch),
            new QuestDef("morning", "Do 1 hour of Work before noon", 3600, true, 50, f => f.MorningWork),
            new QuestDef("work3h", "Work for 3 hours", 10800, true, 75, f => f.Work),
        };
        static readonly QuestDef GamesQuest = new QuestDef("games1h", "Play games for over an hour", 3600, true, 50, f => f.Games);
        static readonly QuestDef AppsQuest = new QuestDef("apps5", "Use 5 different apps", 5, false, 50, f => f.AppsUsed);
        static readonly QuestDef SitesQuest = new QuestDef("sites5", "Visit 5 different websites", 5, false, 50, f => f.Sites);
        static readonly QuestDef FocusQuest = new QuestDef("focus", "Finish a focus session", 1, false, 75, f => f.FocusDone);
        static readonly QuestDef EarlyQuest = new QuestDef("early", "Get going before 10 AM", 1, false, 50, f => f.FirstStart >= 0 && f.FirstStart < 10 * 3600 ? 1 : 0);
        static readonly QuestDef BreakQuest = new QuestDef("break", "Take a 15-minute break", 1, false, 50, f => f.HadBreak ? 1 : 0);
        static readonly QuestDef KeysQuest = new QuestDef("keys", "Type 2,000 keys", 2000, false, 50, f => f.Keys);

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

    /// <summary>The running totals while history is replayed one day at a time. The badge counters live in
    /// CoreBadges.cs (the other half of this class).</summary>
    internal sealed partial class GameRun
    {
        public long TimeXp, QuestXp, BadgeXp, FocusXp, StreakXp;
        public double TotalSecs, WorkSecs, GamesSecs, Marathon, Keys;
        public int Days, Nights, Mornings, AppsCount, FocusCount, QuestCount;
        public int Run, Best, Freezes, FreezesUsed;
        public int DayLevel = 1;   // the level at the start of the last day applied (perks follow it)
        public Dictionary<string, double> AppSecs = new Dictionary<string, double>(StringComparer.Ordinal);
        public List<MilestoneHit> Hits = new List<MilestoneHit>();
        public Dictionary<string, string> Earned = new Dictionary<string, string>(StringComparer.Ordinal);   // badge id -> day
        public int[] FamTiers = new int[Game.Families.Length];   // tiers earned per family (Game.Families order)
        public double[] GamesWindow = new double[14];
        public int GamesPos;
        public List<Quest> Quests = new List<Quest>();   // the last day's

        public long Xp { get { return TimeXp + QuestXp + BadgeXp + FocusXp + StreakXp; } }

        public GameRun Clone()
        {
            var c = (GameRun)MemberwiseClone();
            c.AppSecs = new Dictionary<string, double>(AppSecs, StringComparer.Ordinal);
            c.Hits = new List<MilestoneHit>(Hits);
            c.Earned = new Dictionary<string, string>(Earned, StringComparer.Ordinal);
            c.FamTiers = (int[])FamTiers.Clone();
            c.GamesWindow = (double[])GamesWindow.Clone();
            c.Quests = new List<Quest>(Quests);
            CloneBadgeState(c);
            return c;
        }

        /// <summary>Add one day. Today (still going) never breaks the streak or uses a freeze.</summary>
        public void Apply(DayFacts f, bool today, bool sites, bool keys)
        {
            // the level at the start of the day decides the perks (CoreRewards.cs), so a day stays the same all day
            // and its own XP can't change its own rules
            DayLevel = Game.LevelFor(Xp);
            BeginDay(f);
            TimeXp += (long)(f.Total / 60) + (long)(f.Work / 60);   // a point a minute, Work counts twice
            FocusXp += Game.FocusXpPerMinute * (long)f.FocusMinutes;

            double recentGames = 0;
            foreach (double g in GamesWindow) recentGames += g;
            Quests = Game.QuestsFor(f, recentGames >= Game.GamerSeconds, sites, keys, DayLevel >= Game.BonusQuestLevel);
            int done = 0, mainDone = 0, mainCount = 0;
            foreach (Quest q in Quests)
            {
                if (!q.Bonus) mainCount++;
                if (!q.Done) continue;
                done++; QuestXp += q.Xp;
                if (!q.Bonus) mainDone++;
            }
            if (mainDone == mainCount) QuestXp += Game.AllQuestsBonus;   // the bonus quest is never needed for this
            QuestCount += done;

            int runBefore = Run;
            bool froze = false;
            if (done > 0)   // any quest keeps the streak, the bonus one too
            {
                Run++;
                if (Run % Game.FreezeEvery == 0 && Freezes < Game.FreezeMaxFor(DayLevel)) Freezes++;
                int step = Array.IndexOf(Game.StreakSteps, Run);
                if (step >= 0) StreakXp += Game.StreakBonus[step];
            }
            else if (!today)
            {
                if (Run > 0 && Freezes > 0) { Freezes--; FreezesUsed++; froze = true; }   // a freeze covers the missed day
                else Run = 0;
            }
            Best = Math.Max(Best, Run);

            TotalSecs += f.Total; WorkSecs += f.Work; GamesSecs += f.Games; Keys += f.Keys;
            if (f.Total >= 60) Days++;
            if (f.Longest > Marathon) Marathon = f.Longest;
            if (f.Night >= 1800) Nights++;
            if (f.Early >= 1800) Mornings++;
            FocusCount += f.FocusDone;
            foreach (var kv in f.Apps)
            {
                double before;
                AppSecs.TryGetValue(kv.Key, out before);
                double after = before + kv.Value;
                AppSecs[kv.Key] = after;
                if (before < 300 && after >= 300) AppsCount++;
                if (before < 60 && after >= 60) AppsMinute++;
                if (before < 3600 && after >= 3600) AppsHour++;
                if (before < 50 * 3600.0 && after >= 50 * 3600.0) Inc("rings");   // a gold ring in the app list
                Hi("appmax", after);
                foreach (int h in Service.MilestoneHours)
                    if (before < h * 3600.0 && after >= h * 3600.0) Hits.Add(new MilestoneHit { Exe = kv.Key, Hours = h, Day = f.Day });
            }

            LastDate = f.Date;
            Track(f, today, done, runBefore, froze);

            // badges about badges (Grand Slam...) go second, so they see what this day earned
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < Game.Families.Length; i++)
                {
                    Game.Family fam = Game.Families[i];
                    if (fam.Meta != (pass == 1)) continue;
                    if (fam.Env && (!today || Env == null)) continue;   // about your setup: checked on today only
                    int t = FamTiers[i];   // tiers are earned in order, so the earned ones are always the first few
                    if (t >= fam.Tiers.Length) continue;
                    double m = fam.Metric(this);
                    for (; t < fam.Tiers.Length && m >= fam.Tiers[t]; t++)
                    {
                        Earned[fam.Id + "|" + (t + 1)] = f.Day;
                        BadgeXp += Game.TierXp[fam.TierOf(t)];
                        Counted(fam, t);
                    }
                    FamTiers[i] = t;
                }

            GamesWindow[GamesPos] = f.Games;
            GamesPos = (GamesPos + 1) % GamesWindow.Length;
        }

        public GameState ToState(Func<string, string> appName, long xpBeforeToday, bool showTypist)
        {
            var g = new GameState
            {
                Xp = Xp, TodayXp = Math.Max(0, Xp - xpBeforeToday),
                TimeXp = TimeXp, QuestXp = QuestXp, BadgeXp = BadgeXp, FocusXp = FocusXp, StreakXp = StreakXp,
                Streak = Run, BestStreak = Best, Freezes = Freezes, FreezesUsed = FreezesUsed, QuestsDone = QuestCount,
                Quests = new List<Quest>(Quests),
                AppTotals = AppSecs   // this run is a fresh clone per GetGame call, so no copy is needed
            };
            g.Level = Game.LevelFor(g.Xp);
            g.LevelStart = Game.XpForLevel(g.Level);
            g.NextLevel = Game.XpForLevel(g.Level + 1);
            g.NextReward = Game.NextReward(g.Level);
            g.FreezeMax = Game.FreezeMaxFor(DayLevel);
            foreach (Game.Family fam in Game.Families)
            {
                if (fam.Input && !showTypist && Keys <= 0) continue;   // key counting is off and never was on
                if (fam.Hidden != null && !Earned.ContainsKey(fam.Id + "|1") && fam.Hidden(this)) continue;   // can't be earned here (or any more)
                double m = fam.Env && Env == null ? 0 : fam.Metric(this);
                for (int t = 0; t < fam.Tiers.Length; t++)
                {
                    string id = fam.Id + "|" + (t + 1), day;
                    Earned.TryGetValue(id, out day);
                    int tier = fam.TierOf(t);
                    var b = new Badge
                    {
                        Id = id, Family = fam.Id, Name = fam.Name, Glyph = fam.Glyph, Text = fam.Describe(fam.Tiers[t]),
                        Section = fam.Section, Secret = fam.Secret, NoDate = fam.Env, Input = fam.Input,
                        Tier = tier, Target = fam.Tiers[t], Progress = Math.Max(0, Math.Min(m, fam.Tiers[t])), IsTime = fam.IsTime,
                        EarnedDay = day, Xp = Game.TierXp[tier]
                    };
                    if (day == null && fam.Decoy != null)
                    {
                        // a prank: until it's earned, the card shows a made-up goal (Game.Family.Decoy)
                        b.Name = fam.Decoy[0]; b.Glyph = fam.Decoy[1]; b.Text = fam.Decoy[2];
                        b.IsTime = true; b.Target = Game.DecoyTarget; b.Progress = Math.Min(Get("bigday"), b.Target - 60);
                    }
                    g.Badges.Add(b);
                }
            }
            for (int i = Hits.Count - 1; i >= 0; i--)
                g.Milestones.Add(new MilestoneHit { Exe = Hits[i].Exe, Hours = Hits[i].Hours, Day = Hits[i].Day, Name = appName(Hits[i].Exe) });
            return g;
        }
    }

    /// <summary>XP, levels, quests, streaks, badges and the player card.</summary>
    public sealed partial class Service
    {
        readonly object _gameLock = new object();
        string _gameKey;          // the settings the cache was replayed with
        int _gameEpoch;           // the store's epoch when it was
        GameRun _gamePast;        // everything up to yesterday
        DateTime _gameThrough;    // the last day in _gamePast (DateTime.MinValue = none)
        // the run as it stood at the start of each month's first day (and the first day), to resume a replay from
        readonly SortedList<DateTime, GameRun> _gameMarks = new SortedList<DateTime, GameRun>();

        /// <summary>For tests: how many days the last GetGame replayed (0 = the cache was current).</summary>
        public int GameDaysReplayed { get; private set; }

        /// <summary>The game as of now. Past days are replayed only when the day or the data changes, so this is
        /// cheap enough for the 2-second refresh: only today is worked out each time. A new day adds just yesterday,
        /// and a change to a past day replays from the start of that day's month (or everything, for a change that
        /// can reach any day, like a category).</summary>
        public GameState GetGame()
        {
            _tracker.Commit();
            DateTime today = Today;
            Settings s = _store.GetSettings();
            var meta = _store.GetApps();
            string key = s.TrackSites + "|" + s.InputStats + "|" + s.DayStartHour;
            GameRun past;
            lock (_gameLock)
            {
                int epoch = _store.Epoch;   // read before the data: a change made meanwhile is caught next time
                GameDaysReplayed = 0;
                if (_gamePast == null || key != _gameKey || !Resume(today, epoch, meta, s)) FullReplay(today, meta, s);
                _gameKey = key; _gameEpoch = epoch;
                past = _gamePast;
            }
            GameRun run = past.Clone();
            run.Env = Env(meta, s);
            string d = Fmt.Iso(today);
            run.Apply(Facts(d, _store.Rows(d, d), meta, s, Sources(d, d, s)), true, s.TrackSites, s.InputStats);
            return run.ToState(exe => AppName(meta, exe), past.Xp, s.InputStats);
        }

        GameEnv Env(Dictionary<string, AppInfo> meta, Settings s)
        {
            var e = new GameEnv { Rules = _store.GetRules().Count, Limits = _store.GetLimits().Count };
            int chosen = Set1(s.GameColor) + Set1(s.GameFrame) + Set1(s.GameConfetti) + Set1(s.GameTitle);
            e.Looks = Math.Max(_store.CountMilestones("look|"), chosen);   // looks tried (SetLook remembers each)
            e.Dressed = Set1(s.GameColor) + Set1(s.GameFrame) > 0 || _store.CountMilestones("look|color|") + _store.CountMilestones("look|frame|") > 0 ? 1 : 0;
            e.DayStart = s.DayStartHour != 4 ? 1 : 0;
            e.BackupCopy = Set1(s.BackupCopy);
            e.CardSaved = _store.HasMilestone("flag|card") ? 1 : 0;
            e.Paused = _tracker.Paused || _store.HasMilestone("flag|paused") ? 1 : 0;
            e.BackupDay = _store.HasMilestone("flag|backupday") ? 1 : 0;
            foreach (AppInfo a in meta.Values)
            {
                if (!string.IsNullOrEmpty(a.CustomName)) e.Renamed++;
                if (!string.IsNullOrEmpty(a.Category)) e.Categorized++;
            }
            return e;
        }

        static int Set1(string v) { return string.IsNullOrEmpty(v) ? 0 : 1; }

        /// <summary>What one day looked like to the quests and badges.</summary>
        public DayFacts GetDayFacts(string day)
        {
            _tracker.Commit();
            Settings s = _store.GetSettings();
            return Facts(day, _store.Rows(day, day), _store.GetApps(), s, Sources(day, day, s));
        }

        /// <summary>The first day to replay from, or MinValue when there is nothing before today.</summary>
        DateTime FirstGameDay(DateTime today)
        {
            string first = _store.FirstDay();
            DateTime d0;
            if (first == null || !Fmt.TryParseDay(first, out d0) || d0 >= today) return DateTime.MinValue;
            if (d0 < today.AddYears(-30)) d0 = today.AddYears(-30);   // a bogus date in a file shouldn't mean a million-day loop
            return d0;
        }

        void FullReplay(DateTime today, Dictionary<string, AppInfo> meta, Settings s)
        {
            _gameMarks.Clear();
            var run = new GameRun();
            DateTime d0 = FirstGameDay(today);
            _gamePast = run; _gameThrough = DateTime.MinValue;
            if (d0 == DateTime.MinValue) return;
            run.FirstDay = d0;
            ReplayDays(run, d0, today, meta, s);
        }

        /// <summary>Brings the cache up to yesterday from the latest month mark before anything changed. False when
        /// it can't (a change that can reach every day, or one before the first mark): then everything is replayed.</summary>
        bool Resume(DateTime today, int epoch, Dictionary<string, AppInfo> meta, Settings s)
        {
            DateTime d0 = FirstGameDay(today);
            if (d0 == DateTime.MinValue || _gamePast.FirstDay != d0 || today <= _gameThrough) return false;
            DateTime next = _gameThrough == DateTime.MinValue ? d0 : _gameThrough.AddDays(1);   // the first day not in the cache
            string changed = epoch == _gameEpoch ? null : _store.EarliestChangeSince(_gameEpoch);
            DateTime from = next;
            if (changed != null)
            {
                DateTime c;
                if (!Fmt.TryParseDay(changed, out c)) return false;   // "" = any day
                if (c < from) from = c;
            }
            if (from == next && from >= today) return true;           // nothing new and no change in the past
            GameRun run;
            if (from == next && _gameThrough != DateTime.MinValue) run = _gamePast.Clone();   // just the new days: carry on (a copy: a caller may be cloning the old one)
            else
            {
                int i = _gameMarks.Count - 1;
                while (i >= 0 && _gameMarks.Keys[i] > from) i--;
                if (i < 0) return false;
                from = _gameMarks.Keys[i];
                run = _gameMarks.Values[i].Clone();
                while (_gameMarks.Count > i + 1) _gameMarks.RemoveAt(_gameMarks.Count - 1);
                _gameMarks.RemoveAt(i);   // ReplayDays sets it again (the same state)
            }
            _gamePast = run;
            ReplayDays(run, from, today, meta, s);
            return true;
        }

        /// <summary>Applies the days from <paramref name="from"/> to yesterday, leaving a mark at each month's start.</summary>
        void ReplayDays(GameRun run, DateTime from, DateTime today, Dictionary<string, AppInfo> meta, Settings s)
        {
            if (from >= today) return;
            string first = Fmt.Iso(from), last = Fmt.Iso(today.AddDays(-1));
            var rows = new Dictionary<string, List<UsageRow>>(StringComparer.Ordinal);
            foreach (UsageRow r in _store.Rows(first, last))
            {
                List<UsageRow> list;
                if (!rows.TryGetValue(r.Day, out list)) { list = new List<UsageRow>(); rows[r.Day] = list; }
                list.Add(r);
            }
            DaySources src = Sources(first, last, s);
            var none = new List<UsageRow>();
            for (DateTime d = from; d < today; d = d.AddDays(1))
            {
                if (d.Day == 1 || d == run.FirstDay) _gameMarks[d] = run.Clone();
                string k = Fmt.Iso(d);
                List<UsageRow> dayRows;
                run.Apply(Facts(k, rows.TryGetValue(k, out dayRows) ? dayRows : none, meta, s, src), false, s.TrackSites, s.InputStats);
                GameDaysReplayed++;
            }
            _gameThrough = today.AddDays(-1);
        }

        /// <summary>The per-day extras for a range of days: input counts, websites, documents, focus sessions, limits.</summary>
        sealed class DaySources
        {
            public Dictionary<string, DayFacts> Input = new Dictionary<string, DayFacts>(StringComparer.Ordinal);   // only the input fields are set
            public Dictionary<string, Dictionary<string, double>> Sites, Docs, Flags;
            public Dictionary<string, List<FocusRecord>> Focus;
            public Dictionary<string, double> Limits;
        }

        DaySources Sources(string from, string to, Settings s)
        {
            return new DaySources
            {
                Input = InputByDay(from, to), Sites = NamesByDay(from, to, "site"), Docs = NamesByDay(from, to, "doc"), Flags = NamesByDay(from, to, "tf"),
                Focus = FocusByDay(s.DayStartHour), Limits = _store.GetLimits()
            };
        }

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

        static readonly string[] BuiltInCats = { "Work", "Games", "Browsing", "Social", "Entertainment", "System", "Other" };

        DayFacts Facts(string day, List<UsageRow> rows, Dictionary<string, AppInfo> meta, Settings s, DaySources src)
        {
            var f = new DayFacts { Day = day, DayStartHour = s.DayStartHour };
            Fmt.TryParseDay(day, out f.Date);
            DayFacts inp;
            if (src.Input.TryGetValue(day, out inp))
            {
                f.Keys = inp.Keys; f.Clicks = inp.Clicks; f.RightClicks = inp.RightClicks; f.MiddleClicks = inp.MiddleClicks;
                f.Scroll = inp.Scroll; f.MouseMm = inp.MouseMm; f.Backspace = inp.Backspace; f.Tab = inp.Tab; f.Enter = inp.Enter;
                f.Shift = inp.Shift; f.Esc = inp.Esc; f.Space = inp.Space; f.F5 = inp.F5; f.Letters = inp.Letters;
                f.Ctrl = inp.Ctrl; f.Alt = inp.Alt; f.Win = inp.Win; f.Numpad = inp.Numpad; f.Arrows = inp.Arrows; f.PrintScreen = inp.PrintScreen;
                f.CapsLock = inp.CapsLock; f.OddKeys = inp.OddKeys; f.Insert = inp.Insert; f.FKeys = inp.FKeys; f.KeyKinds = inp.KeyKinds;
                f.CornerClicks = inp.CornerClicks;
            }
            Dictionary<string, double> names;
            if (src.Sites.TryGetValue(day, out names))
            {
                f.SiteTime = names;
                foreach (var kv in names)
                {
                    if (kv.Value >= 60) { f.Sites++; f.SiteNames.Add(kv.Key); }
                    if (kv.Key.IndexOf("wikipedia", StringComparison.OrdinalIgnoreCase) >= 0) f.Wiki += kv.Value;
                    string kind = SiteKind(kv.Key);
                    if (kind != null) AddTo(f.Kinds, kind, kv.Value);
                }
            }
            if (src.Docs.TryGetValue(day, out names))
            {
                f.DocTime = names;
                foreach (var kv in names) if (kv.Value >= 60) f.DocNames.Add(kv.Key);
            }
            // title flags, recorded by the tracker (Extract.TitleFlags) since they were added
            if (src.Flags.TryGetValue(day, out names))
                foreach (var kv in names) f.Flags[kv.Key] = kv.Value;
            List<FocusRecord> fl;
            if (src.Focus.TryGetValue(day, out fl))
                foreach (FocusRecord r in fl)
                {
                    if (!r.Completed) continue;
                    f.FocusDone++;
                    f.FocusMinutes += r.Focused / 60;
                    f.FocusLongest = Math.Max(f.FocusLongest, r.Focused / 60);
                    if (r.Distracted < 1) f.FocusFlawless++;
                    if (r.Start.Hour >= s.DayStartHour && r.Start.Hour < 8) f.FocusEarly = true;
                    if (r.Start.AddMinutes(Math.Max(1, r.Minutes)).Date > r.Start.Date) f.FocusMidnight = true;
                }

            foreach (UsageRow r in rows)
            {
                AppInfo a;
                if (meta.TryGetValue(r.Exe, out a) && a.Ignored) continue;
                string cat = RowCategory(meta, r);
                f.Total += r.Seconds;
                double c;
                f.Cats.TryGetValue(cat, out c); f.Cats[cat] = c + r.Seconds;
                int hr = r.Hour >= 0 && r.Hour < 24 ? r.Hour : 0;
                f.Hours[hr] += r.Seconds;
                if (IsCat(cat, "Work")) { f.Work += r.Seconds; f.WorkHours[hr] += r.Seconds; if (r.Hour >= s.DayStartHour && r.Hour < 12) f.MorningWork += r.Seconds; }
                else if (IsCat(cat, "Games"))
                {
                    f.Games += r.Seconds; f.GameHours[hr] += r.Seconds;
                    f.GameApps.TryGetValue(r.Exe, out c); f.GameApps[r.Exe] = c + r.Seconds;
                }
                if (IsCat(cat, "Entertainment")) f.EntHours[hr] += r.Seconds;
                if (VoiceApps.Contains(r.Exe)) f.VoiceHours[hr] += r.Seconds;
                if (r.Hour < 4) f.Night += r.Seconds;
                else if (r.Hour >= 5 && r.Hour < 7) f.Early += r.Seconds;
                f.Apps.TryGetValue(r.Exe, out c);
                f.Apps[r.Exe] = c + r.Seconds;
            }
            double launcher = 0, otherGames = 0;
            foreach (var kv in f.Apps)
            {
                string kind = EditorApps.Contains(kv.Key) ? "code" : TerminalApps.Contains(kv.Key) ? "terminal" : SheetApps.Contains(kv.Key) ? "sheets"
                            : WordApps.Contains(kv.Key) ? "word" : ArtApps.Contains(kv.Key) ? "art" : MusicApps.Contains(kv.Key) ? "music"
                            : ChatApps.Contains(kv.Key) ? "chat" : null;
                if (kind != null) AddTo(f.Kinds, kind, kv.Value);
                string kind2 = AppKind2(kv.Key);
                if (kind2 != null) AddTo(f.Kinds, kind2, kv.Value);
                if (Extract.IsBrowser(kv.Key)) { AddTo(f.Kinds, "browser", kv.Value); if (kv.Value >= 300) f.Browsers.Add(kv.Key); }
                if (EditorApps.Contains(kv.Key) && kv.Value >= 300) f.Editors++;
                if (kind2 == "launcher") launcher += kv.Value;
                else if (f.GameApps.ContainsKey(kv.Key)) otherGames += kv.Value;
                if (kv.Value > f.TopShare) { f.TopShare = kv.Value; f.TopApp = kv.Key; }
            }
            f.TopShare = f.Total > 0 ? f.TopShare / f.Total : 0;
            f.Lurk = launcher >= 1800 && otherGames < 60;
            for (int h = 0; h < 24; h++)   // games and voice chat in the same three hours
            {
                double play = 0, voice = 0;
                for (int k = 0; k < 3; k++) { play += f.GameHours[(h + k) % 24]; voice += f.VoiceHours[(h + k) % 24]; }
                if (play >= 1800 && voice >= 900) f.LanParty = true;
            }
            for (int i = 0; i < 24; i++)
            {
                int h = (s.DayStartHour + i) % 24;   // the day's order: from the day start round to the next one
                if (f.Hours[h] < 60) continue;
                if (f.FirstHour < 0) f.FirstHour = h;
                f.LastHour = h;
            }
            if (src.Limits.Count > 0)
            {
                f.HasLimits = true; f.WithinLimits = true; f.HalfLimits = true;
                foreach (var kv in src.Limits)
                {
                    double used;
                    if (kv.Key.StartsWith("cat:", StringComparison.Ordinal)) f.Cats.TryGetValue(kv.Key.Substring(4), out used);
                    else f.Apps.TryGetValue(kv.Key, out used);
                    if (used > kv.Value) f.WithinLimits = false;
                    if (used > kv.Value / 2) f.HalfLimits = false;
                    if (kv.Value >= 600 && used <= kv.Value && used >= kv.Value - 120) f.CloseShave = true;
                }
                if (!f.WithinLimits) f.CloseShave = false;
            }

            var segs = _store.Segments(day);
            segs.RemoveAll(g => { AppInfo a; return meta.TryGetValue(g.Exe, out a) && a.Ignored; });
            segs.Sort((x, y) => x.Start.CompareTo(y.Start));
            double lastEnd = -1, workStart = -1, workEnd = -1, gameStart = -1, gameEnd = -1, runStart = -1;
            string lastExe = null, gameExe = null;
            bool firstRunOpen = true, sawWork = false;
            double[] marks = { 3 * 3600 + 33 * 60, 27 * 3600 + 33 * 60 }, pi = { 15 * 3600 + 14 * 60 };
            var switchesByHour = new int[24];
            var siestas = new List<double>();   // time used before each long midday break
            double active = 0;
            foreach (Segment g in segs)
            {
                if (g.Length > f.Longest) f.Longest = g.Length;
                if (f.FirstStart < 0) { f.FirstStart = g.Start; runStart = g.Start; }
                double gap = lastEnd >= 0 ? g.Start - lastEnd : 0;
                if (lastEnd >= 0 && gap >= 900) f.HadBreak = true;
                if (lastEnd >= 0 && gap >= 600) f.Breaks10++;
                if (lastEnd >= 0 && gap >= 300) f.Gaps5++;
                if (lastEnd >= 0 && gap >= 1800 && lastEnd >= 11 * 3600 && lastEnd <= 14 * 3600) f.LunchBreak = true;
                if (lastEnd >= 0 && gap >= 3600 && lastEnd >= 12 * 3600 && g.Start <= 16 * 3600) siestas.Add(active);
                if (lastEnd >= 0 && gap >= 1200 && gap <= 1800 && lastEnd >= 13 * 3600 && g.Start <= 16 * 3600) f.PowerNap = true;
                if (firstRunOpen && lastEnd >= 0 && gap > Game.WorkGap) { f.FirstStretch = lastEnd - runStart; firstRunOpen = false; }
                if (lastExe != null && !string.Equals(lastExe, g.Exe, StringComparison.Ordinal))
                {
                    f.Switches++;
                    switchesByHour[(int)(g.Start / 3600) % 24]++;
                }
                if (string.Equals(g.Exe, "taskmgr.exe", StringComparison.OrdinalIgnoreCase) && !string.Equals(lastExe, g.Exe, StringComparison.OrdinalIgnoreCase)) f.TaskMgrOpens++;
                lastExe = g.Exe;
                lastEnd = Math.Max(lastEnd, g.End);
                active += Math.Max(0, g.Length);
                int m0 = (int)(Math.Max(0, g.Start) / 60), m1 = (int)(Math.Max(0, g.End - 0.001) / 60);
                for (int m = m0; m <= m1 && m - m0 < 1440; m++) f.Minutes[m % 1440] = true;
                foreach (double t in marks) if (g.Start <= t && t <= g.End) f.At333 = true;
                foreach (double t in pi) if (g.Start <= t && t <= g.End) f.AtPi = true;
                string cat = g.Cat ?? CategoryOf(meta, g.Exe);
                if (IsCat(cat, "Work"))
                {
                    if (!sawWork && g.Start - f.FirstStart <= 300) f.QuickWork = true;
                    sawWork = true;
                    if (workStart >= 0 && g.Start - workEnd <= Game.WorkGap) workEnd = Math.Max(workEnd, g.End);
                    else
                    {
                        if (workEnd >= 0) f.WorkGapMax = Math.Max(f.WorkGapMax, g.Start - workEnd);
                        workStart = g.Start; workEnd = g.End;
                    }
                    f.WorkStretch = Math.Max(f.WorkStretch, workEnd - workStart);
                }
                if (IsCat(cat, "Games"))
                {
                    if (gameStart >= 0 && g.Exe == gameExe && g.Start - gameEnd <= Game.WorkGap) gameEnd = Math.Max(gameEnd, g.End);
                    else
                    {
                        if (gameStart >= 0 && gameEnd - gameStart >= 60 && gameEnd - gameStart < 900) f.ShortGames++;
                        gameStart = g.Start; gameEnd = g.End; gameExe = g.Exe;
                    }
                    f.LongestGame = Math.Max(f.LongestGame, gameEnd - gameStart);
                }
            }
            if (gameStart >= 0 && gameEnd - gameStart >= 60 && gameEnd - gameStart < 900) f.ShortGames++;
            if (firstRunOpen && lastEnd >= 0) f.FirstStretch = lastEnd - runStart;
            f.LastEnd = lastEnd;
            foreach (int n in switchesByHour) f.MaxSwitchHour = Math.Max(f.MaxSwitchHour, n);
            foreach (double before in siestas) if (before >= 7200 && active - before >= 7200) f.Siesta = true;
            if (segs.Count == 0 && f.Hours[15] >= 600) f.AtPi = true;   // before the timeline was recorded: the hour is enough

            // a 90-minute focus session spent in one app (a minute at each end is left out: starting and stopping it)
            if (fl != null)
                foreach (FocusRecord r in fl)
                {
                    if (!r.Completed || r.Minutes < 90) continue;
                    double a = (r.Start - f.Date).TotalSeconds + 60, b = a + r.Minutes * 60 - 120;
                    string only = null; bool one = true;
                    foreach (Segment g in segs)
                    {
                        if (g.End <= a || g.Start >= b) continue;
                        if (only == null) only = g.Exe;
                        else if (!string.Equals(only, g.Exe, StringComparison.Ordinal)) { one = false; break; }
                    }
                    if (one && only != null) f.FocusFlow = true;
                }
            return f;
        }

        static bool IsCat(string cat, string name) { return string.Equals(cat, name, StringComparison.OrdinalIgnoreCase); }

        /// <summary>Keyboard and mouse counts per day (only the input fields of each DayFacts are set).</summary>
        Dictionary<string, DayFacts> InputByDay(string start, string end)
        {
            var r = new Dictionary<string, DayFacts>(StringComparer.Ordinal);
            var letters = new Dictionary<string, int>(StringComparer.Ordinal);
            var fkeys = new Dictionary<string, int>(StringComparer.Ordinal);
            var kinds = new Dictionary<string, bool[]>(StringComparer.Ordinal);   // which keys were pressed, per day
            int gw = InputAggregator.GridW, gh = InputAggregator.GridH;
            foreach (var e in _store.StatsByDay(start, end, "in."))
            {
                string k = e.Value.Key;
                if (k.StartsWith("in.ak", StringComparison.Ordinal) || k.StartsWith("in.ac", StringComparison.Ordinal)) continue;
                DayFacts f;
                if (!r.TryGetValue(e.Key, out f)) { f = new DayFacts { Day = e.Key }; r[e.Key] = f; }
                double v = e.Value.Value;
                if (k.StartsWith("in.heat", StringComparison.Ordinal))
                {
                    // the click map: a corner cell is the very corner of the screen area (a close button, a hot corner)
                    int cell;
                    if (k.Length > 8 && int.TryParse(k.Substring(8), NumberStyles.Integer, CultureInfo.InvariantCulture, out cell)
                        && (cell == 0 || cell == gw - 1 || cell == (gh - 1) * gw || cell == gh * gw - 1)) f.CornerClicks += v;
                    continue;
                }
                switch (k)
                {
                    case "in.keys": f.Keys += v; continue;
                    case "in.lc": f.Clicks += v; continue;
                    case "in.rc": f.Clicks += v; f.RightClicks += v; continue;
                    case "in.mc": f.Clicks += v; f.MiddleClicks += v; continue;
                    case "in.scroll": f.Scroll += v; continue;
                    case "in.mm": f.MouseMm += v; continue;
                }
                if (!k.StartsWith("in.vk" + Sep, StringComparison.Ordinal)) continue;
                int vk;
                if (!int.TryParse(k.Substring(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out vk)) continue;
                switch (vk)
                {
                    case 8: f.Backspace += v; break;
                    case 9: f.Tab += v; break;
                    case 13: f.Enter += v; break;
                    case 16: case 160: case 161: f.Shift += v; break;
                    case 27: f.Esc += v; break;
                    case 32: f.Space += v; break;
                    case 116: f.F5 += v; break;
                    case 17: case 162: case 163: f.Ctrl += v; break;
                    case 18: case 164: case 165: f.Alt += v; break;
                    case 91: case 92: f.Win += v; break;
                    case 20: f.CapsLock += v; break;
                    case 19: case 145: f.OddKeys += v; break;   // Pause/Break, Scroll Lock
                    case 45: f.Insert += v; break;
                    case 44: f.PrintScreen += v; break;
                }
                if (vk >= 37 && vk <= 40) f.Arrows += v;
                if (vk >= 96 && vk <= 111) f.Numpad += v;
                if (v <= 0) continue;
                if (vk >= 65 && vk <= 90) { int m; letters.TryGetValue(e.Key, out m); letters[e.Key] = m | (1 << (vk - 65)); }
                if (vk >= 112 && vk <= 123) { int m; fkeys.TryGetValue(e.Key, out m); fkeys[e.Key] = m | (1 << (vk - 112)); }
                if (vk > 0 && vk < 256)
                {
                    bool[] seen;
                    if (!kinds.TryGetValue(e.Key, out seen)) { seen = new bool[256]; kinds[e.Key] = seen; }
                    if (!seen[vk]) { seen[vk] = true; f.KeyKinds++; }
                }
            }
            foreach (var kv in letters) r[kv.Key].Letters = BitCount(kv.Value);
            foreach (var kv in fkeys) r[kv.Key].FKeys = BitCount(kv.Value);
            return r;
        }

        static int BitCount(int m) { int n = 0; while (m != 0) { n += m & 1; m >>= 1; } return n; }

        /// <summary>Seconds per website or document name ("site" / "doc"), per day.</summary>
        Dictionary<string, Dictionary<string, double>> NamesByDay(string start, string end, string kind)
        {
            var r = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
            foreach (var e in _store.StatsByDay(start, end, kind + Sep))
            {
                string[] p = e.Value.Key.Split(Sep);
                if (p.Length < 3) continue;
                Dictionary<string, double> names;
                if (!r.TryGetValue(e.Key, out names)) { names = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); r[e.Key] = names; }
                double c; names.TryGetValue(p[2], out c); names[p[2]] = c + e.Value.Value;
            }
            return r;
        }

        Dictionary<string, List<FocusRecord>> FocusByDay(int dayStart)
        {
            var r = new Dictionary<string, List<FocusRecord>>(StringComparer.Ordinal);
            foreach (FocusRecord f in _store.GetFocus())
            {
                string k = Fmt.Iso(Tracker.LogicalDay(f.Start, dayStart));
                List<FocusRecord> list;
                if (!r.TryGetValue(k, out list)) { list = new List<FocusRecord>(); r[k] = list; }
                list.Add(f);
            }
            return r;
        }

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
                    events.Add(new GameEvent { Kind = "badge", Tier = b.Tier, Title = "Badge unlocked: " + b.Name + (b.Tier == Game.SpecialTier ? "" : " (" + b.TierName + ")"), Text = b.Text + ". +" + Game.Num(b.Xp) + " XP" });
            }
            events.Sort((a, b) => Rank(b).CompareTo(Rank(a)));   // the biggest news first
            if (events.Count > 3)
            {
                // several at once (a big day): one notification, not a pile of them
                var names = new List<string>();
                int best = 0;
                foreach (GameEvent e in events) { names.Add(e.Title.Substring("Badge unlocked: ".Length)); best = Math.Max(best, Game.TierWeight(e.Tier)); }
                string list = string.Join(", ", names.GetRange(0, 3).ToArray()) + " and " + (names.Count - 3) + " more";
                events = new List<GameEvent> { new GameEvent { Kind = "badge", Tier = best, Title = names.Count + " badges unlocked!", Text = list } };
            }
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

        /// <summary>The player card: level, a title from the last 30 days' habits, all-time hours, top app, best badges.</summary>
        public PlayerCard GetPlayerCard(GameState g)
        {
            _tracker.Commit();
            var meta = _store.GetApps();
            DateTime today = Today;
            var card = new PlayerCard { Level = g.Level, Xp = g.Xp, Streak = g.Streak, BestStreak = g.BestStreak, BadgesTotal = g.Badges.Count, Since = _store.FirstDay() };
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
