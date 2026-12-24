using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>One of today's quests.</summary>
    public sealed class Quest
    {
        public string Id, Text;
        public string Kind;               // "work", "play" or "habit": what the quest badges count it as
        public string Short;              // the same in a few words, for the small row on Progress
        public string Icon;               // its picture: a Material icon (Icons.cs)
        public string Hint;               // what counts: the second line of its hover text
        public double Progress, Target;   // seconds when IsTime, else a count (yes/no quests have Target 1)
        public bool IsTime;
        public int Xp;
        public bool Bonus;                // the optional fourth quest (from level 30): never needed for "all three"
        public double ClosesAt = -1;      // seconds after the day's midnight when it can't be done any more; -1 = all day
        public bool Missed;               // closed and not done (today's, from the clock: Service.QuestClock)
        public bool Swapped;              // today's swap put it here (Service.SwapQuest)
        public bool SwapAny, SwapOpen;    // another quest of its kind is free to swap it for; and one of those without a deadline
        public double SwapCloses = -1;    // when the quest a swap gives can't be done any more; -1 = all day
        public bool SwapLate;             // that time has passed: a swap now picks from the quests without a deadline
        public bool Swappable { get { return SwapLate ? SwapOpen : SwapAny; } }
        public bool Done { get { return Progress >= Target; } }
        public double Fraction { get { return Target <= 0 ? 1 : Math.Max(0, Math.Min(1, Progress / Target)); } }

        /// <summary>"1h 12m of 2h", "3 of 5", "By 10 AM" or "Not yet" for yes/no quests; "Done" once done, "Missed" once closed.</summary>
        public string ProgressText
        {
            get
            {
                if (Done) return "Done";
                if (Missed) return "Missed";
                if (IsTime) return Game.Span(Progress) + " of " + Game.Span(Target);
                if (Target <= 1) return ClosesAt >= 0 ? "By " + Game.ClockText(ClosesAt) : "Not yet";
                return Game.Num(Progress) + " of " + Game.Num(Target);
            }
        }
    }

    /// <summary>Your usual day over the last two weeks, for the quests whose goal follows you. -1 = fewer than 3 days to tell
    /// from: the goal is the plain one.</summary>
    public sealed class QuestBasis
    {
        public double Start = -1;         // the first use of the PC, seconds after midnight, on days with half an hour of use
        public double Keys = -1;          // keys typed, on days with 500 or more
    }

    /// <summary>The last 14 days' numbers the quest goals follow: part of the replay (GameRun.QuestPast), so a day's goals
    /// come from the days before it and stay put all day.</summary>
    public sealed class QuestPast
    {
        const int Days = 14;
        double[] _start = Blank(), _keys = new double[Days];
        int _pos;

        static double[] Blank() { var a = new double[Days]; for (int i = 0; i < Days; i++) a[i] = -1; return a; }

        public void Add(DayFacts f)
        {
            _start[_pos] = f.Total >= 1800 ? f.FirstStart : -1;
            _keys[_pos] = f.Keys;
            _pos = (_pos + 1) % Days;
        }

        public QuestPast Clone()
        {
            var c = (QuestPast)MemberwiseClone();
            c._start = (double[])_start.Clone(); c._keys = (double[])_keys.Clone();
            return c;
        }

        public QuestBasis Basis()
        {
            return new QuestBasis { Start = Median(_start, 0), Keys = Median(_keys, 500) };
        }

        /// <summary>The middle of the days at or above min, or -1 with fewer than 3 of them.</summary>
        static double Median(double[] a, double min)
        {
            var v = new List<double>();
            foreach (double x in a) if (x >= min) v.Add(x);
            if (v.Count < 3) return -1;
            v.Sort();
            int m = v.Count / 2;
            return v.Count % 2 == 1 ? v[m] : (v[m - 1] + v[m]) / 2;
        }
    }

    /// <summary>The daily quests: three a day and from level 30 a bonus one, picked from the date so a day's quests stay
    /// put and past days can be scored again. Days from settings.ini quests_from (set once, the day after this build first
    /// ran with history: Service.QuestsFrom) get the 2026-12 book: one for play, a break and a daily habit, with no Work
    /// or focus quests, and one swap a day. Days before keep the first book (Work, play, a habit), so no XP changes.</summary>
    public static partial class Game
    {
        sealed class QuestDef
        {
            public string Id, Kind, Icon, Hint;
            public bool IsTime, YesNo;
            public Func<QuestBasis, DayFacts, double> Goal;   // a time, a count, or for a YesNo quest the clock time it's due
            public Func<double, string> Text, Short;
            public Func<double, int> Xp;
            public Func<DayFacts, double, double> Measure;    // how far the day got; the goal comes second
            public Func<double, double> Closes;              // when it can't be done any more, from the goal; null = all day

            public Quest Make(DayFacts f, QuestBasis b)
            {
                double goal = Goal(b ?? NoBasis, f);
                return new Quest
                {
                    Id = Id, Kind = Kind, Icon = Icon, Hint = Hint, IsTime = IsTime, Text = Text(goal), Short = Short(goal), Xp = Xp(goal),
                    Target = YesNo ? 1 : goal, ClosesAt = Closes != null ? Closes(goal) : -1, Progress = Math.Max(0, Measure(f, goal))
                };
            }
        }

        static readonly QuestBasis NoBasis = new QuestBasis();

        /// <summary>A quest with the same goal every day.</summary>
        static QuestDef Fixed(string id, string kind, string icon, string text, string brief, double target, bool time, int xp, Func<DayFacts, double> measure, string hint, double closes = -1)
        {
            return new QuestDef
            {
                Id = id, Kind = kind, Icon = icon, Hint = hint, IsTime = time, Goal = (b, f) => target, Text = g => text, Short = g => brief, Xp = g => xp,
                Measure = (f, g) => measure(f), Closes = closes >= 0 ? (Func<double, double>)(g => closes) : null
            };
        }

        const string WorkHint = "Time in apps in the Work category counts.";
        const string KeysHint = "Every key you press counts.";

        // the first book (days before quests_from): ids, goals and XP exactly as they were, so those days score the same
        static readonly QuestDef Work2h = Fixed("work2h", "work", "work", "Work for 2 hours", "2 hours of Work", 7200, true, 50, f => f.Work, WorkHint);
        static readonly QuestDef Deep45 = Fixed("deep45", "work", "hourglass", "Work 45 minutes without a break", "45m deep Work", 2700, true, 50, f => f.WorkStretch,
                                                "One stretch of Work. Detours of up to 2 minutes don't break it.");
        static readonly QuestDef Morning = Fixed("morning", "work", "sunny", "Do 1 hour of Work before noon", "1h Work by noon", 3600, true, 50, f => f.MorningWork,
                                                 "Work from the start of your day until noon counts.", 12 * 3600);
        static readonly QuestDef Work3h = Fixed("work3h", "work", "work", "Work for 3 hours", "3 hours of Work", 10800, true, 75, f => f.Work, WorkHint);
        // tracking stops only after the pause-when-away time, so a break takes that much longer unless the PC is locked
        const string AwayHint = "It starts once tracking pauses: at once when you lock the PC, else after the pause-when-away time in Settings.";
        static readonly QuestDef Games1h = Fixed("games1h", "play", "gamepad", "Play games for over an hour", "1 hour of games", 3600, true, 50, f => f.Games,
                                                 "Time in apps in the Games category counts.");
        static readonly QuestDef Apps5 = Fixed("apps5", "play", "apps", "Use 5 different apps", "5 different apps", 5, false, 50, f => f.AppsUsed,
                                               "An app counts once it has a minute today.");
        static readonly QuestDef Sites5 = Fixed("sites5", "play", "public", "Visit 5 different websites", "Visit 5 websites", 5, false, 50, f => f.Sites,
                                                "A website counts once it has a minute today.");
        static readonly QuestDef Focus = Fixed("focus", "habit", "timer", "Finish a focus session", "1 focus session", 1, false, 75, f => f.FocusDone,
                                               "Start one in Tools > Focus or from the tray's quick glance.");
        static readonly QuestDef Early1 = Fixed("early", "habit", "alarm", "Get going before 10 AM", "Early start", 1, false, 50,
                                                f => f.FirstStart >= 0 && f.FirstStart < 10 * 3600 ? 1 : 0, "Your first use of the PC today counts.", 10 * 3600);
        static readonly QuestDef Break = Fixed("break", "habit", "coffee", "Take a 15-minute break", "15-minute break", 1, false, 50, f => f.HadBreak ? 1 : 0,
                                               "15 minutes or more with nothing tracked, between two stretches of use. " + AwayHint);
        static readonly QuestDef Keys1 = Fixed("keys", "habit", "keyboard", "Type 2,000 keys", "Type 2,000 keys", 2000, false, 50, f => f.Keys, KeysHint);

        // the 2026-12 book: no Work or focus quests; one for play, a break, and a habit whose goal follows your usual day
        static readonly QuestDef AllRound = Fixed("allround", "play", "category", "Spend 15 minutes in 3 categories", "Mix 3 categories", 3, false, 50, CategoriesUsed,
                                                  "Any three of Work, Games, Browsing, Social, Entertainment and your own.");
        static readonly QuestDef Breaks3 = Fixed("breaks3", "habit", "self_improvement", "Take three 10-minute breaks", "3 breaks of 10m", 3, false, 50, f => f.Breaks10,
                                                 "Each time nothing is tracked for 10 minutes or more counts, a long time away too. " + AwayHint);
        static readonly QuestDef Early2 = new QuestDef
        {
            Id = "early", Kind = "habit", Icon = "alarm", YesNo = true, Hint = "Your first use of the PC today counts. The time follows when you usually start.",
            Goal = (b, f) => Clamp(b.Start >= 0 ? Ceiling(b.Start, 1800) : 10 * 3600, Math.Max(6, f.DayStartHour + 1) * 3600.0, 15 * 3600),
            Text = g => "Get going by " + ClockText(g), Short = g => "Early start", Xp = g => 50,
            Measure = (f, g) => f.FirstStart >= 0 && f.FirstStart <= g ? 1 : 0, Closes = g => g
        };
        static readonly QuestDef Keys2 = new QuestDef
        {
            Id = "keys", Kind = "habit", Icon = "keyboard", Hint = KeysHint + " The goal follows your usual day.",
            Goal = (b, f) => b.Keys > 0 ? Clamp(Floor(b.Keys * 0.8, 500), 1000, 20000) : 2000,
            Text = g => "Type " + Num(g) + " keys", Short = g => Num(g) + " keys", Xp = g => 50, Measure = (f, g) => f.Keys
        };

        static readonly QuestDef[] WorkBook1 = { Work2h, Deep45, Morning, Work3h };

        static double Clamp(double v, double lo, double hi) { return Math.Max(lo, Math.Min(hi, v)); }
        static double Floor(double v, double step) { return Math.Floor(v / step) * step; }
        static double Ceiling(double v, double step) { return Math.Ceiling(v / step) * step; }

        static double CategoriesUsed(DayFacts f)
        {
            int n = 0;
            foreach (var kv in f.Cats)
                if (kv.Value >= 900 && !string.Equals(kv.Key, "System", StringComparison.OrdinalIgnoreCase) && !string.Equals(kv.Key, "Other", StringComparison.OrdinalIgnoreCase)) n++;
            return n;
        }

        /// <summary>A time of day for a quest: "10 AM", "6:30 AM", "noon".</summary>
        public static string ClockText(double secondsAfterMidnight)
        {
            int m = (int)Math.Round(secondsAfterMidnight / 60) % 1440, h = m / 60, mm = m % 60;
            if (m == 720) return "noon";
            return mm == 0 ? Fmt.HourLabel(h, false) : (h % 12 == 0 ? 12 : h % 12) + ":" + mm.ToString("00") + (h < 12 ? " AM" : " PM");
        }

        static List<QuestDef> Variety(bool v2, bool sites)
        {
            var l = new List<QuestDef> { Apps5 };
            if (sites) l.Add(Sites5);
            if (v2) l.Add(AllRound);
            return l;
        }

        static List<QuestDef> Play(bool v2, bool gamer, bool sites)
        {
            List<QuestDef> l = Variety(v2, sites);
            if (gamer) l.Insert(0, Games1h);
            return l;
        }

        static List<QuestDef> Rest() { return new List<QuestDef> { Break, Breaks3 }; }

        static List<QuestDef> Habits(bool v2, bool keys)
        {
            var l = v2 ? new List<QuestDef> { Early2 } : new List<QuestDef> { Focus, Early1, Break };
            if (keys) l.Add(v2 ? Keys2 : Keys1);
            return l;
        }

        /// <summary>What can stand in a place of the day's list. The first book: 0 Work, 1 play or variety, 2 habit; the
        /// 2026-12 book: 0 play or variety, 1 a break, 2 habit; then the bonus.</summary>
        static List<QuestDef> PoolFor(int place, bool bonus, bool v2, bool gamer, bool sites, bool keys)
        {
            if (bonus)
            {
                if (v2) { var l = Variety(true, sites); l.AddRange(Rest()); l.AddRange(Habits(true, keys)); return l; }
                var one = new List<QuestDef> { Apps5, Focus, Early1, Break };   // the first book's order: the bonus pick depends on it
                if (sites) one.Add(Sites5);
                if (keys) one.Add(Keys1);
                return one;
            }
            if (place == 2) return Habits(v2, keys);
            if (v2) return place == 0 ? Play(true, gamer, sites) : Rest();
            return place == 0 ? new List<QuestDef>(WorkBook1) : Play(false, gamer, sites);
        }

        static QuestDef Pick(List<QuestDef> pool, string key) { return pool[(int)(Hash(key) % (uint)pool.Count)]; }

        /// <summary>Games on two days in three for someone who played lately, else a variety quest.</summary>
        static QuestDef PickPlay(string key, bool v2, bool gamer, bool sites)
        {
            List<QuestDef> variety = Variety(v2, sites);
            uint p = Hash(key);
            return gamer && p % 3 != 0 ? Games1h : variety[(int)(p / 3 % (uint)variety.Count)];
        }

        /// <summary>A day's quests (with the level-30 perk a bonus one last). Picked from the date, so they stay put all day
        /// and past days can be checked. basis: your last two weeks, for the goals that follow you (the 2026-12 book only).</summary>
        public static List<Quest> QuestsFor(DayFacts f, bool gamer, bool sites, bool keys, bool bonus, QuestBasis basis)
        {
            bool v2 = f.NewQuests;
            string salt = v2 ? "|2" : "";
            var list = new List<Quest>();
            if (v2)
            {
                list.Add(PickPlay(f.Day + "|play" + salt, true, gamer, sites).Make(f, basis));
                list.Add(Pick(Rest(), f.Day + "|rest" + salt).Make(f, basis));
                list.Add(Pick(Habits(true, keys), f.Day + "|habit" + salt).Make(f, basis));
            }
            else
            {
                list.Add(Pick(new List<QuestDef>(WorkBook1), f.Day + "|work").Make(f, basis));
                list.Add(PickPlay(f.Day + "|play", false, gamer, sites).Make(f, basis));
                list.Add(Pick(Habits(false, keys), f.Day + "|habit").Make(f, basis));
            }
            if (bonus)
            {
                // the optional fourth quest: a habit or variety quest not already picked today
                List<QuestDef> pool = Free(PoolFor(3, true, v2, gamer, sites, keys), list);
                if (pool.Count > 0)
                {
                    Quest b = Pick(pool, f.Day + "|bonus" + salt).Make(f, basis);
                    b.Bonus = true;
                    b.Xp = BonusQuestXp;
                    list.Add(b);
                }
            }
            int at = f.QuestSwap;
            bool late = at >= LateSwap;   // swapped once the usual pick had closed: one without a deadline
            if (late) at -= LateSwap;
            if (at >= 0 && at < list.Count)
            {
                // the day's swap: another quest that can stand in that place, not one already on the list
                List<QuestDef> alt = Free(PoolFor(at, list[at].Bonus, v2, gamer, sites, keys), list);
                if (late) alt.RemoveAll(d => d.Closes != null);
                if (alt.Count > 0)
                {
                    Quest n = Pick(alt, f.Day + "|swap" + salt).Make(f, basis);
                    n.Bonus = list[at].Bonus;
                    if (n.Bonus) n.Xp = BonusQuestXp;
                    n.Swapped = true;
                    list[at] = n;
                }
            }
            for (int i = 0; i < list.Count; i++)
            {
                List<QuestDef> alt = Free(PoolFor(i, list[i].Bonus, v2, gamer, sites, keys), list);
                if (alt.Count == 0) continue;
                QuestDef next = Pick(alt, f.Day + "|swap" + salt);
                list[i].SwapAny = true;
                list[i].SwapOpen = alt.Exists(d => d.Closes == null);
                list[i].SwapCloses = next.Closes != null ? next.Closes(next.Goal(basis ?? NoBasis, f)) : -1;
            }
            return list;
        }

        /// <summary>Added to the swapped quest's place when the swap came too late for the usual pick (DayFacts.QuestSwap).</summary>
        public const int LateSwap = 10;

        public static List<Quest> QuestsFor(DayFacts f, bool gamer, bool sites, bool keys, bool bonus) { return QuestsFor(f, gamer, sites, keys, bonus, null); }
        public static List<Quest> QuestsFor(DayFacts f, bool gamer, bool sites, bool keys) { return QuestsFor(f, gamer, sites, keys, false, null); }

        static List<QuestDef> Free(List<QuestDef> pool, List<Quest> taken)
        {
            pool.RemoveAll(d => taken.Exists(q => q.Id == d.Id));
            return pool;
        }

        /// <summary>The icon of every quest there is, in either book (a test checks Icons.cs has each).</summary>
        public static List<string> QuestIcons()
        {
            var l = new List<string>();
            foreach (QuestDef d in new[] { Work2h, Deep45, Morning, Work3h, Games1h, Apps5, Sites5, Focus, Early1, Break, Keys1, AllRound, Breaks3, Early2, Keys2 })
                l.Add(d.Icon);
            return l;
        }
    }

    /// <summary>The quests' side of the game: when the new book starts, today's deadlines, and the swap.</summary>
    public sealed partial class Service
    {
        const string SwapKey = "quest|swap|";

        /// <summary>The clock the quests' deadlines and "new quests in" read. Tests and pictures set a fixed one.</summary>
        public Func<DateTime> Clock = () => DateTime.Now;

        /// <summary>The PC's offset from UTC at a moment of its clock, in minutes: what the phone's copy tells its times by
        /// (CorePhoneFeed.cs). Tests and tools set a fixed one, as with <see cref="Clock"/>.</summary>
        public Func<DateTime, int> PhoneOffsetMinutes = t => (int)TimeZoneInfo.Local.GetUtcOffset(t).TotalMinutes;

        /// <summary>The first day with the 2026-12 quests. Set once: today when there is no history yet, else tomorrow, so
        /// the days you already played (and today's quests) stay as they were.</summary>
        string QuestsFrom(Settings s, DateTime today)
        {
            if (!string.IsNullOrEmpty(s.QuestsFrom)) return s.QuestsFrom;
            string first = _store.FirstDay(), d = Fmt.Iso(today);
            string from = first == null || string.CompareOrdinal(first, d) >= 0 ? d : Fmt.Iso(today.AddDays(1));
            _store.EditSettings(x => { if (string.IsNullOrEmpty(x.QuestsFrom)) x.QuestsFrom = from; });
            return _store.GetSettings().QuestsFrom;
        }

        /// <summary>The day -> place of each day's swap (milestones.tsv quest|swap|day|place; a late one Game.LateSwap higher,
        /// so the replay picks the same quest).</summary>
        Dictionary<string, int> QuestSwaps()
        {
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string m in _store.MilestonesWith(SwapKey))
            {
                string[] p = m.Split('|');
                int i, was;
                if (p.Length != 4 || !int.TryParse(p[3], System.Globalization.NumberStyles.None, Fmt.Inv, out i)) continue;
                if (!d.TryGetValue(p[2], out was) || i < was) d[p[2]] = i;   // two for a day (can't happen): the same pick every time
            }
            return d;
        }

        /// <summary>Today's deadlines and "new quests in", from the clock. Left alone when the clock isn't on today (a test
        /// or a picture with a made-up day).</summary>
        void QuestClock(GameState g, DateTime today, int dayStart)
        {
            double now = (Clock() - today).TotalSeconds, end = (24 + dayStart) * 3600.0;
            if (now < dayStart * 3600.0 || now >= end) return;
            g.QuestSecondsLeft = end - now;
            foreach (Quest q in g.Quests)
            {
                q.Missed = !q.Done && q.ClosesAt >= 0 && now >= q.ClosesAt;
                q.SwapLate = q.SwapCloses >= 0 && now >= q.SwapCloses;
            }
        }

        /// <summary>Trades one of today's quests that isn't done yet for another that can stand in its place: once a day.
        /// Returns the new one.</summary>
        public Quest SwapQuest(int index)
        {
            GameState g = GetGame();
            if (index < 0 || index >= g.Quests.Count) throw new UserException("There is no such quest today.");
            Quest q = g.Quests[index];
            if (g.SwapUsed) throw new UserException("You swapped a quest today already. You get a new swap tomorrow.");
            if (q.Done) throw new UserException("That quest is done already.");
            if (!q.Swappable) throw new UserException("There's no other quest to swap that one for today.");
            _store.AddMilestone(SwapKey + Fmt.Iso(Today) + "|" + (q.SwapLate ? index + Game.LateSwap : index).ToString(Fmt.Inv));
            _store.Save();
            return GetGame().Quests[index];
        }
    }
}
