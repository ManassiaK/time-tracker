using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace TimeTracker
{
    /// <summary>The running totals while history is replayed one day at a time. The badge counters live in
    /// CoreBadgeCount.cs and CoreBadgeMore.cs (the other half of this class).</summary>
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
        public QuestPast QuestPast = new QuestPast();      // the last two weeks, for the quests' goals (CoreQuests.cs)
        public bool NewQuestBook;                          // a day with the 2026-12 quests was applied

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
            c.QuestPast = QuestPast.Clone();
            CloneBadgeState(c);
            return c;
        }

        /// <summary>Add one day. Today (still going) never breaks the streak or uses a freeze, and neither does a day
        /// with the PC off.</summary>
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
            Quests = Game.QuestsFor(f, recentGames >= Game.GamerSeconds, sites, keys, DayLevel >= Game.BonusQuestLevel, f.NewQuests ? QuestPast.Basis() : null);
            if (f.NewQuests) NewQuestBook = true;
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
            else if (!today && f.Total >= Game.StreakDaySeconds)   // a day off the PC pauses the streak: no gain, no loss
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

            QuestPast.Add(f);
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
                bool retired = fam.Retired != null && fam.Retired(this);
                if (retired && !Earned.ContainsKey(fam.Id + "|1")) continue;   // what it counts is gone, and none was earned
                double m = fam.Env && Env == null ? 0 : fam.Metric(this);
                for (int t = 0; t < fam.Tiers.Length; t++)
                {
                    string id = fam.Id + "|" + (t + 1), day;
                    Earned.TryGetValue(id, out day);
                    int tier = fam.TierOf(t);
                    var b = new Badge
                    {
                        Id = id, Family = fam.Id, Name = fam.Name, Glyph = fam.Glyph, Art = fam.Id, Text = fam.Describe(fam.Tiers[t]),
                        Section = fam.Section, Secret = fam.Secret, NoDate = fam.Env, Input = fam.Input,
                        Tier = tier, Target = fam.Tiers[t], Progress = Math.Max(0, Math.Min(m, fam.Tiers[t])), IsTime = fam.IsTime,
                        EarnedDay = day, Xp = Game.TierXp[tier], Retired = retired
                    };
                    if (day == null && fam.Decoy != null)
                    {
                        // a prank: until it's earned, the card shows a made-up goal (Game.Family.Decoy)
                        b.Name = fam.Decoy[0]; b.Glyph = fam.Decoy[1]; b.Text = fam.Decoy[2]; b.Art = fam.Id + ".decoy";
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

    /// <summary>The game as of now: the replay cache (monthly snapshots, resumed after a change) and today on top.</summary>
    public sealed partial class Service
    {
        readonly object _gameLock = new object();
        string _gameKey;          // the settings the cache was replayed with
        int _gameEpoch;           // the store's epoch when it was
        GameRun _gamePast;        // everything up to yesterday
        DateTime _gameThrough;    // the last day in _gamePast (DateTime.MinValue = none)
        // the run as it stood at the start of each month's first day (and the first day), to resume a replay from
        SortedList<DateTime, GameRun> _gameMarks = new SortedList<DateTime, GameRun>();
        Thread _gameWorker;       // a full replay running in the background (ReplayInBackground), or null
        bool _gameWorkerFailed;   // it threw: the next full replay runs on the caller's thread (and throws there)

        /// <summary>For tests: how many days the last GetGame replayed (0 = the cache was current).</summary>
        public int GameDaysReplayed { get; private set; }

        /// <summary>When a change needs every day replayed (a category, a rule, a setting) and there is an earlier result,
        /// replay on a worker thread and show the earlier result (with today on top) until it's done, instead of making
        /// the caller wait (~0.5 s at 10 years). The very first replay after start goes to the worker too, for the one
        /// caller that can do without the game for a moment: the window's refresh (GetGameIfCounted). The app turns this
        /// on; tests and tools keep the synchronous default.</summary>
        public bool ReplayInBackground { get; set; }

        /// <summary>True while a background replay runs: GetGame is showing the result from before the change, or
        /// (the first replay after start) waiting for it.</summary>
        public bool GameReplaying { get { lock (_gameLock) return _gameWorker != null; } }

        /// <summary>How long GetGameIfCounted waits for the first replay before it gives up and returns null: a short
        /// history is counted by then, so its window opens with the game in place, as it always did.</summary>
        public int FirstReplayWaitMs = 40;

        /// <summary>A background replay's result is in. Raised on the worker thread: the window asks itself to refresh.</summary>
        public event Action GameReplayed;

        /// <summary>For tests and tools: waits for a background replay to finish. False if it is still running after the timeout.</summary>
        public bool WaitForGameReplay(int timeoutMs)
        {
            Thread t;
            lock (_gameLock) t = _gameWorker;
            return t == null || t.Join(timeoutMs);
        }

        /// <summary>The game as of now. Past days are replayed only when the day or the data changes, so this is
        /// cheap enough for the 2-second refresh: only today is worked out each time. A new day adds just yesterday,
        /// and a change to a past day replays from the start of that day's month (or everything, for a change that
        /// can reach any day, like a category).</summary>
        public GameState GetGame() { return GameNow(true); }

        /// <summary>GetGame for the window's refresh, which must not hold up the start: with ReplayInBackground on, the
        /// first replay after start runs on the worker, and until it is in (GameReplayed says when) this returns null
        /// instead of waiting. A short history is counted within FirstReplayWaitMs and comes back at once. Every other
        /// caller wants the real numbers and uses GetGame, which waits for that worker.</summary>
        public GameState GetGameIfCounted() { return GameNow(false); }

        GameState GameNow(bool wait)
        {
            _tracker.Commit();
            DateTime today = Today;
            Settings s = _store.GetSettings();
            var meta = _store.GetApps();
            s.QuestsFrom = QuestsFrom(s, today);
            string key = s.TrackSites + "|" + s.InputStats + "|" + s.DayStartHour + "|" + s.SpicyOn + "|" + s.SpicyMarks + "|" + s.QuestsFrom;
            GameRun past;
            for (;;)
            {
                Thread first;
                bool began = false;
                lock (_gameLock)
                {
                    int epoch = _store.Epoch;   // read before the data: a change made meanwhile is caught next time
                    GameDaysReplayed = 0;
                    if (_gameWorker != null) { }   // a full replay is running: show the last result until it's in (no Resume: the marks have one writer)
                    else if (_gamePast != null && key == _gameKey && Resume(today, epoch, meta, s)) _gameEpoch = epoch;
                    else if (ReplayInBackground && !_gameWorkerFailed && (_gamePast != null || !wait)) { StartReplay(today, meta, s, key, epoch); began = true; }
                    else
                    {
                        var marks = new SortedList<DateTime, GameRun>();
                        DateTime through;
                        int days;
                        _gamePast = FullReplay(today, meta, s, marks, out through, out days);
                        _gameMarks = marks; _gameThrough = through; GameDaysReplayed = days;
                        _gameKey = key; _gameEpoch = epoch; _gameWorkerFailed = false;
                    }
                    past = _gamePast;
                    first = _gameWorker;
                }
                if (past != null) break;
                // nothing to show yet: the first replay is on its worker. Wait for it (outside the lock: it needs it to
                // hand over) and look again; the window's refresh waits a moment only, and only the time it started it.
                if (wait) first.Join();
                else if (!first.Join(began ? Math.Max(0, FirstReplayWaitMs) : 0)) return null;
            }
            GameRun run = past.Clone();
            run.Env = Env(meta, s);
            string d = Fmt.Iso(today);
            DaySources src = Sources(d, d, s);
            run.Apply(Facts(d, _store.Rows(d, d), meta, s, src), true, s.TrackSites, s.InputStats);
            GameState g = run.ToState(exe => AppName(meta, exe), past.Xp, s.InputStats);
            g.SwapUsed = src.Swaps.ContainsKey(d);
            QuestClock(g, today, s.DayStartHour);
            return g;
        }

        GameEnv Env(Dictionary<string, AppInfo> meta, Settings s)
        {
            var e = new GameEnv { Rules = _store.GetRules().Count, Limits = _store.GetLimitRules().Count };
            int chosen = Set1(s.GameColor) + Set1(s.GameFrame) + Set1(s.GameConfetti) + Set1(s.GameTitle);
            e.Looks = Math.Max(_store.CountMilestones("look|"), chosen);   // looks tried (SetLook remembers each)
            e.Dressed = Set1(s.GameColor) + Set1(s.GameFrame) > 0 || _store.CountMilestones("look|color|") + _store.CountMilestones("look|frame|") > 0 ? 1 : 0;
            e.DayStart = s.DayStartHour != 4 ? 1 : 0;
            e.BackupCopy = Set1(s.BackupCopy);
            e.CardSaved = _store.HasMilestone("flag|card") ? 1 : 0;
            e.Paused = _tracker.Paused || _store.HasMilestone("flag|paused") ? 1 : 0;
            e.Exported = _store.HasMilestone("flag|export") ? 1 : 0;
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

        /// <summary>Every day from the first to yesterday, into new objects: it touches no field, so the worker can run it.</summary>
        GameRun FullReplay(DateTime today, Dictionary<string, AppInfo> meta, Settings s, SortedList<DateTime, GameRun> marks, out DateTime through, out int days)
        {
            var run = new GameRun();
            through = DateTime.MinValue; days = 0;
            DateTime d0 = FirstGameDay(today);
            if (d0 == DateTime.MinValue) return run;
            run.FirstDay = d0;
            days = ReplayDays(run, d0, today, meta, s, marks);
            if (days > 0) through = today.AddDays(-1);
            return run;
        }

        /// <summary>A full replay on a worker thread; the result and its epoch are swapped in when it's done, so a change
        /// made meanwhile is resumed by the next GetGame like any other. Called under _gameLock. If it fails with no
        /// earlier result, the next GetGame replays on its own thread and throws there.</summary>
        void StartReplay(DateTime today, Dictionary<string, AppInfo> meta, Settings s, string key, int epoch)
        {
            var worker = new Thread(() =>
            {
                var marks = new SortedList<DateTime, GameRun>();
                DateTime through = DateTime.MinValue;
                GameRun run = null;
                try { int days; run = FullReplay(today, meta, s, marks, out through, out days); }
                catch (Exception ex) { Log.Error("background game replay failed", ex); }
                lock (_gameLock)
                {
                    if (run != null) { _gamePast = run; _gameMarks = marks; _gameThrough = through; _gameKey = key; _gameEpoch = epoch; }
                    else _gameWorkerFailed = true;
                    _gameWorker = null;
                }
                try { Action done = GameReplayed; if (run != null && done != null) done(); }
                catch (Exception ex) { Log.Error("after the game replay", ex); }
            });
            worker.IsBackground = true;
            worker.Name = "game replay";
            _gameWorker = worker;
            worker.Start();
        }

        /// <summary>Brings the cache up to yesterday from the latest month mark before anything changed. False when
        /// it can't (a change that can reach every day, or one before the first mark): then everything is replayed.</summary>
        bool Resume(DateTime today, int epoch, Dictionary<string, AppInfo> meta, Settings s)
        {
            DateTime d0 = FirstGameDay(today);
            // the first day of use: no day before today, and the cache holds none. Replaying "everything" again would end in
            // GameReplayed, the window's refresh and back here, round and round
            if (d0 == DateTime.MinValue && _gameThrough == DateTime.MinValue) return true;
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
            int days;
            try { days = ReplayDays(run, from, today, meta, s, _gameMarks); }
            catch { _gamePast = null; throw; }   // half applied: count every day again rather than some of them twice
            GameDaysReplayed += days;
            if (days > 0) _gameThrough = today.AddDays(-1);
            return true;
        }

        /// <summary>Applies the days from <paramref name="from"/> to yesterday, leaving a mark at each month's start.
        /// Returns how many days it applied.</summary>
        int ReplayDays(GameRun run, DateTime from, DateTime today, Dictionary<string, AppInfo> meta, Settings s, SortedList<DateTime, GameRun> marks)
        {
            if (from >= today) return 0;
            int days = 0;
            string first = Fmt.Iso(from), last = Fmt.Iso(today.AddDays(-1));
            var rows = new Dictionary<string, List<UsageRow>>(StringComparer.Ordinal);
            foreach (UsageRow r in _store.Rows(first, last, false))   // the whole history at start: nothing kept
            {
                List<UsageRow> list;
                if (!rows.TryGetValue(r.Day, out list)) { list = new List<UsageRow>(); rows[r.Day] = list; }
                list.Add(r);
            }
            DaySources src = Sources(first, last, s);
            var none = new List<UsageRow>();
            for (DateTime d = from; d < today; d = d.AddDays(1))
            {
                if (d.Day == 1 || d == run.FirstDay) marks[d] = run.Clone();
                string k = Fmt.Iso(d);
                List<UsageRow> dayRows;
                run.Apply(Facts(k, rows.TryGetValue(k, out dayRows) ? dayRows : none, meta, s, src), false, s.TrackSites, s.InputStats);
                days++;
            }
            return days;
        }

        /// <summary>The per-day extras for a range of days: input counts, websites, documents, focus sessions, limits.</summary>
        sealed class DaySources
        {
            public Dictionary<string, DayFacts> Input = new Dictionary<string, DayFacts>(StringComparer.Ordinal);   // only the input fields are set
            public Dictionary<string, Dictionary<string, double>> Sites, Docs, Flags;
            public Dictionary<string, double[]> Sides;   // day -> seconds on another screen, in calls, of background sound, with the PC on
            public Dictionary<string, List<FocusRecord>> Focus;
            public List<LimitRule> Limits;
            public string LimitsFrom;                     // days before it had no limits (Settings.LimitBadgesFrom); null: all had
            public Dictionary<string, SpicyDay> Spicy;   // day -> spicy websites, documents and titles per app (CoreSpicy.cs)
            public Dictionary<string, bool> SpicyMarks;   // your marks
            public bool SpicyOn;                          // Settings: off, no day has spicy content
            public Dictionary<string, int> Swaps;         // day -> the quest swapped that day (CoreQuests.cs)
        }

        DaySources Sources(string from, string to, Settings s)
        {
            var d = new DaySources
            {
                Input = InputByDay(from, to), Sites = NamesByDay(from, to, StatKeys.Site), Docs = NamesByDay(from, to, StatKeys.Doc), Flags = NamesByDay(from, to, StatKeys.TitleFlag), Sides = SidesByDay(from, to),
                Focus = FocusByDay(s.DayStartHour), Limits = _store.GetLimitRules(), LimitsFrom = s.LimitBadgesFrom, SpicyMarks = SpicyMarksOf(s), Swaps = QuestSwaps()
            };
            d.SpicyOn = s.SpicyOn;
            d.Spicy = s.SpicyOn ? SpicyByDay(from, to, d.SpicyMarks) : new Dictionary<string, SpicyDay>();
            return d;
        }
    }
}
