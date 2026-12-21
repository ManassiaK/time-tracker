using System;
using System.Collections.Generic;
using TimeTracker;

/// <summary>The daily quests (CoreQuests.cs): the 2026-12 book, goals that follow your usual day, deadlines, the swap, and
/// the day the new book starts (TestGame has the first book).</summary>
static partial class T
{
    static readonly HashSet<string> WorkKinds = new HashSet<string> { "work", "workplus", "deep", "morning", "afternoon" };

    /// <summary>The first day from 2026-12-21 whose quests include id (gamer, sites and keys on, with the bonus).</summary>
    static Quest QuestOf(string id, DayFacts f, QuestBasis b)
    {
        for (int i = 0; i < 400; i++)
        {
            f.Day = Fmt.Iso(new DateTime(2026, 12, 21).AddDays(i));
            foreach (Quest q in Game.QuestsFor(f, true, true, true, true, b)) if (q.Id == id) return q;
        }
        return null;
    }

    static void TestQuests()
    {
        // the 2026-12 book: a Work quest first, every kind comes up, each measures the right thing
        var facts = new DayFacts { NewQuests = true, Work = 7300, WorkStretch = 2800, MorningWork = 3700, Games = 3700, Keys = 2500, Sites = 6,
                                   FocusDone = 1, FirstStart = 9 * 3600, HadBreak = true, LunchBreak = true, Breaks10 = 2 };
        facts.WorkHours[15] = 1800; facts.WorkHours[1] = 600;   // 1 AM is still the day (it starts at 4 AM)
        facts.Cats["Work"] = 7300; facts.Cats["Games"] = 3700; facts.Cats["System"] = 5000; facts.Cats["Social"] = 600;
        facts.Apps["a.exe"] = 100; facts.Apps["b.exe"] = 100;
        var expect = new Dictionary<string, double> { { "work", 7300 }, { "workplus", 7300 }, { "deep", 2800 }, { "morning", 3700 }, { "afternoon", 2400 },
            { "games1h", 3700 }, { "apps5", 2 }, { "sites5", 6 }, { "allround", 2 }, { "focus", 1 }, { "early", 1 }, { "break", 1 }, { "lunch", 1 },
            { "breaks3", 2 }, { "keys", 2500 } };
        var seen = new HashSet<string>();
        bool same = true, shape = true, measured = true, brief = true, told = true, nonGamer = true, optional = true, firstBook = true;
        for (int i = 0; i < 200; i++)
        {
            facts.Day = Fmt.Iso(new DateTime(2026, 12, 21).AddDays(i));
            var q = Game.QuestsFor(facts, true, true, true, true, null);
            var again = Game.QuestsFor(facts, true, true, true, true, null);
            for (int k = 0; k < q.Count; k++) if (q[k].Id != again[k].Id) same = false;
            if (q.Count != 4 || !WorkKinds.Contains(q[0].Id) || q[0].Bonus || !q[3].Bonus) shape = false;
            foreach (Quest x in q)
            {
                seen.Add(x.Id);
                if (!expect.ContainsKey(x.Id) || Math.Abs(expect[x.Id] - x.Progress) > 1e-6) measured = false;
                if (string.IsNullOrEmpty(x.Short) || x.Short.Length > 16) brief = false;
                if (string.IsNullOrEmpty(x.Icon) || string.IsNullOrEmpty(x.Hint) || !x.Swappable) told = false;
            }
            foreach (Quest x in Game.QuestsFor(facts, false, true, true, true, null)) if (x.Id == "games1h") nonGamer = false;
            foreach (Quest x in Game.QuestsFor(facts, true, false, false, true, null)) if (x.Id == "sites5" || x.Id == "keys") optional = false;
            facts.NewQuests = false;
            foreach (Quest x in Game.QuestsFor(facts, true, true, true, true, null)) if (x.Id == "work" || x.Id == "lunch" || x.Id == "allround") firstBook = false;
            facts.NewQuests = true;
        }
        Check(same, "new book: the same day always gets the same quests");
        Check(shape, "new book: a Work quest first, the bonus last");
        Check(measured, "new book: each quest measures the right thing");
        Check(brief, "new book: each has a short name that fits its box on Progress");
        Check(told, "new book: each has an icon and a hint, and can be swapped");
        Eq(expect.Count, seen.Count, "new book: every quest comes up in 200 days");
        Check(nonGamer, "new book: no games quest without recent games");
        Check(optional, "new book: no site or key quests when those aren't tracked");
        Check(firstBook, "days before the new book keep the first one");

        // goals that follow your last two weeks, within bounds; the plain goals with too few days to tell
        var b = new QuestBasis { Work = 3 * 3600 + 5 * 60, Stretch = 50 * 60, Start = 6 * 3600 + 10 * 60, Keys = 12000 };
        Quest w = QuestOf("work", facts, b), more = QuestOf("workplus", facts, b), deep = QuestOf("deep", facts, b), early = QuestOf("early", facts, b), keys = QuestOf("keys", facts, b);
        Eq(9900.0, w.Target, "Work: 90% of your usual, in quarter hours (2h 45m)");
        Eq("Work for 2h 45m", w.Text, "Work: the goal is in its name");
        Eq(12600.0, more.Target, "Beat your usual: half an hour past it");
        Eq(75, more.Xp, "Beat your usual is worth more");
        Eq(2700.0, deep.Target, "deep Work: your usual longest stretch");
        Eq(23400.0, early.ClosesAt, "early: by the half hour after you usually start (6:30)");
        Eq("Get going by 6:30 AM", early.Text, "early: the time is in its name");
        Eq("By 6:30 AM", early.ProgressText, "early: due by then, until it's done");
        Eq(1.0, early.Target, "early is a yes/no quest");
        Eq(0.0, early.Progress, "starting at 9 doesn't make 6:30");
        Eq(9500.0, keys.Target, "keys: 80% of your usual, in 500s");
        var none = new QuestBasis();
        Eq(7200.0, QuestOf("work", facts, none).Target, "Work: 2 hours with no history");
        Eq(10800.0, QuestOf("workplus", facts, none).Target, "Beat your usual: 3 hours with no history");
        Eq(36000.0, QuestOf("early", facts, none).ClosesAt, "early: 10 AM with no history");
        Eq(2000.0, QuestOf("keys", facts, none).Target, "keys: 2,000 with no history");
        Eq(3600.0, QuestOf("work", facts, new QuestBasis { Work = 1800 }).Target, "Work: an hour at least");
        Eq(6 * 3600.0, QuestOf("work", facts, new QuestBasis { Work = 12 * 3600 }).Target, "Work: 6 hours at most");
        Quest deepLong = QuestOf("deep", facts, new QuestBasis { Stretch = 100 * 60 });
        Check(deepLong.Target == 5400 && deepLong.Xp == 75, "deep Work: 90 minutes at most, and an hour or more is worth more");
        facts.DayStartHour = 8;
        Eq(9 * 3600.0, QuestOf("early", facts, b).ClosesAt, "early: never before an hour into the day");
        facts.DayStartHour = 4;

        // the medians come from days that count: 3 or more of them
        var past = new QuestPast();
        Func<double, DayFacts> day = h => new DayFacts { Work = h * 3600, WorkStretch = h * 1800, Total = h * 3600 + 600, FirstStart = 8 * 3600, Keys = 4000 };
        past.Add(day(3)); past.Add(day(5));
        Eq(-1.0, past.Basis().Work, "two days: too few to tell");
        past.Add(day(0.2)); past.Add(new DayFacts());   // a short day and a day off don't count
        Eq(-1.0, past.Basis().Work, "short days and days off don't count");
        past.Add(day(4));
        QuestBasis pb = past.Basis();
        Check(pb.Work == 4 * 3600 && pb.Stretch == 2 * 3600 && pb.Start == 8 * 3600 && pb.Keys == 4000, "three days: their middle");
        for (int i = 0; i < 14; i++) past.Add(day(6));
        Eq(6 * 3600.0, past.Basis().Work, "only the last 14 days count");

        // the swap: another quest that can stand in that place, not one already on the list
        facts.Day = "2027-01-05"; facts.QuestSwap = -1;
        List<Quest> before = Game.QuestsFor(facts, true, true, true, true, null);
        bool swaps = true;
        for (int at = 0; at < before.Count; at++)
        {
            facts.QuestSwap = at;
            List<Quest> after = Game.QuestsFor(facts, true, true, true, true, null);
            var ids = new HashSet<string>();
            foreach (Quest x in after) ids.Add(x.Id);
            for (int k = 0; k < after.Count; k++)
                if (k == at ? after[k].Id == before[k].Id || !after[k].Swapped || after[k].Bonus != before[k].Bonus : after[k].Id != before[k].Id || after[k].Swapped) swaps = false;
            if (ids.Count != after.Count || at == 0 && !WorkKinds.Contains(after[0].Id) || after[at].Id != Game.QuestsFor(facts, true, true, true, true, null)[at].Id) swaps = false;
        }
        facts.QuestSwap = -1;
        Check(swaps, "a swap changes only that quest, for one of its kind, the same one every time");

        // texts
        Eq("6:30 AM", Game.ClockText(6.5 * 3600), "clock: half past"); Eq("10 AM", Game.ClockText(10 * 3600), "clock: on the hour");
        Eq("noon", Game.ClockText(12 * 3600), "clock: noon"); Eq("2:30 PM", Game.ClockText(14.5 * 3600), "clock: afternoon");
        Eq("By 10 AM", new Quest { Target = 1, ClosesAt = 36000 }.ProgressText, "a quest with a deadline says when");
        Eq("Missed", new Quest { Target = 3600, IsTime = true, Progress = 600, Missed = true }.ProgressText, "a missed quest says so");
        Eq("Done", new Quest { Target = 1, Progress = 1, Missed = true }.ProgressText, "done beats missed");

        // the new book starts the day after this build first runs with history: the days you played keep their quests and XP
        string stDir = NewDir();
        var st = new UsageStore(stDir);
        var old = new UsageStore(NewDir());
        old.EditSettings(x => x.QuestsFrom = "2999-01-01");
        DateTime today = new DateTime(2026, 12, 21);
        foreach (UsageStore s in new[] { st, old })
            for (int i = 1; i <= 20; i++) WorkDay(s, Fmt.Iso(today.AddDays(-i)), 3 + i % 3);
        var svc = Svc(st, today);
        GameState g = svc.GetGame();
        Eq("2026-12-22", st.GetSettings().QuestsFrom, "with history: new quests from tomorrow");
        Eq(Svc(old, today).GetGame().Xp, g.Xp, "so no XP changes, today's included");
        var fresh = new UsageStore(NewDir());
        Svc(fresh, today).GetGame();
        Eq("2026-12-21", fresh.GetSettings().QuestsFrom, "a new user: new quests from today");
        var kept = new UsageStore(NewDir());
        kept.EditSettings(x => x.QuestsFrom = "2026-01-01");
        Svc(kept, today).GetGame();
        Eq("2026-01-01", kept.GetSettings().QuestsFrom, "set once");

        // with the new book: the Work goal follows the last two weeks (4h in the middle: 3, 4 and 5 hour days)
        st.EditSettings(x => x.QuestsFrom = "2026-11-01");
        g = svc.GetGame();
        var goal = new Dictionary<string, double> { { "work", 12600 }, { "workplus", 16200 }, { "deep", 5400 }, { "morning", 3600 }, { "afternoon", 3600 } };
        Check(goal.ContainsKey(g.Quests[0].Id) && goal[g.Quests[0].Id] == g.Quests[0].Target, "today's Work goal from the last two weeks: " + g.Quests[0].Id + " " + g.Quests[0].Target);
        Eq(-1.0, g.QuestSecondsLeft, "no clock on today: no countdown");

        // deadlines: today's quests from the clock; a day with a deadline quest
        DateTime dl = today;
        Settings set = st.GetSettings();
        for (int i = 0; i < 60; i++)
        {
            var probe = Game.QuestsFor(new DayFacts { Day = Fmt.Iso(today.AddDays(i)), NewQuests = true }, false, set.TrackSites, set.InputStats, false, null);
            if (probe.Exists(x => x.ClosesAt >= 0 && x.ClosesAt < 15 * 3600)) { dl = today.AddDays(i); break; }
        }
        DateTime now = dl.AddHours(15);
        var svc2 = Svc(st, dl);
        svc2.Clock = () => now;
        g = svc2.GetGame();
        Near(13 * 3600, g.QuestSecondsLeft, "new quests at 4 AM");
        bool missed = false, rightly = true;
        foreach (Quest q in g.Quests)
        {
            bool due = q.ClosesAt >= 0 && q.ClosesAt <= 15 * 3600 && !q.Done;
            if (q.Missed != due) rightly = false;
            if (q.Missed) missed = true;
        }
        Check(missed && rightly, "past its deadline and not done: missed; the rest are not");
        now = dl.AddHours(26);   // 2 AM: still the same day
        Near(2 * 3600, svc2.GetGame().QuestSecondsLeft, "after midnight the day goes on until 4 AM");
        now = dl.AddDays(-2);
        g = svc2.GetGame();
        Check(g.QuestSecondsLeft < 0 && !g.Quests.Exists(q => q.Missed), "a clock on another day: nothing missed");

        // the swap, once a day, kept in the data and seen by the replay
        now = dl.AddHours(9);
        g = svc2.GetGame();
        Check(!g.SwapUsed, "a swap is left today");
        int pick = g.Quests.FindIndex(q => !q.Done && q.Swappable);
        string was = g.Quests[pick].Id;
        Quest got = svc2.SwapQuest(pick);
        g = svc2.GetGame();
        Check(got.Id != was && got.Swapped && g.Quests[pick].Id == got.Id && g.SwapUsed, "a swap trades a quest for another: " + was + " for " + got.Id);
        Throws(() => svc2.SwapQuest(pick == 0 ? 1 : 0), "one swap a day");
        Throws(() => svc2.SwapQuest(9), "no such quest");
        Eq(pick, svc2.GetDayFacts(Fmt.Iso(dl)).QuestSwap, "the swap is part of the day the replay sees");
        Eq(got.Id, Svc(new UsageStore(stDir), dl).GetGame().Quests[pick].Id, "and stays: the next start sees it");
    }
}
