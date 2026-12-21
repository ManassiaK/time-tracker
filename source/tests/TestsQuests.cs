using System;
using System.Collections.Generic;
using TimeTracker;

/// <summary>The daily quests (CoreQuests.cs): the 2026-12 book (play, a break, a habit; no Work or focus quests), goals
/// that follow your usual day, deadlines, the swap, and the day the new book starts (TestGame has the first book).</summary>
static partial class T
{
    static readonly HashSet<string> RestKinds = new HashSet<string> { "break", "breaks3" };
    static readonly HashSet<string> HabitKinds = new HashSet<string> { "early", "keys" };
    static readonly HashSet<string> GoneKinds = new HashSet<string> { "work2h", "deep45", "morning", "work3h", "focus" };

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
        // the 2026-12 book: play first, then a break, then a habit; every kind comes up, each measures the right thing
        var facts = new DayFacts { NewQuests = true, Work = 7300, WorkStretch = 2800, MorningWork = 3700, Games = 3700, Keys = 2500, Sites = 6,
                                   FocusDone = 1, FirstStart = 9 * 3600, HadBreak = true, LunchBreak = true, Breaks10 = 2 };
        facts.Cats["Work"] = 7300; facts.Cats["Games"] = 3700; facts.Cats["System"] = 5000; facts.Cats["Social"] = 600;
        facts.Apps["a.exe"] = 100; facts.Apps["b.exe"] = 100;
        var expect = new Dictionary<string, double> { { "games1h", 3700 }, { "apps5", 2 }, { "sites5", 6 }, { "allround", 2 },
            { "break", 1 }, { "breaks3", 2 }, { "early", 1 }, { "keys", 2500 } };
        var seen = new HashSet<string>();
        bool same = true, shape = true, measured = true, brief = true, told = true, swappable = true, nonGamer = true, optional = true, firstBook = true;
        for (int i = 0; i < 200; i++)
        {
            facts.Day = Fmt.Iso(new DateTime(2026, 12, 21).AddDays(i));
            var q = Game.QuestsFor(facts, true, true, true, true, null);
            var again = Game.QuestsFor(facts, true, true, true, true, null);
            for (int k = 0; k < q.Count; k++) if (q[k].Id != again[k].Id) same = false;
            if (q.Count != 4 || q[0].Kind != "play" || !RestKinds.Contains(q[1].Id) || !HabitKinds.Contains(q[2].Id) || q[0].Bonus || !q[3].Bonus) shape = false;
            foreach (Quest x in q)
            {
                seen.Add(x.Id);
                if (!expect.ContainsKey(x.Id) || Math.Abs(expect[x.Id] - x.Progress) > 1e-6 || x.Kind == "work" || GoneKinds.Contains(x.Id)) measured = false;
                if (string.IsNullOrEmpty(x.Short) || x.Short.Length > 16) brief = false;
                if (string.IsNullOrEmpty(x.Icon) || string.IsNullOrEmpty(x.Hint) || x.Xp != (x.Bonus ? Game.BonusQuestXp : 50)) told = false;
            }
            foreach (Quest x in Game.QuestsFor(facts, true, true, true, false, null)) if (!x.Swappable) swappable = false;
            foreach (Quest x in Game.QuestsFor(facts, false, true, true, true, null)) if (x.Id == "games1h") nonGamer = false;
            foreach (Quest x in Game.QuestsFor(facts, true, false, false, true, null)) if (x.Id == "sites5" || x.Id == "keys") optional = false;
            facts.NewQuests = false;
            var old = Game.QuestsFor(facts, true, true, true, true, null);
            if (old[0].Kind != "work" || old[1].Kind != "play" || old[2].Kind != "habit" || old.Exists(x => x.Id == "allround" || x.Id == "breaks3")) firstBook = false;
            facts.NewQuests = true;
        }
        Check(same, "new book: the same day always gets the same quests");
        Check(shape, "new book: one for play, a break, a habit, the bonus last");
        Check(measured, "new book: each quest measures the right thing, and none is about Work or focus");
        Check(brief, "new book: each has a short name that fits its box on Progress");
        Check(told, "new book: each has an icon and a hint, and is worth 50 XP (the bonus 25)");
        Check(swappable, "new book: each of the three can be swapped");
        Eq(expect.Count, seen.Count, "new book: every quest comes up in 200 days");
        Check(nonGamer, "new book: no games quest without recent games");
        Check(optional, "new book: no site or key quests when those aren't tracked");
        Check(firstBook, "days before the new book keep the first one: Work, play, a habit");

        // goals that follow your last two weeks, within bounds; the plain goals with too few days to tell
        var b = new QuestBasis { Start = 6 * 3600 + 10 * 60, Keys = 12000 };
        Quest early = QuestOf("early", facts, b), keys = QuestOf("keys", facts, b);
        Eq(23400.0, early.ClosesAt, "early: by the half hour after you usually start (6:30)");
        Eq("Get going by 6:30 AM", early.Text, "early: the time is in its name");
        Eq("By 6:30 AM", early.ProgressText, "early: due by then, until it's done");
        Eq(1.0, early.Target, "early is a yes/no quest");
        Eq(0.0, early.Progress, "starting at 9 doesn't make 6:30");
        Eq(9500.0, keys.Target, "keys: 80% of your usual, in 500s");
        var none = new QuestBasis();
        Eq(36000.0, QuestOf("early", facts, none).ClosesAt, "early: 10 AM with no history");
        Eq(2000.0, QuestOf("keys", facts, none).Target, "keys: 2,000 with no history");
        Eq(13.5 * 3600, QuestOf("early", facts, new QuestBasis { Start = 13 * 3600 + 10 * 60 }).ClosesAt, "early: a late riser's usual start (1:30 PM)");
        Eq(15 * 3600.0, QuestOf("early", facts, new QuestBasis { Start = 20 * 3600 }).ClosesAt, "early: 3 PM at the latest");
        Eq(1000.0, QuestOf("keys", facts, new QuestBasis { Keys = 600 }).Target, "keys: 1,000 at least");
        facts.DayStartHour = 8;
        Eq(9 * 3600.0, QuestOf("early", facts, b).ClosesAt, "early: never before an hour into the day");
        facts.DayStartHour = 4;

        // the medians come from days that count: 3 or more of them
        var past = new QuestPast();
        Func<double, double, DayFacts> day = (start, k) => new DayFacts { Total = 3 * 3600, FirstStart = start * 3600, Keys = k };
        past.Add(day(8, 4000)); past.Add(day(10, 6000));
        Check(past.Basis().Start == -1 && past.Basis().Keys == -1, "two days: too few to tell");
        past.Add(new DayFacts { Total = 600, FirstStart = 5 * 3600, Keys = 100 }); past.Add(new DayFacts());   // a short day and a day off don't count
        Check(past.Basis().Start == -1 && past.Basis().Keys == -1, "short days and days off don't count");
        past.Add(day(9, 5000));
        QuestBasis pb = past.Basis();
        Check(pb.Start == 9 * 3600 && pb.Keys == 5000, "three days: their middle");
        for (int i = 0; i < 14; i++) past.Add(day(7, 3000));
        Check(past.Basis().Start == 7 * 3600 && past.Basis().Keys == 3000, "only the last 14 days count");

        // the swap: another quest that can stand in that place, not one already on the list
        facts.Day = "2027-01-05"; facts.QuestSwap = -1;
        List<Quest> before = Game.QuestsFor(facts, true, true, true, true, null);
        bool swaps = true;
        for (int at = 0; at < before.Count; at++)
        {
            facts.QuestSwap = at;
            List<Quest> after = Game.QuestsFor(facts, true, true, true, true, null);
            if (!before[at].Swappable) { swaps &= after[at].Id == before[at].Id; continue; }
            var ids = new HashSet<string>();
            foreach (Quest x in after) ids.Add(x.Id);
            for (int k = 0; k < after.Count; k++)
                if (k == at ? after[k].Id == before[k].Id || !after[k].Swapped || after[k].Bonus != before[k].Bonus : after[k].Id != before[k].Id || after[k].Swapped) swaps = false;
            if (ids.Count != after.Count || at < 3 && after[at].Kind != before[at].Kind || at == 1 && !RestKinds.Contains(after[1].Id)) swaps = false;
            if (after[at].Id != Game.QuestsFor(facts, true, true, true, true, null)[at].Id) swaps = false;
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
        var old2 = new UsageStore(NewDir());
        old2.EditSettings(x => x.QuestsFrom = "2999-01-01");
        DateTime today = new DateTime(2026, 12, 21);
        foreach (UsageStore s in new[] { st, old2 })
            for (int i = 1; i <= 30; i++) WorkDay(s, Fmt.Iso(today.AddDays(-i)), 3 + i % 3);
        var svc = Svc(st, today);
        GameState g = svc.GetGame();
        Eq("2026-12-22", st.GetSettings().QuestsFrom, "with history: new quests from tomorrow");
        Eq(Svc(old2, today).GetGame().Xp, g.Xp, "so no XP changes, today's included");
        Check(g.Quests[0].Kind == "work" && g.Badges.Exists(x => x.Family == "workq" && x.Earned && !x.Retired), "today still has a Work quest, and Work Quest Master goes on");
        var fresh = new UsageStore(NewDir());
        Svc(fresh, today).GetGame();
        Eq("2026-12-21", fresh.GetSettings().QuestsFrom, "a new user: new quests from today");
        var kept = new UsageStore(NewDir());
        kept.EditSettings(x => x.QuestsFrom = "2026-01-01");
        Svc(kept, today).GetGame();
        Eq("2026-01-01", kept.GetSettings().QuestsFrom, "set once");

        // Work Quest Master: what it counts is gone. Earned before the new book: it stays, and stops there
        st.EditSettings(x => x.QuestsFrom = Fmt.Iso(today));
        g = svc.GetGame();
        Badge wq = g.Badges.Find(x => x.Family == "workq" && !x.Earned);
        Check(!g.Quests.Exists(x => x.Kind == "work") && wq != null && wq.Retired && g.Badges.Exists(x => x.Family == "workq" && x.Earned),
              "Work quests end with the new book; Work Quest Master keeps what you earned, and its next tier says it stops");
        // never earned: not listed
        st.EditSettings(x => x.QuestsFrom = "2026-11-01");
        g = svc.GetGame();
        Check(!g.Badges.Exists(x => x.Family == "workq"), "Work Quest Master isn't listed for someone who never had Work quests");
        Check(g.Badges.Exists(x => x.Family == "habitq") && g.Badges.Exists(x => x.Family == "playq"), "the other quest badges are");
        Eq(-1.0, g.QuestSecondsLeft, "a clock on another day: no countdown");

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
